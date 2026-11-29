using System;
using UnityEngine;

namespace FireCA
{
    /// <summary>
    /// The tunables of the suppression tools and of the Firebrands that have no measured source. Each value is an
    /// Assumption of docs/07-suppression-spotting.md. One asset holds every value
    /// (docs/08-milestones-m10-m14.md, "Rules for M10 to M14").
    /// </summary>
    [CreateAssetMenu(fileName = "SuppressionSettings", menuName = "FireCA/Suppression Settings")]
    public sealed class SuppressionSettings : ScriptableObject
    {
        [Header("Treatment")]
        [Tooltip("Full retardant coverage stops spread in dead fuel.")]
        public float retardantStrength = 1f;
        public float waterStrength = 1f;
        [Tooltip("Water coverage decays with this time constant, s.")]
        public float waterLifeS = 1800f;

        [Header("Drops")]
        public float airTankerCapacityL = 11356f;
        public float helicopterCapacityL = 1136f;
        public float airTankerSwathWidthM = 20f;
        public float helicopterSwathWidthM = 8f;
        [Tooltip("The part of the load that lands inside the swath.")]
        public float dropEfficiency = 0.7f;

        [Header("Travel")]
        [Tooltip("Hand crew travel rate for the slope classes 0 to 10, 10 to 20, 20 to 40, and 40 to 60 percent, m/s. The use of the rates downhill is an assumption.")]
        public float[] handCrewTravelMps = { 1.3f, 0.9f, 0.6f, 0.3f };
        [Tooltip("Hand crew travel rate over 60 percent, m/s.")]
        public float handCrewSteepMps = 0.15f;
        [Tooltip("Dozer travel rate for the same four slope classes, m/s.")]
        public float[] dozerTravelMps = { 1.0f, 1.0f, 0.7f, 0.4f };
        [Tooltip("A dozer does not travel or work above this slope, percent.")]
        public float dozerMaxSlopePct = 55f;

        [Header("Burnout and safety")]
        [Tooltip("A crew walks a Burnout at this share of the travel rate.")]
        public float burnoutSpeedFactor = 0.5f;
        [Tooltip("A Burnout ignites the cells within this distance of the line, m.")]
        public float burnoutRadiusM = 3f;
        [Tooltip("A ground Resource stops when a flaming cell is within this distance, m.")]
        public float fireCloseM = 30f;
        [Tooltip("A crew that burns out does not stop for its own fire, and is not overrun by it, until this time after its last Burnout step, s.")]
        public float burnoutGraceS = 300f;

        [Header("Breach")]
        [Tooltip("A hand line fails when the flame length toward the line is above this value, m. Hauling chart: 4 ft.")]
        public float handLineHoldM = 1.2f;
        [Tooltip("A dozer line fails above this flame length, m. Hauling chart: 8 ft.")]
        public float dozerLineHoldM = 2.4f;
        [Tooltip("Retardant fails above this flame length, m. Hauling chart: 8 ft.")]
        public float retardantHoldM = 2.4f;

        [Header("Firebrands")]
        [Tooltip("Launches per flaming cell per second, before the fuel factor and the flame factor.")]
        public float brandRate = 0.0005f;
        [Tooltip("A cell launches Firebrands when its head flame length is at least this value, m.")]
        public float brandMinFlameM = 1.2f;
        [Tooltip("The start height of a Firebrand as a multiple of the flame length: smallest and largest.")]
        public float loftMin = 1f;
        public float loftMax = 6f;
        [Tooltip("The time for which a Firebrand burns, s: smallest and largest.")]
        public float lifeMinS = 20f;
        public float lifeMaxS = 90f;
        [Tooltip("The fall speed of a new Firebrand in still air, m/s.")]
        public float fallSpeed = 6f;
        public float brandTurbulenceGain = 1f;
        [Tooltip("The size of the Firebrand buffer.")]
        public int brandCapacity = 131072;
        [Tooltip("fuelBrandFactor for the fuel codes 1 to 13.")]
        public float[] fuelBrandFactor = { 0.2f, 0.2f, 0.2f, 1f, 1f, 1f, 1f, 0.5f, 0.5f, 1.5f, 2f, 2f, 2f };

        /// <summary>The hand crew travel rate for a slope, m/s along the surface.</summary>
        public float HandCrewTravel(double slopePct)
        {
            if (slopePct <= 10.0) return handCrewTravelMps[0];
            if (slopePct <= 20.0) return handCrewTravelMps[1];
            if (slopePct <= 40.0) return handCrewTravelMps[2];
            if (slopePct <= 60.0) return handCrewTravelMps[3];
            return handCrewSteepMps;
        }

