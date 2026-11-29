using System;
using UnityEngine;

namespace FireCA
{
    /// <summary>The values of one Fire Grid cell that a Probe reads from the simulation.</summary>
    public struct ProbeValues
    {
        // From the readback of the simulation textures.
        public float M1;
        public float InsolationWm2;
        /// <summary>The Slope gradient (rise over run) on X and on Z.</summary>
        public Vector2 Gradient;
        /// <summary>The Surface Wind at 6.1 m (X, Z), m/s.</summary>
        public Vector2 Wind;
        public float ArrivalS;
        public int FuelCode;
        public Vector4 SpreadA, SpreadB;
        /// <summary>The Treatment of the cell. R: Fireline type, G: breach mark, B: retardant ratio, A: water ratio.</summary>
        public Vector4 Treatment;
        public float RetardantStrength, WaterStrength;
        // From the Weather Model and the CPU copy of Elevation, at the time of the readback.
        public float M10, M100, MLive;
        public float AirTempC, RhPct, ElevationM;
        public double ClockS;
        public float SourceHoldS;
    }

    public enum FireBehaviorClass { Low, Moderate, High, Extreme }
    public enum CellState { Unburned, Flaming, Smoldering, BurnedOut }

    /// <summary>
    /// The readouts of the Probe Panel for one cell (docs/06-instruction-tools.md, "Probe Panel"). The values of the
    /// simulation come from the textures. The wind factor, the slope factor, and the check of the head rate of
    /// spread come from the Reference Model.
    /// </summary>
    public sealed class ProbeReading
    {
        public ProbeValues Values;
        public double SlopePct;
        /// <summary>The direction that the slope faces, degrees clockwise from north.</summary>
        public double AspectDeg;
        /// <summary>The upslope direction, degrees clockwise from north.</summary>
        public double UpslopeDeg;
        public string FuelName;
        public double FuelDepthM, MxDeadPct;
        public double WindSpeedMps, WindFromDeg, WindToDeg, MidflameMps;
        public bool Sunlit;
        public bool Burnable;
        /// <summary>The reason why the cell does not burn, or null.</summary>
        public string NotBurnReason;
        // Fire behavior, from Spread A and Spread B.
        public double R0Mps, HeadRosMps, HeadDeg, FlameLengthM, ReactionKwM2, ResidenceS;
        public FireBehaviorClass Class;
        /// <summary>The fire behavior of the Reference Model for the values of the cell.</summary>
        public FireBehavior Model;
        /// <summary>True when the head rate of the Reference Model differs from Spread A by more than 1 percent.</summary>
        public bool ModelMismatch;
        /// <summary>The three parts of the spread budget bar, m/s. The parts sum to the head rate of spread.</summary>
        public double BudgetNoWindMps, BudgetWindMps, BudgetSlopeMps;
        public CellState State;
        public bool Ignited;
        /// <summary>The Treatment of the cell as a text, for example "hand line" or "retardant 67 %".</summary>
        public string TreatmentText = "none";
        /// <summary>True for a Fireline cell that is not breached.</summary>
        public bool IntactFireline;
    }

    public static class ProbeModel
    {
        /// <summary>A cell is sunlit when its insolation is above this value, W/m2.</summary>
        public const float SunlitWm2 = 200f;
        public const double MismatchLimit = 0.01;

        /// <summary>The fire behavior class of a flame length, from the hauling chart (Andrews and Rothermel 1982).</summary>
        public static FireBehaviorClass ClassOf(double flameLengthM)
        {
            if (flameLengthM < 1.2) return FireBehaviorClass.Low;
            if (flameLengthM < 2.4) return FireBehaviorClass.Moderate;
            if (flameLengthM <= 3.4) return FireBehaviorClass.High;
            return FireBehaviorClass.Extreme;
        }

        public static string ClassMeaning(FireBehaviorClass c)
        {
            switch (c)
            {
                case FireBehaviorClass.Low: return "Hand tools can work at the fire edge.";
                case FireBehaviorClass.Moderate: return "Too intense for hand tools at the head.";
                case FireBehaviorClass.High: return "Control at the head will probably fail.";
                default: return "Control at the head fails.";
            }
        }

        public static string StateName(CellState state)
        {
            switch (state)
            {
                case CellState.Flaming: return "Flaming";
                case CellState.Smoldering: return "Smoldering";
                case CellState.BurnedOut: return "Burned out";
                default: return "Unburned";
            }
        }

        static double Azimuth(double x, double z)
        {
            double deg = Math.Atan2(x, z) * 180.0 / Math.PI;
            return deg < 0.0 ? deg + 360.0 : deg;
        }

