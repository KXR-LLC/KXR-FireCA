using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of decision D47 (docs/decisions.md): the default Unit System, the tooltips, the names of the
    /// controls, the map symbols of the legend, the pointer readout, and the clock of the Tool Bar. Each test runs
    /// on south-canyon, the startup Scenario, with Lesson Mode off.
    /// </summary>
    public sealed class UsabilityTests
    {
        FireCAApp _app;
        ControlPanel _panel;
        MapView _map;
        VisualElement _root;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            _panel = Object.FindFirstObjectByType<ControlPanel>();
            _map = Object.FindFirstObjectByType<MapView>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_panel);
            Assert.IsNotNull(_map);
            _root = _panel.GetComponent<UIDocument>().rootVisualElement;
        }

        [TearDown]
        public void RestoreUnits() => Units.Set(UnitSystem.SI);

        List<string> LegendTexts()
        {
            var texts = new List<string>();
            foreach (Label label in _root.Q("overlay-legend").Query<Label>().Build()) texts.Add(label.text);
            return texts;
        }

        // ---- the Unit System ----

        [Test]
        public void Units_TheDefaultIsTheUsFireUnits_AndTheWindSpeedIsInKnots()
        {
            Assert.AreEqual(UnitSystem.USFire, Units.Default);
            Units.Set(UnitSystem.USFire);
            // 10 m/s is 19.438 knots. 0 deg C is 32 deg F.
            Assert.AreEqual("19.4 kt", Units.WindSpeed(10.0));
            Assert.AreEqual("kt", Units.WindSpeedUnit);
            Assert.AreEqual("32.0 deg F", Units.Temperature(0.0));
            Assert.AreEqual("2.5 acres", Units.Area(1.0));
            Units.Set(UnitSystem.SI);
            Assert.AreEqual("10.0 m/s", Units.WindSpeed(10.0));
        }

        [UnityTest]
        public IEnumerator Units_TheSlidersAndTheLegendFollowTheUnitSystem()
        {
            _panel.SetPanelOpen(true);
            _app.Overlays.Select(Overlays.Find("Surface wind"));
            yield return null;
            yield return null;
            CollectionAssert.Contains(LegendTexts(), "Unit: m/s. Range: 0 to 20.");
            Units.Set(UnitSystem.USFire);
            yield return null;
            yield return null;
            CollectionAssert.Contains(LegendTexts(), "Unit: kt. Range: 0 to 39.");
            var windSpeed = _root.Q<VisualElement>("wind-speed");
            bool knots = false;
            foreach (Label label in windSpeed.Query<Label>().Build()) knots |= label.text.EndsWith(" kt");
            Assert.IsTrue(knots, "The background wind speed slider must show knots.");
        }

        // ---- tooltips ----

        [UnityTest]
        public IEnumerator Tooltips_EachControlOfTheToolBarHasOne()
        {
            _map.SetMapIsMain(true);
            yield return null;
            foreach (string name in new[] { "gear", "help-tool", "ignite-tool", "orbit-tool", "probe-tool", "swap-view", "inset-toggle",
                "tool-distance", "tool-path", "tool-rectangle", "tool-polygon", "tool-freehand", "tool-fire-size", "predict-tool",
                "order-place", "order-move", "order-fireline", "order-burnout", "order-drop" })
            {
                VisualElement control = _root.Q<VisualElement>(name);
                Assert.IsNotNull(control, $"The Tool Bar has no control '{name}'.");
                Assert.IsFalse(string.IsNullOrEmpty(UiTip.TextOf(control)), $"The control '{name}' has no tooltip.");
            }
        }

        [Test]
        public void Tooltips_EachNameOfTheControlPanelListIsAControl()
        {
            VisualElement panel = _root.Q<VisualElement>("control-panel");
            foreach (var tip in ControlPanelTips.ByName)
            {
                VisualElement control = panel.Q<VisualElement>(tip.Key);
                Assert.IsNotNull(control, $"The Control Panel has no control '{tip.Key}'.");
                Assert.AreEqual(tip.Value, UiTip.TextOf(control));
                // The writing rules of the project.
                StringAssert.DoesNotContain("—", tip.Value);
                StringAssert.DoesNotContain(";", tip.Value);
            }
            // Each switch of the Map group has a tooltip: two of them had names that a user did not know.
            foreach (string name in new[] { "map-contours", "map-ghost", "map-wind-arrows", "map-furniture-switch" })
                Assert.IsTrue(ControlPanelTips.ByName.ContainsKey(name), name);
        }

        [UnityTest]
        public IEnumerator Tooltips_TheCardShowsAfterThePointerRestsOnAControl_AndGoesWhenItLeaves()
        {
            VisualElement gear = _root.Q<VisualElement>("gear");
            using (PointerEnterEvent enter = PointerEnterEvent.GetPooled())
            {
                enter.target = gear;
                gear.SendEvent(enter);
            }
            yield return null;
            Assert.AreEqual("", UiTip.Shown, "The tooltip must wait for the pointer to rest.");
            yield return new WaitForSecondsRealtime(UiTip.DelayMs / 1000f + 0.4f);
            Assert.AreEqual(UiTip.TextOf(gear), UiTip.Shown);
            Label card = _root.panel.visualTree.Q<Label>(UiTip.CardName);
            Assert.IsNotNull(card);
            Assert.AreEqual(DisplayStyle.Flex, card.resolvedStyle.display);
            // The card does not take the pointer from the terrain.
            Assert.AreEqual(PickingMode.Ignore, card.pickingMode);
            using (PointerLeaveEvent leave = PointerLeaveEvent.GetPooled())
            {
                leave.target = gear;
                gear.SendEvent(leave);
            }
            yield return null;
            Assert.AreEqual("", UiTip.Shown);
            Assert.AreEqual(DisplayStyle.None, card.resolvedStyle.display);
        }

        // ---- the legend, the readout, and the clock ----

        [UnityTest]
        public IEnumerator Legend_TheMapViewShowsItsSymbols_AndTheSymbolsOfLessonModeOnlyInLessonMode()
        {
            _map.SetMapIsMain(true);
            yield return null;
            yield return null;
            List<string> texts = LegendTexts();
            CollectionAssert.Contains(texts, "MAP SYMBOLS");
            for (int k = 0; k < 3; k++) CollectionAssert.Contains(texts, ControlPanel.MapSymbolNames[k]);
            Assert.IsFalse(_app.LessonMode);
            Assert.IsFalse(_app.FirebrandsEnabled, "The tests start with the Firebrands off.");
            for (int k = 3; k < ControlPanel.MapSymbolNames.Length; k++) CollectionAssert.DoesNotContain(texts, ControlPanel.MapSymbolNames[k]);

            // The Spot Fire symbol follows the Firebrands switch, with Lesson Mode off too (decision D55).
            _app.FirebrandsEnabled = true;
            yield return null;
            yield return null;
            texts = LegendTexts();
            CollectionAssert.Contains(texts, ControlPanel.MapSymbolNames[3]);
            for (int k = 4; k < ControlPanel.MapSymbolNames.Length; k++) CollectionAssert.DoesNotContain(texts, ControlPanel.MapSymbolNames[k]);

            _app.LessonMode = true;
            yield return null;
            yield return null;
            _app.FirebrandsEnabled = true;
            yield return null;
            yield return null;
            texts = LegendTexts();
            foreach (string name in ControlPanel.MapSymbolNames) CollectionAssert.Contains(texts, name);
            _app.LessonMode = false;
            _app.FirebrandsEnabled = false;
            yield return null;
        }

        [Test]
        public void Readout_EachValueHasAName()
        {
            MapReadout readout = _map.ReadoutAt(new Vector2(2000f, 2000f));
            string line = MapView.ReadoutLine(readout);
            // south-canyon has a georeference, so the readout gives the latitude and the longitude (decision D50).
            StringAssert.IsMatch(@"^39\.\d{5} N   107\.\d{5} W   elevation ", line);
            StringAssert.Contains("   slope ", line);
            StringAssert.Contains("   fuel ", line);
        }

        [UnityTest]
        public IEnumerator Clock_TheToolBarShowsTheDate_ApartFromTheTime()
        {
            // south-canyon has dayOfYear 187: 6 July.
            Assert.AreEqual("Jul 6", _panel.DateText(1));
            Assert.AreEqual("Jul 7", _panel.DateText(2));
            float start = Time.realtimeSinceStartup;
            while (_app.Scheduler.SpinningUp && Time.realtimeSinceStartup - start < 60f) yield return null;
            yield return null;
            bool found = false;
            foreach (Label label in _root.Q("tool-bar").Query<Label>().Build()) found |= label.text == "JUL 6";
            Assert.IsTrue(found, "The Tool Bar must show the date 'JUL 6'.");
        }

        [UnityTest]
        public IEnumerator FuelColorSmoothing_IsOffWhileTheGroundImageCoversTheFuelColors()
        {
            _panel.SetPanelOpen(true);
            yield return null;
            yield return null;
            VisualElement slider = _root.Q<VisualElement>("fuel-color-smoothing");
            Assert.IsNotNull(_app.Overlays.GroundImage, "south-canyon has a Ground Image.");
            Assert.IsFalse(_panel.FuelSmoothingHasEffect);
            Assert.IsFalse(slider.enabledSelf);
            _app.Overlays.SetGroundImageOpacity(0.5f);
            yield return null;
            Assert.IsTrue(slider.enabledSelf);
            _app.Overlays.SetGroundImageOpacity(1f);
            yield return null;
            Assert.IsFalse(slider.enabledSelf);
        }
    }
}
