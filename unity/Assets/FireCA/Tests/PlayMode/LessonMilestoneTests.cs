using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of milestone M12: Lesson Mode, the Action Log, the Snapshots, the Ghost Run, and the Baseline
    /// Run (docs/08-milestones-m10-m14.md and docs/decisions.md, decision D38). Each test runs in Lesson Mode unless
    /// the test states the normal mode. The Firebrands are not built in M12, so every test runs with no Firebrands.
    /// </summary>
    public sealed class LessonMilestoneTests
    {
        static float Cell => GridSpec.FireCellSizeM;
        const double TwoHours = 7200.0;

        FireCAApp _app;
        int _frameRateBefore, _vSyncBefore;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            _frameRateBefore = Application.targetFrameRate;
            _vSyncBefore = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            // The scene starts in Lesson Mode, as in the player.
            FireCAApp.StartupLessonMode = true;
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            Assert.IsNotNull(_app);
        }

        [TearDown]
        public void Restore()
        {
            FireCAApp.StartupLessonMode = false;
            Application.targetFrameRate = _frameRateBefore;
            QualitySettings.vSyncCount = _vSyncBefore;
        }

        // ---- helpers ----

        static float[] ReadArrival(FireCAApp app)
        {
            var request = AsyncGPUReadback.Request(app.Registry.Get(SimTextures.ArrivalTime), 0, TextureFormat.RFloat);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError, "The readback of the Arrival Time failed.");
            return request.GetData<float>().ToArray();
        }

        // The limits of criterion 1: the burned areas differ by under 0.1 percent, and at least 99.9 percent of the
        // Fire Grid cells have the same ignited state.
        static void AssertSameFire(float[] a, float[] b, double time, string what)
        {
            long ignitedA = 0, ignitedB = 0, different = 0;
            for (int k = 0; k < a.Length; k++)
            {
                bool x = a[k] <= time, y = b[k] <= time;
                if (x) ignitedA++;
                if (y) ignitedB++;
                if (x != y) different++;
            }
            Debug.Log($"[FireCA test] {what}: {ignitedA} and {ignitedB} ignited cells, {different} cells with a different state.");
            Assert.Greater(ignitedA, 100, what + ": the first run has no fire.");
            Assert.Less(Math.Abs(ignitedA - ignitedB) / (double)ignitedA, 0.001, what + ": the burned areas differ.");
            Assert.Less(different / (double)a.Length, 0.001, what + ": the ignited states differ.");
        }

        IEnumerator WaitForSpinUp()
        {
            float start = Time.realtimeSinceStartup;
            while (_app.Scheduler.SpinningUp && Time.realtimeSinceStartup - start < 90f) yield return null;
            Assert.IsFalse(_app.Scheduler.SpinningUp, "The spin-up of the Wind Solver did not end.");
        }

        // Runs the Sim Clock to a time and waits for the pause.
        IEnumerator RunTo(double seconds, float timeScale, float timeoutS = 600f)
        {
            _app.Scheduler.StopAtSeconds = seconds;
            _app.Clock.SetTimeScale(timeScale);
            _app.Clock.Playing = true;
            float start = Time.realtimeSinceStartup;
            while (_app.Clock.Playing && Time.realtimeSinceStartup - start < timeoutS) yield return null;
            Assert.IsFalse(_app.Clock.Playing, $"The run did not reach {seconds} s in {timeoutS} s of real time.");
            Assert.AreEqual(seconds, _app.Clock.Seconds, 1e-6);
        }

        // ---- criterion 1: repeat ----

        // Scenario: south-canyon, Lesson Mode, seed 1, the Scenario ignition, with the Wind Nest.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Criterion01_Repeat_TwoRunsWithDifferentFrameRatesGiveTheSameFire()
        {
            Assert.IsTrue(_app.LessonMode, "Lesson Mode must be on at startup.");
            Assert.AreEqual("south-canyon", _app.Scenario.Id);
            Assert.Greater(_app.Scenario.Data.ignitions.Length, 0, "The Scenario has no ignition.");

            // Run 1: no frame rate limit, time scale 300.
            yield return WaitForSpinUp();
            yield return RunTo(TwoHours, 300f);
            Assert.AreEqual(3600, _app.Scheduler.TickNumber);
            float[] first = ReadArrival(_app);
            double areaFirst = _app.Spread.BurnedAreaHa;

            // Run 2: 30 frames per second, time scale 60.
            Assert.IsTrue(_app.ResetScenario());
            Application.targetFrameRate = 30;
            yield return WaitForSpinUp();
            yield return RunTo(TwoHours, 60f);
            Application.targetFrameRate = -1;
            float[] second = ReadArrival(_app);
            Debug.Log($"[FireCA test] Repeat: {areaFirst:F2} ha and {_app.Spread.BurnedAreaHa:F2} ha after 2 hours.");
            AssertSameFire(first, second, TwoHours, "Repeat");
        }

        // ---- criteria 2 and 7: restore, and its speed ----

        // Scenario: south-canyon, Lesson Mode, seed 1, the Scenario ignition, with the Wind Nest.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Criteria02And07_Restore_GivesTheSameFire_InUnderOneSecond()
        {
            var snapshots = UnityEngine.Object.FindFirstObjectByType<Snapshots>();
            var probes = UnityEngine.Object.FindFirstObjectByType<Probes>();
            Assert.IsNotNull(snapshots, "The scene has no Snapshots component.");
            yield return WaitForSpinUp();

            // The app takes a Snapshot only while the Sim Clock is paused.
            _app.Clock.Playing = true;
            yield return null;
            Assert.IsNull(snapshots.Take(), "A Snapshot must need a paused Sim Clock.");
            _app.Clock.Playing = false;

            yield return RunTo(3600.0, 300f);
            Probe probe = probes.Place(new Vector2(_app.Scenario.Data.ignitions[0].xM + 40f, _app.Scenario.Data.ignitions[0].zM));
            _app.IgniteAt(_app.Scenario.Data.ignitions[0].xM + 300f, _app.Scenario.Data.ignitions[0].zM + 200f);
            int actionsAtSnapshot = _app.Actions.Count;
            Snapshot snapshot = snapshots.Take();
            Assert.IsNotNull(snapshot, snapshots.Message);
            Assert.AreEqual(1800, snapshot.Tick);
            Assert.IsTrue(_app.Nest.Active, "The run must have a Wind Nest.");
            Debug.Log($"[FireCA test] Snapshot of south-canyon with a Wind Nest: {snapshot.Bytes / (1024.0 * 1024.0):F0} MB.");

            yield return RunTo(TwoHours, 300f);
            float[] first = ReadArrival(_app);
            _app.IgniteAt(_app.Scenario.Data.ignitions[0].xM - 500f, _app.Scenario.Data.ignitions[0].zM);
            Assert.Greater(_app.Actions.Count, actionsAtSnapshot);
            Assert.Greater(probe.Samples.Count, 50);

            // The restore keeps the present run as a Ghost Run.
            Assert.IsTrue(snapshots.Restore(snapshot, true), snapshots.Message);
            Assert.Less(snapshots.LastRestoreSeconds, 1f, "A restore must take under 1 second.");
            Debug.Log($"[FireCA test] Restore: {snapshots.LastRestoreSeconds * 1000f:F0} ms.");
            Assert.AreEqual(3600.0, _app.Clock.Seconds, 1e-9);
            Assert.AreEqual(1800, _app.Scheduler.TickNumber);
            Assert.AreEqual(actionsAtSnapshot, _app.Actions.Count, "A restore must cut the Action Log at the Tick of the Snapshot.");
            Assert.AreEqual(1, snapshots.Ghosts.Count);
            // A restore keeps the Probes and removes the samples that are later than the Snapshot.
            Assert.AreEqual(1, probes.Count);
            foreach (ProbeSample sample in probe.Samples) Assert.LessOrEqual(sample.TimeS, 3600.0 + 1e-6);

            // The second run has a limit of 60 frames per second and another time scale.
            Application.targetFrameRate = 60;
            yield return RunTo(TwoHours, 120f);
            Application.targetFrameRate = -1;
            AssertSameFire(first, ReadArrival(_app), TwoHours, "Restore");

            // The Stats HUD reports the memory of each Snapshot.
            var hud = UnityEngine.Object.FindFirstObjectByType<StatsHud>();
            hud.SelectTab(1);
            yield return new WaitForSecondsRealtime(0.6f);
            bool found = false;
            foreach (Label label in hud.GetComponent<UIDocument>().rootVisualElement.Q("stats-hud").Query<Label>().ToList())
                if (label.text.Contains($"{snapshot.Bytes / (1024.0 * 1024.0):F0}") && label.text.Contains("MB")) found = true;
            Assert.IsTrue(found, "The Stats HUD must report the memory of the Snapshot.");
        }

        // ---- criterion 3: replay ----

        // Scenario: south-canyon, Lesson Mode, seed 1, with the Wind Nest. Three manual ignitions and one change of the background wind.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Criterion03_Replay_OfTheActionLogGivesTheSameFire()
        {
            yield return WaitForSpinUp();
            ScenarioData.IgnitionData at = _app.Scenario.Data.ignitions[0];
            _app.IgniteAt(at.xM + 400f, at.zM + 100f);
            yield return RunTo(300.0, 300f);
            _app.IgniteAt(at.xM - 300f, at.zM + 350f);
            yield return RunTo(600.0, 300f);
            _app.SetManualWeather(9f, 250f, _app.Weather.TempMaxC, _app.Weather.TempMinC, _app.Weather.RhMinPct);
            yield return RunTo(900.0, 300f);
            _app.IgniteAt(at.xM + 100f, at.zM - 450f);
            const double end = 2400.0;
            yield return RunTo(end, 300f);
            float[] first = ReadArrival(_app);
            Assert.AreEqual(4, _app.Actions.Count, "The Action Log must hold the three ignitions and the wind change.");
            Assert.AreEqual(0, _app.Actions.Actions[0].tick);
            Assert.AreEqual(150, _app.Actions.Actions[1].tick);
            Assert.AreEqual(LessonAction.ManualWeather, _app.Actions.Actions[2].kind);

            string path = Path.Combine(Application.temporaryCachePath, "fireca-test-action-log.json");
            Assert.AreEqual(path, _app.SaveActionLog(path));
            ActionLogFile file = ActionLog.Load(path);
            File.Delete(path);
            Assert.AreEqual(4, file.actions.Count);
            Assert.AreEqual("south-canyon", file.scenario);

            // The replay runs at 30 frames per second with another time scale.
            Assert.IsTrue(_app.ReplayActionLog(file));
            Assert.AreEqual(0, _app.Actions.Count);
            Application.targetFrameRate = 30;
            yield return WaitForSpinUp();
            yield return RunTo(end, 120f);
            Application.targetFrameRate = -1;
            Assert.AreEqual(4, _app.Actions.Count, "The Action Log of the replay must hold the same actions.");
            Assert.AreEqual(9f, _app.Weather.WindSpeedMps, 1e-4f);
            AssertSameFire(first, ReadArrival(_app), end, "Replay");
        }

        // ---- criterion 4: seed ----

        // Scenario: south-canyon, Lesson Mode, with the Wind Nest. The Firebrands are not built, so the seed changes nothing.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Criterion04_Seed_WithNoFirebrandsTwoSeedsGiveTheSameFire()
        {
            var snapshots = UnityEngine.Object.FindFirstObjectByType<Snapshots>();
            const double end = 1800.0;
            _app.LessonSeed = 1;
            yield return WaitForSpinUp();
            yield return RunTo(end, 300f);
            float[] first = ReadArrival(_app);
            _app.LessonSeed = 7;
            Assert.IsTrue(_app.ResetScenario());
            yield return WaitForSpinUp();
            yield return RunTo(end, 300f);
            AssertSameFire(first, ReadArrival(_app), end, "Seed");
            _app.LessonSeed = 1;

            // The seeded random function has the same results in HLSL and in C#.
            const int count = 4096;
            float[] gpu = snapshots.GpuRandom(1u, 123u, 2u, count);
            float[] other = snapshots.GpuRandom(7u, 123u, 2u, count);
            int different = 0;
            double mean = 0.0;
            for (int k = 0; k < count; k++)
            {
                Assert.AreEqual(LessonRandom.Value(1u, 123u, (uint)k, 2u), gpu[k], $"The random value of index {k} differs between HLSL and C#.");
                Assert.IsTrue(gpu[k] >= 0f && gpu[k] < 1f);
                if (gpu[k] != other[k]) different++;
                mean += gpu[k];
            }
            Assert.Greater(different, count * 0.99, "Two seeds must give different random values.");
            Assert.AreEqual(0.5, mean / count, 0.02);
        }

        // ---- criterion 5: physics ----

        // Scenario: synthetic-canyon-01, the Scenario ignition, with the Wind Nest. One run in Lesson Mode and one run in the normal mode.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Criterion05_Physics_LessonModeBurnsTheAreaOfTheNormalMode()
        {
            Assert.IsTrue(_app.LoadScenario("synthetic-canyon-01"));
            yield return WaitForSpinUp();
            yield return RunTo(TwoHours, 300f);
            yield return null;
            double lesson = ReadIgnitedHa(TwoHours);
            long warnings = _app.Spread.StepWarnings;

            _app.LessonMode = false;
            Assert.IsFalse(_app.Scheduler.LessonMode);
            yield return WaitForSpinUp();
            _app.Scheduler.StopAtSeconds = TwoHours;
            _app.Clock.SetTimeScale(300f);
            _app.Clock.Playing = true;
            float start = Time.realtimeSinceStartup;
            while (_app.Clock.Playing && Time.realtimeSinceStartup - start < 300f) yield return null;
            Assert.IsFalse(_app.Clock.Playing);
            yield return null;
            double normal = ReadIgnitedHa(TwoHours);
            Debug.Log($"[FireCA test] Physics on synthetic-canyon-01 after 2 hours: {lesson:F1} ha in Lesson Mode with {warnings} step warnings, " +
                $"{normal:F1} ha in the normal mode ({(lesson / normal - 1.0) * 100.0:F2} percent).");
            Assert.Greater(normal, 1.0);
            Assert.Less(Math.Abs(lesson - normal) / normal, 0.05, "The burned area in Lesson Mode must be within 5 percent of the normal mode.");
        }

        double ReadIgnitedHa(double time)
        {
            float[] arrival = ReadArrival(_app);
            long ignited = 0;
            foreach (float a in arrival) if (a <= time) ignited++;
            return ignited * (double)(Cell * Cell) / 10000.0;
        }

        // ---- criterion 6: warning ----

        static ScenarioFiles Flat(string id, byte fuel)
        {
            const int n = 512;
            var data = ScenarioData.CreateDefault(id, n);
            data.ignitions = Array.Empty<ScenarioData.IgnitionData>();
            data.moisture = new ScenarioData.MoistureData { m1Pct = 8f, m10Pct = 8f, m100Pct = 8f, livePct = 100f };
            var e = new float[n * n];
            var f = new byte[n * n];
            for (int k = 0; k < e.Length; k++) { e[k] = 1200f; f[k] = fuel; }
            return new ScenarioFiles { Id = id, Folder = null, Data = data, Elevation = e, Fuel = f, MinElevation = 1200f, MaxElevation = 1200f, Grid = new GridSpec(n, 1200f) };
        }

        // Loads a flat Scenario in Lesson Mode with the Wind Solver off, the Weather Model off, and a uniform wind.
        void LoadFlat(string id, byte fuel, Vector2 surfaceWind)
        {
            _app.WindSolverEnabled = false;
            Assert.IsTrue(_app.LoadScenarioFiles(Flat(id, fuel)));
            Assert.IsTrue(_app.Scheduler.LessonMode);
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.08f, 0.08f, 0.08f, 1.0f);
            _app.Weather.FillSurfaceWind(surfaceWind);
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
        }

        // Scenario: a flat plane of 512 cells, Lesson Mode, Wind Solver off. Fuel 1 with no wind, then fuel 3 with a wind for a head rate of 5 m/s.
        [UnityTest]
        public IEnumerator Criterion06_Warning_CountsTheFireStepsOfAFastFront()
        {
            _app.SchedulerEnabled = false;
            LoadFlat("lesson-slow", 1, Vector2.zero);
            yield return null;
            _app.Spread.IgniteCell(256, 256, 0.0);
            for (int k = 0; k < 60; k++) _app.Scheduler.RunTick();
            Assert.Less(_app.Spread.RMax, 4f);
            Assert.AreEqual(0, _app.Spread.StepWarnings, "A fire with a head rate under 4 m/s must give no warning.");
            Assert.AreEqual(120.0, _app.Clock.Seconds, 1e-9, "60 Ticks are 120 seconds of the Sim Clock.");
            Assert.AreEqual(240, _app.Spread.StepCount, "A Tick has 4 Fire steps.");
            Assert.AreEqual(0.5f, _app.Spread.LastDt, 1e-6f);

            // The wind at 6.1 m that gives fuel 3 a head rate of 5 m/s.
            double waf = FuelTable.Get(3).WindAdjustmentFactor;
            float wind = 0f;
            for (float w = 1f; w < 60f; w += 0.25f)
            {
                if (ReferenceModel.Spread(3, 0.08, 0.08, 0.08, 1.0, waf * w, 90.0, 0.0, 0.0).RHeadMps < 5.0) continue;
                wind = w;
                break;
            }
            Assert.Greater(wind, 0f, "No wind gives fuel 3 a head rate of 5 m/s.");
            LoadFlat("lesson-fast", 3, new Vector2(wind, 0f));
            yield return null;
            _app.Spread.IgniteCell(60, 256, 0.0);
            for (int k = 0; k < 20; k++) _app.Scheduler.RunTick();
            Debug.Log($"[FireCA test] Warning: a head rate of {_app.Spread.RMax:F2} m/s with a wind of {wind:F2} m/s gives {_app.Spread.StepWarnings} step warnings in 80 Fire steps.");
            Assert.GreaterOrEqual(_app.Spread.RMax, 4.9f);
            Assert.Greater(_app.Spread.StepWarnings, 0, "A fire with a head rate of 5 m/s must give a warning.");
        }

        // ---- criterion 8: memory ----

        // Scenario: south-canyon, Lesson Mode, with a Wind Nest.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Criterion08_Memory_FourSnapshotsWithAWindNestFit()
        {
            var snapshots = UnityEngine.Object.FindFirstObjectByType<Snapshots>();
            yield return WaitForSpinUp();
            yield return RunTo(600.0, 300f);
            Assert.IsTrue(_app.Nest.Active);
            for (int k = 0; k < Snapshots.MaxSnapshots; k++)
            {
                Assert.IsNotNull(snapshots.Take(), snapshots.Message);
                yield return RunTo(600.0 + 120.0 * (k + 1), 300f);
            }
            Assert.IsNull(snapshots.Take(), "The app must hold at most 4 Snapshots.");
            double snapshotMb = snapshots.TotalBytes / (1024.0 * 1024.0);
            double simulationMb = (_app.Registry.TotalBytes + _app.Nest.TotalBytes) / (1024.0 * 1024.0);
            Debug.Log($"[FireCA test] Memory: four Snapshots use {snapshotMb:F0} MB next to {simulationMb:F0} MB of simulation textures, " +
                $"on a GPU with {SystemInfo.graphicsMemorySize} MB.");
            Assert.AreEqual(snapshots.TotalBytes, _app.Registry.SnapshotBytes);
            Assert.Less(snapshotMb + simulationMb, SystemInfo.graphicsMemorySize * 0.5, "The Snapshots and the simulation must fit in the memory of the GPU.");
            // The simulation runs on with four Snapshots, and each Snapshot restores.
            Assert.IsTrue(snapshots.Restore(snapshots.Items[0]));
            Assert.AreEqual(600.0, _app.Clock.Seconds, 1e-9);
            yield return RunTo(900.0, 300f);
            Assert.AreEqual(0, _app.Spread.CountNonFinite(_app.Registry.Get(SimTextures.SurfaceWind)));
            snapshots.Delete(snapshots.Items[0]);
            Assert.AreEqual(3, snapshots.Items.Count);
            Assert.IsNotNull(snapshots.Take(), snapshots.Message);
        }

        // ---- criterion 9: ghost ----

        // Scenario: a flat plane of 512 cells with fuel 1, Lesson Mode, Wind Solver off.
        [UnityTest]
        public IEnumerator Criterion09_Ghost_TheOutlineMatchesThePerimeterOfTheStoredArrivalTime()
        {
            var snapshots = UnityEngine.Object.FindFirstObjectByType<Snapshots>();
            var map = UnityEngine.Object.FindFirstObjectByType<MapView>();
            _app.SchedulerEnabled = false;
            LoadFlat("lesson-ghost", 1, Vector2.zero);
            yield return null;
            // The stored run: a circle of 100 m at 0 s, and a circle of 200 m at 600 s.
            var center = new Vector2(512f, 512f);
            _app.Spread.Ignite(center, 100f, 0.0);
            _app.Spread.Ignite(center, 200f, 600.0);
            GhostRun ghost = snapshots.KeepGhost();
            Assert.IsNotNull(ghost);
            _app.Spread.ClearFire();
            map.WindArrowsVisible = false;
            map.ContoursVisible = false;

            var target = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Point };
            target.Create();
            Color32 ghostColor = new Color(0.624f, 0.706f, 0.784f);
            foreach ((double clock, float radius) in new[] { (300.0, 100f), (700.0, 200f) })
            {
                _app.Clock.SetSeconds(clock);
                yield return null;
                yield return null;
                map.RenderMap(target, center, 2f);
                var request = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32);
                request.WaitForCompletion();
                var pixels = request.GetData<Color32>();
                int outline = 0;
                float worst = 0f;
                for (int y = 0; y < 512; y++)
                {
                    for (int x = 0; x < 512; x++)
                    {
                        Color32 c = pixels[y * 512 + x];
                        if (Mathf.Abs(c.r - ghostColor.r) > 6 || Mathf.Abs(c.g - ghostColor.g) > 6 || Mathf.Abs(c.b - ghostColor.b) > 6) continue;
                        outline++;
                        // A pixel is 2 m. The pixel center is at (x + 0.5) * 2 m.
                        float distance = Vector2.Distance(new Vector2((x + 0.5f) * 2f, (y + 0.5f) * 2f), center);
                        worst = Mathf.Max(worst, Mathf.Abs(distance - radius));
                    }
                }
                float circumferencePixels = 2f * Mathf.PI * radius / 2f;
                Debug.Log($"[FireCA test] Ghost at {clock} s: {outline} outline pixels on a circle of {circumferencePixels:F0} pixels, largest distance {worst:F1} m.");
                Assert.Greater(outline, circumferencePixels * 0.8f, $"The Ghost Run must have an outline at {clock} s.");
                Assert.Less(worst, 6f, $"The outline at {clock} s must be on the perimeter of the stored Arrival Time.");
            }
            // The Map group has a switch for the layer.
            map.GhostVisible = false;
            map.RenderMap(target, center, 2f);
            var hidden = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32);
            hidden.WaitForCompletion();
            int left = 0;
            foreach (Color32 c in hidden.GetData<Color32>())
                if (Mathf.Abs(c.r - ghostColor.r) <= 6 && Mathf.Abs(c.g - ghostColor.g) <= 6 && Mathf.Abs(c.b - ghostColor.b) <= 6) left++;
            Assert.AreEqual(0, left, "With the Ghost Run switch off, the Map View must draw no outline.");
            map.GhostVisible = true;
            target.Release();

            // The app holds at most 3 Ghost Runs.
            for (int k = 0; k < 4; k++) snapshots.KeepGhost();
            Assert.AreEqual(Snapshots.MaxGhostRuns, snapshots.Ghosts.Count);
        }

        // ---- criterion 10: baseline ----

        // Scenario: south-canyon, Lesson Mode, seed 1, the Scenario ignition, with the Wind Nest.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Criterion10_Baseline_ReturnsTheSimulationToTheSnapshot()
        {
            var snapshots = UnityEngine.Object.FindFirstObjectByType<Snapshots>();
            yield return WaitForSpinUp();
            yield return RunTo(1800.0, 300f);
            Snapshot snapshot = snapshots.Take();
            Assert.IsNotNull(snapshot, snapshots.Message);
            float[] before = ReadArrival(_app);
            double areaBefore = ReadIgnitedHa(1800.0);

            Assert.IsTrue(snapshots.RunBaseline(snapshot, 3600.0), snapshots.Message);
            Assert.IsTrue(snapshots.BaselineRunning);
            float start = Time.realtimeSinceStartup;
            int frames = 0;
            while (snapshots.BaselineRunning && Time.realtimeSinceStartup - start < 300f) { frames++; yield return null; }
            Assert.IsFalse(snapshots.BaselineRunning, "The Baseline Run did not end.");
            // 900 Ticks at 30 Ticks per frame.
            Assert.AreEqual(30, frames, 3);

            GhostRun baseline = snapshots.Baseline;
            Assert.IsNotNull(baseline, "The app must store the result as the Baseline Run.");
            Assert.AreEqual(3600.0, baseline.EndClockS, 1e-6);
            Assert.Greater(baseline.BurnedHa, areaBefore);
            // The state after the return equals the state before the run.
            Assert.AreEqual(1800.0, _app.Clock.Seconds, 1e-9);
            Assert.AreEqual(900, _app.Scheduler.TickNumber);
            Assert.IsFalse(_app.Clock.Playing);
            AssertSameFire(before, ReadArrival(_app), 1e9, "Baseline return");

            // The run from the Snapshot gives the fire of the Baseline Run.
            yield return RunTo(3600.0, 300f);
            var request = AsyncGPUReadback.Request(baseline.Arrival, 0, TextureFormat.RFloat);
            request.WaitForCompletion();
            AssertSameFire(request.GetData<float>().ToArray(), ReadArrival(_app), 3600.0, "Baseline against a run from the Snapshot");
            Debug.Log($"[FireCA test] Baseline Run: {areaBefore:F2} ha at the Snapshot, {baseline.BurnedHa:F2} ha at the end, {frames} frames.");
        }

        // ---- criterion 11: time scale ----

        // Scenario: synthetic-canyon-01, Lesson Mode, no Wind Nest, in the Editor.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator Criterion11_TimeScale_AtARequestOf240()
        {
            _app.WindNestEnabled = false;
            Assert.IsTrue(_app.LoadScenario("synthetic-canyon-01"));
            yield return WaitForSpinUp();
            yield return RunTo(1800.0, 240f);
            _app.Clock.SetTimeScale(240f);
            _app.Clock.Playing = true;
            yield return new WaitForSecondsRealtime(2f);
            double clockStart = _app.Clock.Seconds;
            float start = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(10f);
            double achieved = (_app.Clock.Seconds - clockStart) / (Time.realtimeSinceStartup - start);
            _app.Clock.Playing = false;
            _app.WindNestEnabled = true;
            Debug.Log($"[FireCA test] Lesson Mode time scale in the Editor: achieved {achieved:F0} at a request of 240, with {_app.Spread.BurnedAreaHa:F0} ha burned.");
            Assert.GreaterOrEqual(achieved, 200.0, "The achieved time scale at a request of 240 must be at least 200.");
        }

        // ---- the Lesson group and the Snapshots group ----

        // Scenario: south-canyon, the startup Scenario.
        [UnityTest]
        public IEnumerator Ui_HasTheLessonGroupAndTheSnapshotsGroup_AndTheSwitchResetsTheScenario()
        {
            var panel = UnityEngine.Object.FindFirstObjectByType<ControlPanel>();
            VisualElement root = panel.GetComponent<UIDocument>().rootVisualElement;
            panel.SetPanelOpen(true);
            yield return null;
            foreach (string name in new[] { "lesson-mode", "lesson-seed", "lesson-save", "lesson-replay", "snapshot-take", "snapshot-list", "baseline-run", "baseline-hours" })
                Assert.IsNotNull(root.Q("control-panel").Q(name), $"The Tools tab has no control '{name}'.");
            panel.SetPanelOpen(false);
            Assert.AreEqual(StepScheduler.DefaultLessonFireSteps, _app.Scheduler.LessonFireSteps);
            Assert.AreEqual(4, _app.Scheduler.LessonTickBudget);
            Assert.AreEqual(1, _app.LessonSeed);

            yield return WaitForSpinUp();
            yield return RunTo(60.0, 60f);
            Assert.AreEqual(30, _app.Scheduler.TickNumber);
            // A change of the Lesson Mode switch resets the Scenario.
            _app.LessonMode = false;
            Assert.AreEqual(0.0, _app.Clock.Seconds);
            Assert.IsFalse(_app.Scheduler.LessonMode);
            _app.LessonMode = true;
            Assert.IsTrue(_app.Scheduler.LessonMode);
            Assert.AreEqual(0, _app.Scheduler.TickNumber);
        }
    }
}
