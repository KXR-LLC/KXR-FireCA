using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of decision D51 (docs/decisions.md): the slide tab of the panels at the edges of the screen,
    /// and the drag of a placed Probe. Each test runs on south-canyon, the startup Scenario.
    /// </summary>
    public sealed class PanelAndProbeTests
    {
        FireCAApp _app;
        ControlPanel _panel;
        MapView _map;
        Probes _probes;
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
            _probes = Object.FindFirstObjectByType<Probes>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_panel);
            Assert.IsNotNull(_map);
            Assert.IsNotNull(_probes);
            _root = _panel.GetComponent<UIDocument>().rootVisualElement;
        }

        // ---- the slide tab ----

        [Test]
        public void Slide_EachPanelAtAnEdgeOfTheScreenHasATabWithATooltip()
        {
            foreach (string name in new[] { "control-panel", "probe-panel", "stats-hud", "resource-panel" })
            {
                VisualElement panel = _root.panel.visualTree.Q<VisualElement>(name);
                Assert.IsNotNull(panel, $"The screen has no panel '{name}'.");
                VisualElement tab = panel.Q<VisualElement>(UiSlide.TabName(panel));
                Assert.IsNotNull(tab, $"The panel '{name}' has no slide tab.");
                Assert.IsFalse(string.IsNullOrEmpty(UiTip.TextOf(tab)), $"The slide tab of '{name}' has no tooltip.");
                Assert.IsFalse(UiSlide.IsAway(panel));
            }
        }

        [UnityTest]
        public IEnumerator Slide_TheStatsHudLeavesTheScreen_ItsTabStays_AndTheHudComesBack()
        {
            yield return null;
            VisualElement hud = _root.panel.visualTree.Q<VisualElement>("stats-hud");
            VisualElement tab = hud.Q<VisualElement>(UiSlide.TabName(hud));
            float width = hud.parent.layout.width;
            Rect home = hud.worldBound;
            Assert.Less(home.xMax, width + 0.5f, "At startup the Stats HUD is on the screen.");

            UiSlide.Set(hud, true);
            Assert.IsTrue(UiSlide.IsAway(hud));
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.GreaterOrEqual(hud.worldBound.xMin, width - 1.5f, "The Stats HUD must be off the screen.");
            Assert.LessOrEqual(tab.worldBound.xMax, width + 0.5f, "The slide tab must stay on the screen.");
            Assert.Greater(tab.worldBound.width, 8f);
            // The place of the Stats HUD is free for the pointer.
            Assert.IsFalse(_panel.IsPointerOverUi(new Vector2(home.center.x, Screen.height - home.center.y)), "The place of the Stats HUD must not take the pointer.");

            UiSlide.Set(hud, false);
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.AreEqual(home.xMin, hud.worldBound.xMin, 0.5f, "The Stats HUD must come back to its place.");
        }

        [UnityTest]
        public IEnumerator Slide_TheControlPanelGoesToTheLeft_AndTheGearButtonBringsItBack()
        {
            _panel.SetPanelOpen(true);
            yield return null;
            yield return null;
            VisualElement panel = _root.Q<VisualElement>("control-panel");
            UiSlide.Set(panel, true);
            Assert.Less(UiSlide.AwayOffset(panel), 0f, "A panel at the left edge goes to the left.");
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.LessOrEqual(panel.worldBound.xMax, 1.5f, "The Control Panel must be off the screen.");
            Assert.IsTrue(_panel.PanelOpen, "A panel that is off the screen stays open.");
            VisualElement tab = panel.Q<VisualElement>(UiSlide.TabName(panel));
            Assert.GreaterOrEqual(tab.worldBound.xMin, -0.5f, "The slide tab must stay on the screen.");
            _panel.SetPanelOpen(true);
            Assert.IsFalse(UiSlide.IsAway(panel), "The gear button must bring the Control Panel back.");
        }

        // ---- the drag of a Probe ----

        [UnityTest]
        public IEnumerator Probe_ADragOfThePinMovesTheProbe_AndAClickDoesNot()
        {
            _map.SetMapIsMain(true);
            yield return null;
            yield return null;
            float extent = _app.Scenario.Grid.ExtentM;
            Probe a = _probes.Place(new Vector2(extent * 0.5f, extent * 0.5f));
            Probe b = _probes.Place(new Vector2(extent * 0.5f + 600f, extent * 0.5f + 600f));
            _probes.SetPanelOpen(false);
            yield return null;
            yield return null;
            Assert.IsTrue(_probes.MainScreenPosition(a, out Vector2 at), "The pin of Probe A must be on the Map View.");
            Vector2 start = a.World;

            // A click on the pin selects the Probe and does not move it.
            _probes.HandlePointer(at, true, true, false);
            Assert.AreSame(a, _probes.Selected);
            _probes.HandlePointer(at + new Vector2(2f, 0f), false, true, false);
            Assert.IsFalse(_probes.Dragging, "A move under the threshold is not a drag.");
            _probes.HandlePointer(at + new Vector2(2f, 0f), false, false, true);
            Assert.AreEqual(start, a.World);

            // A drag to a place 150 pixels to the left and 90 pixels down moves the Probe there.
            Vector2 target = at + new Vector2(-150f, -90f);
            Assert.IsTrue(_app.PickTerrain(target, out Vector3 expected), "The target of the drag must be on the terrain.");
            _probes.HandlePointer(at, true, true, false);
            _probes.HandlePointer(Vector2.Lerp(at, target, 0.5f), false, true, false);
            Assert.IsTrue(_probes.Dragging);
            Assert.AreSame(a, _probes.Dragged);
            _probes.HandlePointer(target, false, true, false);
            _probes.HandlePointer(target, false, false, true);
            Assert.IsFalse(_probes.Dragging);
            Assert.AreEqual(expected.x, a.World.x, GridSpec.FireCellSizeM);
            Assert.AreEqual(expected.z, a.World.y, GridSpec.FireCellSizeM);
            Assert.AreEqual(0, a.Index, "The Probe keeps its letter.");
            Assert.AreEqual(0, a.Samples.Count, "A move clears the samples of the Probe.");
            Assert.AreEqual(2, _probes.Count, "A drag places no new Probe.");
            Assert.AreSame(b, _probes.PlaceAt(1, b.World), "Probe B stays at its slot.");

            // A release over a panel leaves the Probe at its place.
            yield return null;
            yield return null;
            Assert.IsTrue(_probes.MainScreenPosition(a, out at));
            Vector2 moved = a.World;
            VisualElement hud = _root.panel.visualTree.Q<VisualElement>("stats-hud");
            var overHud = new Vector2(hud.worldBound.center.x, Screen.height - hud.worldBound.center.y);
            Assert.IsTrue(_panel.IsPointerOverUi(overHud));
            _probes.HandlePointer(at, true, true, false);
            _probes.HandlePointer(overHud, false, true, false);
            _probes.HandlePointer(overHud, false, false, true);
            Assert.AreEqual(moved, a.World, "A release over a panel must not move the Probe.");
        }
    }
}