        public static ProbeReading Compute(in ProbeValues v)
        {
            var r = new ProbeReading { Values = v };
            double slope = v.Gradient.magnitude;
            r.SlopePct = slope * 100.0;
            r.UpslopeDeg = slope > 1e-6 ? Azimuth(v.Gradient.x, v.Gradient.y) : 0.0;
            r.AspectDeg = (r.UpslopeDeg + 180.0) % 360.0;

            FuelConstants k = FuelTable.Get(v.FuelCode);
            r.FuelName = FuelCodes.NameOf(v.FuelCode);
            r.Burnable = k.Burnable;
            r.FuelDepthM = k.Burnable ? k.DepthFt * ReferenceModel.FtToM : 0.0;
            r.MxDeadPct = k.Burnable ? k.MxDead * 100.0 : 0.0;
            if (!k.Burnable) r.NotBurnReason = $"fuel code {v.FuelCode} ({r.FuelName})";
            // The Treatment (docs/07-suppression-spotting.md). An intact Fireline cell has no fuel.
            int lineType = Mathf.RoundToInt(v.Treatment.x * 255f);
            bool breached = v.Treatment.y > 0.5f;
            r.IntactFireline = lineType > 0 && !breached;
            var parts = new System.Collections.Generic.List<string>();
            if (lineType > 0) parts.Add((lineType == 2 ? "dozer line" : "hand line") + (breached ? ", breached" : ""));
            if (v.Treatment.z > 0f) parts.Add($"retardant {v.Treatment.z * 100f:F0} %");
            if (v.Treatment.w > 0f) parts.Add($"water {v.Treatment.w * 100f:F0} %");
            if (parts.Count > 0) r.TreatmentText = string.Join(", ", parts);
            if (k.Burnable && r.IntactFireline)
            {
                r.Burnable = false;
                r.NotBurnReason = "the Fireline";
            }

            r.WindSpeedMps = v.Wind.magnitude;
            r.WindToDeg = r.WindSpeedMps > 1e-6 ? Azimuth(v.Wind.x, v.Wind.y) : 0.0;
            r.WindFromDeg = (r.WindToDeg + 180.0) % 360.0;
            r.MidflameMps = k.Burnable ? k.WindAdjustmentFactor * r.WindSpeedMps : 0.0;
            r.Sunlit = v.InsolationWm2 > SunlitWm2;

            r.HeadRosMps = v.SpreadA.x;
            r.HeadDeg = v.SpreadA.x > 0f ? Azimuth(v.SpreadA.y, v.SpreadA.z) : 0.0;
            r.ReactionKwM2 = v.SpreadB.x;
            r.ResidenceS = v.SpreadB.y;
            r.FlameLengthM = v.SpreadB.z;
            r.R0Mps = v.SpreadB.w;
            r.Class = ClassOf(r.FlameLengthM);

            if (r.Burnable)
            {
                // The behavior pass keeps the 1-h moisture between 1 percent and 60 percent.
                double m1 = Math.Min(0.60, Math.Max(0.01, v.M1));
                double m10 = v.M10, m100 = v.M100;
                // Retardant and water move the dead fuel moisture values toward the moisture of extinction.
                double cover = Math.Min(1.0, Math.Max(0.0, v.RetardantStrength * v.Treatment.z + v.WaterStrength * v.Treatment.w));
                if (cover > 0.0)
                {
                    m1 += (k.MxDead - m1) * cover;
                    m10 += (k.MxDead - m10) * cover;
                    m100 += (k.MxDead - m100) * cover;
                }
                r.Model = ReferenceModel.Spread(v.FuelCode, m1, m10, m100, v.MLive, r.MidflameMps, r.WindToDeg, slope, r.UpslopeDeg);
                double scale = Math.Max(Math.Abs(r.HeadRosMps), 1e-5);
                r.ModelMismatch = Math.Abs(r.Model.RHeadMps - r.HeadRosMps) > MismatchLimit * scale;
                // The wind part and the slope part share the rate above the no-wind rate in the ratio of the factors.
                r.BudgetNoWindMps = Math.Min(r.R0Mps, r.HeadRosMps);
                double extra = Math.Max(0.0, r.HeadRosMps - r.BudgetNoWindMps);
                double factors = r.Model.PhiW + r.Model.PhiS;
                r.BudgetWindMps = factors > 0.0 ? extra * r.Model.PhiW / factors : 0.0;
                r.BudgetSlopeMps = factors > 0.0 ? extra * r.Model.PhiS / factors : 0.0;
            }

            double age = v.ClockS - v.ArrivalS;
            r.Ignited = v.ArrivalS < 1.0e29f && age >= 0.0;
            r.State = !r.Ignited ? CellState.Unburned
                : age < r.ResidenceS ? CellState.Flaming
                : age < v.SourceHoldS ? CellState.Smoldering
                : CellState.BurnedOut;
            return r;
        }
    }
}
