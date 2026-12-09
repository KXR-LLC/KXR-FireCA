using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of decision D48 (docs/decisions.md): the color of the fire perimeter, the Arrival time
    /// Overlay, and the Enclosed Mask. Each test uses a flat plane of 512 cells with no wind and drives the
    /// Spread Solver directly.
    /// </summary>
    public sealed class FireDisplayTests
    {
        const int N = 512;
        static float Cell => GridSpec.FireCellSizeM;
        const byte Rock = 99;

        FireCAApp _app;
        MapView _map;
        ControlPanel _panel;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            _map = UnityEngine.Object.FindFirstObjectByType<MapView>();
            _panel = UnityEngine.Object.FindFirstObjectByType<ControlPanel>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_map);
            Assert.IsNotNull(_panel);
            _app.SchedulerEnabled = false;
            _app.WindSolverEnabled = false;
        }

        // ---- helpers ----

        void Load(string id, Func<int, int, byte> fuel)
        {
            var data = ScenarioData.CreateDefault(id, N);
            data.ignitions = Array.Empty<ScenarioData.IgnitionData>();
            data.moisture = new ScenarioData.MoistureData { m1Pct = 8f, m10Pct = 8f, m100Pct = 8f, livePct = 100f };
            var e = new float[N * N];
            var f = new byte[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++) { e[j * N + i] = 1200f; f[j * N + i] = fuel(i, j); }
            var files = new ScenarioFiles
            {
                Id = id, Folder = null, Data = data, Elevation = e, Fuel = f,
                MinElevation = 1200f, MaxElevation = 1200f, Grid = new GridSpec(N, 1200f),
            };
            Assert.IsTrue(_app.LoadScenarioFiles(files));
            _app.Weather.Enabled = false;
            _app.Weather.SetMoisture(0.08f, 0.08f, 0.08f, 1.0f);
            _app.Weather.FillSurfaceWind(Vector2.zero);
            _app.Spread.SynchronousReadback = true;
            _app.Spread.RunBehavior(true);
            _map.WindArrowsVisible = false;
            _map.ContoursVisible = false;
        }

        // Sets the Sim Clock, and gives the display the fire state of that time.
        void ShowAt(double seconds)
        {
            _app.Clock.SetSeconds(seconds);
            _app.Overlays.BindFire(_app.Registry, (float)seconds, _app.Spread.SourceHoldS, _app.Spread.FirstIgnitionTime);
            _app.Enclosed.UpdateNow(_app.Registry, seconds);
        }

        static Vector2 Center => new Vector2(N * Cell * 0.5f, N * Cell * 0.5f);

        // Draws the whole Scenario at 2 m per pixel: one pixel is one cell, and the row 0 is the south edge.
        Color32[] RenderMap()
        {
            var target = new RenderTexture(N, N, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Point };
            target.Create();
            _map.RenderMap(target, Center, Cell);
            var request = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError);
            Color32[] pixels = request.GetData<Color32>().ToArray();
            target.Release();
            return pixels;
        }

        float[] ReadMask()
        {
            var request = AsyncGPUReadback.Request(_app.Enclosed.Mask, 0, TextureFormat.R8);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError);
            byte[] bytes = request.GetData<byte>().ToArray();
            var values = new float[bytes.Length];
            for (int k = 0; k < bytes.Length; k++) values[k] = bytes[k] / 255f;
            return values;
        }

        static int Max(Color32 c) => Mathf.Max(c.r, Mathf.Max(c.g, c.b));

        // ---- the color of the fire perimeter ----

        [Test]
        public void Perimeter_TheColorScaleRunsFromBlackOverRedAndYellowToWhite()
        {
            Assert.AreEqual(Color.black, MapView.PerimeterColor(0f));
            Assert.AreEqual(Color.black, MapView.PerimeterColor(MapView.EdgeRateMinMps));
            Assert.AreEqual(Color.white, MapView.PerimeterColor(MapView.EdgeRateMaxMps));
            Assert.AreEqual(Color.white, MapView.PerimeterColor(10f));
            Color red = MapView.PerimeterColor(MapView.EdgeRateAt(1f / 3f));
            Assert.Greater(red.r, 0.7f);
            Assert.Less(red.g, 0.1f);
            Color yellow = MapView.PerimeterColor(MapView.EdgeRateAt(2f / 3f));
            Assert.Greater(yellow.r, 0.9f);
            Assert.Greater(yellow.g, 0.7f);
            Assert.Less(yellow.b, 0.1f);
            // The ends of the scale are 1 chain/h and 160 chains/h.
            Assert.AreEqual(1.0, MapView.EdgeRateMinMps * 3600.0 / 20.1168, 1e-3);
            Assert.AreEqual(160.0, MapView.EdgeRateMaxMps * 3600.0 / 20.1168, 0.1);
            // The brightness rises with the rate of spread.
            float last = -1f;
            for (int k = 0; k <= 30; k++)
            {
                Color c = MapView.PerimeterColor(MapView.EdgeRateAt(k / 30f));
                float sum = c.r + c.g + c.b;
                Assert.GreaterOrEqual(sum, last);
                last = sum;
            }
        }

        // Scenario: fuel 1 (short grass) with no wind and no slope. The fire spreads as a circle with one rate.
        [UnityTest]
        public IEnumerator Perimeter_TheLineHasTheColorOfTheRateOfSpread_AndIsBlackAfterTheEdgeStops()
        {
            Load("display-perimeter", (i, j) => 1);
            yield return null;
            _app.Spread.Ignite(Center, 20f, 0.0);
            _app.Spread.RunUntil(900.0);
            ShowAt(900.0);
            Color32[] pixels = RenderMap();
            // The line east of the center, on the row through the center: the first pixel that is not burned ground,
            // from the east edge.
            int row = N / 2;
            int edge = -1;
            for (int i = N - 1; i > N / 2; i--)
            {
                float arrival = 0f;
                if (IgnitedAt(i, row, 900.0, out arrival)) { edge = i; break; }
            }
            Assert.Greater(edge, N / 2 + 12, "The fire must spread from the ignition circle.");
            float radiusM = (edge + 0.5f - N / 2) * Cell;
            float rate = (radiusM - 20f) / 900f;
            Color expected = MapView.PerimeterColor(rate).gamma;
            Color32 line = pixels[row * N + edge];
            Debug.Log($"[FireCA test] Perimeter: radius {radiusM:F0} m at 900 s, rate {rate * 60f:F2} m/min, line color {line}, expected {(Color32)expected}.");
            Assert.AreEqual(expected.r * 255f, line.r, 40f, "Red of the line");
            Assert.AreEqual(expected.g * 255f, line.g, 40f, "Green of the line");
            Assert.AreEqual(expected.b * 255f, line.b, 40f, "Blue of the line");

            // The fire does not step, and the Sim Clock goes past the source hold time: the edge stopped.
            ShowAt(900.0 + _app.Spread.SourceHoldS + 60.0);
            pixels = RenderMap();
            line = pixels[row * N + edge];
            Assert.Less(Max(line), 30, "The line of an edge that stopped must be black.");
        }

        bool IgnitedAt(int i, int j, double clock, out float arrival)
        {
            _arrival ??= ReadArrival();
            arrival = _arrival[j * N + i];
            return arrival < 1e29f && arrival <= clock;
        }

        float[] _arrival;

        float[] ReadArrival()
        {
            var request = AsyncGPUReadback.Request(_app.Registry.Get(SimTextures.ArrivalTime), 0, TextureFormat.RFloat);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError);
            return request.GetData<float>().ToArray();
        }

        // ---- the Arrival time Overlay ----

        [UnityTest]
        public IEnumerator ArrivalTime_TheColorMapStartsAtTheFirstIgnition_AndALineMarksEachSixHours()
        {
            Load("display-arrival", (i, j) => 1);
            yield return null;
            Assert.IsTrue(double.IsPositiveInfinity(_app.Spread.FirstIgnitionTime));
            // The fire starts at 1 h. A second ignition at 8 h burns a ring around the first circle.
            _app.Spread.Ignite(Center, 100f, 3600.0);
            _app.Spread.Ignite(Center, 300f, 8.0 * 3600.0);
            Assert.AreEqual(3600.0, _app.Spread.FirstIgnitionTime, 1e-6);
            _map.MapOverlay = Overlays.Find("Arrival time");
            _map.MapOverlayOpacity = 1f;
            ShowAt(9.0 * 3600.0);
            Color32[] pixels = RenderMap();
            int row = N / 2;
            // 20 m east of the center: the first circle, at the start of the color map (dark purple).
            Color32 inner = pixels[row * N + N / 2 + 10];
            // 200 m east of the center: the ring, at 7 h of 8 h (yellow green).
            Color32 outer = pixels[row * N + N / 2 + 100];
            Debug.Log($"[FireCA test] Arrival time: inner {inner}, outer {outer}.");
            Assert.Greater(inner.b, inner.g + 40, "The first circle must have the color of the start of the color map.");
            Assert.Greater(outer.g, outer.b + 60, "The ring must have a color near the end of the color map.");
            Assert.Greater(outer.g, 150);
            // The line of 6 hours is between the circle and the ring, at 100 m from the center.
            bool line = false;
            for (int i = N / 2 + 44; i <= N / 2 + 56; i++) line |= Max(pixels[row * N + i]) < 70;
            Assert.IsTrue(line, "A dark line must mark the place of the fire at 6 hours.");
            // No line inside the first circle or inside the ring.
            for (int i = N / 2 + 5; i <= N / 2 + 40; i++) Assert.Greater(Max(pixels[row * N + i]), 70, $"Pixel {i} of the first circle");
            for (int i = N / 2 + 62; i <= N / 2 + 140; i++) Assert.Greater(Max(pixels[row * N + i]), 70, $"Pixel {i} of the ring");

            // The legend gives the time from the first ignition.
            Assert.AreEqual("now, 8.0 h", _panel.ArrivalEndText());
            _app.ClearFire();
            Assert.IsTrue(double.IsPositiveInfinity(_app.Spread.FirstIgnitionTime));
            Assert.AreEqual("now", _panel.ArrivalEndText());
        }

        // ---- the arrows of the Surface Wind (decision D49) ----

        Color32[] _noArrows;

        // The count of the pixels that the arrows of a wind change on the Map View.
        int CountWindPixels(Vector2 wind)
        {
            _map.WindArrowsVisible = false;
            _noArrows ??= RenderMap();
            _app.Weather.FillSurfaceWind(wind);
            _map.WindArrowsVisible = true;
            Color32[] pixels = RenderMap();
            _map.WindArrowsVisible = false;
            int count = 0;
            for (int k = 0; k < pixels.Length; k++)
                if (pixels[k].r != _noArrows[k].r || pixels[k].g != _noArrows[k].g || pixels[k].b != _noArrows[k].b) count++;
            return count;
        }

        [UnityTest]
        public IEnumerator WindArrows_TheLengthRisesWithTheSpeed_UpToTheFullSpeed()
        {
            Load("display-arrows", (i, j) => 1);
            yield return null;
            int calm = CountWindPixels(new Vector2(0.5f, 0f));
            int half = CountWindPixels(new Vector2(Overlays.ArrowFullSpeedMps * 0.5f, 0f));
            int full = CountWindPixels(new Vector2(Overlays.ArrowFullSpeedMps, 0f));
            int over = CountWindPixels(new Vector2(Overlays.ArrowFullSpeedMps * 2f, 0f));
            Debug.Log($"[FireCA test] Wind arrow pixels: {calm} at 0.5 m/s, {half} at 6 m/s, {full} at 12 m/s, {over} at 24 m/s.");
            Assert.Greater(calm, 0, "A light wind has an arrow.");
            Assert.Greater(half, calm * 1.3f, "The arrow of 6 m/s must be longer than the arrow of a light wind.");
            Assert.Greater(full, half * 1.3f, "The arrow of 12 m/s must be longer than the arrow of 6 m/s.");
            Assert.AreEqual(full, over, full * 0.02f, "An arrow does not grow past the full speed.");
            Assert.AreEqual(0, CountWindPixels(Vector2.zero), "No wind has no arrow.");
            // The legend names the speed of the full arrow in the Unit System.
            Units.Set(UnitSystem.USFire);
            StringAssert.Contains("23 kt or more", ControlPanel.WindArrowTexts()[0]);
            Units.Set(UnitSystem.SI);
            StringAssert.Contains("12 m/s or more", ControlPanel.WindArrowTexts()[0]);
        }

        // ---- the Enclosed Mask ----

        // Scenario: fuel 1 with two groups of cells with no fuel: a block of 8 x 8 cells at 40 m east of the center,
        // and a block of 8 x 8 cells at 150 m west of the center.
        [UnityTest]
        public IEnumerator Enclosed_ACellGroupWithNoFuelInsideTheBurnDrawsAsBurned()
        {
            int nearI = N / 2 + 20, farI = N / 2 - 75, j0 = N / 2 - 4;
            Load("display-enclosed", (i, j) =>
                (byte)(j >= j0 && j < j0 + 8 && ((i >= nearI && i < nearI + 8) || (i >= farI && i < farI + 8)) ? Rock : 1));
            yield return null;
            Assert.AreEqual(2, _app.Enclosed.GroupCount);
            ShowAt(0.0);
            float[] mask = ReadMask();
            Assert.AreEqual(0f, mask[(j0 + 3) * N + nearI + 3], "With no fire, no group is enclosed.");

            // A fire of 100 m radius surrounds the near block. The far block is outside the fire.
            _app.Spread.Ignite(Center, 100f, 0.0);
            ShowAt(10.0);
            mask = ReadMask();
            long enclosed = 0;
            foreach (float v in mask) if (v > 0.5f) enclosed++;
            Assert.AreEqual(64, enclosed, "Only the 64 cells of the near block are enclosed.");
            Assert.AreEqual(1f, mask[(j0 + 3) * N + nearI + 3]);
            Assert.AreEqual(0f, mask[(j0 + 3) * N + farI + 3]);
            // A burnable cell is never in the mask.
            Assert.AreEqual(0f, mask[(N / 2) * N + N / 2]);

            // The Map View: no perimeter line around the near block, and the block is as dark as the burned ground.
            Color32[] pixels = RenderMap();
            Color32 burned = pixels[(j0 - 10) * N + nearI + 3];
            Color32 block = pixels[(j0 + 3) * N + nearI + 3];
            for (int i = nearI - 4; i < nearI + 12; i++)
                Assert.Less(Max(pixels[(j0 + 3) * N + i]), 200, $"No bright line at pixel {i} of the row through the block.");
            Assert.Less(Max(block), Max(burned) + 40, "The enclosed block must be dark, as the burned ground.");

            // Before the ignition time, the block is not enclosed: the mask follows the Sim Clock.
            _app.ClearFire();
            _app.Spread.Ignite(Center, 100f, 500.0);
            ShowAt(100.0);
            Assert.AreEqual(0f, ReadMask()[(j0 + 3) * N + nearI + 3]);
            ShowAt(600.0);
            Assert.AreEqual(1f, ReadMask()[(j0 + 3) * N + nearI + 3]);
            // The burned area of the Stats HUD does not count the enclosed cells.
            long burnable = 0;
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    float dx = (i + 0.5f) * Cell - Center.x, dz = (j + 0.5f) * Cell - Center.y;
                    bool rock = j >= j0 && j < j0 + 8 && i >= nearI && i < nearI + 8;
                    if (!rock && dx * dx + dz * dz <= 100f * 100f) burnable++;
                }
            Assert.AreEqual(burnable, _app.Spread.IgnitedCells, 40, "The count of the ignited cells has no enclosed cell.");
        }
    }
}
