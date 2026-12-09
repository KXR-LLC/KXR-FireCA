using System;
using NUnit.Framework;

namespace FireCA.Tests
{
    /// <summary>EditMode tests of the cell size, the weather observations, and the Record (docs/decisions.md, decision D54).</summary>
    public sealed class RecordAndCellSizeTests
    {
        [TearDown]
        public void DefaultCellSize() => GridSpec.SetFireCellSize(GridSpec.DefaultFireCellSizeM);

        [Test]
        public void TheGridOfAScenarioWithCellsOf32mCovers65Km_AndTheWindGridCellIs512m()
        {
            var grid = new GridSpec(2048, 437f, 32f);
            Assert.AreEqual(65536f, grid.ExtentM);
            Assert.AreEqual(0f, grid.WindBottomY, "The bottom of the Wind Grid is a multiple of the Wind Grid cell size of 512 m.");
            GridSpec.SetFireCellSize(grid.CellSizeM);
            Assert.AreEqual(32f, GridSpec.FireCellSizeM);
            Assert.AreEqual(512f, GridSpec.WindCellSizeM);
            Assert.AreEqual(16f, GridSpec.CellScale);
        }

        [Test]
        public void TheWindParticleSpeedGrowsWithAScenarioLargerThan8Km()
        {
            Assert.AreEqual(1f, WindParticles.ScenarioScale(1024f));
            Assert.AreEqual(1f, WindParticles.ScenarioScale(8192f));
            Assert.AreEqual(4f, WindParticles.ScenarioScale(65536f));
        }

        [Test]
        public void ACellSizeThatIsNotValidGivesTheDefault()
        {
            Assert.IsTrue(GridSpec.IsValidCellSize(2f) && GridSpec.IsValidCellSize(16f) && GridSpec.IsValidCellSize(32f));
            Assert.IsFalse(GridSpec.IsValidCellSize(3f) || GridSpec.IsValidCellSize(64f) || GridSpec.IsValidCellSize(0f));
            GridSpec.SetFireCellSize(3f);
            Assert.AreEqual(2f, GridSpec.FireCellSizeM);
            Assert.AreEqual(2f, new GridSpec(512, 0f).CellSizeM);
        }

        [Test]
        public void TheDiurnalValuesOfAnObservation_GiveTheObservedTemperatureAndHumidity()
        {
            foreach (double hour in new[] { 0.0, 6.5, 15.0, 21.25 })
            {
                foreach ((double temp, double rh) in new[] { (37.0, 4.5), (24.0, 38.0), (0.5, 53.0) })
                {
                    WeatherEquations.DiurnalValuesFor(temp, rh, hour, out double max, out double min, out double rhMin);
                    Assert.Greater(max, min);
                    double t = WeatherEquations.ReferenceTempC(max, min, hour);
                    double h = WeatherEquations.RelativeHumidityPct(WeatherEquations.VaporPressure(rhMin, max), t);
                    Assert.AreEqual(temp, t, 1e-9, $"Temperature at solar hour {hour}");
                    Assert.AreEqual(rh, h, 1e-6, $"Humidity at solar hour {hour}");
                }
            }
        }

        [Test]
        public void TheObservationsInterpolateByTime_AndTheEndsHoldTheirValues()
        {
            var o = new[]
            {
                new ScenarioData.WeatherObservation { hour = 0f, tempC = 30f, rhPct = 20f },
                new ScenarioData.WeatherObservation { hour = 2f, tempC = 36f, rhPct = 6f },
            };
            WeatherEquations.InterpolateObservations(o, 0.5, out double t, out double h);
            Assert.AreEqual(31.5, t, 1e-6);
            Assert.AreEqual(16.5, h, 1e-6);
            WeatherEquations.InterpolateObservations(o, -1.0, out t, out _);
            Assert.AreEqual(30.0, t, 1e-6);
            WeatherEquations.InterpolateObservations(o, 9.0, out t, out h);
            Assert.AreEqual(36.0, t, 1e-6);
            Assert.AreEqual(6.0, h, 1e-6);
        }

        static RecordData SquareRecord() => new RecordData
        {
            perimeters = new[]
            {
                // A square of 320 m at hour 1, and a square of 640 m with a hole of 128 m at hour 2.
                new RecordData.Perimeter { name = "first", hour = 1f, rings = new[] { new RecordData.Ring { xz = new[] { 320f, 320f, 640f, 320f, 640f, 640f, 320f, 640f } } } },
                new RecordData.Perimeter
                {
                    name = "second", hour = 2f, rings = new[]
                    {
                        new RecordData.Ring { xz = new[] { 160f, 160f, 800f, 160f, 800f, 800f, 160f, 800f } },
                        new RecordData.Ring { xz = new[] { 672f, 672f, 800f - 0.001f, 672f, 800f - 0.001f, 800f - 0.001f, 672f, 800f - 0.001f } },
                    },
                },
            },
        };

        [Test]
        public void TheRecordFillsEachPerimeter_AndACellKeepsTheEarliestTime()
        {
            const int n = 32;
            const float cell = 32f;
            float[] arrival = FireRecord.Rasterize(SquareRecord(), n, cell);
            int first = 0, second = 0;
            foreach (float a in arrival)
            {
                if (a <= 3600f) first++;
                if (a <= 7200f) second++;
            }
            Assert.AreEqual(100, first, "A square of 320 m holds 10 x 10 cells of 32 m.");
            Assert.AreEqual(400 - 16, second, "A square of 640 m holds 20 x 20 cells, and the hole of 128 m takes 4 x 4 cells.");
            Assert.AreEqual(3600f, arrival[12 * n + 12], "A cell inside both perimeters keeps the time of the first perimeter.");
            Assert.AreEqual(SpreadSolver.NotIgnited, arrival[0]);
        }

        [Test]
        public void TheComparisonGivesTheAreas_AndTheOverlapOfAModelThatMatchesHalfThePerimeter()
        {
            const int n = 32;
            const float cell = 32f;
            float[] observed = FireRecord.Rasterize(SquareRecord(), n, cell);
            // The model burns the west half of the first square before hour 1, and nothing else.
            var model = new float[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    model[j * n + i] = i >= 10 && i < 15 && j >= 10 && j < 20 ? 1800f : SpreadSolver.NotIgnited;

            double cellHa = cell * cell / 10000.0;
            var record = new FireRecord(SquareRecord(), n, cell);
            try
            {
                Assert.AreEqual(observed, record.ArrivalS);
                Assert.AreEqual(0, record.Compare(model, 1800.0).Count, "A perimeter after the given time is not in the result.");
                var scores = record.Compare(model, 3600.0);
                Assert.AreEqual(1, scores.Count);
                RecordScore score = scores[0];
                Assert.AreEqual("first", score.Name);
                Assert.AreEqual(100 * cellHa, score.ObservedHa, 1e-9);
                Assert.AreEqual(50 * cellHa, score.ModelHa, 1e-9);
                Assert.AreEqual(50 * cellHa, score.BothHa, 1e-9);
                Assert.AreEqual(2.0 * 50 / 150, score.Sorensen, 1e-9);
                Assert.AreEqual(0.5, score.Jaccard, 1e-9);
            }
            finally
            {
                record.Dispose();
            }
        }
    }
}
