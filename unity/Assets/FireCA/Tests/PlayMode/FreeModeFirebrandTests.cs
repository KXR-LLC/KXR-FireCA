using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FireCA.Tests
{
    /// <summary>
    /// The Firebrands with Lesson Mode off (docs/decisions.md, decision D55). Each test runs the Step Scheduler by
    /// hand on a flat plane of 512 cells of fuel code 4, with the Wind Solver off.
    /// </summary>
    public class FreeModeFirebrandTests
    {
        const int N = 512;

        FireCAApp _app;
        Firebrands _firebrands;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            FireCAApp.StartupLessonMode = false;
            FireCAApp.StartupFirebrands = true;
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            _firebrands = UnityEngine.Object.FindFirstObjectByType<Firebrands>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_firebrands, "The scene has no Firebrands component.");
            _app.SchedulerEnabled = false;
            _app.WindSolverEnabled = false;
        }

        [TearDown]
        public void Restore() => FireCAApp.StartupFirebrands = false;

        void Load(string id)
        {
            var data = ScenarioData.CreateDefault(id, N);
            data.ignitions = Array.Empty<ScenarioData.IgnitionData>();
            data.moisture = new ScenarioData.MoistureData { m1Pct = 5f, m10Pct = 6f, m100Pct = 7f, livePct = 80f };
            var e = new float[N * N];
            var f = new byte[N * N];
            for (int k = 0; k < e.Length; k++) { e[k] = 1200f; f[k] = 4; }
            var files = new ScenarioFiles { Id = id, Folder = null, Data = data, Elevation = e, Fuel = f, MinElevation = 1200f, MaxElevation = 1200f, Grid = new GridSpec(N, 1200f) };
            Assert.IsTrue(_app.LoadScenarioFiles(files));
            Assert.IsFalse(_app.Scheduler.LessonMode, "These tests run with Lesson Mode off.");
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.05f, 0.06f, 0.07f, 0.8f);
            _app.Weather.FillSurfaceWind(new Vector2(8f, 0f));
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
            _app.FirebrandRate = FireCAApp.MaxFirebrandRate;
        }

        [UnityTest]
        public IEnumerator WithLessonModeOff_AFireLaunchesFirebrands_AndTheSwitchStopsThem()
        {
            Load("free-brands");
            Assert.IsTrue(_app.FirebrandsEnabled, "The Firebrands switch is on at startup.");
            _app.Spread.Ignite(new Vector2(301f, 513f), 6f, 0.0);
            _app.Clock.SetTimeScale(60f);
            _app.Clock.Playing = true;
            int updates = 0;
            // 300 frames of 0.2 s at a time scale of 60: 3600 s of the Sim Clock.
            for (int k = 0; k < 300; k++)
            {
                _app.Scheduler.Tick(0.2f);
                updates += _app.Scheduler.BrandUpdatesThisFrame;
                if (k % 50 == 49) yield return null;
            }
            FirebrandStats stats = _firebrands.ReadStats();
            Debug.Log($"[FireCA test] Lesson Mode off: Sim Clock {_app.Clock.Seconds:F0} s, {updates} firebrand updates, {stats.Launched} launched, {stats.Landed} landed, {stats.SpotFires} Spot Fires.");
            Assert.Greater(_app.Clock.Seconds, 1800.0, "The Sim Clock must run.");
            // One firebrand update for each dtWind that the Sim Clock passed.
            Assert.AreEqual(_app.Clock.Seconds / _app.Scheduler.TickSeconds, updates, 2.0);
            Assert.Greater(stats.Launched, 0u, "A fire in fuel code 4 must launch Firebrands with Lesson Mode off.");
            Assert.Greater(stats.Landed, 0u, "Firebrands must land.");

            // With the switch off, no Firebrand launches.
            _app.FirebrandsEnabled = false;
            for (int k = 0; k < 20; k++) _app.Scheduler.Tick(0.2f);
            uint before = _firebrands.ReadStats().Launched;
            for (int k = 0; k < 50; k++) _app.Scheduler.Tick(0.2f);
            Assert.AreEqual(before, _firebrands.ReadStats().Launched, "The switch must stop the launches.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator WithLessonModeOff_AFrameRunsNoMoreThanTheBudgetOfFirebrandUpdates()
        {
            Load("free-brands-budget");
            _app.Spread.Ignite(new Vector2(301f, 513f), 6f, 0.0);
            _app.Clock.SetTimeScale(1000f);
            _app.Clock.Playing = true;
            int most = 0;
            for (int k = 0; k < 20; k++)
            {
                _app.Scheduler.Tick(0.2f);
                most = Mathf.Max(most, _app.Scheduler.BrandUpdatesThisFrame);
            }
            yield return null;
            Assert.Greater(most, 0);
            Assert.LessOrEqual(most, StepScheduler.BrandUpdateBudget);
        }
    }
}
