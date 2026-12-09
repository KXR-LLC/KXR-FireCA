using NUnit.Framework;
using UnityEngine;

namespace FireCA.Tests
{
    /// <summary>
    /// EditMode tests of decision D52 (docs/decisions.md): the Fuel model Overlay has the colors of LANDFIRE for
    /// FBFM13. The values are the columns R, G, and B of the attribute file LF2025_FBFM13.csv.
    /// </summary>
    public sealed class FuelPaletteTests
    {
        static readonly (int code, byte r, byte g, byte b)[] Landfire =
        {
            (1, 255, 255, 190), (2, 255, 255, 0), (3, 230, 197, 11), (4, 255, 211, 127), (5, 255, 170, 102),
            (6, 205, 170, 102), (7, 137, 112, 68), (8, 211, 255, 190), (9, 112, 168, 0), (10, 38, 115, 0),
            (11, 232, 190, 255), (12, 122, 142, 245), (13, 197, 0, 255),
            (91, 132, 0, 138), (92, 159, 161, 240), (93, 233, 115, 255), (98, 0, 0, 255), (99, 191, 191, 191),
        };

        [Test]
        public void TheFuelModelOverlayHasTheColorsOfLandfire()
        {
            foreach (var row in Landfire)
            {
                Color32 c = Overlays.CategoricalColor(row.code);
                Assert.AreEqual((row.r, row.g, row.b), (c.r, c.g, c.b), $"Fuel code {row.code}");
            }
        }

        [Test]
        public void EachFuelCodeOfTheLegendHasItsOwnColor()
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            for (int code = 1; code <= FuelCodes.FuelModelCount; code++)
            {
                Color32 c = Overlays.CategoricalColor(code);
                Assert.IsTrue(seen.Add(c.r << 16 | c.g << 8 | c.b), $"Fuel model {code} has the color of another fuel code.");
            }
            foreach (int code in Overlays.NotBurnableCodes)
            {
                Color32 c = Overlays.CategoricalColor(code);
                Assert.IsTrue(seen.Add(c.r << 16 | c.g << 8 | c.b), $"Fuel code {code} has the color of another fuel code.");
            }
        }
    }
}
