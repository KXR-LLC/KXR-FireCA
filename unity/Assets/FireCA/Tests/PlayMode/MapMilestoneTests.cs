using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of milestone M10: the Map View, the measurement tools, and the prediction tool
    /// (docs/08-milestones-m10-m14.md and docs/decisions.md, decision D36). Each test states its Scenario.
    /// Lesson Mode and the Firebrands are not built in M10, so every test runs with the normal frame loop and
    /// with no Firebrands.
    /// </summary>
    public sealed class MapMilestoneTests
    {
        const int N = 512;
        static float Cell => GridSpec.FireCellSizeM;

        FireCAApp _app;
        MapView _map;
        AnnotationTools _tools;
        ControlPanel _panel;
        VisualElement _root;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            _map = UnityEngine.Object.FindFirstObjectByType<MapView>();
            _tools = UnityEngine.Object.FindFirstObjectByType<AnnotationTools>();
            _panel = UnityEngine.Object.FindFirstObjectByType<ControlPanel>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_map, "The scene has no Map View.");
            Assert.IsNotNull(_tools, "The scene has no Annotation tools.");
            Assert.IsNotNull(_panel);
            _root = _panel.GetComponent<UIDocument>().rootVisualElement;
            // The tests use a uniform Surface Wind and drive the Spread Solver directly.
            _app.SchedulerEnabled = false;
            _app.WindSolverEnabled = false;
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

        // Loads a test Scenario with the Weather Model off, no wind, and the moisture values 8, 8, 8, and 100 percent.
        void Load(ScenarioFiles files)
        {
            Assert.IsTrue(_app.LoadScenarioFiles(files));
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.08f, 0.08f, 0.08f, 1.0f);
            _app.Weather.FillSurfaceWind(Vector2.zero);
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
        }

        static ScenarioFiles Flat(string id, byte fuel = 1) => MakeScenario(id, (i, j) => 1200f, (i, j) => fuel);

        static Color32[] Readback(RenderTexture texture)
        {
            var request = AsyncGPUReadback.Request(texture, 0, TextureFormat.RGBA32);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError, "The readback of the Map View failed.");
            return request.GetData<Color32>().ToArray();
        }

        static RenderTexture MakeTarget(int width, int height)
        {
            var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Point };
            texture.Create();
            return texture;
        }

        static void AssertWithin(double expected, double actual, double relative, string what)
        {
            double tolerance = Math.Abs(expected) * relative;
            if (Math.Abs(actual - expected) > tolerance)
                Assert.Fail($"{what}: expected {expected:G6}, measured {actual:G6}, tolerance {tolerance:G3}.");
        }

        // A press and a release of the left mouse button at the center of a UI element.
        static void Click(VisualElement element)
        {
            Assert.IsNotNull(element);
            var e = new Event { type = EventType.MouseDown, mousePosition = element.worldBound.center, button = 0, clickCount = 1 };
            using (PointerDownEvent down = PointerDownEvent.GetPooled(e)) element.panel.visualTree.SendEvent(down);
            e.type = EventType.MouseUp;
            using (PointerUpEvent up = PointerUpEvent.GetPooled(e)) element.panel.visualTree.SendEvent(up);
        }

        static bool Shown(VisualElement element)
        {
            if (element == null || element.panel == null) return false;
            for (VisualElement e = element; e != null; e = e.parent)
                if (e.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }

        static List<Vector2> Corners(float x0, float z0, float x1, float z1) =>
            new List<Vector2> { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1) };

        // ---- criterion 1: position ----

        // Scenario: synthetic-canyon-01, Wind Solver off.
        [UnityTest]
        public IEnumerator Criterion01_Position_TheMapAndTheReadoutAgreeWithTheWorldAtThreeZooms()
        {
            Assert.IsTrue(_app.LoadScenario("synthetic-canyon-01"));
            _app.Spread.SynchronousReadback = true;
            yield return null;
            ScenarioData.IgnitionData ignition = _app.Scenario.Data.ignitions[0];
            int ci = Mathf.FloorToInt(ignition.xM / Cell), cj = Mathf.FloorToInt(ignition.zM / Cell);
            var world = new Vector2((ci + 0.5f) * Cell, (cj + 0.5f) * Cell);
            int n = _app.Scenario.Grid.FireCells;
            Assert.IsTrue(FuelCodes.IsBurnable(_app.Scenario.Fuel[cj * n + ci]), "The ignition cell of the Scenario must be burnable.");

            _map.SetMapIsMain(true);
            _map.WindArrowsVisible = false;
            yield return null;
            RenderTexture target = MakeTarget(Screen.width, Screen.height);
            foreach (float zoom in new[] { 0f, 0.5f, 1f })
            {
                _map.SetZoom01(zoom);
                // The ignition cell is off the center of the view.
                _map.SetView(world + new Vector2(60f, -40f) * _map.MetersPerPixel, _map.MetersPerPixel);
                Vector2 expected = _map.WorldToScreen(world);
                Assert.IsTrue(expected.x > 4f && expected.y > 4f && expected.x < Screen.width - 4f && expected.y < Screen.height - 4f);

                _app.Spread.ClearFire();
                _map.RenderMap(target, _map.Center, _map.MetersPerPixel);
                Color32[] before = Readback(target);
                _app.Spread.Ignite(world, 9f, 0.0);
                _map.RenderMap(target, _map.Center, _map.MetersPerPixel);
                Color32[] after = Readback(target);

                // The center of the pixels that the fire changed is the screen position of the ignition cell.
                double sx = 0.0, sy = 0.0;
                int changed = 0;
                for (int y = 0; y < target.height; y++)
                {
                    for (int x = 0; x < target.width; x++)
                    {
                        Color32 a = before[y * target.width + x], b = after[y * target.width + x];
                        if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 24) continue;
                        sx += x + 0.5;
                        sy += y + 0.5;
                        changed++;
                    }
                }
                Assert.Greater(changed, 0, $"Zoom {zoom}: the Map View does not show the fire.");
                var center = new Vector2((float)(sx / changed), (float)(sy / changed));
                Assert.Less(Vector2.Distance(center, expected), 1.5f,
                    $"Zoom {zoom}: the fire is at pixel {center}, and the ignition cell is at pixel {expected}.");

                // The coordinate readout at that screen position is the world position of the cell.
                MapReadout readout = _map.ReadoutAt(_map.ScreenToWorld(expected));
                Assert.IsTrue(readout.Inside);
                Assert.Less(Mathf.Abs(readout.XM - world.x), 2f, $"Zoom {zoom}: X of the readout.");
                Assert.Less(Mathf.Abs(readout.ZM - world.y), 2f, $"Zoom {zoom}: Z of the readout.");
                Assert.AreEqual(_app.SampleElevation(world.x, world.y), readout.ElevationM, 0.01f);
                Assert.AreEqual(_app.Scenario.Fuel[cj * n + ci], readout.FuelCode);
                StringAssert.Contains(FuelCodes.NameOf(readout.FuelCode), MapView.ReadoutLine(readout));
                Debug.Log($"[FireCA test] Map position, zoom {zoom}: {_map.MetersPerPixel:F2} m per pixel, {changed} pixels changed, " +
                    $"offset {Vector2.Distance(center, expected):F2} pixels.");
            }
            target.Release();
        }

        // ---- criterion 2: perimeter line ----

        // Scenario: a flat plane of 512 cells with fuel 1.
        [UnityTest]
        public IEnumerator Criterion02_PerimeterLine_IsThreePixelsWideAtBothEndsOfTheZoomRange()
        {
            Load(Flat("map-perimeter"));
            yield return null;
            var center = new Vector2(N * Cell * 0.5f, N * Cell * 0.5f);
            _app.Spread.Ignite(center, 200f, 0.0);
            _map.WindArrowsVisible = false;
            _map.ContoursVisible = false;
            // 8 m per pixel is near the smallest zoom of a Scenario of 4096 cells. 2 m per pixel is the largest zoom.
            foreach (float metersPerPixel in new[] { 8f, 2f })
            {
                int size = Mathf.RoundToInt(N * Cell * 2f / metersPerPixel);
                RenderTexture target = MakeTarget(size, size);
                _map.RenderMap(target, center, metersPerPixel);
                Color32[] pixels = Readback(target);
                // The white runs along the row and along the column through the center of the fire.
                var runs = new List<int>();
                for (int axis = 0; axis < 2; axis++)
                {
                    int run = 0;
                    for (int k = 0; k < size; k++)
                    {
                        Color32 c = axis == 0 ? pixels[(size / 2) * size + k] : pixels[k * size + size / 2];
                        bool white = c.r > 240 && c.g > 240 && c.b > 240;
                        if (white) run++;
                        else if (run > 0) { runs.Add(run); run = 0; }
                    }
                    if (run > 0) runs.Add(run);
                }
                Assert.AreEqual(4, runs.Count, $"{metersPerPixel} m per pixel: the row and the column must each cross the line two times.");
                foreach (int run in runs)
                    Assert.IsTrue(run >= 2 && run <= 4, $"{metersPerPixel} m per pixel: the line is {run} pixels wide. Expected 3, within 1.");
                Debug.Log($"[FireCA test] Perimeter line at {metersPerPixel} m per pixel: widths {string.Join(", ", runs)} pixels.");
                target.Release();
            }
        }

        // ---- criterion 3: exchange ----

        // Scenario: south-canyon, the startup Scenario, with the Wind Solver on.
        [UnityTest]
        public IEnumerator Criterion03_Exchange_SwapButtonTabKeyAndInsetClick()
        {
            yield return null;
            Camera camera = _map.ViewCamera;
            Assert.IsFalse(_map.MapIsMain, "At startup, the 3D view must be the Main View.");
            Assert.IsTrue(_map.InsetVisible);
            VisualElement inset = _root.Q("map-inset");
            Assert.IsTrue(Shown(inset));
            // The Inset is a square at the bottom right, with a side of 28 percent of the screen height.
            Rect rect = _map.InsetScreenRect;
            Assert.AreEqual(Screen.height * 0.28f, rect.width, 1f);
            Assert.AreEqual(rect.width, rect.height, 0.01f);
            Assert.Greater(rect.xMin, Screen.width * 0.5f);
            Assert.Less(rect.yMax, Screen.height * 0.5f);
            Assert.AreEqual(Screen.width, camera.pixelWidth, 1);
            Assert.IsFalse(Shown(_root.Q("measure-tools")), "The measurement group must be hidden while the 3D view is the Main View.");

            // The swap button.
            Click(_root.Q("swap-view"));
            yield return null;
            yield return null;
            Assert.IsTrue(_map.MapIsMain, "The swap button must exchange the views.");
            Assert.IsTrue(Shown(_root.Q("measure-tools")));
            // The 3D view in the Inset renders at the resolution of the Inset.
            Assert.AreEqual(rect.width, camera.pixelWidth, 1.5f);
            Assert.AreEqual(rect.height, camera.pixelHeight, 1.5f);
            Assert.IsNotNull(_map.MainTexture);
            Assert.AreEqual(Screen.width, _map.MainTexture.width);

            // A click on the Inset.
            Click(inset);
            yield return null;
            yield return null;
            Assert.IsFalse(_map.MapIsMain, "A click on the Inset must exchange the views.");
            Assert.AreEqual(Screen.width, camera.pixelWidth, 1);

            // The Tab key.
            InputSettings settings = InputSystem.settings;
            var focusBefore = settings.backgroundBehavior;
#if UNITY_EDITOR
            var editorBefore = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Keyboard keyboard = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
            settings.backgroundBehavior = focusBefore;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = editorBefore;
#endif
            Assert.IsTrue(_map.MapIsMain, "The Tab key must exchange the views.");

            // The Inset toggle hides the Inset.
            _map.SetInsetVisible(false);
            yield return null;
            Assert.IsFalse(Shown(inset));
            _map.SetInsetVisible(true);
            _map.SetMapIsMain(false);
            yield return null;
            // In the Inset, the Map View shows the whole Scenario.
            Assert.IsTrue(Shown(_root.Q("inset-canvas")));
        }

        // ---- criterion 4: distance ----

        // Scenario: a plane of 512 cells that rises to the north with a slope of 30 percent.
        [UnityTest]
        public IEnumerator Criterion04_Distance_OnASlopeOfThirtyPercent()
        {
            Load(MakeScenario("map-slope", (i, j) => 1000f + 0.3f * (j + 0.5f) * Cell, (i, j) => 1));
            yield return null;
            Annotation a = _tools.AddMeasurement(AnnotationKind.Distance, new[] { new Vector2(512f, 12f), new Vector2(512f, 1012f) });
            Assert.IsNotNull(a);
            AssertWithin(1000.0, a.HorizontalM, 0.005, "Horizontal distance");
            AssertWithin(1044.03, a.SurfaceM, 0.005, "Surface distance");
            AssertWithin(300.0, a.ElevationChangeM, 0.005, "Elevation change");
            AssertWithin(30.0, a.MeanSlopePct, 0.005, "Mean slope");
            Debug.Log($"[FireCA test] Distance: {a.HorizontalM:F2} m horizontal, {a.SurfaceM:F2} m on the surface, {a.ElevationChangeM:F2} m up, {a.MeanSlopePct:F2} percent.");

            // A Path of three points reports the sum of its parts.
            Annotation path = _tools.AddMeasurement(AnnotationKind.Path, new[] { new Vector2(200f, 100f), new Vector2(200f, 400f), new Vector2(600f, 400f) });
            AssertWithin(700.0, path.HorizontalM, 0.005, "Horizontal length of the Path");
            AssertWithin(300.0 * Math.Sqrt(1.09) + 400.0, path.SurfaceM, 0.005, "Surface length of the Path");
            // The 3D view draws each visible Measurement as a line.
            Assert.AreEqual(2, _tools.VisibleLineCount);
            _tools.SetVisible(path, false);
            Assert.AreEqual(1, _tools.VisibleLineCount);
        }

        // ---- criteria 5 and 6: rectangle and polygon ----

        // Scenario: a flat plane of 512 cells with fuel 1.
        [UnityTest]
        public IEnumerator Criteria05And06_RectangleAndPolygon()
        {
            Load(Flat("map-shapes"));
            yield return null;
            Annotation rectangle = _tools.AddMeasurement(AnnotationKind.Rectangle, new[] { new Vector2(300f, 300f), new Vector2(700f, 550f) });
            AssertWithin(10.0, rectangle.AreaHa, 0.005, "Area of the rectangle");
            AssertWithin(1300.0, rectangle.PerimeterM, 0.005, "Perimeter of the rectangle");

            var circle = new List<Vector2>();
            for (int k = 0; k < 512; k++)
            {
                double angle = k * 2.0 * Math.PI / 512.0;
                circle.Add(new Vector2(512f + 200f * (float)Math.Cos(angle), 512f + 200f * (float)Math.Sin(angle)));
            }
            Annotation polygon = _tools.AddMeasurement(AnnotationKind.Polygon, circle);
            Assert.AreEqual(512, polygon.Points.Count);
            AssertWithin(12.57, polygon.AreaHa, 0.01, "Area of the polygon");
            AssertWithin(2.0 * Math.PI * 200.0, polygon.PerimeterM, 0.01, "Perimeter of the polygon");

            // The Freehand tool simplifies a drawn line to at most 512 points with a tolerance of 2 m.
            var drawn = new List<Vector2>();
            for (int k = 0; k < 4000; k++)
            {
                double angle = k * 2.0 * Math.PI / 4000.0;
                drawn.Add(new Vector2(512f + 300f * (float)Math.Cos(angle), 512f + 300f * (float)Math.Sin(angle)));
            }
            Annotation freehand = _tools.AddMeasurement(AnnotationKind.Freehand, drawn);
            Assert.LessOrEqual(freehand.Points.Count, 512);
            Assert.Greater(freehand.Points.Count, 16);
            AssertWithin(Math.PI * 300.0 * 300.0 / 10000.0, freehand.AreaHa, 0.02, "Area of the freehand shape");
            Debug.Log($"[FireCA test] Shapes: rectangle {rectangle.AreaHa:F3} ha, polygon {polygon.AreaHa:F3} ha, freehand {freehand.Points.Count} points and {freehand.AreaHa:F3} ha.");

            // Undo takes back the last edit. A corner moves, and Delete removes the selected Measurement.
            Assert.AreEqual(3, _tools.Items.Count);
            Assert.IsTrue(_tools.Undo());
            Assert.AreEqual(2, _tools.Items.Count);
            Annotation kept = _tools.Items[0];
            Assert.IsTrue(_tools.MoveCorner(kept, 1, new Vector2(700f, 800f)));
            AssertWithin(20.0, kept.AreaHa, 0.005, "Area of the rectangle after the move of a corner");
            Assert.IsTrue(_tools.Undo());
            AssertWithin(10.0, _tools.Items[0].AreaHa, 0.005, "Area of the rectangle after the undo");
            _tools.DeleteAllMeasurements();
            Assert.AreEqual(0, _tools.Items.Count);
        }

        // ---- criterion 7: fire size ----

        // Scenario: the circle test fire of docs/02-fire-spread.md. A flat plane of 512 cells with fuel 1 and no wind.
        [UnityTest]
        public IEnumerator Criterion07_FireSize_GivesTheAreaOfTheCircleTestFire()
        {
            Load(Flat("map-circle"));
            const float time = 3600f;
            _app.Spread.IgniteCell(N / 2, N / 2, 0.0);
            _app.Spread.RunUntil(time);
            _app.Clock.Advance(time, 0f);
            yield return null;
            double radius = ReferenceModel.Spread(1, 0.08, 0.08, 0.08, 1.0, 0.0, 0.0, 0.0, 0.0).R0Mps * time;
            double expectedHa = Math.PI * radius * radius / 10000.0;
            Annotation a = _tools.AddFireSize();
            Assert.IsNotNull(a);
            // The tool reports the area of the ignited cells. A count of the Arrival Time values gives the same area.
            var request = AsyncGPUReadback.Request(_app.Registry.Get(SimTextures.ArrivalTime), 0, TextureFormat.RFloat);
            request.WaitForCompletion();
            int ignited = 0;
            foreach (float arrival in request.GetData<float>()) if (arrival <= time) ignited++;
            double countedHa = ignited * (double)(Cell * Cell) / 10000.0;
            AssertWithin(countedHa, a.AreaHa, 0.001, "Area of the Fire size tool against the count of ignited cells");
            // The Spread Solver spreads in 16 directions, so the test fire has 16 sides (docs/02-fire-spread.md).
            // A shape with 16 corners on the circle has 97.45 percent of the area of the circle (decision D36).
            double sixteenSides = expectedHa * 8.0 * Math.Sin(Math.PI / 8.0) / Math.PI;
            AssertWithin(sixteenSides, a.AreaHa, 0.02, "Area of the Fire size tool against the shape with 16 sides");
            AssertWithin(expectedHa, a.AreaHa, 0.04, "Area of the Fire size tool against the circle");
            // The perimeter is a count of cell edges: longer than the smooth outline, by up to 27 percent.
            double smooth = 2.0 * Math.PI * radius;
            Assert.Greater(a.PerimeterM, smooth);
            Assert.Less(a.PerimeterM, smooth * 1.30);
            StringAssert.Contains("cell edge perimeter", a.Label(_app.Clock));
            Debug.Log($"[FireCA test] Fire size: {a.AreaHa:F3} ha, counted {countedHa:F3} ha, circle {expectedHa:F3} ha ({(a.AreaHa / expectedHa - 1.0) * 100.0:F2} percent). Cell edge perimeter {a.PerimeterM:F0} m, " +
                $"{a.PerimeterM / smooth:F3} times the circle.");
        }

        // ---- criteria 8 and 9: score ----

        // Two islands of fuel 1, each 100 x 100 cells, on barren ground. Island A covers X and Z from 200 m to 400 m.
        // Island B covers X from 600 m to 800 m.
        static byte Islands(int i, int j)
        {
            bool row = j >= 100 && j < 200;
            return row && ((i >= 100 && i < 200) || (i >= 300 && i < 400)) ? (byte)1 : FuelCodes.Barren;
        }

        static readonly Vector2 IslandA = new Vector2(300f, 300f), IslandB = new Vector2(700f, 300f);

        // Scenario: two islands of fuel 1 on a flat plane of 512 cells.
        [UnityTest]
        public IEnumerator Criterion08_Score_Is100_0_And50()
        {
            Load(MakeScenario("map-score", (i, j) => 1200f, Islands));
            yield return null;
            // The actual growth is island A: every cell of the island ignites at 10 s.
            _app.Spread.Ignite(IslandA, 150f, 10.0);

            Annotation exact = _tools.AddPrediction(1, Corners(180f, 180f, 420f, 420f), 60.0, 0.0);
            PredictionScore full = _tools.ScorePrediction(exact);
            Assert.AreEqual(100.0, full.Score, 1e-6, "A Prediction that equals the actual growth.");
            Assert.AreEqual(4.0, full.ActualHa, 1e-6);
            Assert.AreEqual(4.0, full.PredictedHa, 1e-6);

            Annotation miss = _tools.AddPrediction(2, Corners(580f, 180f, 820f, 420f), 60.0, 0.0);
            PredictionScore none = _tools.ScorePrediction(miss);
            Assert.AreEqual(0.0, none.Score, 1e-6, "A Prediction that shares no cell with the actual growth.");
            Assert.AreEqual(4.0, none.OverHa, 1e-6);
            Assert.AreEqual(4.0, none.UnderHa, 1e-6);

            Annotation half = _tools.AddPrediction(3, Corners(180f, 180f, 300f, 420f), 60.0, 0.0);
            PredictionScore part = _tools.ScorePrediction(half);
            Assert.AreEqual(50.0, part.Score, 1.0, "A Prediction that covers one half of the actual growth.");
            Assert.AreEqual(0.0, part.OverHa, 1e-6);

            // With no predicted growth and no actual growth, the score is 100.
            _app.Spread.ClearFire();
            Annotation empty = _tools.AddPrediction(4, Corners(440f, 440f, 560f, 560f), 60.0, 0.0);
            Assert.AreEqual(100.0, _tools.ScorePrediction(empty).Score, 1e-6);
            Debug.Log($"[FireCA test] Score: exact {full.Score:F1}, miss {none.Score:F1}, half {part.Score:F2}.");

            // The Score Card ranks the teams by score, and "Copy" writes the table as tab-separated text.
            _tools.OpenScoreCard(60.0);
            yield return null;
            Assert.IsTrue(_tools.ScoreCardOpen);
            List<Annotation> rows = _tools.ScoreCardRows();
            Assert.AreEqual(4, rows.Count);
            for (int k = 1; k < rows.Count; k++) Assert.GreaterOrEqual(rows[k - 1].Score.Score, rows[k].Score.Score);
            Click(_root.Q("score-copy"));
            Assert.IsNotNull(_tools.LastCopiedText);
            string[] lines = _tools.LastCopiedText.TrimEnd('\n').Split('\n');
            Assert.AreEqual(5, lines.Length);
            Assert.AreEqual(6, lines[1].Split('\t').Length);
            _tools.CloseScoreCard();
            Assert.IsFalse(_tools.ScoreCardOpen);
            Assert.IsTrue(_tools.HasScoreCard, "The Score Card must stay available after the user closes it.");
        }

        // Scenario: two islands of fuel 1 on a flat plane of 512 cells.
        [UnityTest]
        public IEnumerator Criterion09_Score_GivesNoCreditForOldFire()
        {
            Load(MakeScenario("map-old-fire", (i, j) => 1200f, Islands));
            yield return null;
            // Island A is burned at the creation time of 5 s. Island B burns after it.
            _app.Spread.Ignite(IslandA, 150f, 0.0);
            _app.Spread.Ignite(IslandB, 150f, 30.0);
            Annotation growthOnly = _tools.AddPrediction(1, Corners(580f, 180f, 820f, 420f), 60.0, 5.0);
            Annotation withOldFire = _tools.AddPrediction(2, Corners(180f, 180f, 820f, 420f), 60.0, 5.0);
            PredictionScore a = _tools.ScorePrediction(growthOnly), b = _tools.ScorePrediction(withOldFire);
            Assert.AreEqual(a.Score, b.Score, 1e-9, "Two Predictions that differ only inside the burned area must get the same score.");
            Assert.AreEqual(100.0, a.Score, 1e-6);
            Assert.AreEqual(a.PredictedHa, b.PredictedHa, 1e-9);
            Assert.AreEqual(4.0, b.ActualHa, 1e-6);
            // A new drawing of a team for the same target time replaces the old one.
            int count = _tools.Items.Count;
            _tools.AddPrediction(2, Corners(580f, 180f, 700f, 420f), 60.0, 5.0);
            Assert.AreEqual(count, _tools.Items.Count);
        }

        // ---- criterion 10: pause ----

        // Scenario: a flat plane of 512 cells with fuel 1. The Step Scheduler runs.
        [UnityTest]
        public IEnumerator Criterion10_Pause_TheSimClockPausesAtTheTargetTime_AndTheScoreCardOpens()
        {
            Load(Flat("map-pause"));
            _app.SchedulerEnabled = true;
            _app.Spread.IgniteCell(N / 2, N / 2, 0.0);
            Assert.IsTrue(_tools.PauseAtTarget, "The default of \"Pause at target time\" must be on.");
            const double horizon = 600.0;
            Annotation a = _tools.AddPrediction(1, Corners(462f, 462f, 562f, 562f), horizon);
            Assert.AreEqual(_app.Clock.Seconds + horizon, a.TargetS, 1e-6);
            StringAssert.StartsWith("Team 1, ", a.Label(_app.Clock));
            _app.Clock.SetTimeScale(120f);
            _app.Clock.Playing = true;
            float start = Time.realtimeSinceStartup;
            while (_app.Clock.Playing && Time.realtimeSinceStartup - start < 60f) yield return null;
            Assert.IsFalse(_app.Clock.Playing, "The Sim Clock did not pause.");
            float fireStep = Mathf.Max(_app.Spread.LastDt, 0.01f);
            Assert.LessOrEqual(Math.Abs(_app.Clock.Seconds - a.TargetS), fireStep,
                $"The Sim Clock paused at {_app.Clock.Seconds:F2} s. The target time is {a.TargetS:F2} s, and one Fire step is {fireStep:F2} s.");
            yield return null;
            yield return null;
            Assert.IsTrue(a.Scored);
            Assert.IsTrue(_tools.ScoreCardOpen, "The Score Card must open at the target time.");
            Assert.IsTrue(Shown(_root.Q("score-card")));
            Debug.Log($"[FireCA test] Pause: clock {_app.Clock.Seconds:F3} s, target {a.TargetS:F3} s, Fire step {fireStep:F3} s, score {a.Score.Score:F1}.");
            // The user cannot edit a Prediction more than 60 seconds after its creation.
            Assert.IsTrue(_tools.IsLocked(a));
            Assert.IsFalse(_tools.MoveCorner(a, 0, new Vector2(400f, 400f)));
        }

        // ---- criterion 11: units ----

        // Scenario: a flat plane of 512 cells with fuel 1.
        [UnityTest]
        public IEnumerator Criterion11_Units_UsFireUnits()
        {
            Load(Flat("map-units"));
            yield return null;
            Annotation line = _tools.AddMeasurement(AnnotationKind.Distance, new[] { new Vector2(12f, 500f), new Vector2(1012f, 500f) });
            Annotation area = _tools.AddMeasurement(AnnotationKind.Rectangle, new[] { new Vector2(300f, 300f), new Vector2(700f, 550f) });
            StringAssert.Contains("1000 m", line.Label(_app.Clock));
            StringAssert.Contains("10.0 ha", area.Label(_app.Clock));

            Units.Set(UnitSystem.USFire);
            Assert.AreEqual("49.7 chains", Units.Distance(1000.0));
            Assert.AreEqual("24.7 acres", Units.Area(10.0));
            StringAssert.Contains("49.7 chains", line.Label(_app.Clock));
            StringAssert.Contains("24.7 acres", area.Label(_app.Clock));
            Assert.AreEqual("29.8 chains/h", Units.RateOfSpread(10.0 / 60.0));
            Assert.AreEqual("77.0 deg F", Units.Temperature(25.0));
            // The simulation stays in SI.
            AssertWithin(1000.0, line.HorizontalM, 1e-6, "Stored distance");
            Units.Set(UnitSystem.SI);
            Assert.AreEqual("10.0 m/min", Units.RateOfSpread(10.0 / 60.0));
        }

        // ---- criterion 12: cost ----

        // Scenario: synthetic-canyon-01, Wind Solver off, with a fire of 500 m radius.
        [UnityTest]
        public IEnumerator Criterion12_Cost_TheMapShaderTakesUnderHalfAMillisecond()
        {
            Assert.IsTrue(_app.LoadScenario("synthetic-canyon-01"));
            _app.Spread.SynchronousReadback = true;
            yield return null;
            ScenarioData.IgnitionData ignition = _app.Scenario.Data.ignitions[0];
            _app.Spread.Ignite(new Vector2(ignition.xM, ignition.zM), 500f, 0.0);
            _map.SetMapIsMain(true);
            yield return null;
            RenderTexture target = MakeTarget(2560, 1440);
            float extent = _app.Scenario.Grid.ExtentM;
            var center = new Vector2(extent * 0.5f, extent * 0.5f);
            double worst = 0.0;
            foreach (float metersPerPixel in new[] { extent / 1440f, 2f })
            {
                for (int k = 0; k < 8; k++) _map.RenderMap(target, center, metersPerPixel);
                Flush(target);
                const int count = 200;
                var watch = Stopwatch.StartNew();
                for (int k = 0; k < count; k++) _map.RenderMap(target, center, metersPerPixel);
                Flush(target);
                double ms = watch.Elapsed.TotalMilliseconds / count;
                worst = Math.Max(worst, ms);
                Debug.Log($"[FireCA test] Map Shader at 2560 x 1440, {metersPerPixel:F2} m per pixel: {ms:F3} ms.");
            }
            target.Release();
            Assert.Less(worst, 0.5, "The Map Shader must take under 0.5 ms at 2560 x 1440.");
        }

        // Waits until the GPU has drawn every queued pass.
        static void Flush(RenderTexture texture)
        {
            var request = AsyncGPUReadback.Request(texture, 0, 0, 1, 0, 1, 0, 1, TextureFormat.RGBA32);
            request.WaitForCompletion();
        }

        // ---- drawing with the mouse ----

        // Scenario: synthetic-canyon-01, Wind Solver off.
        [UnityTest]
        public IEnumerator Mouse_TwoClicksOfTheDistanceToolMakeAMeasurement()
        {
            Assert.IsTrue(_app.LoadScenario("synthetic-canyon-01"));
            yield return null;
            _map.SetMapIsMain(true);
            _tools.SetTool(AnnotationTool.Distance);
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
            // Two points near the center of the screen, away from every panel.
            var first = new Vector2(Screen.width * 0.40f, Screen.height * 0.45f);
            var second = new Vector2(Screen.width * 0.55f, Screen.height * 0.55f);
            foreach (Vector2 at in new[] { first, second })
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
                // The second click is not a double click.
                yield return new WaitForSecondsRealtime(0.5f);
            }
            settings.backgroundBehavior = focusBefore;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = editorBefore;
