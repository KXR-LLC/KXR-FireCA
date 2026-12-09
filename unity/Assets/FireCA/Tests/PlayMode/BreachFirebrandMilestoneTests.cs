using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of milestone M14: the breach rule and the Firebrands (docs/08-milestones-m10-m14.md and
    /// docs/decisions.md, decision D40). Each test runs in Lesson Mode on a flat plane of 512 cells with the Wind
    /// Solver off and the moisture values 8, 8, 8, and 100 percent. The stated wind is a uniform midflame wind toward
    /// the east. Each test states its Firebrands setting.
    /// </summary>
    public sealed class BreachFirebrandMilestoneTests
    {
        const int N = 512;
        static float Cell => GridSpec.FireCellSizeM;

        FireCAApp _app;
        Suppression _suppression;
        Firebrands _firebrands;
        Snapshots _snapshots;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            FireCAApp.StartupLessonMode = true;
            FireCAApp.StartupFirebrands = true;
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            _suppression = UnityEngine.Object.FindFirstObjectByType<Suppression>();
            _firebrands = UnityEngine.Object.FindFirstObjectByType<Firebrands>();
            _snapshots = UnityEngine.Object.FindFirstObjectByType<Snapshots>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_suppression, "The scene has no Suppression component.");
            Assert.IsNotNull(_firebrands, "The scene has no Firebrands component.");
            _app.SchedulerEnabled = false;
            _app.WindSolverEnabled = false;
        }

        [TearDown]
        public void Restore()
        {
            FireCAApp.StartupLessonMode = false;
            FireCAApp.StartupFirebrands = false;
        }

        // ---- helpers ----

        // The values that docs/07-suppression-spotting.md gives for the tunables of the breach rule and of the Firebrands.
        void UseDocumentValues()
        {
            SuppressionSettings s = _firebrands.Settings;
            Assert.AreSame(s, _suppression.Settings, "The Resources and the Firebrands must use one settings asset.");
            s.handLineHoldM = 1.2f; s.dozerLineHoldM = 2.4f; s.retardantHoldM = 2.4f;
            s.retardantStrength = 1f; s.waterStrength = 1f;
            s.brandRate = 0.0005f; s.brandMinFlameM = 1.2f; s.loftMin = 1f; s.loftMax = 6f;
            s.lifeMinS = 20f; s.lifeMaxS = 90f; s.fallSpeed = 6f; s.brandTurbulenceGain = 1f; s.brandCapacity = 131072;
            s.fuelBrandFactor = new[] { 0.2f, 0.2f, 0.2f, 1f, 1f, 1f, 1f, 0.5f, 0.5f, 1.5f, 2f, 2f, 2f };
        }

        // A flat plane of one fuel code, with a uniform midflame wind toward the east.
        void Load(string id, byte fuel, float midflameMps, bool firebrands, ScenarioData.ResourcesData resources = null)
        {
            UseDocumentValues();
            var data = ScenarioData.CreateDefault(id, N);
            data.ignitions = Array.Empty<ScenarioData.IgnitionData>();
            data.moisture = new ScenarioData.MoistureData { m1Pct = 8f, m10Pct = 8f, m100Pct = 8f, livePct = 100f };
            if (resources != null) data.resources = resources;
            var e = new float[N * N];
            var f = new byte[N * N];
            for (int k = 0; k < e.Length; k++) { e[k] = 1200f; f[k] = fuel; }
            var files = new ScenarioFiles { Id = id, Folder = null, Data = data, Elevation = e, Fuel = f, MinElevation = 1200f, MaxElevation = 1200f, Grid = new GridSpec(N, 1200f) };
            Assert.IsTrue(_app.LoadScenarioFiles(files));
            Assert.IsTrue(_app.Scheduler.LessonMode, "The tests of M14 run in Lesson Mode.");
            _app.FirebrandsEnabled = firebrands;
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.08f, 0.08f, 0.08f, 1.0f);
            // The Surface Wind is the wind at 6.1 m: the midflame wind over the wind adjustment factor of the fuel.
            float waf = (float)FuelTable.Get(fuel).WindAdjustmentFactor;
            _app.Weather.FillSurfaceWind(new Vector2(midflameMps / waf, 0f));
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
        }

        IEnumerator RunTicks(int count)
        {
            for (int k = 0; k < count; k++)
            {
                _app.Scheduler.RunTick();
                if (k % 150 == 149) yield return null;
            }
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

        static int Column(float x) => Mathf.FloorToInt(x / Cell);

        // The count of breached Fireline cells in a column range and a row range.
        static int Breached(Color32[] treatment, int i0, int i1, int j0, int j1)
        {
            int count = 0;
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                    if (treatment[j * N + i].r > 0 && treatment[j * N + i].g > 127) count++;
            return count;
        }

        static int BurnedEastOf(float[] arrival, float x)
        {
            int count = 0;
            for (int j = 0; j < N; j++)
                for (int i = Column(x) + 1; i < N; i++)
                    if (arrival[j * N + i] < 1.0e29f) count++;
            return count;
        }

        // The head flame length and the flank flame length of the Reference Model, m.
        static (double head, double flank) Flames(int fuel, double midflameMps)
        {
            FireBehavior b = ReferenceModel.Spread(fuel, 0.08, 0.08, 0.08, 1.0, midflameMps, 90.0, 0.0, 0.0);
            double flankRate = b.RateAtAngle(90.0);
            return (b.FlameLengthM, b.FlameLengthM * Math.Pow(flankRate / b.RHeadMps, 0.46));
        }

        // ---- criteria 1 and 2 ----

        // Fuel 1, wind 3 m/s, Firebrands off. A hand line from north to south at 150 m east of the ignition, and a
        // hand line from east to west at 40 m north of the ignition.
        [UnityTest]
        public IEnumerator Criterion01And02_HeadFireBreachesAHandLine_AndAFlankFireDoesNot()
        {
            Load("breach-hand", 1, 3f, false);
            yield return null;
            (double head, double flank) = Flames(1, 3.0);
            Assert.AreEqual(1.65, head, 0.02, "Head flame length of fuel 1 at 3 m/s");
            Assert.AreEqual(0.49, flank, 0.02, "Flank flame length of fuel 1 at 3 m/s");

            _suppression.BuildLineNow(new[] { new Vector2(451f, 0f), new Vector2(451f, 1023f) }, false);
            _suppression.BuildLineNow(new[] { new Vector2(0f, 553f), new Vector2(1023f, 553f) }, false);
            _app.Spread.Ignite(new Vector2(301f, 513f), 4f, 0.0);
            yield return RunTicks(1800);

            Color32[] treatment = ReadTreatment();
            float[] arrival = ReadArrival();
            int lineI = Column(451f), lineJ = Column(553f);
            // The line from north to south, south of the crossing.
            int headBreached = Breached(treatment, lineI, lineI, 0, lineJ - 1);
            // The line from east to west, with the cell of the crossing.
            int flankBreached = Breached(treatment, 0, N - 1, lineJ, lineJ);
            int east = BurnedEastOf(arrival, 453f);
            int north = 0;
            for (int j = lineJ + 1; j < N; j++)
                for (int i = 0; i < N; i++)
                    if (arrival[j * N + i] < 1.0e29f) north++;
            Debug.Log($"[FireCA test] Hand line: head flame {head:F2} m and flank flame {flank:F2} m. {headBreached} breached cells in the line east of the fire, " +
                $"{east} burned cells east of it. {flankBreached} breached cells in the line north of the fire, {north} burned cells north of it.");
            Assert.Greater(headBreached, 0, "The head fire must breach the hand line.");
            Assert.Greater(east, 500, "The fire must burn east of the breached line.");
            Assert.AreEqual(0, flankBreached, "The flank fire breached the hand line.");
            Assert.AreEqual(0, north, "The fire crossed the hand line north of the ignition.");
            // The Score Card counts 2 m of line for each breached hand line cell.
            Assert.AreEqual(headBreached * 2.0, _suppression.ComputeScore().BreachedM, 1e-6);
        }

        // ---- criteria 3 and 4 ----

        // Fuel 1, wind 3 m/s, Firebrands off. A dozer line from north to south at 150 m east of the ignition.
        [UnityTest]
        public IEnumerator Criterion03_DozerLineHolds_InFuel1()
        {
            Load("breach-dozer-holds", 1, 3f, false);
            yield return null;
            _suppression.BuildLineNow(new[] { new Vector2(451f, 0f), new Vector2(451f, 1023f) }, true);
            _app.Spread.Ignite(new Vector2(301f, 513f), 4f, 0.0);
            yield return RunTicks(1800);
            int breached = Breached(ReadTreatment(), 0, N - 1, 0, N - 1);
            float[] arrival = ReadArrival();
            int east = BurnedEastOf(arrival, 457f), reached = 0;
            for (int j = 0; j < N; j++) if (arrival[j * N + Column(451f) - 1] < 1.0e29f) reached++;
            Debug.Log($"[FireCA test] Dozer line in fuel 1 at 3 m/s: the fire reached {reached} cells at the line, {breached} breached cells, {east} burned cells east of the line.");
            Assert.Greater(reached, 50, "The fire must reach the dozer line.");
            Assert.AreEqual(0, breached, "A head flame of 1.65 m breached the dozer line.");
            Assert.AreEqual(0, east);
        }

        // Fuel 3, wind 2 m/s, Firebrands off. The same dozer line.
        [UnityTest]
        public IEnumerator Criterion04_DozerLineFails_InFuel3()
        {
            Load("breach-dozer-fails", 3, 2f, false);
            yield return null;
            (double head, double flank) = Flames(3, 2.0);
            Assert.AreEqual(3.47, head, 0.03, "Head flame length of fuel 3 at 2 m/s");
            Assert.AreEqual(1.30, flank, 0.03, "Flank flame length of fuel 3 at 2 m/s");
            _suppression.BuildLineNow(new[] { new Vector2(451f, 0f), new Vector2(451f, 1023f) }, true);
            _app.Spread.Ignite(new Vector2(301f, 513f), 4f, 0.0);
            yield return RunTicks(900);
            int breached = Breached(ReadTreatment(), 0, N - 1, 0, N - 1);
            int east = BurnedEastOf(ReadArrival(), 457f);
            PlanScore score = _suppression.ComputeScore();
            Debug.Log($"[FireCA test] Dozer line in fuel 3 at 2 m/s: head flame {head:F2} m, {breached} breached cells ({score.BreachedM:F0} m of line), {east} burned cells east of the line.");
            Assert.Greater(breached, 0, "A head flame of 3.47 m must breach the dozer line.");
            Assert.Greater(east, 500);
            Assert.AreEqual(breached * 1.0, score.BreachedM, 1e-6, "The Score Card counts 2 m of line for each two breached dozer line cells.");
        }

        // Fuel 1, wind 3 m/s, Firebrands off. A retardant swath north of the ignition holds a flank fire, and a
        // retardant swath in fuel 3 at 2 m/s fails under the head fire.
        [UnityTest]
        public IEnumerator Breach_OfRetardant_UnderAHeadFlameAboveTheHoldLimit()
        {
            var aircraft = new ScenarioData.ResourcesData
            {
                handCrewType1 = 1, handCrewType2 = 1, dozer = 1, airTanker = 1, helicopter = 1,
                airTankerFirstDropMin = 0.1f, airTankerTurnaroundMin = 1f, helicopterFirstDropMin = 0.1f, helicopterTurnaroundMin = 1f,
            };
            Load("breach-retardant", 3, 2f, false, aircraft);
            yield return null;
            Resource tanker = null;
            foreach (Resource r in _suppression.Resources) if (r.Type == ResourceType.AirTanker) tanker = r;
            // Fuel 3 needs coverage level 3: a swath of 325 m by 20 m from north to south, east of the ignition.
            Assert.IsNotNull(_suppression.AddOrder(tanker, OrderKind.Drop, new[] { new Vector2(451f, 351f), new Vector2(451f, 451f) }, 3));
            yield return RunTicks(5);
            uint covered = _suppression.CountTreatment()[3];
            Assert.Greater(covered, 1000u);
            _app.Spread.Ignite(new Vector2(301f, 513f), 4f, _app.Clock.Seconds);
            yield return RunTicks(600);
            uint left = _suppression.CountTreatment()[3];
            int east = BurnedEastOf(ReadArrival(), 465f);
            Debug.Log($"[FireCA test] Retardant in fuel 3 at 2 m/s: {covered} cells with retardant before the fire, {left} after it, {east} burned cells east of the swath.");
            Assert.Less(left, covered, "A head flame of 3.47 m must breach retardant cells.");
            Assert.Greater(east, 500);
        }

        // ---- criterion 5 ----

        // No Scenario of its own. Firebrands on.
        [UnityTest]
        public IEnumerator Criterion05_Probability_OfIgnitionInHlslAndInCSharp()
        {
            yield return null;
            float[] moisture = { 0.02f, 0.04f, 0.06f, 0.08f, 0.10f, 0.15f };
            float[] airTemp = { 15f, 25f, 35f };
            double[,] expected =
            {
                { 0.93, 0.98, 1.00 }, { 0.70, 0.75, 0.80 }, { 0.53, 0.56, 0.61 },
                { 0.39, 0.43, 0.46 }, { 0.29, 0.32, 0.35 }, { 0.13, 0.14, 0.16 },
            };
            var inputs = new Vector4[18];
            for (int m = 0; m < 6; m++)
                for (int t = 0; t < 3; t++)
                    inputs[m * 3 + t] = new Vector4(airTemp[t], 800f, moisture[m], 0f);     // a sunlit cell
            float[] gpu = _firebrands.ProbabilityOnGpu(inputs);
            double worstCpu = 0.0, worstGpu = 0.0;
            for (int k = 0; k < 18; k++)
            {
                double cpu = FirebrandModel.IgnitionProbability(FirebrandModel.FuelTempC(inputs[k].x, inputs[k].y), inputs[k].z);
                double e = expected[k / 3, k % 3];
                worstCpu = Math.Max(worstCpu, Math.Abs(cpu - e));
                worstGpu = Math.Max(worstGpu, Math.Abs(gpu[k] - e));
                Assert.AreEqual(e, cpu, 0.01, $"C#: moisture {inputs[k].z}, air temperature {inputs[k].x} deg C");
                Assert.AreEqual(e, gpu[k], 0.01, $"HLSL: moisture {inputs[k].z}, air temperature {inputs[k].x} deg C");
            }
            // A cell in shade is 11 deg C colder than a sunlit cell, so its probability is lower.
            Assert.Less(FirebrandModel.IgnitionProbability(FirebrandModel.FuelTempC(25.0, 0.0), 0.08), FirebrandModel.IgnitionProbability(FirebrandModel.FuelTempC(25.0, 800.0), 0.08));
            Debug.Log($"[FireCA test] Probability of ignition: the largest difference from the 18 table values is {worstCpu:F4} in C# and {worstGpu:F4} in HLSL.");
        }

        // ---- criteria 6 and 7 ----

        // Fuel 10, wind 4 m/s, Firebrands on with a rate of 4. A dozer line from north to south at 100 m east of the ignition.
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Criterion06And07_SpotFireOverALine_AndFirebrandsLandDownwind()
        {
            Load("brand-line", 10, 4f, true);
            _app.FirebrandRate = 4f;
            _firebrands.LogLandings = true;
            yield return null;
            (double head, double _) = Flames(10, 4.0);
            Assert.AreEqual(2.11, head, 0.02, "Head flame length of fuel 10 at 4 m/s");
            _suppression.BuildLineNow(new[] { new Vector2(401f, 0f), new Vector2(401f, 1023f) }, true);
            _app.Spread.Ignite(new Vector2(301f, 513f), 4f, 0.0);
            int ticks = 0;
            List<Vector3> spots = new List<Vector3>();
            // The run ends at 2 hours, or 10 minutes after the first Spot Fire east of the line.
            int stopAt = 3600;
            while (ticks < stopAt)
            {
                yield return RunTicks(150);
                ticks += 150;
                spots = _firebrands.ReadSpotFires();
                if (stopAt == 3600 && spots.Any(s => s.x > 405f)) stopAt = Math.Min(3600, ticks + 300);
            }
            int breached = Breached(ReadTreatment(), 0, N - 1, 0, N - 1);
            int spotsEast = spots.Count(s => s.x > 405f);
            float first = spotsEast > 0 ? spots.Where(s => s.x > 405f).Min(s => s.z) : float.NaN;
            int east = BurnedEastOf(ReadArrival(), 407f);
            FirebrandStats stats = _firebrands.ReadStats();
            List<FirebrandLanding> landings = _firebrands.ReadLandings();
            int downwind = landings.Count(l => l.Land.x > l.Launch.x);
            Debug.Log($"[FireCA test] Spot Fire over a dozer line in fuel 10 at 4 m/s: {breached} breached cells, {spotsEast} Spot Fires east of the line, the first at {first:F0} s, " +
                $"{east} burned cells east of the line after {ticks * 2} s. {stats.Launched} launches, {stats.Landed} landings, {stats.Expired} burned out, {stats.Left} left the grid.");
            Debug.Log($"[FireCA test] Downwind: {downwind} of {landings.Count} landings are east of the launch cell ({100.0 * downwind / Math.Max(1, landings.Count):F1} percent).");
            Assert.AreEqual(0, breached, "A head flame of 2.11 m breached the dozer line.");
            Assert.GreaterOrEqual(spotsEast, 1, "No Spot Fire started east of the line within 2 hours.");
            Assert.Greater(east, 0);
            Assert.Greater(landings.Count, 20);
            Assert.GreaterOrEqual(downwind, 0.9 * landings.Count, "At least 90 percent of the Firebrands must land east of their launch cells.");
            Assert.AreEqual(0u, stats.Skipped);
            // The Score Card shows the count of Spot Fires.
            Assert.AreEqual((int)stats.SpotFires, _suppression.ComputeScore().SpotFires);
        }

        // ---- criteria 8 and 14 ----

        static double Percentile(List<float> sorted, double p) => sorted.Count == 0 ? double.NaN : sorted[Mathf.Clamp((int)Math.Round(p * (sorted.Count - 1)), 0, sorted.Count - 1)];

        // Fuel 10 at winds of 2 m/s, 4 m/s, and 8 m/s. Firebrands on with a rate of 4. The test states brandMinFlameM
        // as 0.5 m, so that the fire at 2 m/s launches Firebrands, and brandRate as 0.02 per cell per second, so that
        // each run has some hundred landings. Neither value changes the flight of a Firebrand.
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Criterion08And14_WindSpeed_AndTheReportOfTheFlightDistance()
        {
            var mean = new Dictionary<float, double>();
            foreach (float wind in new[] { 2f, 4f, 8f })
            {
                Load($"brand-wind-{wind:F0}", 10, wind, true);
                _firebrands.Settings.brandMinFlameM = 0.5f;
                _firebrands.Settings.brandRate = 0.02f;
                _app.FirebrandRate = 4f;
                _firebrands.LogLandings = true;
                yield return null;
                _app.Spread.Ignite(new Vector2(201f, 513f), 6f, 0.0);
                yield return RunTicks(900);
                List<FirebrandLanding> landings = _firebrands.ReadLandings();
                FirebrandStats stats = _firebrands.ReadStats();
                Assert.Greater(landings.Count, 100, $"The fire at {wind} m/s launched too few Firebrands.");
                List<float> distances = landings.Select(l => l.DistanceM).OrderBy(d => d).ToList();
                mean[wind] = distances.Average();
                (double head, double _) = Flames(10, wind);
                Debug.Log($"[FireCA test] Flight distance in fuel 10 at a midflame wind of {wind:F0} m/s (head flame {head:F2} m, {landings.Count} landings in 30 minutes): " +
                    $"mean {mean[wind]:F1} m, median {Percentile(distances, 0.5):F1} m, 95th percentile {Percentile(distances, 0.95):F1} m, largest {distances[distances.Count - 1]:F1} m. " +
                    $"{stats.SpotFires} Spot Fires, {stats.Expired} burned out in the air.");
            }
            Assert.Greater(mean[4f], mean[2f], "The mean flight distance at 4 m/s must be larger than at 2 m/s.");
            Assert.Greater(mean[8f], mean[4f]);
        }

        // ---- criterion 9 ----

        // Fuel 10, no wind, Firebrands on. An air tanker drops retardant at coverage level 4, which fuel 10 needs.
        [UnityTest]
        public IEnumerator Criterion09_Retardant_AFirebrandOnFullCoverageSeldomStartsASpotFire()
        {
            var aircraft = new ScenarioData.ResourcesData
            {
                handCrewType1 = 1, handCrewType2 = 1, dozer = 1, airTanker = 1, helicopter = 1,
                airTankerFirstDropMin = 0.1f, airTankerTurnaroundMin = 1f, helicopterFirstDropMin = 0.1f, helicopterTurnaroundMin = 1f,
            };
            Load("brand-retardant", 10, 0f, true, aircraft);
            yield return null;
            Resource tanker = null;
            foreach (Resource r in _suppression.Resources) if (r.Type == ResourceType.AirTanker) tanker = r;
            Assert.IsNotNull(_suppression.AddOrder(tanker, OrderKind.Drop, new[] { new Vector2(301f, 301f), new Vector2(401f, 301f) }, 4));
            yield return RunTicks(5);
            Color32[] treatment = ReadTreatment();
            Assert.AreEqual(255, treatment[Column(301f) * N + Column(400f)].b, "The swath must have a retardant ratio of 1.");

            // 2000 Firebrands 1 m above the swath, and 2000 Firebrands 1 m above fuel with no Treatment.
            var random = new System.Random(5);
            var brands = new List<Vector4>();
            for (int k = 0; k < 2000; k++)
                brands.Add(new Vector4(311f + (float)random.NextDouble() * 220f, 1201f, 295f + (float)random.NextDouble() * 12f, 30f));
            _firebrands.Inject(brands);
            yield return RunTicks(3);
            FirebrandStats onRetardant = _firebrands.ReadStats();
            Assert.AreEqual(2000u, onRetardant.Landed);
            // The landings are on cells with a ratio of 1.
            foreach (Vector4 b in brands) Assert.AreEqual(255, treatment[Column(b.z) * N + Column(b.x)].b);

            brands.Clear();
            for (int k = 0; k < 2000; k++)
                brands.Add(new Vector4(100f + (float)random.NextDouble() * 800f, 1201f, 600f + (float)random.NextDouble() * 300f, 30f));
            _firebrands.Inject(brands);
            yield return RunTicks(3);
            FirebrandStats all = _firebrands.ReadStats();
            Assert.AreEqual(4000u, all.Landed);
            double treated = onRetardant.SpotFires / 2000.0, plain = (all.SpotFires - onRetardant.SpotFires) / 2000.0;
            // The probability of the model for fuel 10: the moisture of extinction is 25 percent.
            float airTemp = (float)WeatherEquations.AirTempC(_app.Weather.ReferenceTempC, _app.Scenario.Data.weather.lapseRateCPerKm, 1200.0, _app.Scenario.Data.weather.referenceElevationM);
            Debug.Log($"[FireCA test] Retardant: {onRetardant.SpotFires} Spot Fires from 2000 landings on a retardant ratio of 1 ({treated:F3}), " +
                $"and {all.SpotFires - onRetardant.SpotFires} from 2000 landings on fuel with no Treatment ({plain:F3}), at an air temperature of {airTemp:F1} deg C.");
            Assert.Less(treated, 0.05, "A Firebrand on a retardant ratio of 1 must start a Spot Fire with a probability under 0.05.");
            Assert.Greater(plain, 0.2, "A Firebrand on fuel 10 with 8 percent moisture must often start a Spot Fire.");
        }

        // ---- criterion 10 ----

        // Fuel 10, wind 4 m/s, Firebrands on with a rate of 4.
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Criterion10_Seed_TheSameSeedGivesTheSameSpotFireCells()
        {
            var runs = new List<(HashSet<long> cells, uint count, long ignited)>();
            foreach (int seed in new[] { 1, 1, 7 })
            {
                Load($"brand-seed-{runs.Count}", 10, 4f, true);
                _app.LessonSeed = seed;
                _app.FirebrandRate = 4f;
                yield return null;
                _app.Spread.Ignite(new Vector2(301f, 513f), 4f, 0.0);
                yield return RunTicks(750);
                var cells = new HashSet<long>();
                foreach (Vector3 s in _firebrands.ReadSpotFires()) cells.Add((long)Column(s.y) * N + Column(s.x));
                long ignited = 0;
                foreach (float a in ReadArrival()) if (a < 1.0e29f) ignited++;
                runs.Add((cells, _firebrands.ReadStats().SpotFires, ignited));
            }
            Debug.Log($"[FireCA test] Seed: the seed 1 gives {runs[0].count} and {runs[1].count} Spot Fires in {runs[0].cells.Count} and {runs[1].cells.Count} cells, " +
                $"with {runs[0].ignited} and {runs[1].ignited} ignited cells. The seed 7 gives {runs[2].count} Spot Fires and {runs[2].ignited} ignited cells.");
            Assert.Greater(runs[0].cells.Count, 3);
            Assert.IsTrue(runs[0].cells.SetEquals(runs[1].cells), "Two runs with the same seed gave different Spot Fire cells.");
            Assert.AreEqual(runs[0].count, runs[1].count);
            Assert.AreEqual(runs[0].ignited, runs[1].ignited);
            Assert.IsFalse(runs[0].cells.SetEquals(runs[2].cells), "Two runs with different seeds gave the same Spot Fire cells.");
        }

        // ---- criterion 11 ----

        // Fuel 10, wind 4 m/s, Firebrands on with a rate of 4. The test sets a buffer of 256 Firebrands, a brandRate of
        // 0.05 per cell per second, and a fall speed of 0.2 m/s, so that each Firebrand stays in the air until it burns out.
        [UnityTest]
        public IEnumerator Criterion11_FullBuffer_NoNaNAndTheCountOfSkippedFirebrands()
        {
            Load("brand-full", 10, 4f, true);
            _firebrands.Settings.brandCapacity = 256;
            _firebrands.Settings.brandRate = 0.05f;
            _firebrands.Settings.fallSpeed = 0.2f;
            _app.FirebrandRate = 4f;
            yield return null;
            _app.Spread.Ignite(new Vector2(301f, 513f), 8f, 0.0);
            _app.SchedulerEnabled = true;
            _app.Scheduler.StopAtSeconds = 600.0;
            _app.Clock.SetTimeScale(240f);
            _app.Clock.Playing = true;
            float start = Time.realtimeSinceStartup;
            while (_app.Clock.Playing && Time.realtimeSinceStartup - start < 120f) yield return null;
            Assert.IsFalse(_app.Clock.Playing, "The run did not reach 600 s.");
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(256, _firebrands.Capacity);
            FirebrandStats stats = _firebrands.ReadStats();
            Assert.Greater(stats.Skipped, 0u, "The run must fill the Firebrand buffer.");
            Assert.LessOrEqual(stats.InFlight, 256u);
            Assert.AreEqual(0, _firebrands.CountNonFinite(), "The Firebrand buffer holds a value that is not finite.");
            Assert.AreEqual(0, _app.Spread.CountNonFinite(_app.Registry.Get(SimTextures.ArrivalTime)));
            // The Stats HUD shows the count of skipped Firebrands.
            VisualElement root = UnityEngine.Object.FindFirstObjectByType<ControlPanel>().GetComponent<UIDocument>().rootVisualElement;
            bool shown = false;
            foreach (Label label in root.Query<Label>().ToList()) if (label.text.Contains("skipped")) shown = true;
            Assert.IsTrue(shown, "The Stats HUD must show the count of skipped Firebrands.");
            Debug.Log($"[FireCA test] Full buffer of 256 Firebrands: {stats.Launched} launches, {stats.Skipped} skipped, {stats.InFlight} in flight, no value that is not finite.");
            _firebrands.Settings.brandCapacity = 131072;
            _firebrands.Settings.brandRate = 0.0005f;
            _firebrands.Settings.fallSpeed = 6f;
        }

        // ---- the controls, the Snapshot, and the replay ----

        // Fuel 10, wind 4 m/s, Firebrands on at startup with a rate of 4.
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator ControlsSnapshotAndReplay_OfARunWithFirebrands()
        {
            Assert.IsTrue(_app.FirebrandsEnabled, "The Firebrands switch must be on at startup.");
            Load("brand-snapshot", 10, 4f, true);
            _app.SchedulerEnabled = true;
            yield return null;
            yield return null;
            VisualElement root = UnityEngine.Object.FindFirstObjectByType<ControlPanel>().GetComponent<UIDocument>().rootVisualElement;
            Assert.IsNotNull(root.Q("firebrands-switch"), "The Control Panel has no Firebrands switch.");
            Assert.IsNotNull(root.Q("firebrand-rate"), "The Control Panel has no \"Firebrand rate\" slider.");
            bool inFlight = false, spotRow = false;
            foreach (Label label in root.Query<Label>().ToList())
            {
                if (label.text == "Firebrands in flight") inFlight = true;
                if (label.text == "Spot Fires") spotRow = true;
            }
            Assert.IsTrue(inFlight && spotRow, "The Conditions tab must show the Firebrands in flight and the Spot Fires.");

            _app.FirebrandRate = 4f;
            _app.IgniteAt(301f, 513f);
            yield return RunClockTo(600.0);
            Snapshot snapshot = _snapshots.Take();
            Assert.IsNotNull(snapshot, _snapshots.Message);
            uint spotsAtSnapshot = _firebrands.ReadStats().SpotFires;
            yield return RunClockTo(1200.0);
            HashSet<long> first = SpotCells();
            float[] firstArrival = ReadArrival();
            Assert.Greater(first.Count, 3);

            Assert.IsTrue(_snapshots.Restore(snapshot));
            Assert.AreEqual(spotsAtSnapshot, _firebrands.ReadStats().SpotFires, "A restore must return the count of Spot Fires.");
            yield return RunClockTo(1200.0);
            HashSet<long> second = SpotCells();
            float[] secondArrival = ReadArrival();
            long different = 0;
            for (int k = 0; k < firstArrival.Length; k++) if ((firstArrival[k] < 1.0e29f) != (secondArrival[k] < 1.0e29f)) different++;
            Debug.Log($"[FireCA test] Snapshot with Firebrands: {first.Count} and {second.Count} Spot Fire cells at 1200 s, {different} cells with a different state.");
            Assert.IsTrue(first.SetEquals(second), "The run from the Snapshot gave different Spot Fire cells.");
            Assert.AreEqual(0, different);

            // The Action Log holds the "Firebrand rate" change, and a replay gives the same Spot Fire cells.
            Assert.IsTrue(_app.Actions.Actions.Any(a => a.kind == LessonAction.FirebrandRate));
            ActionLogFile file = _app.BuildActionLogFile();
            Assert.IsTrue(_app.ReplayActionLog(file));
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.08f, 0.08f, 0.08f, 1.0f);
            _app.Weather.FillSurfaceWind(new Vector2(4f / (float)FuelTable.Get(10).WindAdjustmentFactor, 0f));
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
            yield return RunClockTo(1200.0);
            HashSet<long> replay = SpotCells();
            Debug.Log($"[FireCA test] Replay with Firebrands: {replay.Count} Spot Fire cells at 1200 s.");
            Assert.IsTrue(first.SetEquals(replay), "The replay gave different Spot Fire cells.");
        }

        HashSet<long> SpotCells()
        {
            var cells = new HashSet<long>();
            foreach (Vector3 s in _firebrands.ReadSpotFires()) cells.Add((long)Column(s.y) * N + Column(s.x));
            return cells;
        }

        IEnumerator RunClockTo(double seconds)
        {
            _app.Scheduler.StopAtSeconds = seconds;
            _app.Clock.SetTimeScale(1000f);
            _app.Clock.Playing = true;
            float start = Time.realtimeSinceStartup;
            while (_app.Clock.Playing && Time.realtimeSinceStartup - start < 240f) yield return null;
            Assert.IsFalse(_app.Clock.Playing, $"The run did not reach {seconds} s.");
        }
    }
}
