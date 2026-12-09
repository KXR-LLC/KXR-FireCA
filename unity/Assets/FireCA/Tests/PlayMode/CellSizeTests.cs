using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of a Scenario with a Fire Grid cell above 2 m, and of the Record (docs/decisions.md, decision D54).
    /// </summary>
    public sealed class CellSizeTests
    {
        const int N = 512;
        const float M = 0.08f;

        FireCAApp _app;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            Assert.IsNotNull(_app);
        }

        [TearDown]
        public void DefaultCellSize() => GridSpec.SetFireCellSize(GridSpec.DefaultFireCellSizeM);

        static ScenarioFiles Flat(string id, float cellSizeM, byte fuel)
        {
            var data = ScenarioData.CreateDefault(id, N);
            data.cellSizeM = cellSizeM;
            data.ignitions = Array.Empty<ScenarioData.IgnitionData>();
            data.moisture = new ScenarioData.MoistureData { m1Pct = 8f, m10Pct = 8f, m100Pct = 8f, livePct = 100f };
            var e = new float[N * N];
            var f = new byte[N * N];
            for (int k = 0; k < e.Length; k++) { e[k] = 1200f; f[k] = fuel; }
            return new ScenarioFiles
            {
                Id = id, Folder = null, Data = data, Elevation = e, Fuel = f, MinElevation = 1200f, MaxElevation = 1200f,
                Grid = new GridSpec(N, 1200f, cellSizeM),
            };
        }

        float[] ReadArrival()
        {
            var request = AsyncGPUReadback.Request(_app.Registry.Get(SimTextures.ArrivalTime), 0, TextureFormat.RFloat);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError);
            return request.GetData<float>().ToArray();
        }

        // The distance from the origin to the fire edge along a direction, with the part of the last cell that the fire crossed.
        static double EdgeDistance(float[] arrival, Vector2 origin, Vector2 dir, float time, double rate, float cell)
        {
            double edge = 0.0;
            for (float d = 0f; d < N * cell; d += 0.25f * cell)
            {
                Vector2 p = origin + dir * d;
                int i = Mathf.FloorToInt(p.x / cell), j = Mathf.FloorToInt(p.y / cell);
                if (i < 0 || j < 0 || i >= N || j >= N) break;
                float a = arrival[j * N + i];
                if (a > time) break;
                Vector2 center = new Vector2(i + 0.5f, j + 0.5f) * cell;
                edge = Math.Max(edge, Vector2.Dot(center - origin, dir) + (time - a) * rate);
            }
            return edge;
        }

        [UnityTest]
        public IEnumerator AFireOnCellsOf32m_MatchesTheAnalyticEllipse()
        {
            _app.SchedulerEnabled = false;
            _app.WindSolverEnabled = false;
            const float cell = 32f;
            // 16 times the time of the ellipse test of M1, so the fire covers the same count of cells.
            const float time = 9600f;
            const int ci = 100, cj = N / 2;
            float waf = (float)FuelTable.Get(1).WindAdjustmentFactor;
            Assert.IsTrue(_app.LoadScenarioFiles(Flat("ellipse-32", cell, 1)));
            Assert.AreEqual(cell, GridSpec.FireCellSizeM);
            Assert.AreEqual(N * cell, _app.Scenario.Grid.ExtentM);
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(M, M, M, 1f);
            _app.Weather.FillSurfaceWind(new Vector2(2f / waf, 0f));
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
            _app.Spread.IgniteCell(ci, cj, 0.0);
            _app.Spread.RunUntil(time);
            yield return null;
            float[] arrival = ReadArrival();

            FireBehavior r = ReferenceModel.Spread(1, M, M, M, 1.0, 2.0, 90.0, 0.0, 0.0);
            double head = r.RHeadMps * time;
            double back = head * (1.0 - r.Eccentricity) / (1.0 + r.Eccentricity);
            double width = (head + back) * Math.Sqrt(1.0 - r.Eccentricity * r.Eccentricity);
            Vector2 origin = new Vector2(ci + 0.5f, cj + 0.5f) * cell;
            double headMeasured = EdgeDistance(arrival, origin, Vector2.right, time, r.RHeadMps, cell);
            double backMeasured = EdgeDistance(arrival, origin, Vector2.left, time, r.RateAtAngle(180.0), cell);
            int widest = 0;
            for (int i = 0; i < N; i++)
            {
                int run = 0;
                for (int j = 0; j < N; j++) if (arrival[j * N + i] <= time) run++;
                widest = Mathf.Max(widest, run);
            }
            double widthMeasured = widest * cell;
            Debug.Log($"[FireCA test] Ellipse on 32 m cells: head {headMeasured:F0} m (analytic {head:F0}), back {backMeasured:F0} m " +
                $"(analytic {back:F0}), width {widthMeasured:F0} m (analytic {width:F0}).");
            Assert.AreEqual(head, headMeasured, Math.Max(0.06 * head, 2.0 * cell), "Head distance");
            Assert.AreEqual(back, backMeasured, Math.Max(0.06 * back, 2.0 * cell), "Back distance");
            Assert.AreEqual(width, widthMeasured, Math.Max(0.06 * width, 2.0 * cell), "Largest width");
        }

        [UnityTest]
        public IEnumerator AnIgnitionWithASmallRadius_IgnitesACellOf32m_AndTheNextScenarioHasCellsOf2m()
        {
            _app.SchedulerEnabled = false;
            _app.WindSolverEnabled = false;
            Assert.IsTrue(_app.LoadScenarioFiles(Flat("ignite-32", 32f, 1)));
            _app.Spread.SynchronousReadback = true;
            // A circle of 6 m between four cell centers holds no cell center of a grid of 32 m.
            _app.Spread.Ignite(new Vector2(3200f, 3200f), 6f, 0.0);
            yield return null;
            Assert.GreaterOrEqual(_app.Spread.IgnitedCells, 1, "The ignition has one cell or more.");
            Assert.AreEqual(1800f * 16f, _app.Spread.SourceHoldS, "The source hold time grows with the cell size.");
            Assert.IsFalse(WindNest.Available, "A Scenario with cells of 32 m has no Wind Nest.");

            // The culling boxes of the terrain tiles cover the whole Scenario. A box that is too small hides a tile.
            var total = new Bounds(new Vector3(N * 16f, 1200f, N * 16f), Vector3.zero);
            foreach (MeshRenderer tile in _app.Terrain.Root.GetComponentsInChildren<MeshRenderer>())
            {
                Assert.AreEqual(N * 32f / 4f, tile.bounds.size.x, 0.5f, "A tile is one quarter of the side of this Scenario.");
                total.Encapsulate(tile.bounds);
            }
            Assert.AreEqual(N * 32f, total.size.x, 1f);
            Assert.AreEqual(N * 32f, total.size.z, 1f);

            Assert.IsTrue(_app.LoadScenarioFiles(Flat("ignite-2", 2f, 1)));
            Assert.AreEqual(2f, GridSpec.FireCellSizeM);
            Assert.AreEqual(1800f, _app.Spread.SourceHoldS);
            Assert.IsTrue(WindNest.Available);
            Assert.AreEqual(N * 2f, _app.Scenario.Grid.ExtentM);
        }

        [UnityTest]
        public IEnumerator TheRheaFireScenario_LoadsWithItsRecord_AndTheFireStarts()
        {
            string folder = Path.Combine(ScenarioLoader.ScenariosRoot, "rhea-fire");
            if (!File.Exists(Path.Combine(folder, "elevation.r32")))
                Assert.Ignore("The elevation file of rhea-fire is not in the repository. data/rhea/README.md gives the commands that build it.");
            Assert.IsTrue(_app.LoadScenarioFolder(folder), _app.LastError);
            yield return null;
            Assert.AreEqual(32f, GridSpec.FireCellSizeM);
            Assert.AreEqual(65536f, _app.Scenario.Grid.ExtentM);
            Assert.IsNotNull(_app.FireRecord, "The Scenario has a Record.");
            Assert.AreEqual(3, _app.FireRecord.Data.perimeters.Length);
            Assert.IsTrue(_app.Weather.UsesObservations);
            Assert.IsTrue(_app.Scenario.Data.TryLatLon(13866.3, 15599.8, out double latitude, out double longitude));
            Assert.AreEqual(35.8487, latitude, 0.001);
            Assert.AreEqual(-99.2132, longitude, 0.001);

            // The area of the first perimeter on the Fire Grid is the area that the source states, within 1 percent.
            RecordData.Perimeter first = _app.FireRecord.Data.perimeters[0];
            long inside = 0;
            foreach (float a in _app.FireRecord.ArrivalS) if (a <= first.hour * 3600f) inside++;
            double ha = inside * 32.0 * 32.0 / 10000.0;
            Assert.AreEqual(first.areaHa, ha, 0.01 * first.areaHa, "Area of the first perimeter of the Record");

            // The weather at the start is the observation of hour 0, and the fire starts.
            _app.Clock.SetTimeScale(60f);
            _app.Clock.Playing = true;
            float wait = Time.realtimeSinceStartup + 60f;
            while (_app.Clock.Seconds < 900.0 && Time.realtimeSinceStartup < wait) yield return null;
            Assert.GreaterOrEqual(_app.Clock.Seconds, 900.0, "The Sim Clock ran for 15 minutes.");
            Assert.AreEqual(_app.Scenario.Data.weather.observations[0].tempC, _app.Weather.ReferenceTempC, 2.5f);
            Assert.Greater(_app.Spread.IgnitedCells, 1, "The fire spreads from the ignition.");
            var scores = _app.CompareWithRecord();
            Assert.AreEqual(0, scores.Count, "No perimeter of the Record has a time before the Sim Clock time.");
        }
    }
}
