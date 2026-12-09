using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireCA
{
    /// <summary>The content of the Record file of a Scenario: the observed perimeters of a real fire.</summary>
    [Serializable]
    public sealed class RecordData
    {
        public string source = "";
        public Perimeter[] perimeters = Array.Empty<Perimeter>();

        [Serializable]
        public sealed class Perimeter
        {
            public string name = "";
            /// <summary>Hours from the start of the Scenario.</summary>
            public float hour;
            /// <summary>The area that the source states, ha. 0 when the source states no area.</summary>
            public float areaHa;
            public Ring[] rings = Array.Empty<Ring>();
        }

        /// <summary>One closed ring: x0, z0, x1, z1, and so on, in meters from the southwest corner of the Scenario.</summary>
        [Serializable]
        public sealed class Ring
        {
            public float[] xz = Array.Empty<float>();
        }
    }

    /// <summary>The comparison of the model with one perimeter of the Record.</summary>
    public struct RecordScore
    {
        public string Name;
        public double Hour;
        /// <summary>The area inside the perimeter of the Record, on the Fire Grid, ha.</summary>
        public double ObservedHa;
        /// <summary>The area that the model burned up to the time of the perimeter, ha.</summary>
        public double ModelHa;
        /// <summary>The area that both hold, ha.</summary>
        public double BothHa;
        /// <summary>The Sorensen index: 2 * both / (observed + model). 1 is a perfect match, and 0 is no overlap.</summary>
        public double Sorensen => ObservedHa + ModelHa > 0.0 ? 2.0 * BothHa / (ObservedHa + ModelHa) : 0.0;
        /// <summary>The Jaccard index: both / (observed + model - both).</summary>
        public double Jaccard => ObservedHa + ModelHa - BothHa > 0.0 ? BothHa / (ObservedHa + ModelHa - BothHa) : 0.0;
    }

    /// <summary>
    /// The Record of a Scenario on the Fire Grid (docs/decisions.md, decision D54). Each cell holds the time of the
    /// first perimeter of the Record that has the cell inside, in seconds from the start of the Scenario, or
    /// SpreadSolver.NotIgnited. The Map View draws the perimeters from the texture. Compare gives the scores.
    /// </summary>
    public sealed class FireRecord : IDisposable
    {
        public RecordData Data { get; }
        /// <summary>Row-major, row 0 is the south edge. The same layout as the Arrival Time.</summary>
        public float[] ArrivalS { get; }
        public Texture2D Texture { get; private set; }
        public int Cells { get; }
        public float CellSizeM { get; }

        public FireRecord(RecordData data, int cells, float cellSizeM)
        {
            Data = data;
            Cells = cells;
            CellSizeM = cellSizeM;
            ArrivalS = Rasterize(data, cells, cellSizeM);
            Texture = new Texture2D(cells, cells, TextureFormat.RFloat, false, true)
            {
                name = "FireCA Record", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            Texture.SetPixelData(ArrivalS, 0);
            Texture.Apply(false, false);
        }

        public void Dispose()
        {
            if (Texture == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(Texture);
            else UnityEngine.Object.DestroyImmediate(Texture);
            Texture = null;
        }

        /// <summary>
        /// Fills each perimeter by the even-odd rule over all its rings, at the centers of the cells. A cell keeps the
        /// earliest time.
        /// </summary>
        public static float[] Rasterize(RecordData data, int cells, float cellSizeM)
        {
            var arrival = new float[cells * cells];
            for (int i = 0; i < arrival.Length; i++) arrival[i] = SpreadSolver.NotIgnited;
            if (data?.perimeters == null) return arrival;
            var crossings = new List<float>();
            foreach (RecordData.Perimeter perimeter in data.perimeters)
            {
                if (perimeter?.rings == null) continue;
                float time = perimeter.hour * 3600f;
                for (int j = 0; j < cells; j++)
                {
                    float z = (j + 0.5f) * cellSizeM;
                    crossings.Clear();
                    foreach (RecordData.Ring ring in perimeter.rings)
                    {
                        float[] p = ring?.xz;
                        if (p == null || p.Length < 6) continue;
                        int count = p.Length / 2;
                        for (int a = 0, b = count - 1; a < count; b = a++)
                        {
                            float za = p[2 * a + 1], zb = p[2 * b + 1];
                            if ((za > z) == (zb > z)) continue;
                            float xa = p[2 * a], xb = p[2 * b];
                            crossings.Add(xa + (z - za) / (zb - za) * (xb - xa));
                        }
                    }
                    if (crossings.Count < 2) continue;
                    crossings.Sort();
                    for (int k = 0; k + 1 < crossings.Count; k += 2)
                    {
                        // The cells with a center between the two crossings.
                        int i0 = Mathf.Max(0, Mathf.CeilToInt(crossings[k] / cellSizeM - 0.5f));
                        int i1 = Mathf.Min(cells - 1, Mathf.FloorToInt(crossings[k + 1] / cellSizeM - 0.5f));
                        int row = j * cells;
                        for (int i = i0; i <= i1; i++)
                            if (time < arrival[row + i]) arrival[row + i] = time;
                    }
                }
            }
            return arrival;
        }

        /// <summary>
        /// Compares an Arrival Time field of the model with each perimeter of the Record at the time of the perimeter.
        /// A perimeter later than untilS is not in the result.
        /// </summary>
        public List<RecordScore> Compare(float[] modelArrivalS, double untilS)
        {
            var scores = new List<RecordScore>();
            if (Data?.perimeters == null || modelArrivalS == null || modelArrivalS.Length != ArrivalS.Length) return scores;
            double cellHa = (double)CellSizeM * CellSizeM / 10000.0;
            foreach (RecordData.Perimeter perimeter in Data.perimeters)
            {
                float time = perimeter.hour * 3600f;
                if (time > untilS) continue;
                long observed = 0, model = 0, both = 0;
                for (int i = 0; i < ArrivalS.Length; i++)
                {
                    bool o = ArrivalS[i] <= time, m = modelArrivalS[i] <= time;
                    if (o) observed++;
                    if (m) model++;
                    if (o && m) both++;
                }
                scores.Add(new RecordScore
                {
                    Name = perimeter.name, Hour = perimeter.hour, ObservedHa = observed * cellHa, ModelHa = model * cellHa, BothHa = both * cellHa,
                });
            }
            return scores;
        }
    }
}
