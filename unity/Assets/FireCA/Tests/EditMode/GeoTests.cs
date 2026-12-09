using NUnit.Framework;

namespace FireCA.Tests
{
    /// <summary>EditMode tests of the conversion between UTM and latitude and longitude (docs/decisions.md, decision D50).</summary>
    public sealed class GeoTests
    {
        [Test]
        public void TheCentralMeridianOfAZone_IsAtTheFalseEasting()
        {
            Assert.AreEqual(-105.0, Geo.CentralMeridianDeg(13));
            Geo.UtmToLatLon(13, true, 500000.0, 0.0, out double lat, out double lon);
            Assert.AreEqual(0.0, lat, 1e-9);
            Assert.AreEqual(-105.0, lon, 1e-9);
        }

        // The center of south-canyon. data/south-canyon/README.md gives 39.5780 N, 107.4100 W. The import script
        // (tools/import_canyon.py, utm_to_latitude) gives the latitude 39.578004 from a different series.
        [Test]
        public void TheCenterOfSouthCanyon_MatchesTheImportScript()
        {
            Geo.UtmToLatLon(13, true, 293010.0, 4383696.0, out double lat, out double lon);
            Assert.AreEqual(39.578004, lat, 2e-6);
            Assert.AreEqual(-107.4100, lon, 1e-4);
        }

        [Test]
        public void AConversionToUtmAndBack_ReturnsThePoint()
        {
            foreach (var (zone, north, e, n) in new[] { (13, true, 288914.0, 4379600.0), (13, true, 297106.0, 4387792.0), (10, true, 550000.0, 4200000.0), (55, false, 334000.0, 5812000.0) })
            {
                Geo.UtmToLatLon(zone, north, e, n, out double lat, out double lon);
                Geo.LatLonToUtm(zone, north, lat, lon, out double e2, out double n2);
                Assert.AreEqual(e, e2, 1e-3, $"Easting of zone {zone}");
                Assert.AreEqual(n, n2, 1e-3, $"Northing of zone {zone}");
                Assert.AreEqual(north, lat > 0.0);
            }
        }

        [Test]
        public void TheText_HasFiveDecimalsAndTheLettersOfTheHemisphere()
        {
            Assert.AreEqual("39.57800 N   107.41000 W", Geo.Format(39.578, -107.41));
            Assert.AreEqual("37.81000 S   144.96000 E", Geo.Format(-37.81, 144.96));
        }

        [Test]
        public void AScenarioWithNoGeoreference_HasNoLatitude()
        {
            var data = new ScenarioData();
            Assert.IsFalse(data.HasGeoreference);
            Assert.IsFalse(data.TryLatLon(100.0, 100.0, out _, out _));
            data.georeference = new ScenarioData.GeoreferenceData { utmZone = 13, originEastingM = 288914.0, originNorthingM = 4379600.0 };
            Assert.IsTrue(data.TryLatLon(4096.0, 4096.0, out double lat, out double lon));
            Assert.AreEqual(39.578004, lat, 2e-6);
            Assert.AreEqual(-107.4100, lon, 1e-4);
        }
    }
}
