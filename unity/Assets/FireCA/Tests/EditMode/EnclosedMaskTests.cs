using NUnit.Framework;

namespace FireCA.Tests
{
    /// <summary>EditMode tests of the groups of the Enclosed Mask (docs/decisions.md, decision D48).</summary>
    public sealed class EnclosedMaskTests
    {
        const byte Grass = 1, Rock = 99;

        static byte[] Grid(int cells, params (int i, int j)[] rock)
        {
            var fuel = new byte[cells * cells];
            for (int k = 0; k < fuel.Length; k++) fuel[k] = Grass;
            foreach (var (i, j) in rock) fuel[j * cells + i] = Rock;
            return fuel;
        }

        [Test]
        public void AGridWithNoCellWithoutFuel_HasNoGroup()
        {
            ushort[] groups = EnclosedMask.LabelGroups(Grid(6), 6, out int count);
            Assert.AreEqual(0, count);
            foreach (ushort g in groups) Assert.AreEqual(0, g);
        }

        [Test]
        public void CellsThatTouchOnAnEdge_AreOneGroup()
        {
            ushort[] groups = EnclosedMask.LabelGroups(Grid(6, (2, 2), (3, 2), (3, 3)), 6, out int count);
            Assert.AreEqual(1, count);
            Assert.AreEqual(1, groups[2 * 6 + 2]);
            Assert.AreEqual(1, groups[2 * 6 + 3]);
            Assert.AreEqual(1, groups[3 * 6 + 3]);
            Assert.AreEqual(0, groups[3 * 6 + 2], "A burnable cell has no group.");
        }

        [Test]
        public void CellsThatTouchOnACornerOnly_AreTwoGroups()
        {
            ushort[] groups = EnclosedMask.LabelGroups(Grid(6, (2, 2), (3, 3)), 6, out int count);
            Assert.AreEqual(2, count);
            Assert.AreNotEqual(groups[2 * 6 + 2], groups[3 * 6 + 3]);
        }

        [Test]
        public void AGroupThatTouchesTheEdgeOfTheGrid_IsNeverEnclosed()
        {
            // A line of rock from the west edge, and one cell of rock away from the edge.
            ushort[] groups = EnclosedMask.LabelGroups(Grid(6, (0, 1), (1, 1), (2, 1), (4, 4)), 6, out int count);
            Assert.AreEqual(1, count);
            Assert.AreEqual(0, groups[1 * 6 + 0]);
            Assert.AreEqual(0, groups[1 * 6 + 2]);
            Assert.AreEqual(1, groups[4 * 6 + 4]);
        }
    }
}
