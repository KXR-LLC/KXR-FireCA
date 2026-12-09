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
    /// PlayMode tests of milestone M13: the Treatment, the Resources, and their Orders
    /// (docs/08-milestones-m10-m14.md and docs/decisions.md, decision D39). Each test runs in Lesson Mode with no
    /// Firebrands, on a plane of 512 cells with the Wind Solver off and the moisture values 8, 8, 8, and 100
    /// percent. The plane is flat unless the test states a slope.
    /// </summary>
    public sealed class ResourceMilestoneTests
    {
        const int N = 512;
        static float Cell => GridSpec.FireCellSizeM;

        FireCAApp _app;
        Suppression _suppression;
        Snapshots _snapshots;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            FireCAApp.StartupLessonMode = true;
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            _suppression = UnityEngine.Object.FindFirstObjectByType<Suppression>();
            _snapshots = UnityEngine.Object.FindFirstObjectByType<Snapshots>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_suppression, "The scene has no Suppression component.");
            _app.SchedulerEnabled = false;
            _app.WindSolverEnabled = false;
        }

        [TearDown]
        public void Restore() => FireCAApp.StartupLessonMode = false;

        // ---- helpers ----

        void Load(string id, Func<int, int, float> elevation, Func<int, int, byte> fuel, ScenarioData.ResourcesData resources = null)
        {
            var data = ScenarioData.CreateDefault(id, N);
            data.ignitions = Array.Empty<ScenarioData.IgnitionData>();
            data.moisture = new ScenarioData.MoistureData { m1Pct = 8f, m10Pct = 8f, m100Pct = 8f, livePct = 100f };
            if (resources != null) data.resources = resources;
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
            var files = new ScenarioFiles { Id = id, Folder = null, Data = data, Elevation = e, Fuel = f, MinElevation = min, MaxElevation = max, Grid = new GridSpec(N, min) };
            Assert.IsTrue(_app.LoadScenarioFiles(files));
            Assert.IsTrue(_app.Scheduler.LessonMode, "The tests of M13 run in Lesson Mode.");
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.08f, 0.08f, 0.08f, 1.0f);
            _app.Weather.FillSurfaceWind(Vector2.zero);
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
        }

        static float FlatGround(int i, int j) => 1200f;

        // Runs Ticks of the fixed schedule. A frame passes each 150 Ticks.
        IEnumerator RunTicks(int count)
        {
            for (int k = 0; k < count; k++)
            {
                _app.Scheduler.RunTick();
                if (k % 150 == 149) yield return null;
            }
        }

        IEnumerator RunUntil(Func<bool> done, int maxTicks)
        {
            for (int k = 0; k < maxTicks && !done(); k++)
            {
                _app.Scheduler.RunTick();
                if (k % 150 == 149) yield return null;
            }
            Assert.IsTrue(done(), $"The run did not end in {maxTicks} Ticks.");
        }

        Resource First(ResourceType type, int skip = 0)
        {
            foreach (Resource r in _suppression.Resources)
                if (r.Type == type && skip-- == 0) return r;
            Assert.Fail($"The Scenario has no Resource of the type {type}.");
            return null;
        }

        Color32[] ReadTreatment()
        {
            var request = AsyncGPUReadback.Request(_app.Registry.Get(SimTextures.Treatment), 0, TextureFormat.RGBA32);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError);
            return request.GetData<Color32>().ToArray();
        }

        float[] ReadArrival()
        {
            var request = AsyncGPUReadback.Request(_app.Registry.Get(SimTextures.ArrivalTime), 0, TextureFormat.RFloat);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError);
            return request.GetData<float>().ToArray();
        }

        static void AssertWithin(double expected, double actual, double relative, string what)
        {
            if (Math.Abs(actual - expected) > Math.Abs(expected) * relative)
                Assert.Fail($"{what}: expected {expected:G6}, measured {actual:G6}, tolerance {Math.Abs(expected) * relative:G3}.");
        }

        // ---- criterion 1: hand line holds ----

        // Fuel 1, no wind. A hand line crosses the grid at 30 degrees to the grid axis.
        [UnityTest]
        public IEnumerator Criterion01_HandLineHolds_AFireInFuel1ForTwoHours()
        {
            Load("resource-line", FlatGround, (i, j) => 1);
            yield return null;
            float tan = Mathf.Tan(30f * Mathf.Deg2Rad);
            _suppression.BuildLineNow(new[] { new Vector2(0f, 300f), new Vector2(1023f, 300f + 1023f * tan) }, false);
            Assert.IsTrue(_app.Spread.TreatmentOn);
            // The fire starts 48 m south of the line.
            _app.Spread.Ignite(new Vector2(512f, 540f), 4f, 0.0);
            yield return RunTicks(3600);
            float[] arrival = ReadArrival();
            int north = 0, atLine = 0;
            for (int j = 0; j < N; j++)
            {
                for (int i = 0; i < N; i++)
                {
                    if (arrival[j * N + i] > 7200f) continue;
                    float x = (i + 0.5f) * Cell, z = (j + 0.5f) * Cell;
                    float offset = z - (300f + x * tan);
                    if (offset > 0f) north++;
                    if (offset > -6f) atLine++;
                }
            }
            Debug.Log($"[FireCA test] Hand line: {_app.Spread.BurnedAreaHa:F2} ha burned in 2 hours, {atLine} burned cells within 6 m of the line, {north} cells past the line.");
            Assert.Greater(atLine, 20, "The fire must reach the hand line.");
            Assert.AreEqual(0, north, "The fire crossed the hand line.");
            // A hand line is 1 cell wide, and each cell of the line shares an edge with the next cell.
            uint[] counts = _suppression.CountTreatment();
            Assert.Greater(counts[0], 600u);
            Assert.AreEqual(0u, counts[1]);
        }

        // ---- criteria 2 and 3: hand crew rates and travel ----

        // Fuel 1 south of Z = 512 m, and fuel 5 north of it.
        [UnityTest]
        public IEnumerator Criterion02_HandCrewRates_Type1InFuel1AndType2InFuel5()
        {
            Load("resource-rates", FlatGround, (i, j) => j < 256 ? (byte)1 : (byte)5);
            yield return null;
            Resource type1 = First(ResourceType.HandCrewType1), type2 = First(ResourceType.HandCrewType2);
            Assert.IsTrue(_suppression.Place(type1, new Vector2(200f, 200f)));
            Assert.IsTrue(_suppression.Place(type2, new Vector2(200f, 800f)));
            Assert.IsFalse(_suppression.Place(type1, new Vector2(300f, 300f)), "The user places a ground Resource once.");
            Assert.IsNotNull(_suppression.AddOrder(type1, OrderKind.BuildFireline, new[] { new Vector2(200f, 200f), new Vector2(900f, 200f) }));
            Assert.IsNotNull(_suppression.AddOrder(type2, OrderKind.BuildFireline, new[] { new Vector2(200f, 800f), new Vector2(900f, 800f) }));
            yield return RunTicks(1800);
            Debug.Log($"[FireCA test] Hand crew rates in 1 hour: Type 1 in fuel 1 built {type1.LineM:F1} m, Type 2 in fuel 5 built {type2.LineM:F1} m.");
            AssertWithin(191.0, type1.LineM, 0.02, "Line of a Type 1 crew in fuel 1 in 1 hour");
            AssertWithin(84.0, type2.LineM, 0.02, "Line of a Type 2 crew in fuel 5 in 1 hour");
            Assert.AreEqual(ResourceState.Building, type1.State);
            // The Treatment holds the cells that the crews finished: 2 m of line per cell.
            uint[] counts = _suppression.CountTreatment();
            Assert.AreEqual((type1.LineM + type2.LineM) / Cell, counts[0], 4.0);
            // The progress of the Order: built length over total length.
            AssertWithin(700.0, type1.Queue[0].TotalM, 0.001, "Total length of the Order");
            AssertWithin(type1.LineM, type1.Queue[0].DoneM, 0.001, "Built length of the Order");
        }

        // A flat plane, and a plane that rises to the north with a slope of 30 percent.
        [UnityTest]
        public IEnumerator Criterion03_Travel_OnFlatGroundAndOnASlopeOfThirtyPercent()
        {
            Load("resource-travel-flat", FlatGround, (i, j) => 1);
            yield return null;
            Resource crew = First(ResourceType.HandCrewType1);
            _suppression.Place(crew, new Vector2(12f, 500f));
            _suppression.AddOrder(crew, OrderKind.Move, new[] { new Vector2(12f, 500f), new Vector2(1012f, 500f) });
            yield return RunUntil(() => crew.Queue.Count == 0, 1000);
            double flat = _app.Clock.Seconds;
            Assert.AreEqual(1012.0, crew.X, 0.01);
            AssertWithin(769.0, flat, 0.02, "Travel time of 1000 m on flat ground");

            Load("resource-travel-slope", (i, j) => 1000f + 0.3f * (j + 0.5f) * Cell, (i, j) => 1);
            yield return null;
            crew = First(ResourceType.HandCrewType1);
            _suppression.Place(crew, new Vector2(500f, 12f));
            _suppression.AddOrder(crew, OrderKind.Move, new[] { new Vector2(500f, 12f), new Vector2(500f, 1012f) });
            yield return RunUntil(() => crew.Queue.Count == 0, 2000);
            double slope = _app.Clock.Seconds;
            AssertWithin(1740.0, slope, 0.02, "Travel time of 1000 m of horizontal distance on a slope of 30 percent");
            Debug.Log($"[FireCA test] Hand crew travel of 1000 m: {flat:F0} s on flat ground, {slope:F0} s on a slope of 30 percent.");
            Assert.AreEqual(0.0, crew.LineM, "A Move Order builds no line.");
        }

        // ---- criteria 4 and 5: dozer ----

        // Fuel 1, flat. The line of the dozer has three parts and is 1800 m long.
        [UnityTest]
        public IEnumerator Criterion04_DozerRate_OnFlatGroundInFuel1()
        {
            Load("resource-dozer", FlatGround, (i, j) => 1);
            yield return null;
            Resource dozer = First(ResourceType.Dozer);
            _suppression.Place(dozer, new Vector2(100f, 200f));
            Assert.IsNull(_suppression.AddOrder(dozer, OrderKind.BurnOut, new[] { new Vector2(100f, 200f), new Vector2(200f, 200f) }), "Only a hand crew can do a Burnout.");
            _suppression.AddOrder(dozer, OrderKind.BuildFireline, new[] { new Vector2(100f, 200f), new Vector2(900f, 200f), new Vector2(900f, 400f), new Vector2(100f, 400f) });
            yield return RunTicks(1800);
            Debug.Log($"[FireCA test] Dozer in 1 hour on flat ground in fuel 1: {dozer.LineM:F1} m of line.");
            AssertWithin(1458.0, dozer.LineM, 0.02, "Line of a dozer in fuel 1 in 1 hour");
            // The line is 2 cells wide.
            Color32[] treatment = ReadTreatment();
            int row = Mathf.FloorToInt(200f / Cell);
            foreach (int i in new[] { 100, 200, 300, 400 })
            {
                Assert.AreEqual(2, treatment[row * N + i].r, $"Cell ({i}, {row}) must be a dozer line cell.");
                Assert.AreEqual(2, treatment[(row + 1) * N + i].r, $"Cell ({i}, {row + 1}) must be a dozer line cell.");
                Assert.AreEqual(0, treatment[(row + 2) * N + i].r);
                Assert.AreEqual(0, treatment[(row - 1) * N + i].r);
            }
            uint[] counts = _suppression.CountTreatment();
            Assert.AreEqual(dozer.LineM, counts[1], dozer.LineM * 0.03, "A dozer line has 2 cells per 2 m of line.");
        }

        // A plane that rises to the north with a slope of 60 percent.
        [UnityTest]
        public IEnumerator Criterion05_DozerLimit_OnASlopeOfSixtyPercent()
        {
            Load("resource-steep", (i, j) => 1000f + 0.6f * (j + 0.5f) * Cell, (i, j) => 1);
            yield return null;
            Resource dozer = First(ResourceType.Dozer);
            _suppression.Place(dozer, new Vector2(500f, 300f));
            _suppression.AddOrder(dozer, OrderKind.BuildFireline, new[] { new Vector2(500f, 300f), new Vector2(500f, 700f) });
            yield return RunTicks(300);
            Assert.AreEqual(ResourceState.TooSteep, dozer.State);
            Assert.AreEqual(300.0, dozer.Z, 1e-6, "The dozer must not move on a slope of 60 percent.");
            Assert.AreEqual(0.0, dozer.LineM);
            Assert.AreEqual("Too steep", Resource.StateName(dozer.State));
            // The Resource Panel shows the state.
            _app.SchedulerEnabled = true;
            yield return new WaitForSecondsRealtime(0.5f);
            VisualElement panel = UnityEngine.Object.FindFirstObjectByType<ControlPanel>().GetComponent<UIDocument>().rootVisualElement.Q("resource-panel");
            Assert.IsNotNull(panel, "The UI has no Resource Panel.");
            bool shown = false;
            foreach (Label label in panel.Query<Label>().ToList()) if (label.text.Contains("Too steep")) shown = true;
            Assert.IsTrue(shown, "The Resource Panel must show \"Too steep\".");
            // A hand crew travels on the same slope.
            Resource crew = First(ResourceType.HandCrewType1);
            _app.SchedulerEnabled = false;
            _suppression.Place(crew, new Vector2(400f, 300f));
            _suppression.AddOrder(crew, OrderKind.Move, new[] { new Vector2(400f, 300f), new Vector2(400f, 400f) });
            yield return RunTicks(100);
            Assert.Greater(crew.Z, 320.0);
        }

        // ---- criteria 6 to 9: Drops ----

        static ScenarioData.ResourcesData Aircraft(int tankers, int helicopters) => new ScenarioData.ResourcesData
        {
            handCrewType1 = 1, handCrewType2 = 1, dozer = 1, airTanker = tankers, helicopter = helicopters,
            airTankerFirstDropMin = 1f, airTankerTurnaroundMin = 5f, helicopterFirstDropMin = 0.1f, helicopterTurnaroundMin = 1f,
        };

        // Fuel 10 west of X = 512 m, and fuel 4 east of it. Two air tankers.
        [UnityTest]
        public IEnumerator Criterion06_Swath_OfARetardantDropAtCoverageLevel4()
        {
            Load("resource-swath", FlatGround, (i, j) => i < 256 ? (byte)10 : (byte)4, Aircraft(2, 1));
            yield return null;
            Resource first = First(ResourceType.AirTanker), second = First(ResourceType.AirTanker, 1);
            Assert.IsNull(_suppression.AddOrder(first, OrderKind.Drop, new[] { new Vector2(120f, 300f), new Vector2(200f, 300f) }, 5), "The coverage level list holds 1, 2, 3, 4, 6, and 8.");
            Assert.IsNotNull(_suppression.AddOrder(first, OrderKind.Drop, new[] { new Vector2(120f, 301f), new Vector2(200f, 301f) }, 4));
            Assert.IsNotNull(_suppression.AddOrder(second, OrderKind.Drop, new[] { new Vector2(600f, 701f), new Vector2(700f, 701f) }, 4));
            Assert.AreEqual(244f, _suppression.SwathSize(ResourceType.AirTanker, 4).x, 0.5f);
            yield return RunTicks(40);
            Assert.AreEqual(1, first.Drops);
            Assert.AreEqual(1, second.Drops);

            Color32[] treatment = ReadTreatment();
            foreach ((int i0, int i1, float expected, string fuel) in new[] { (0, 256, 1.0f, "fuel 10"), (256, 512, 0.67f, "fuel 4") })
            {
                int minI = int.MaxValue, maxI = -1, minJ = int.MaxValue, maxJ = -1;
                float ratio = 0f;
                for (int j = 0; j < N; j++)
                {
                    for (int i = i0; i < i1; i++)
                    {
                        Color32 c = treatment[j * N + i];
                        if (c.b == 0) continue;
                        minI = Mathf.Min(minI, i); maxI = Mathf.Max(maxI, i); minJ = Mathf.Min(minJ, j); maxJ = Mathf.Max(maxJ, j);
                        ratio = c.b / 255f;
                        Assert.AreEqual(0, c.a, "An air tanker writes the retardant channel.");
                    }
                }
                float length = (maxI - minI + 1) * Cell, width = (maxJ - minJ + 1) * Cell;
                Debug.Log($"[FireCA test] Swath in {fuel}: {length:F0} m by {width:F0} m, coverage ratio {ratio:F2}.");
                Assert.AreEqual(244f, length, Cell + 0.5f, $"Length of the swath in {fuel}");
                Assert.AreEqual(20f, width, Cell + 0.5f, $"Width of the swath in {fuel}");
                Assert.AreEqual(expected, ratio, 0.01f, $"Coverage ratio in {fuel}");
            }
        }

        // Fuel 1, no wind. A retardant swath of 975 m by 20 m lies north of the fire.
        [UnityTest]
        public IEnumerator Criterion07_RetardantStopsSpread_InFuel1()
        {
            Load("resource-retardant", FlatGround, (i, j) => 1, Aircraft(1, 1));
            yield return null;
            // The test states the Assumption of the criterion: full coverage stops spread in dead fuel.
            _suppression.Settings.retardantStrength = 1f;
            Resource tanker = First(ResourceType.AirTanker);
            _suppression.AddOrder(tanker, OrderKind.Drop, new[] { new Vector2(20f, 561f), new Vector2(100f, 561f) }, 1);
            yield return RunTicks(31);
            Assert.AreEqual(1, tanker.Drops);
            _app.Spread.RunBehavior(true);
            // The head rate of spread is 0 in each cell with a retardant ratio of 1.
            Color32[] treatment = ReadTreatment();
            var request = AsyncGPUReadback.Request(_app.Registry.Get(SimTextures.SpreadA), 0, TextureFormat.RGBAFloat);
            request.WaitForCompletion();
            var spread = request.GetData<Vector4>();
            int covered = 0;
            for (int k = 0; k < treatment.Length; k++)
            {
                if (treatment[k].b < 255) continue;
                covered++;
                Assert.AreEqual(0f, spread[k].x, $"Cell {k} has a retardant ratio of 1 and a head rate of {spread[k].x} m/s.");
            }
            Assert.Greater(covered, 4000);
            Assert.Greater(spread[100 * N + 100].x, 0f);

            _app.Spread.Ignite(new Vector2(512f, 500f), 4f, _app.Clock.Seconds);
            yield return RunTicks(3600);
            float[] arrival = ReadArrival();
            int north = 0, south = 0;
            for (int j = 0; j < N; j++)
            {
                for (int i = 0; i < N; i++)
                {
                    if (arrival[j * N + i] > 1.0e29f) continue;
                    if ((j + 0.5f) * Cell > 571f) north++; else south++;
                }
            }
            Debug.Log($"[FireCA test] Retardant: {covered} cells with a ratio of 1, {south} burned cells south of the swath, {north} north of it after 2 hours.");
            Assert.Greater(south, 1000);
            Assert.AreEqual(0, north, "The fire crossed the retardant swath.");
        }

        // Fuel 1. A helicopter drops water at coverage level 1.
        [UnityTest]
        public IEnumerator Criterion08_WaterDecay_To037After1800Seconds()
        {
            Load("resource-water", FlatGround, (i, j) => 1, Aircraft(1, 1));
            yield return null;
            // The test states the Assumption of the criterion: a time constant of 1800 s.
            _suppression.Settings.waterLifeS = 1800f;
            Resource helicopter = First(ResourceType.Helicopter);
            _suppression.AddOrder(helicopter, OrderKind.Drop, new[] { new Vector2(300f, 301f), new Vector2(400f, 301f) }, 1);
            yield return RunUntil(() => helicopter.Drops == 1, 60);
            double landed = _app.Clock.Seconds;
            int index = Mathf.FloorToInt(301f / Cell) * N + Mathf.FloorToInt(350f / Cell);
            Color32 before = ReadTreatment()[index];
            Assert.AreEqual(255, before.a, "The water ratio at the landing must be 1.0.");
            Assert.AreEqual(0, before.b, "A helicopter writes the water channel.");
            yield return RunTicks(900);
            float after = ReadTreatment()[index].a / 255f;
            Debug.Log($"[FireCA test] Water: a ratio of 1.00 at {landed:F0} s, {after:F3} after 1800 s.");
            Assert.AreEqual(0.37f, after, 0.02f, "The water ratio after 1800 simulated seconds");
            Assert.AreEqual(244f, _suppression.SwathSize(ResourceType.Helicopter, 1).x, 0.5f);
            // Clear Fire does not clear the Treatment. "Clear Treatment" does.
            _app.ClearFire();
            Assert.Greater(_suppression.CountTreatment()[4], 0u);
            _suppression.ClearTreatment();
            Assert.AreEqual(0u, _suppression.CountTreatment()[4]);
            Assert.IsFalse(_app.Spread.TreatmentOn);
        }

        // Fuel 1. An air tanker with a first drop time of 1 minute and a turnaround time of 5 minutes.
        [UnityTest]
        public IEnumerator Criterion09_Turnaround_TheSecondDropWaitsForTheAirTanker()
        {
            Load("resource-turnaround", FlatGround, (i, j) => 1, Aircraft(1, 1));
            yield return null;
            Resource tanker = First(ResourceType.AirTanker);
            _suppression.AddOrder(tanker, OrderKind.Drop, new[] { new Vector2(100f, 301f), new Vector2(200f, 301f) }, 4);
            _suppression.AddOrder(tanker, OrderKind.Drop, new[] { new Vector2(100f, 501f), new Vector2(200f, 501f) }, 4);
            Assert.IsNull(_suppression.AddOrder(tanker, OrderKind.BuildFireline, new[] { new Vector2(0f, 0f), new Vector2(10f, 0f) }), "An aircraft builds no Fireline.");
            yield return RunUntil(() => tanker.Drops == 1, 100);
            double first = tanker.LastDropS;
            Assert.AreEqual(60.0, first, 2.0, "The first Drop lands the first drop time after the Order.");
            Assert.AreEqual(ResourceState.Inbound, tanker.State);
            yield return RunUntil(() => tanker.Drops == 2, 400);
            double second = tanker.LastDropS;
            Debug.Log($"[FireCA test] Turnaround: the Drops landed at {first:F0} s and at {second:F0} s, with a turnaround time of 300 s.");
            Assert.GreaterOrEqual(second - first, 300.0 - 1e-6, "The second Drop must land no sooner than the turnaround time after the first Drop.");
            Assert.Less(second - first, 300.0 + 4.0);
            Assert.AreEqual(ResourceState.Idle, tanker.State);
        }

        // ---- criterion 10: burnout ----

        // Fuel 1, no wind.
        [UnityTest]
        public IEnumerator Criterion10_Burnout_IgnitesTheCellsNearTheLine_AtHalfOfTheTravelRate()
        {
            Load("resource-burnout", FlatGround, (i, j) => 1);
            yield return null;
            // The test states the Assumptions of the criterion: half of the travel rate, and 3 m.
            _suppression.Settings.burnoutSpeedFactor = 0.5f;
            _suppression.Settings.burnoutRadiusM = 3f;
            Resource crew = First(ResourceType.HandCrewType1);
            _suppression.Place(crew, new Vector2(301f, 501f));
            _suppression.AddOrder(crew, OrderKind.BurnOut, new[] { new Vector2(301f, 501f), new Vector2(501f, 501f) });
            yield return RunUntil(() => crew.Queue.Count == 0, 400);
            double seconds = _app.Clock.Seconds;
            // 200 m at half of 1.3 m/s.
            AssertWithin(200.0 / 0.65, seconds, 0.02, "Time of a Burnout of 200 m");
            Assert.AreNotEqual(ResourceState.Overrun, crew.State, "A crew that burns out is not overrun by its own fire.");

            float[] arrival = ReadArrival();
            int row = Mathf.FloorToInt(501f / Cell);
            int near = 0;
            for (int i = Mathf.FloorToInt(305f / Cell); i < Mathf.FloorToInt(497f / Cell); i++)
            {
                // The crew passes X at X minus 301 m over 0.65 m/s. A cell within 3 m of the line ignites at that time.
                double pass = ((i + 0.5f) * Cell - 301.0) / 0.65;
                foreach (int dj in new[] { -1, 0, 1 })
                {
                    float a = arrival[(row + dj) * N + i];
                    Assert.Less(a, 1.0e29f, $"Cell ({i}, {row + dj}) is within 3 m of the line and is not ignited.");
                    Assert.AreEqual(pass, a, 8.0, $"Cell ({i}, {row + dj}) must ignite when the crew passes.");
                    near++;
                }
                // A cell 9 m from the line ignites later, from the spread of the fire.
                float far = arrival[(row + 4) * N + i];
                Assert.Greater(far, pass + 20.0, $"Cell ({i}, {row + 4}) is 8 m from the line and ignited with the Burnout.");
            }
            Debug.Log($"[FireCA test] Burnout: 200 m in {seconds:F0} s, {near} cells within 3 m of the line ignited as the crew passed.");
            Assert.AreEqual(1, _app.Actions.Count - 1, "The Action Log records a Burnout as one Order, after the placement.");
        }

        // ---- criterion 11: stop ----

        // A strip of fuel 1 along Z = 500 m, and an island of fuel 1 at 20 m north of the strip, on barren ground.
        static byte StripAndIsland(int i, int j)
        {
            float x = (i + 0.5f) * Cell, z = (j + 0.5f) * Cell;
            if (z > 490f && z < 510f) return 1;
            if (x > 400f && x < 412f && z > 518f && z < 526f) return 1;
            return FuelCodes.Barren;
        }

        [UnityTest]
        public IEnumerator Criterion11_Stop_ForAFireThatIsClose_AndOverrun()
        {
            Load("resource-stop", FlatGround, StripAndIsland);
            yield return null;
            _suppression.Settings.fireCloseM = 30f;
            Resource crew = First(ResourceType.HandCrewType1), other = First(ResourceType.HandCrewType2);
            _suppression.Place(crew, new Vector2(395f, 501f));
            _suppression.Place(other, new Vector2(701f, 501f));
            _suppression.AddOrder(crew, OrderKind.BuildFireline, new[] { new Vector2(395f, 501f), new Vector2(600f, 501f) });
            _suppression.AddOrder(other, OrderKind.BuildFireline, new[] { new Vector2(701f, 501f), new Vector2(900f, 501f) });
            yield return RunTicks(20);
            Assert.AreEqual(ResourceState.Building, crew.State);
            double built = crew.LineM;
            Assert.Greater(built, 0.0);

            // The island burns 22 m from the crew. The crew stops while a cell flames.
            _app.Spread.Ignite(new Vector2(406f, 522f), 8f, _app.Clock.Seconds);
            _app.Scheduler.RunTick();
            Assert.AreEqual(ResourceState.StoppedFireClose, crew.State);
            Assert.AreEqual("Stopped: fire close", Resource.StateName(crew.State));
            Assert.AreEqual(ResourceState.Building, other.State, "A crew that is 300 m from the fire works on.");
            double stopped = crew.LineM;
            _app.Scheduler.RunTick();
            Assert.AreEqual(stopped, crew.LineM, 1e-9, "A stopped crew builds no line.");
            // The crew goes on when the fire is out.
            yield return RunUntil(() => crew.State == ResourceState.Building, 200);
            double resumed = _app.Clock.Seconds;
            yield return RunTicks(50);
            Assert.Greater(crew.LineM, stopped + 1.0);

            // The cell of the second crew ignites: the crew is overrun and builds no more line.
            _app.Spread.Ignite(new Vector2((float)other.X, (float)other.Z), 3f, _app.Clock.Seconds);
            _app.Scheduler.RunTick();
            Assert.AreEqual(ResourceState.Overrun, other.State);
            double line = other.LineM;
            yield return RunTicks(100);
            Assert.AreEqual(ResourceState.Overrun, other.State);
            Assert.AreEqual(line, other.LineM, 1e-9, "An overrun crew builds no more line.");
            Assert.IsNull(_suppression.AddOrder(other, OrderKind.Move, new[] { new Vector2(701f, 501f), new Vector2(800f, 501f) }));
            Assert.AreEqual(1, _suppression.ComputeScore().Overrun, "The Score Card counts the overrun Resources.");
            Debug.Log($"[FireCA test] Stop: the crew stopped with {stopped:F1} m of line and went on at {resumed:F0} s. The second crew is overrun with {line:F1} m of line.");
        }

        // ---- criterion 12: estimate ----

        // Fuel 1 west of X = 400 m, fuel 5 to X = 600 m, and fuel 10 east of it.
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Criterion12_Estimate_OfABuildFirelineOrderAcrossThreeFuelCodes()
        {
            Load("resource-estimate", FlatGround, (i, j) => i < 200 ? (byte)1 : i < 300 ? (byte)5 : (byte)10);
            yield return null;
            Resource crew = First(ResourceType.HandCrewType1);
            _suppression.Place(crew, new Vector2(250f, 300f));
            var line = new[] { new Vector2(300f, 500f), new Vector2(700f, 500f) };
            OrderEstimate estimate = _suppression.Estimate(crew, OrderKind.BuildFireline, line);
            Assert.IsTrue(estimate.Possible);
            AssertWithin(400.0, estimate.LengthM, 0.001, "Length of the line");
            // 206 m of travel at 1.3 m/s. 100 m at 191 m/h, 200 m at 99 m/h, and 100 m at 139 m/h.
            AssertWithin(Math.Sqrt(50.0 * 50.0 + 200.0 * 200.0) / 1.3, estimate.TravelS, 0.02, "Travel time to the start");
            double expectedWork = (100.0 / (9.5 * 20.1168) + 200.0 / (4.9 * 20.1168) + 100.0 / (6.9 * 20.1168)) * 3600.0;
            AssertWithin(expectedWork, estimate.WorkS, 0.02, "Build time from the tables");
            Assert.AreEqual(estimate.TravelS + estimate.WorkS, estimate.CompleteS - _app.Clock.Seconds, 1e-6);

            _suppression.AddOrder(crew, OrderKind.BuildFireline, line);
            yield return RunUntil(() => crew.Queue.Count == 0, 8000);
            double measured = _app.Clock.Seconds;
            Debug.Log($"[FireCA test] Estimate: the tool shows {estimate.TravelS + estimate.WorkS:F0} s for a line across three fuel codes, and the crew took {measured:F0} s.");
            AssertWithin(measured, estimate.TravelS + estimate.WorkS, 0.02, "Completion time that the tool shows");
            AssertWithin(400.0, crew.LineM, 0.01, "Length of the built line");
        }

        // ---- criteria 13 and 14: score and replay ----

        // Fuel 1 with a wind toward the north of 3 m/s at 6.1 m. The Step Scheduler runs.
        IEnumerator RunClockTo(double seconds)
        {
            _app.Scheduler.StopAtSeconds = seconds;
            _app.Clock.SetTimeScale(1000f);
            _app.Clock.Playing = true;
            float start = Time.realtimeSinceStartup;
            while (_app.Clock.Playing && Time.realtimeSinceStartup - start < 240f) yield return null;
            Assert.IsFalse(_app.Clock.Playing, $"The run did not reach {seconds} s.");
        }

        void LoadWindy(string id)
        {
            Load(id, FlatGround, (i, j) => 1, Aircraft(1, 1));
            _app.Weather.FillSurfaceWind(new Vector2(0f, 3f));
            _app.Spread.RunBehavior(true);
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Criterion13_Score_TheAreaSavedIsTheBaselineMinusThePlan()
        {
            LoadWindy("resource-score");
            _app.SchedulerEnabled = true;
            yield return null;
            _app.IgniteAt(512f, 300f);
            yield return RunClockTo(120.0);
            Snapshot snapshot = _snapshots.Take();
            Assert.IsNotNull(snapshot, _snapshots.Message);
            Assert.IsTrue(_snapshots.RunBaseline(snapshot, 1800.0), _snapshots.Message);
            float start = Time.realtimeSinceStartup;
            while (_snapshots.BaselineRunning && Time.realtimeSinceStartup - start < 120f) yield return null;
            GhostRun baseline = _snapshots.Baseline;
            Assert.IsNotNull(baseline);
            Assert.AreEqual(120.0, _app.Clock.Seconds, 1e-9);

            // The plan: a retardant Drop across the head of the fire, and a dozer line.
            Resource tanker = First(ResourceType.AirTanker), dozer = First(ResourceType.Dozer);
            _suppression.AddOrder(tanker, OrderKind.Drop, new[] { new Vector2(380f, 361f), new Vector2(480f, 361f) }, 4);
            _suppression.Place(dozer, new Vector2(300f, 250f));
            _suppression.AddOrder(dozer, OrderKind.BuildFireline, new[] { new Vector2(300f, 250f), new Vector2(420f, 250f) });
            // The Sim Clock pauses at the end time of the Baseline Run, and the Score Card opens.
            _app.Clock.SetTimeScale(1000f);
            _app.Clock.Playing = true;
            start = Time.realtimeSinceStartup;
            while ((_app.Clock.Playing || !_suppression.Ui.ScoreCardOpen) && Time.realtimeSinceStartup - start < 240f) yield return null;
            Assert.AreEqual(1800.0, _app.Clock.Seconds, 1e-9, "The Sim Clock must pause at the end time of the Baseline Run.");
            Assert.IsTrue(_suppression.Ui.ScoreCardOpen, "The plan Score Card must open at the end time.");

            PlanScore score = _suppression.Ui.LastScore;
            Assert.IsTrue(score.HasBaseline);
            Assert.AreEqual(baseline.BurnedHa, score.BaselineHa, 1e-9);
            Assert.AreEqual(score.BaselineHa - score.BurnedHa, score.SavedHa, 1e-9, "The area saved is the burned area of the Baseline Run minus the burned area of the plan.");
            Assert.Greater(score.SavedHa, 0.0, "The plan must save area.");
            Assert.AreEqual(1, score.RetardantDrops);
            Assert.Greater(score.DozerLineM, 50.0);
            Assert.AreEqual(0.0, score.BreachedM);
            // The burned area with the plan is the count of ignited cells.
            float[] arrival = ReadArrival();
            int ignited = 0;
            foreach (float a in arrival) if (a < 1.0e29f) ignited++;
            Assert.AreEqual(ignited * 4.0 / 10000.0, score.BurnedHa, 1e-6);
            Debug.Log($"[FireCA test] Score: {score.BurnedHa:F2} ha with the plan, {score.BaselineHa:F2} ha in the Baseline Run, {score.SavedHa:F2} ha saved ({score.SavedPct:F0} percent).");
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Criterion14_Replay_OfAPlanWithFiveOrders()
        {
            LoadWindy("resource-replay");
            _app.SchedulerEnabled = true;
            yield return null;
            _app.IgniteAt(512f, 300f);
            yield return RunClockTo(60.0);
            Resource crew = First(ResourceType.HandCrewType1), dozer = First(ResourceType.Dozer), tanker = First(ResourceType.AirTanker), helicopter = First(ResourceType.Helicopter);
            _suppression.Place(crew, new Vector2(400f, 420f));
            _suppression.Place(dozer, new Vector2(620f, 420f));
            // Five Orders.
            _suppression.AddOrder(crew, OrderKind.BuildFireline, new[] { new Vector2(400f, 420f), new Vector2(500f, 440f) });
            _suppression.AddOrder(dozer, OrderKind.BuildFireline, new[] { new Vector2(620f, 420f), new Vector2(520f, 440f) });
            _suppression.AddOrder(tanker, OrderKind.Drop, new[] { new Vector2(400f, 381f), new Vector2(500f, 381f) }, 2);
            _suppression.AddOrder(helicopter, OrderKind.Drop, new[] { new Vector2(480f, 341f), new Vector2(560f, 341f) }, 1);
            yield return RunClockTo(300.0);
            _suppression.AddOrder(crew, OrderKind.Move, new[] { new Vector2(500f, 440f), new Vector2(450f, 470f) });
            const double end = 1500.0;
            yield return RunClockTo(end);
            float[] first = ReadArrival();
            PlanScore firstScore = _suppression.ComputeScore();
            uint[] firstCounts = _suppression.CountTreatment();
            int actions = _app.Actions.Count;
            Assert.AreEqual(8, actions, "The Action Log must hold the ignition, two placements, and five Orders.");

            string path = Path.Combine(Application.temporaryCachePath, "fireca-test-plan.json");
            _app.SaveActionLog(path);
            ActionLogFile file = ActionLog.Load(path);
            File.Delete(path);
            Assert.AreEqual(actions, file.actions.Count);
            Assert.IsTrue(_app.ReplayActionLog(file));
            // The replay starts from the Scenario of the app: the test sets the same wind again.
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.08f, 0.08f, 0.08f, 1.0f);
            _app.Weather.FillSurfaceWind(new Vector2(0f, 3f));
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
            yield return RunClockTo(end);
            Assert.AreEqual(actions, _app.Actions.Count);

            float[] second = ReadArrival();
            long ignited = 0, different = 0;
            for (int k = 0; k < first.Length; k++)
            {
                bool a = first[k] < 1.0e29f, b = second[k] < 1.0e29f;
                if (a) ignited++;
                if (a != b) different++;
            }
            PlanScore secondScore = _suppression.ComputeScore();
            uint[] secondCounts = _suppression.CountTreatment();
            Debug.Log($"[FireCA test] Replay of a plan: {ignited} ignited cells, {different} cells with a different state. " +
                $"Hand line {firstScore.HandLineM:F1} m and {secondScore.HandLineM:F1} m, dozer line {firstScore.DozerLineM:F1} m and {secondScore.DozerLineM:F1} m.");
            Assert.Greater(ignited, 500);
            Assert.Less(different / (double)first.Length, 0.001);
            Assert.Less(Math.Abs(firstScore.BurnedHa - secondScore.BurnedHa) / firstScore.BurnedHa, 0.001);
            // The same Score Card.
            Assert.AreEqual(firstScore.HandLineM, secondScore.HandLineM, 1e-9);
            Assert.AreEqual(firstScore.DozerLineM, secondScore.DozerLineM, 1e-9);
            Assert.AreEqual(firstScore.RetardantDrops, secondScore.RetardantDrops);
            Assert.AreEqual(firstScore.WaterDrops, secondScore.WaterDrops);
            CollectionAssert.AreEqual(firstCounts, secondCounts);
        }

        // ---- the Resource Panel, the Order tools, and the Snapshots ----

        // Scenario: a flat plane of 512 cells with fuel 1, with the Resources of a Scenario that has no resources object.
        [UnityTest]
        public IEnumerator Ui_ResourcePanelOrderToolsAndSnapshot()
        {
            Load("resource-ui", FlatGround, (i, j) => 1);
            _app.SchedulerEnabled = true;
            yield return null;
            yield return null;
            // The defaults: one Type 1 crew, two Type 2 crews, one dozer, one air tanker, and one helicopter.
            Assert.AreEqual(6, _suppression.Resources.Count);
            VisualElement root = UnityEngine.Object.FindFirstObjectByType<ControlPanel>().GetComponent<UIDocument>().rootVisualElement;
            Assert.AreEqual(6, root.Q("resource-panel").Query("resource-row").ToList().Count);
            foreach (string name in new[] { "order-place", "order-move", "order-fireline", "order-burnout", "order-drop" })
                Assert.IsNotNull(root.Q("tool-bar").Q(name), $"The Tool Bar has no Order tool '{name}'.");

            // The Order tools work while the Map View is the Main View, with a selected Resource.
            SuppressionUi ui = _suppression.Ui;
            ui.SetTool(OrderTool.Fireline);
            Assert.AreEqual(OrderTool.None, ui.Tool);
            UnityEngine.Object.FindFirstObjectByType<MapView>().SetMapIsMain(true);
            Resource crew = First(ResourceType.HandCrewType1);
            ui.Select(crew);
            _suppression.Place(crew, new Vector2(300f, 300f));
            ui.SetTool(OrderTool.Fireline);
            Assert.AreEqual(OrderTool.Fireline, ui.Tool);
            ui.Draft.Add(new Vector2(300f, 300f));
            ui.Draft.Add(new Vector2(400f, 300f));
            yield return null;
            StringAssert.Contains("complete at", ui.HelpText);
            Order order = ui.CommitDraft();
            Assert.IsNotNull(order);
            Assert.AreEqual(1, crew.Queue.Count);
            yield return null;
            yield return null;
            Assert.AreEqual(1, root.Q("resource-panel").Query("order-cancel").ToList().Count);

            // A Snapshot holds the Treatment and the Resource states.
            yield return RunClockTo(600.0);
            double built = crew.LineM;
            Assert.Greater(built, 20.0);
            Snapshot snapshot = _snapshots.Take();
            Assert.IsNotNull(snapshot, _snapshots.Message);
            uint cells = _suppression.CountTreatment()[0];
            yield return RunClockTo(1200.0);
            Assert.Greater(_suppression.CountTreatment()[0], cells);
            Assert.IsTrue(_snapshots.Restore(snapshot));
            crew = First(ResourceType.HandCrewType1);
            Assert.AreEqual(built, crew.LineM, 1e-9, "A restore must return the state of each Resource.");
            Assert.AreEqual(cells, _suppression.CountTreatment()[0], "A restore must return the Treatment.");
            Assert.AreEqual(1, crew.Queue.Count);
            // The user cancels an Order that the Resource has not finished.
            Assert.IsTrue(_suppression.Cancel(crew, crew.Queue[0].Id));
            Assert.AreEqual(ResourceState.Idle, crew.State);
        }
    }
}