        /// <summary>The dozer travel rate for a slope, m/s along the surface. 0 above the largest slope of a dozer.</summary>
        public float DozerTravel(double slopePct)
        {
            if (slopePct > dozerMaxSlopePct) return 0f;
            if (slopePct <= 10.0) return dozerTravelMps[0];
            if (slopePct <= 20.0) return dozerTravelMps[1];
            if (slopePct <= 40.0) return dozerTravelMps[2];
            return dozerTravelMps[3];
        }
    }

    /// <summary>The published tables of docs/07-suppression-spotting.md: production rates and required coverage.</summary>
    public static class SuppressionTables
    {
        public const double ChainM = 20.1168;
        /// <summary>One gallon per 100 square feet, in liters per square meter.</summary>
        public const double CoverageLitersPerM2 = 0.4075;
        public static readonly int[] CoverageLevels = { 1, 2, 3, 4, 6, 8 };

        // Sustained rates for indirect line of a 20-person crew, chains per hour, by fuel code 1 to 13.
        static readonly double[] Type1 = { 9.5, 9.5, 9.5, 5.0, 4.9, 4.9, 4, 6.9, 6.9, 6.9, 15, 7, 5 };
        static readonly double[] Type2 = { 4.2, 4.2, 4.2, 4.2, 4.2, 4.2, 2, 4.2, 4.2, 4.2, 9, 4, 3 };
        // The coverage level that each fuel code needs, gallons per 100 square feet.
        static readonly int[] Required = { 1, 2, 3, 6, 3, 6, 4, 2, 2, 4, 3, 8, 8 };

        // Dozer rates, chains per hour, for a Type 3 dozer and a single pass. Rows: fuel group. Columns: slope class 1 to 4.
        static readonly double[,] DozerUp = { { 72.5, 42.5, 19, 4 }, { 57.5, 35, 13.5, 1 }, { 27.5, 15, 5, 0 }, { 45, 25, 7.5, 0 }, { 20, 11, 3.5, 0 }, { 11.5, 5.5, 1.5, 0 } };
        static readonly double[,] DozerDown = { { 100, 100, 55, 10 }, { 75, 72.5, 32.5, 0 }, { 37.5, 32.5, 12.5, 0 }, { 57.5, 50, 20, 0 }, { 27.5, 20, 5, 0 }, { 12.5, 7.5, 2.5, 0 } };
        // The fuel group of each fuel code 1 to 13: (1, 2), (3, 5, 8), (4), (6, 7, 9), (11, 12), (10, 13).
        static readonly int[] DozerGroup = { 0, 0, 1, 2, 1, 3, 3, 1, 3, 5, 4, 4, 5 };

        /// <summary>The Fireline production rate of a hand crew in a fuel code, m/s along the surface.</summary>
        public static double HandCrewBuildMps(bool type1, int fuelCode)
        {
            if (!FuelCodes.IsBurnable(fuelCode)) return 0.0;
            return (type1 ? Type1 : Type2)[fuelCode - 1] * ChainM / 3600.0;
        }

        /// <summary>The slope class of the dozer table: 1 to 4. 5 above 74 percent.</summary>
        public static int DozerSlopeClass(double slopePct) => slopePct <= 25.0 ? 1 : slopePct <= 40.0 ? 2 : slopePct <= 55.0 ? 3 : slopePct <= 74.0 ? 4 : 5;

        /// <summary>The Fireline production rate of a dozer, m/s along the surface. uphill is true when the elevation rises along the build direction.</summary>
        public static double DozerBuildMps(int fuelCode, double slopePct, bool uphill)
        {
            if (!FuelCodes.IsBurnable(fuelCode)) return 0.0;
            int slopeClass = DozerSlopeClass(slopePct);
            if (slopeClass > 4) return 0.0;
            double chains = (uphill ? DozerUp : DozerDown)[DozerGroup[fuelCode - 1], slopeClass - 1];
            return chains * ChainM / 3600.0;
        }

        /// <summary>The retardant coverage level that a fuel code needs. 0 for a fuel code that does not burn.</summary>
        public static int RequiredCoverage(int fuelCode) => FuelCodes.IsBurnable(fuelCode) ? Required[fuelCode - 1] : 0;

        /// <summary>The length of the swath of a Drop, m.</summary>
        public static double SwathLengthM(double capacityL, double efficiency, int coverageLevel, double swathWidthM) =>
            capacityL * efficiency / (coverageLevel * CoverageLitersPerM2 * swathWidthM);
    }
}
