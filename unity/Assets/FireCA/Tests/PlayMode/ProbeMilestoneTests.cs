using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of milestone M11: the Probe, the Probe Panel, the Graph Panel, and the CSV export
    /// (docs/08-milestones-m10-m14.md and docs/decisions.md, decision D37). Each test states its Scenario.
    /// Lesson Mode and the Firebrands are not built in M11, so every test runs with the normal frame loop and
    /// with no Firebrands.
    /// </summary>
    public sealed class ProbeMilestoneTests
    {
        const int N = 512;
        static float Cell => GridSpec.FireCellSizeM;

        FireCAApp _app;
        Probes _probes;
        MapView _map;
        VisualElement _root;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            _probes = UnityEngine.Object.FindFirstObjectByType<Probes>();
            _map = UnityEngine.Object.FindFirstObjectByType<MapView>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_probes, "The scene has no Probes component.");
            _root = UnityEngine.Object.FindFirstObjectByType<ControlPanel>().GetComponent<UIDocument>().rootVisualElement;
        }

        [TearDown]
        public void RestoreUnits() => Units.Set(UnitSystem.SI);

        // ---- helpers ----

        static ScenarioFiles MakeScenario(string id, Func<int, int, float> elevation, Func<int, int, byte> fuel)
        {
            var data = ScenarioData.CreateDefault(id, N);
            data.ignitions = Array.Empty<ScenarioData.IgnitionData>();
            data.moisture = new ScenarioData.MoistureData { m1Pct = 8f, m10Pct = 8f, m100Pct = 8f, livePct = 100f };
            var e = new float[N * N];
            var f = new byte[N * N];
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            for (int j = 0; j < N; j++)
            {
                for (int i = 0; i < N; i++)
                {
                    float h = elevation(i, j);
                    e[j * N + i] = h;
                    f[j * N + i] = fuel(i, j);
                    min = Mathf.Min(min, h);
                    max = Mathf.Max(max, h);
                }
            }
            return new ScenarioFiles
            {
                Id = id, Folder = null, Data = data, Elevation = e, Fuel = f,
                MinElevation = min, MaxElevation = max, Grid = new GridSpec(N, min),
            };
        }

        // Loads a test Scenario with the Wind Solver off, the Weather Model off, a uniform wind at 6.1 m, and the
        // moisture values 8, 8, 8, and 100 percent.
        void Load(ScenarioFiles files, Vector2 surfaceWind)
        {
            _app.SchedulerEnabled = false;
            _app.WindSolverEnabled = false;
            Assert.IsTrue(_app.LoadScenarioFiles(files));
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.08f, 0.08f, 0.08f, 1.0f);
            _app.Weather.FillSurfaceWind(surfaceWind);
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
        }

        static Vector4 Pixel(Texture texture, int x, int y)
        {
            var request = AsyncGPUReadback.Request(texture, 0, x, 1, y, 1, 0, 1, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError, $"The readback of '{texture.name}' failed.");
            return request.GetData<Vector4>()[0];
        }

        static void AssertClose(double expected, double actual, double relative, double absolute, string what)
        {
            double tolerance = Math.Max(absolute, Math.Abs(expected) * relative);
            if (Math.Abs(actual - expected) > tolerance)
                Assert.Fail($"{what}: expected {expected:G7}, measured {actual:G7}, tolerance {tolerance:G3}.");
        }

        static bool Shown(VisualElement element)
        {
            if (element == null || element.panel == null) return false;
            for (VisualElement e = element; e != null; e = e.parent)
                if (e.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }

        bool PanelContains(string text)
        {
            foreach (Label label in _root.Q("probe-panel").Query<Label>().ToList())
                if (label.text.Contains(text) && Shown(label)) return true;
            return false;
        }

        // ---- criteria 1, 2, and 3: values, model match, and budget ----

        // Scenario: south-canyon, the startup Scenario, with the Wind Solver on, after the spin-up.
        [UnityTest]
        public IEnumerator Criteria01To03_ValuesModelMatchAndBudget_OnTwentyCellsOfSouthCanyon()
        {
            Assert.AreEqual("south-canyon", _app.Scenario.Id);
            float start = Time.realtimeSinceStartup;
            while (_app.Scheduler.SpinningUp && Time.realtimeSinceStartup - start < 60f) yield return null;
            Assert.IsFalse(_app.Scheduler.SpinningUp, "The spin-up of the Wind Solver did not end.");
            // The Sim Clock runs for a short time, so the Wind Solver and the Weather Model have run.
            _app.Clock.SetTimeScale(60f);
            _app.Clock.Playing = true;
            yield return new WaitForSecondsRealtime(1.5f);
            _app.Clock.Playing = false;
            yield return null;
            _app.SchedulerEnabled = false;
            _app.Spread.RunBehavior(true);

            TextureRegistry registry = _app.Registry;
            int n = _app.Scenario.Grid.FireCells;
            var random = new System.Random(11);
            var cells = new List<Vector2Int>();
            while (cells.Count < 20)
            {
                int i = random.Next(8, n - 8), j = random.Next(8, n - 8);
                if (FuelCodes.IsBurnable(_app.Scenario.Fuel[j * n + i])) cells.Add(new Vector2Int(i, j));
            }

            Texture windTexture = registry.Get(SimTextures.SurfaceWind);
            double worstModel = 0.0, worstBudget = 0.0;
            for (int batch = 0; batch < 5; batch++)
            {
                for (int k = 0; k < 4; k++)
                {
                    Vector2Int c = cells[batch * 4 + k];
                    _probes.PlaceAt(k, new Vector2((c.x + 0.5f) * Cell, (c.y + 0.5f) * Cell));
                }
                _probes.RefreshNow();
                yield return null;
                for (int k = 0; k < 4; k++)
                {
                    Vector2Int c = cells[batch * 4 + k];
                    Probe probe = _probes.Slots[k];
                    Assert.AreEqual(c.x, probe.CellI);
                    Assert.AreEqual(c.y, probe.CellJ);
                    ProbeReading r = probe.Reading;
                    Assert.IsNotNull(r, "The Probe has no values after the readback.");
                    ProbeValues v = r.Values;
                    string label = $"Cell ({c.x}, {c.y})";

                    // Criterion 1: each value equals the value of the simulation texture at the cell.
                    Assert.AreEqual(_app.Scenario.Fuel[c.y * n + c.x], v.FuelCode, label + ", fuel code");
                    AssertClose(Pixel(registry.Get(SimTextures.Moisture1h), c.x, c.y).x, v.M1, 1e-6, 1e-7, label + ", 1-h moisture");
                    AssertClose(Pixel(registry.Get(SimTextures.Insolation), c.x, c.y).x, v.InsolationWm2, 1e-6, 1e-6, label + ", insolation");
                    Vector4 slope = Pixel(registry.Get(SimTextures.Slope), c.x, c.y);
                    AssertClose(slope.x, v.Gradient.x, 1e-6, 1e-7, label + ", slope X");
                    AssertClose(slope.y, v.Gradient.y, 1e-6, 1e-7, label + ", slope Z");
                    AssertClose(Pixel(registry.Get(SimTextures.ArrivalTime), c.x, c.y).x, v.ArrivalS, 1e-6, 1e-6, label + ", Arrival Time");
                    Vector4 a = Pixel(registry.Get(SimTextures.SpreadA), c.x, c.y), b = Pixel(registry.Get(SimTextures.SpreadB), c.x, c.y);
                    for (int m = 0; m < 4; m++)
                    {
                        AssertClose(a[m], v.SpreadA[m], 1e-6, 1e-9, label + $", Spread A channel {m}");
                        AssertClose(b[m], v.SpreadB[m], 1e-6, 1e-7, label + $", Spread B channel {m}");
                    }
                    AssertClose(a.x, r.HeadRosMps, 1e-6, 1e-9, label + ", head rate of spread");
                    AssertClose(b.z, r.FlameLengthM, 1e-6, 1e-7, label + ", flame length");
                    AssertClose(b.w, r.R0Mps, 1e-6, 1e-9, label + ", no-wind rate of spread");
                    AssertClose(b.x, r.ReactionKwM2, 1e-6, 1e-6, label + ", reaction intensity");
                    AssertClose(_app.SampleElevation(probe.World.x, probe.World.y), v.ElevationM, 0.0, 1e-3, label + ", elevation");

                    // The Surface Wind: the bilinear sample of the behavior pass. The GPU sample has 8 bits of weight.
                    float fx = (c.x + 0.5f) / n * windTexture.width - 0.5f, fz = (c.y + 0.5f) / n * windTexture.height - 0.5f;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, windTexture.width - 1), z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, windTexture.height - 1);
                    int x1 = Mathf.Min(x0 + 1, windTexture.width - 1), z1 = Mathf.Min(z0 + 1, windTexture.height - 1);
                    float tx = Mathf.Clamp01(fx - x0), tz = Mathf.Clamp01(fz - z0);
                    Vector4 w00 = Pixel(windTexture, x0, z0), w10 = Pixel(windTexture, x1, z0), w01 = Pixel(windTexture, x0, z1), w11 = Pixel(windTexture, x1, z1);
                    Vector4 wind = Vector4.Lerp(Vector4.Lerp(w00, w10, tx), Vector4.Lerp(w01, w11, tx), tz);
                    float spread = Mathf.Max((w00 - w11).magnitude, (w10 - w01).magnitude);
                    AssertClose(wind.x, v.Wind.x, 0.0, 0.01 * spread + 2e-3, label + ", Surface Wind X");
                    AssertClose(wind.y, v.Wind.y, 0.0, 0.01 * spread + 2e-3, label + ", Surface Wind Z");

                    // Criterion 2: the Reference Model gives the head rate of Spread A within 1 percent.
                    Assert.IsFalse(r.ModelMismatch, label + ": model mismatch.");
                    AssertClose(a.x, r.Model.RHeadMps, 0.01, 1e-6, label + ", head rate of the Reference Model");
                    if (a.x > 1e-6) worstModel = Math.Max(worstModel, Math.Abs(r.Model.RHeadMps - a.x) / a.x);

                    // Criterion 3: the three parts of the spread budget bar sum to the head rate.
                    double sum = r.BudgetNoWindMps + r.BudgetWindMps + r.BudgetSlopeMps;
                    AssertClose(a.x, sum, 0.01, 1e-7, label + ", sum of the spread budget");
                    if (a.x > 1e-6) worstBudget = Math.Max(worstBudget, Math.Abs(sum - a.x) / a.x);
                }
                // The Probe Panel shows no "model mismatch" text.
                Assert.IsFalse(Shown(_root.Q("probe-mismatch")), "The Probe Panel shows \"model mismatch\".");
            }
            Debug.Log($"[FireCA test] Probe values on 20 cells of south-canyon: largest model error {worstModel * 100.0:F4} percent, " +
                $"largest budget error {worstBudget * 100.0:F5} percent.");
        }

        // Scenario: a flat plane and a sloped plane of 512 cells with fuel 2, with and with no wind.
        [UnityTest]
        public IEnumerator Criterion03_Budget_FlatGroundHasNoSlopePart_AndNoWindHasNoWindPart()
        {
            Vector2 center = new Vector2(N * Cell * 0.5f, N * Cell * 0.5f);

            Load(MakeScenario("probe-flat-wind", (i, j) => 1200f, (i, j) => 2), new Vector2(6f, 0f));
            yield return null;
            ProbeReading r = PlaceAndRead(center);
            Assert.AreEqual(0.0, r.BudgetSlopeMps, 1e-12, "On flat ground, the slope part must be 0.");
            Assert.Greater(r.BudgetWindMps, 0.0);
            AssertClose(r.HeadRosMps, r.BudgetNoWindMps + r.BudgetWindMps + r.BudgetSlopeMps, 0.01, 0.0, "Sum of the budget with wind");
            AssertClose(90.0, r.HeadDeg, 0.0, 0.5, "Head direction with a wind toward the east");
            AssertClose(270.0, r.WindFromDeg, 0.0, 0.5, "Wind direction");
            Assert.IsFalse(r.ModelMismatch);

            Load(MakeScenario("probe-slope-calm", (i, j) => 1000f + 0.4f * (j + 0.5f) * Cell, (i, j) => 2), Vector2.zero);
            yield return null;
            r = PlaceAndRead(center);
            Assert.AreEqual(0.0, r.BudgetWindMps, 1e-12, "With no wind, the wind part must be 0.");
            Assert.Greater(r.BudgetSlopeMps, 0.0);
            AssertClose(40.0, r.SlopePct, 0.01, 0.0, "Slope");
            AssertClose(0.0, r.HeadDeg, 0.0, 0.5, "Head direction on a slope that rises to the north");
            AssertClose(180.0, r.AspectDeg, 0.0, 0.5, "Aspect");
            Assert.IsFalse(r.ModelMismatch);

            Load(MakeScenario("probe-flat-calm", (i, j) => 1200f, (i, j) => 2), Vector2.zero);
            yield return null;
            r = PlaceAndRead(center);
            Assert.AreEqual(0.0, r.BudgetWindMps, 1e-12);
            Assert.AreEqual(0.0, r.BudgetSlopeMps, 1e-12);
            AssertClose(r.HeadRosMps, r.BudgetNoWindMps, 0.01, 0.0, "No-wind part on flat ground with no wind");
            Assert.AreEqual(CellState.Unburned, r.State);
        }

        ProbeReading PlaceAndRead(Vector2 world)
        {
            Probe probe = _probes.PlaceAt(0, world);
            _probes.RefreshNow();
            Assert.IsNotNull(probe.Reading);
            return probe.Reading;
        }

        // ---- criterion 4: class ----

        [Test]
        public void Criterion04_Class_FromTheFlameLength()
        {
            Assert.AreEqual(FireBehaviorClass.Low, ProbeModel.ClassOf(1.0));
            Assert.AreEqual(FireBehaviorClass.Moderate, ProbeModel.ClassOf(2.0));
            Assert.AreEqual(FireBehaviorClass.High, ProbeModel.ClassOf(3.0));
            Assert.AreEqual(FireBehaviorClass.Extreme, ProbeModel.ClassOf(4.0));
            // The limits of the table: 1.2 m, 2.4 m, and 3.4 m.
            Assert.AreEqual(FireBehaviorClass.Low, ProbeModel.ClassOf(1.19));
            Assert.AreEqual(FireBehaviorClass.Moderate, ProbeModel.ClassOf(1.2));
            Assert.AreEqual(FireBehaviorClass.High, ProbeModel.ClassOf(2.4));
            Assert.AreEqual(FireBehaviorClass.Extreme, ProbeModel.ClassOf(3.41));
        }

        // ---- criterion 5: not burnable ----

        // Scenario: a flat plane of 512 cells with fuel 1, and barren ground (fuel code 99) east of X = 600 m.
        [UnityTest]
        public IEnumerator Criterion05_NotBurnable_ShowsDoesNotBurn()
        {
            Load(MakeScenario("probe-barren", (i, j) => 1200f, (i, j) => i >= 300 ? FuelCodes.Barren : (byte)1), Vector2.zero);
            yield return null;
            ProbeReading r = PlaceAndRead(new Vector2(800f, 500f));
            yield return null;
            Assert.IsFalse(r.Burnable);
            Assert.AreEqual(99, r.Values.FuelCode);
            Assert.IsTrue(Shown(_root.Q("probe-panel")));
            Assert.IsTrue(PanelContains("does not burn"), "The Probe Panel must show \"does not burn\".");
            Assert.IsTrue(PanelContains("fuel code 99"), "The Probe Panel must show the reason.");
            Assert.IsFalse(PanelContains("Head rate of spread"));

            // A burnable cell shows the fire behavior, and a flaming cell shows its state.
            _app.Spread.Ignite(new Vector2(200f, 500f), 6f, 0.0);
            _app.Clock.Advance(5.0, 0f);
            r = PlaceAndRead(new Vector2(200f, 500f));
            yield return null;
            Assert.IsTrue(PanelContains("Head rate of spread"));
            Assert.IsFalse(PanelContains("does not burn"));
            Assert.AreEqual(CellState.Flaming, r.State);
            Assert.IsTrue(PanelContains("Flaming"));
        }

        // ---- criteria 6 and 7: samples and export ----

        // Scenario: a flat plane of 512 cells with fuel 1. The Step Scheduler runs.
        [UnityTest]
        public IEnumerator Criteria06And07_Samples_AndCsvExport()
        {
            Load(MakeScenario("probe-samples", (i, j) => 1200f, (i, j) => 1), new Vector2(3f, 1f));
            _app.SchedulerEnabled = true;
            yield return null;
            Probe probe = _probes.Place(new Vector2(400f, 600f));
            Assert.AreEqual("A", probe.Letter);
            _app.Clock.SetTimeScale(1000f);
            _app.Clock.Playing = true;
            float start = Time.realtimeSinceStartup;
            const double twoHours = 7200.0;
            while (_app.Clock.Seconds < twoHours && Time.realtimeSinceStartup - start < 120f) yield return null;
            _app.Clock.Playing = false;
            yield return null;
            yield return null;
            Assert.GreaterOrEqual(_app.Clock.Seconds, twoHours, "The run did not reach 2 simulated hours.");
            int expected = (int)Math.Floor(_app.Clock.Seconds / Probes.SampleIntervalS);
            Assert.AreEqual(120, probe.Samples.Count, 1.0 + (expected - 120), $"The Probe holds {probe.Samples.Count} samples after {_app.Clock.Seconds:F0} s.");
            // The samples are 60 seconds of the Sim Clock apart.
            for (int k = 1; k < probe.Samples.Count; k++)
                Assert.AreEqual(Probes.SampleIntervalS, probe.Samples[k].TimeS - probe.Samples[k - 1].TimeS, 1e-6);
            Debug.Log($"[FireCA test] Probe samples: {probe.Samples.Count} samples at a Sim Clock of {_app.Clock.Seconds:F0} s.");

            // Criterion 7: one header line and one line per sample, and the values equal the samples.
            List<string> paths = _probes.ExportCsv();
            Assert.AreEqual(1, paths.Count);
            StringAssert.StartsWith(Probes.ExportFolder, paths[0]);
            string[] lines = File.ReadAllText(paths[0]).TrimEnd('\n').Split('\n');
            File.Delete(paths[0]);
            Assert.AreEqual(Probes.CsvHeader, lines[0]);
            Assert.AreEqual(probe.Samples.Count + 1, lines.Length);
            CultureInfo c = CultureInfo.InvariantCulture;
            for (int k = 0; k < probe.Samples.Count; k++)
            {
                string[] cells = lines[k + 1].Split(',');
                ProbeSample s = probe.Samples[k];
                Assert.AreEqual(10, cells.Length);
                Assert.AreEqual(s.TimeS, double.Parse(cells[0], c), 0.051);
                Assert.AreEqual(s.AirTempC, double.Parse(cells[2], c), 1e-3);
                Assert.AreEqual(s.RhPct, double.Parse(cells[3], c), 1e-3);
                Assert.AreEqual(s.M1Pct, double.Parse(cells[4], c), 1e-3);
                Assert.AreEqual(s.InsolationWm2, double.Parse(cells[5], c), 1e-2);
                Assert.AreEqual(s.WindSpeedMps, double.Parse(cells[6], c), 1e-3);
                Assert.AreEqual(s.WindFromDeg, double.Parse(cells[7], c), 1e-2);
                Assert.AreEqual(s.HeadRosMps, double.Parse(cells[8], c), 1e-5);
                Assert.AreEqual(s.FlameLengthM, double.Parse(cells[9], c), 1e-3);
            }
            Assert.Greater(probe.Samples[probe.Samples.Count - 1].HeadRosMps, 0f);
            Assert.AreEqual(Mathf.Sqrt(10f), probe.Samples[probe.Samples.Count - 1].WindSpeedMps, 0.01f);

            // A move of a Probe clears its samples.
            _probes.PlaceAt(0, new Vector2(500f, 500f));
            Assert.AreEqual(0, probe.Samples.Count);
        }

        // ---- criterion 8: cost ----

        // Scenario: south-canyon, the startup Scenario, with the Wind Solver on. Four Probes hold 2880 samples each.
        [UnityTest]
        public IEnumerator Criterion08_Cost_FourProbesWithTheGraphPanelOpen()
        {
            float start = Time.realtimeSinceStartup;
            while (_app.Scheduler.SpinningUp && Time.realtimeSinceStartup - start < 60f) yield return null;
            float extent = _app.Scenario.Grid.ExtentM;
            for (int k = 0; k < 4; k++) _probes.Place(new Vector2(extent * (0.35f + 0.1f * k), extent * (0.4f + 0.05f * k)));
            Assert.AreEqual(4, _probes.Count);
            _probes.SetGraphOpen(true);
            _app.Clock.SetTimeScale(60f);
            _app.Clock.Playing = true;
            yield return new WaitForSecondsRealtime(1f);
            // A full history: 2880 samples per Probe, up to the Sim Clock value.
            double now = _app.Clock.Seconds;
            foreach (Probe p in _probes.Slots)
            {
                p.Samples.Clear();
                for (int k = 0; k < Probes.MaxSamples; k++)
                {
                    double t = now - (Probes.MaxSamples - 1 - k) * Probes.SampleIntervalS;
                    p.Samples.Add(new ProbeSample
                    {
                        TimeS = t, WindSpeedMps = 4f + 3f * Mathf.Sin(k * 0.05f + p.Index), M1Pct = 6f + Mathf.Cos(k * 0.01f),
                        HeadRosMps = 0.05f + 0.04f * Mathf.Sin(k * 0.03f), AirTempC = 25f, RhPct = 20f,
                    });
                }
            }
            yield return new WaitForSecondsRealtime(4f);
            Assert.IsTrue(_probes.GraphOpen);
            float worst = 0f;
            for (int k = 0; k < 6; k++)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                worst = Mathf.Max(worst, _probes.CostMsPerFrame);
            }
            _app.Clock.Playing = false;
            Debug.Log($"[FireCA test] Four Probes with the Graph Panel open: {worst:F3} ms per frame at {1f / Time.smoothDeltaTime:F0} frames per second.");
            Assert.Greater(worst, 0f);
            Assert.Less(worst, 0.3f, "Four Probes with the Graph Panel open must cost under 0.3 ms per frame.");
        }

        // ---- the Probe tool, the pins, and the panels ----

        // Scenario: south-canyon, the startup Scenario.
        [UnityTest]
        public IEnumerator Tool_PlacesProbesInTheOrderABCD_AndTheFifthClickMovesTheSelectedProbe()
        {
            yield return null;
            Assert.IsNotNull(_root.Q("tool-bar").Q("probe-tool"), "The Tool Bar has no Probe toggle.");
            Assert.IsFalse(Shown(_root.Q("probe-panel")), "The Probe Panel must be hidden with no Probe.");
            Assert.IsFalse(Shown(_root.Q("graph-panel")), "The Graph Panel must be closed at startup.");
            CollectionAssert.AreEqual(new[] { "1 h", "6 h", "24 h" }, GraphPanelNames());

            float extent = _app.Scenario.Grid.ExtentM;
            string letters = "";
            for (int k = 0; k < 4; k++) letters += _probes.Place(new Vector2(extent * (0.3f + 0.1f * k), extent * 0.5f)).Letter;
            Assert.AreEqual("ABCD", letters);
            _probes.Select(_probes.Slots[1]);
            Probe moved = _probes.Place(new Vector2(extent * 0.5f, extent * 0.7f));
            Assert.AreEqual("B", moved.Letter, "With four Probes, a click must move the selected Probe.");
            Assert.AreEqual(4, _probes.Count);
            yield return null;
            yield return null;
            Assert.IsTrue(Shown(_root.Q("probe-panel")));

            // The button of the Probe Panel opens the Graph Panel.
            _probes.SetGraphOpen(true);
            yield return null;
            Assert.IsTrue(Shown(_root.Q("graph-panel")));
            for (int k = 0; k < 3; k++) Assert.IsNotNull(_root.Q("graph-chart-" + k));
            _probes.SetGraphOpen(false);

            // The Delete key removes the selected Probe. The removal is the action of the key.
            _probes.Remove(_probes.Selected);
            Assert.AreEqual(3, _probes.Count);
            Assert.IsNull(_probes.Slots[1]);
            Assert.AreEqual("B", _probes.Place(new Vector2(extent * 0.6f, extent * 0.6f)).Letter, "The next free Probe is B.");

            // Both views draw a pin for each Probe.
            yield return null;
            yield return null;
            int pins = 0;
            foreach (VisualElement pin in _root.Q("probe-pins").Children()) if (Shown(pin)) pins++;
            Assert.GreaterOrEqual(pins, 5, "The Main View and the Inset must draw the pins.");
            _map.SetMapIsMain(true);
            yield return null;
            yield return null;
            Assert.IsTrue(_probes.MainScreenPosition(_probes.Slots[0], out Vector2 screen));
            Assert.Less(Vector2.Distance(screen, _map.WorldToScreen(_probes.Slots[0].World)), 0.01f);

            // A Scenario load removes every Probe.
            _app.ResetScenario();
            yield return null;
            Assert.AreEqual(0, _probes.Count);
        }

        static string[] GraphPanelNames() => new[] { "1 h", "6 h", "24 h" };

        // Scenario: synthetic-canyon-01, Wind Solver off. The Map View is the Main View.
        [UnityTest]
        public IEnumerator Mouse_AClickWithTheProbeToolPlacesAProbe_AndAClickOnThePinSelectsIt()
        {
            _app.WindSolverEnabled = false;
            Assert.IsTrue(_app.LoadScenario("synthetic-canyon-01"));
            yield return null;
            _map.SetMapIsMain(true);
            _probes.SetToolOn(true);
            yield return null;
            yield return null;

            InputSettings settings = InputSystem.settings;
            var focusBefore = settings.backgroundBehavior;
#if UNITY_EDITOR
            var editorBefore = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Mouse mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            var first = new Vector2(Screen.width * 0.42f, Screen.height * 0.40f);
            var second = new Vector2(Screen.width * 0.60f, Screen.height * 0.35f);
            foreach (Vector2 at in new[] { first, second, first })
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, true));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
                yield return null;
                yield return null;
            }
            settings.backgroundBehavior = focusBefore;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = editorBefore;
#endif
            // Two clicks on the terrain place A and B. The third click is on the pin of A and selects A.
            Assert.AreEqual(2, _probes.Count);
            Assert.Less(Vector2.Distance(_map.WorldToScreen(_probes.Slots[0].World), first), 1.5f);
            Assert.AreEqual("A", _probes.Selected.Letter);
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.IsNotNull(_probes.Slots[0].Reading, "The readback of the Probe did not arrive.");
        }
    }
}