#endif
            Assert.AreEqual(1, _tools.Items.Count, "Two clicks of the Distance tool must make one Measurement.");
            Annotation a = _tools.Items[0];
            Assert.AreEqual(AnnotationKind.Distance, a.Kind);
            double expected = Vector2.Distance(first, second) * _map.MetersPerPixel;
            AssertWithin(expected, a.HorizontalM, 0.01, "Horizontal distance of the drawn line");
            Debug.Log($"[FireCA test] Mouse: a Distance of {a.HorizontalM:F1} m, expected {expected:F1} m.");
            // Ctrl+Z is the undo of the last Annotation edit.
            Assert.IsTrue(_tools.Undo());
            Assert.AreEqual(0, _tools.Items.Count);
        }

        // ---- the Tool Bar, the Control Panel groups, and the presentation rules ----

        // Scenario: south-canyon, the startup Scenario.
        [UnityTest]
        public IEnumerator Ui_HasTheMapGroupTheAnnotationsGroupAndTheTools()
        {
            yield return null;
            VisualElement bar = _root.Q("tool-bar");
            foreach (string name in new[] { "swap-view", "inset-toggle", "measure-tools", "tool-distance", "tool-path", "tool-rectangle",
                "tool-polygon", "tool-freehand", "tool-fire-size", "predict-tool" })
                Assert.IsNotNull(bar.Q(name), $"The Tool Bar has no element '{name}'.");

            _panel.SetPanelOpen(true);
            yield return null;
            VisualElement panel = _root.Q("control-panel");
            foreach (string name in new[] { "annotation-list", "delete-measurements", "score-card-open" })
                Assert.IsNotNull(panel.Q(name), $"The Tools tab has no control '{name}'.");
            foreach (string name in new[] { "map-overlay-list", "map-overlay-opacity", "map-contours", "map-ghost", "map-wind-arrows",
                "map-furniture-switch", "unit-system", "presentation-scale" })
                Assert.IsNotNull(panel.Q(name), $"The Display tab has no control '{name}'.");
            _panel.SetPanelOpen(false);

            // A tool works only while the Map View is the Main View, and shows one line of help text.
            _tools.SetTool(AnnotationTool.Distance);
            Assert.AreEqual(AnnotationTool.None, _tools.ActiveTool);
            _map.SetMapIsMain(true);
            _tools.SetTool(AnnotationTool.Distance);
            yield return null;
            yield return null;
            Assert.AreEqual(AnnotationTool.Distance, _tools.ActiveTool);
            Assert.IsTrue(Shown(_root.Q("tool-help")));
            StringAssert.StartsWith("Distance:", _tools.HelpText);
            _tools.SetTool(AnnotationTool.Prediction);
            yield return null;
            Assert.IsTrue(Shown(_root.Q("predict-options")));
            CollectionAssert.AreEqual(new[] { "10 min", "30 min", "1 h", "2 h", "6 h", "10 h", "Custom" }, AnnotationTools.HorizonNames);
            // The stop of the tools is the action of the Escape key.
            _tools.StopTools();
            yield return null;
            yield return null;
            Assert.AreEqual(AnnotationTool.None, _tools.ActiveTool);
            Assert.IsFalse(Shown(_root.Q("tool-help")));

            // The Map View has the furniture, and a Map Overlay that is independent of the Overlay of the 3D view.
            Assert.IsTrue(Shown(_root.Q("map-furniture")));
            _map.MapOverlay = Overlays.Find("Slope");
            Assert.IsNull(_app.Overlays.Selected);
            _map.MapOverlay = null;

            // The Presentation scale scales every UI element.
            Assert.AreEqual(1f, _map.PresentationScale);
            float before = _root.Q("stats-hud").worldBound.width * _map.PixelsPerPanelUnit;
            _map.PresentationScale = 2f;
            yield return null;
            yield return null;
            float after = _root.Q("stats-hud").worldBound.width * _map.PixelsPerPanelUnit;
            Assert.AreEqual(2f, after / before, 0.05f, "A Presentation scale of 2 must double the size of the Stats HUD on the screen.");
            _map.PresentationScale = 1f;
            yield return null;
        }
    }
}
