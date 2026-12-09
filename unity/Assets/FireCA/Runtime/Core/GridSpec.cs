using System;

namespace FireCA
{
    /// <summary>Sizes of the Fire Grid and the Wind Grid for one Scenario.</summary>
    public readonly struct GridSpec
    {
        /// <summary>The Fire Grid cell size of a Scenario with no other value, m.</summary>
        public const float DefaultFireCellSizeM = 2f;
        /// <summary>
        /// The Fire Grid cell size of the loaded Scenario, m. The Scenario loader sets the value (docs/decisions.md,
        /// decision D54). One Scenario is loaded at a time.
        /// </summary>
        public static float FireCellSizeM { get; private set; } = DefaultFireCellSizeM;
        /// <summary>The Wind Grid cell size of the loaded Scenario, m: one Wind Grid column covers BlockSize Fire Grid cells.</summary>
        public static float WindCellSizeM => FireCellSizeM * BlockSize;
        /// <summary>The Fire Grid cell size divided by the default cell size. 1 for a Scenario with cells of 2 m.</summary>
        public static float CellScale => FireCellSizeM / DefaultFireCellSizeM;

        public static bool IsValidCellSize(float m) => m == 2f || m == 4f || m == 8f || m == 16f || m == 32f;

        /// <summary>Sets the cell size of the loaded Scenario. A value that is not valid gives the default.</summary>
        public static void SetFireCellSize(float m) => FireCellSizeM = IsValidCellSize(m) ? m : DefaultFireCellSizeM;
        /// <summary>Fire Grid cells per Wind Grid column, on X and on Z.</summary>
        public const int BlockSize = 16;
        public const int WindCellsY = 128;

        /// <summary>Fire Grid cells per side.</summary>
        public readonly int FireCells;
        /// <summary>World Y of the bottom face of the Wind Grid, m.</summary>
        public readonly float WindBottomY;
        /// <summary>The Fire Grid cell size of this Scenario, m.</summary>
        public readonly float CellSizeM;

        public GridSpec(int fireCells, float minElevationM, float cellSizeM = DefaultFireCellSizeM)
        {
            FireCells = fireCells;
            CellSizeM = IsValidCellSize(cellSizeM) ? cellSizeM : DefaultFireCellSizeM;
            float windCell = CellSizeM * BlockSize;
            WindBottomY = (float)(Math.Floor(minElevationM / windCell) * windCell);
        }

        public int WindCellsX => FireCells / BlockSize;
        public int WindCellsZ => FireCells / BlockSize;
        public float ExtentM => FireCells * (CellSizeM > 0f ? CellSizeM : DefaultFireCellSizeM);
        public long FireCellTotal => (long)FireCells * FireCells;
        public long WindCellTotal => (long)WindCellsX * WindCellsY * WindCellsZ;

        public static bool IsValidFireSize(int n) => n == 512 || n == 1024 || n == 2048 || n == 4096;

    }
}
