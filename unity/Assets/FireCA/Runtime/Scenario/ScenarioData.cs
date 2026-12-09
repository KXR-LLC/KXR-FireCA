using System;
using UnityEngine;

namespace FireCA
{
    /// <summary>The content of a scenario.json file. Field names, types, and units follow docs/01-data-layers.md.</summary>
    [Serializable]
    public sealed class ScenarioData
    {
        public string name = "";
        public int gridSize;
        public float cellSizeM;
        public string elevationFile = "elevation.r32";
        public string fuelFile = "fuel.png";
        /// <summary>Optional. The Ground Image: a JPEG or PNG color image of the ground. See docs/decisions.md, decision D29.</summary>
        public string groundImageFile = "";
        /// <summary>Optional. The file of the Record: the observed perimeters of a real fire (docs/decisions.md, decision D54).</summary>
        public string recordFile = "";
        public float latitudeDeg;
        public int dayOfYear;
        public float startSolarHour;
        public WeatherData weather = new WeatherData();
        public MoistureData moisture = new MoistureData();
        public IgnitionData[] ignitions = Array.Empty<IgnitionData>();
        /// <summary>Optional. See docs/decisions.md, decision D3.</summary>
        public CameraPresetData[] cameraPresets = Array.Empty<CameraPresetData>();
        /// <summary>Optional named points of the terrain. See docs/decisions.md, decision D3.</summary>
        public LandmarkData[] landmarks = Array.Empty<LandmarkData>();

        /// <summary>Optional. The place of the Scenario on the Earth (docs/decisions.md, decision D50).</summary>
        public GeoreferenceData georeference = new GeoreferenceData();

        /// <summary>
        /// The UTM coordinate of the corner of the Scenario at X = 0 and Z = 0. X goes east and Z goes north.
        /// A utmZone of 0 means that the Scenario has no place on the Earth.
        /// </summary>
        [Serializable]
        public sealed class GeoreferenceData
        {
            public int utmZone;
            public bool northernHemisphere = true;
            public double originEastingM;
            public double originNorthingM;
            public string datum = "";
        }

        /// <summary>True when the Scenario has a place on the Earth.</summary>
        public bool HasGeoreference => georeference != null && georeference.utmZone >= 1 && georeference.utmZone <= 60;

        /// <summary>The latitude (degrees north) and the longitude (degrees east) of a world position. False with no georeference.</summary>
        public bool TryLatLon(double xM, double zM, out double latitudeDeg, out double longitudeDeg)
        {
            latitudeDeg = longitudeDeg = 0.0;
            if (!HasGeoreference) return false;
            Geo.UtmToLatLon(georeference.utmZone, georeference.northernHemisphere, georeference.originEastingM + xM,
                georeference.originNorthingM + zM, out latitudeDeg, out longitudeDeg);
            return true;
        }

        /// <summary>
        /// A world position as text: the latitude and the longitude for a Scenario with a georeference, and East and
        /// North in meters from the corner of the Scenario otherwise.
        /// </summary>
        public string PositionText(double xM, double zM) => TryLatLon(xM, zM, out double latitude, out double longitude)
            ? Geo.Format(latitude, longitude)
            : $"East {xM:F0} m   North {zM:F0} m";

        /// <summary>Optional. The Resources of the Scenario (docs/07-suppression-spotting.md, "Scenario fields").</summary>
        public ResourcesData resources = new ResourcesData();

        /// <summary>The counts of the Resources and the times of the aircraft. The values are the defaults for a Scenario with no resources object.</summary>
        [Serializable]
        public sealed class ResourcesData
        {
            public int handCrewType1 = 1;
            public int handCrewType2 = 2;
            public int dozer = 1;
            public int airTanker = 1;
            public int helicopter = 1;
            public float airTankerFirstDropMin = 20f;
            public float airTankerTurnaroundMin = 45f;
            public float helicopterFirstDropMin = 6f;
            public float helicopterTurnaroundMin = 6f;
        }

        [Serializable]
        public sealed class LandmarkData
        {
            public string name = "";
            public float xM;
            public float zM;
        }

        public const string LandmarkChuteBase = "chuteBase";
        public const string LandmarkChuteTop = "chuteTop";

        /// <summary>Finds a landmark by name. Returns false when the Scenario has no landmark with the name.</summary>
        public bool TryGetLandmark(string landmarkName, out Vector2 positionXZ)
        {
            positionXZ = default;
            if (landmarks == null) return false;
            foreach (var landmark in landmarks)
            {
                if (landmark == null || landmark.name != landmarkName) continue;
                positionXZ = new Vector2(landmark.xM, landmark.zM);
                return true;
            }
            return false;
        }

        [Serializable]
        public sealed class WeatherData
        {
            public float tempMaxC;
            public float tempMinC;
            public float rhMinPct;
            public float referenceElevationM;
            public float lapseRateCPerKm;
            public float stabilityKPerM;
            public WindEntry[] wind = Array.Empty<WindEntry>();
            /// <summary>
            /// Optional. The observed air temperature and humidity at the reference elevation, by time. With one entry
            /// or more, the Weather Model uses these values in place of the daily curve of tempMaxC, tempMinC, and
            /// rhMinPct (docs/decisions.md, decision D54).
            /// </summary>
            public WeatherObservation[] observations = Array.Empty<WeatherObservation>();
        }

        [Serializable]
        public sealed class WeatherObservation
        {
            /// <summary>Hours from the start of the Scenario.</summary>
            public float hour;
            public float tempC;
            public float rhPct;
        }

        [Serializable]
        public sealed class WindEntry
        {
            public float hour;
            public float speedMps;
            public float fromDeg;
        }

        [Serializable]
        public sealed class MoistureData
        {
            public float m1Pct;
            public float m10Pct;
            public float m100Pct;
            public float livePct;
        }

        [Serializable]
        public sealed class IgnitionData
        {
            public float hour;
            public float xM;
            public float zM;
            public float radiusM;
        }

        [Serializable]
        public sealed class CameraPresetData
        {
            public string name = "";
            public Vector3 positionM;
            public Vector3 lookAtM;
        }

        /// <summary>The default values from the example in docs/01-data-layers.md.</summary>
        public static ScenarioData CreateDefault(string name, int gridSize)
        {
            return new ScenarioData
            {
                name = name,
                gridSize = gridSize,
                cellSizeM = 2.0f,
                elevationFile = "elevation.r32",
                fuelFile = "fuel.png",
                latitudeDeg = 37.0f,
                dayOfYear = 213,
                startSolarHour = 13.0f,
                weather = new WeatherData
                {
                    tempMaxC = 35.0f,
                    tempMinC = 16.0f,
                    rhMinPct = 12.0f,
                    referenceElevationM = 1200.0f,
                    lapseRateCPerKm = 6.5f,
                    stabilityKPerM = 0.003f,
                    wind = new[]
                    {
                        new WindEntry { hour = 0.0f, speedMps = 4.0f, fromDeg = 225.0f },
                        new WindEntry { hour = 3.0f, speedMps = 7.0f, fromDeg = 250.0f },
                    },
                },
                moisture = new MoistureData { m1Pct = 5.0f, m10Pct = 6.0f, m100Pct = 8.0f, livePct = 80.0f },
                ignitions = new[] { new IgnitionData { hour = 0.0f, xM = 4100.0f, zM = 1500.0f, radiusM = 6.0f } },
            };
        }
    }
}
