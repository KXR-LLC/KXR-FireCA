using System;

namespace FireCA
{
    public enum UnitSystem { SI, USFire }

    /// <summary>
    /// The Unit System: the setting that selects SI units or US fire units for every readout
    /// (docs/06-instruction-tools.md). The simulation stays in SI. The Unit System changes the display only.
    /// </summary>
    public static class Units
    {
        public const double ChainM = 20.1168;
        public const double FootM = 0.3048;
        public const double MileM = 1609.344;
        public const double AcreHa = 0.404686;
        /// <summary>One chain per hour, in m/min.</summary>
        public const double ChainPerHourMPerMin = 0.33528;
        public const double MphMps = 0.44704;
        /// <summary>One knot, in m/s. The wind speed of the US fire units is in knots (docs/decisions.md, decision D47).</summary>
        public const double KnotMps = 1852.0 / 3600.0;
        /// <summary>The Unit System at the start of the scene.</summary>
        public const UnitSystem Default = UnitSystem.USFire;

        public static UnitSystem System { get; private set; } = Default;
        public static bool IsSI => System == UnitSystem.SI;
        /// <summary>Raised after the Unit System changes.</summary>
        public static event Action Changed;

        public static void Set(UnitSystem system)
        {
            if (system == System) return;
            System = system;
            Changed?.Invoke();
        }

        /// <summary>A distance: m and km, or ft, chains, and miles.</summary>
        public static string Distance(double meters)
        {
            double a = Math.Abs(meters);
            if (IsSI) return a < 10000.0 ? $"{meters:F0} m" : $"{meters / 1000.0:F2} km";
            if (a < ChainM) return $"{meters / FootM:F0} ft";
            if (a < MileM) return $"{meters / ChainM:F1} chains";
            return $"{meters / MileM:F2} miles";
        }

        /// <summary>A short length, such as a flame length: m or ft.</summary>
        public static string Length(double meters) => IsSI ? $"{meters:F1} m" : $"{meters / FootM:F1} ft";

        public static string Area(double hectares) => IsSI ? $"{hectares:F1} ha" : $"{hectares / AcreHa:F1} acres";

        public static string RateOfSpread(double metersPerSecond)
        {
            double mPerMin = metersPerSecond * 60.0;
            return IsSI ? $"{mPerMin:F1} m/min" : $"{mPerMin / ChainPerHourMPerMin:F1} chains/h";
        }

        public static string FlameLength(double meters) => Length(meters);

        public static double WindSpeedValue(double metersPerSecond) => IsSI ? metersPerSecond : metersPerSecond / KnotMps;
        public static string WindSpeedUnit => IsSI ? "m/s" : "kt";
        public static string WindSpeed(double metersPerSecond) => $"{WindSpeedValue(metersPerSecond):F1} {WindSpeedUnit}";

        public static double TemperatureValue(double celsius) => IsSI ? celsius : celsius * 9.0 / 5.0 + 32.0;
        public static string TemperatureUnit => IsSI ? "deg C" : "deg F";
        public static string Temperature(double celsius) => $"{TemperatureValue(celsius):F1} {TemperatureUnit}";

        /// <summary>A rate of spread without the unit: m/min or chains/h.</summary>
        public static double RateOfSpreadValue(double metersPerSecond) => IsSI ? metersPerSecond * 60.0 : metersPerSecond * 60.0 / ChainPerHourMPerMin;
        public static string RateOfSpreadUnit => IsSI ? "m/min" : "chains/h";
        public static double LengthValue(double meters) => IsSI ? meters : meters / FootM;
        public static string LengthUnit => IsSI ? "m" : "ft";

        public static string Elevation(double meters) => IsSI ? $"{meters:F0} m" : $"{meters / FootM:F0} ft";

        /// <summary>A round length for the scale bar that is at most the given length, and its text.</summary>
        public static double RoundLength(double maxMeters, out string text)
        {
            if (IsSI)
            {
                double m = RoundDown(maxMeters);
                text = m >= 1000.0 ? $"{m / 1000.0:G3} km" : $"{m:G3} m";
                return m;
            }
            if (maxMeters >= MileM)
            {
                double miles = RoundDown(maxMeters / MileM);
                text = miles == 1.0 ? "1 mile" : $"{miles:G3} miles";
                return miles * MileM;
            }
            if (maxMeters >= ChainM)
            {
                double chains = RoundDown(maxMeters / ChainM);
                text = chains == 1.0 ? "1 chain" : $"{chains:G3} chains";
                return chains * ChainM;
            }
            double feet = RoundDown(maxMeters / FootM);
            text = $"{feet:G3} ft";
            return feet * FootM;
        }

        // The largest value of 1, 2, or 5 times a power of 10 that is at most the value.
        static double RoundDown(double value)
        {
            if (value <= 0.0) return 0.0;
            double power = Math.Pow(10.0, Math.Floor(Math.Log10(value)));
            double lead = value / power;
            return (lead >= 5.0 ? 5.0 : lead >= 2.0 ? 2.0 : 1.0) * power;
        }
    }
}
