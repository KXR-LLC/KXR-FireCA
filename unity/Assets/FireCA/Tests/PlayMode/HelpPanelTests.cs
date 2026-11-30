using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of decision D41 (docs/decisions.md): the Help Panel, the close button of the Probe Panel,
    /// and the Resource Panel that is on show in Lesson Mode only. Each test runs on south-canyon, the startup
    /// Scenario, with the Firebrands switch off. Each test states its Lesson Mode setting.
    /// </summary>
    public sealed class HelpPanelTests
    {
        FireCAApp _app;
        ControlPanel _panel;
        Probes _probes;
        Suppression _suppression;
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
            _probes = Object.FindFirstObjectByType<Probes>();
            _suppression = Object.FindFirstObjectByType<Suppression>();
            _map = Object.FindFirstObjectByType<MapView>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_panel);
            _root = _panel.GetComponent<UIDocument>().rootVisualElement;
        }

        [TearDown]
        public void Restore() => FireCAApp.StartupLessonMode = false;

        static bool Shown(VisualElement element) => element != null && element.resolvedStyle.display != DisplayStyle.None;

        // ---- the help document ----

        // No Scenario. The test reads the parser only.
        [Test]
        public void Parse_SplitsTheDocumentIntoTopics_AndReadsTableCellsAndIcons()
        {
            List<HelpTopic> topics = HelpDocument.Parse("ignored\n# One\ntext\n\n## Part\n- item\n# Two\n| Icon | Item |\n|---|---|\n| {Gear} | Gear button |\n");
            Assert.AreEqual(2, topics.Count);
            Assert.AreEqual("One", topics[0].Title);
            Assert.AreEqual(4, topics[0].Lines.Count);
            Assert.AreEqual("Two", topics[1].Title);
            CollectionAssert.AreEqual(new[] { "{Gear}", "Gear button" }, HelpDocument.Cells(topics[1].Lines[2]));
            Assert.IsNotNull(HelpDocument.IconPath("{Gear}"));
            Assert.IsNotNull(HelpDocument.IconPath("{Help}"));
            Assert.IsNull(HelpDocument.IconPath("{NoSuchIcon}"));
            Assert.IsNull(HelpDocument.IconPath("Gear"));
        }

        // No Scenario. The test reads the help document of the build.
        [Test]
        public void Document_HasTheTopicsOfEachTool_AndFollowsTheWritingRules()
        {
            List<HelpTopic> topics = HelpDocument.Load();
            var titles = new List<string>();
            foreach (HelpTopic t in topics) titles.Add(t.Title);
            foreach (string title in new[] { "Start here", "Tool Bar", "Map View", "Measurement tools", "Prediction tool", "Probes and graphs",
                "Lesson Mode", "Snapshots and the Baseline Run", "Resources and Orders", "Firelines, retardant, and water",
                "Firebrands and Spot Fires", "Stats HUD", "Keys and mouse", "Limits of the model" })
                CollectionAssert.Contains(titles, title, $"The help document has no topic '{title}'.");
            foreach (HelpTopic t in topics)
            {
                Assert.Greater(t.Lines.Count, 3, $"The topic '{t.Title}' is empty.");
                foreach (string line in t.Lines)
                {
                    Assert.IsFalse(line.Contains("—"), $"An em-dash is in the topic '{t.Title}': {line}");
                    Assert.IsFalse(line.Contains(";"), $"A semicolon is in the topic '{t.Title}': {line}");
                    if (!line.StartsWith("|")) continue;
                    foreach (string cell in HelpDocument.Cells(line))
                        if (HelpDocument.IsIconCell(cell)) Assert.IsNotNull(HelpDocument.IconPath(cell), $"The icon {cell} of the topic '{t.Title}' does not exist.");
                }
            }
        }

        // ---- the Help Panel ----

        // Lesson Mode: off.
        [UnityTest]
        public IEnumerator HelpPanel_OpensFromTheToolBar_ShowsEachTopic_AndClosesTheControlPanel()
        {
            yield return null;
            Assert.IsNotNull(_root.Q("tool-bar").Q("help-tool"), "The Tool Bar has no help button.");
            Assert.IsFalse(_panel.HelpOpen, "The Help Panel must be closed at startup.");
            Assert.IsFalse(Shown(_root.Q("help-panel")));
            Assert.GreaterOrEqual(_panel.HelpTopicCount, 14);

            _panel.SetPanelOpen(true);
            _panel.SetHelpOpen(true);
            yield return null;
            yield return null;
            Assert.IsTrue(_panel.HelpOpen);
            Assert.IsTrue(Shown(_root.Q("help-panel")));
            Assert.IsFalse(_panel.PanelOpen, "The Help Panel must close the Control Panel.");
            Assert.AreEqual(_panel.HelpTopicCount, _root.Q("help-panel").Query("help-topic").ToList().Count);

            VisualElement page = _root.Q("help-page");
            Assert.Greater(page.resolvedStyle.width, 400f);
            Assert.Greater(page.resolvedStyle.height, 200f);
            for (int k = 0; k < _panel.HelpTopicCount; k++)
            {
                _panel.SelectHelpTopic(k);
                yield return null;
                yield return null;
                Assert.AreEqual(k, _panel.SelectedHelpTopic);
                List<Label> labels = page.Query<Label>().ToList();
                Assert.Greater(labels.Count, 3, $"The topic {k} shows no text.");
                foreach (Label label in labels)
                {
                    Assert.IsFalse(label.text.Contains("**"), $"The topic {k} shows a bold mark: {label.text}");
                    // Each text is inside the width of the page.
                    Assert.LessOrEqual(label.worldBound.xMax, page.worldBound.xMax + 1f, $"A text of the topic {k} is wider than the page: {label.text}");
                }
            }
            // The topic "Tool Bar" is longer than the page, so the page scrolls. A short topic does not scroll.
            _panel.SelectHelpTopic(2);
            yield return null;
            yield return null;
            Assert.AreEqual(0f, _panel.HelpScrollOffset);
            _panel.ScrollHelpPages(0.2f);
            yield return null;
            Assert.Greater(_panel.HelpScrollOffset, 50f, "The page of the Help Panel must scroll.");
            _panel.ScrollHelpPages(100f);
            yield return null;
            float end = _panel.HelpScrollOffset;
            _panel.ScrollHelpPages(1f);
            Assert.AreEqual(end, _panel.HelpScrollOffset, 0.01f, "The page must stop at the end of the topic.");
            _panel.ScrollHelpPages(-100f);
            Assert.AreEqual(0f, _panel.HelpScrollOffset);
            _panel.SelectHelpTopic(3);
            yield return null;
            Assert.AreEqual(0f, _panel.HelpScrollOffset, "A new topic must start at its top.");

            // The mouse wheel scrolls the page under the pointer.
            _panel.SelectHelpTopic(2);
            yield return null;
            yield return null;
            Mouse mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            Rect pageBound = page.worldBound;
            float pixels = Screen.height / _root.resolvedStyle.height;
            var over = new Vector2(pageBound.center.x * pixels, Screen.height - pageBound.center.y * pixels);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = over });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = over, scroll = new Vector2(0f, -120f) });
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = over });
            yield return null;
            Assert.Greater(_panel.HelpScrollOffset, 0f, "A turn of the mouse wheel toward the user must move the page down.");
            _panel.ScrollHelpPages(-100f);

            Assert.AreEqual(0, _panel.HelpMissingIcons, "A table of the help document names an icon that does not exist.");

            // The Help Panel is over the pointer, so a click does not reach the terrain.
            Rect bound = page.worldBound;
            float scale = Screen.height / _root.resolvedStyle.height;
            Assert.IsTrue(_panel.IsPointerOverUi(new Vector2(bound.center.x * scale, Screen.height - bound.center.y * scale)));

            _panel.SetPanelOpen(true);
            yield return null;
            Assert.IsFalse(_panel.HelpOpen, "The Control Panel must close the Help Panel.");
            _panel.SetPanelOpen(false);
        }

        // Lesson Mode: off.
        [UnityTest]
        public IEnumerator ToolBar_WithTheHelpButton_StaysLeftOfTheStatsHud()
        {
            yield return null;
            if (_map != null && !_map.MapIsMain) _map.Swap();
            yield return null;
            yield return null;
            VisualElement bar = _root.Q("tool-bar"), hud = _root.Q("stats-hud");
            Assert.IsNotNull(hud);
            if (_root.resolvedStyle.width < 1900f) Assert.Ignore($"The panel is {_root.resolvedStyle.width:F0} units wide. The test needs 1920.");
            float right = 0f;
            foreach (VisualElement child in bar.Query<VisualElement>().ToList())
                if (Shown(child) && !float.IsNaN(child.worldBound.xMax)) right = Mathf.Max(right, child.worldBound.xMax);
            Assert.Less(right, hud.worldBound.xMin, "The Tool Bar with the Order tools must end left of the Stats HUD.");
        }

        // ---- the Probe Panel ----

        // Lesson Mode: off.
        [UnityTest]
        public IEnumerator ProbePanel_Closes_KeepsTheProbes_AndOpensAgain()
        {
            yield return null;
            float extent = _app.Scenario.Grid.ExtentM;
            Probe a = _probes.Place(new Vector2(extent * 0.4f, extent * 0.5f));
            yield return null;
            Assert.IsTrue(Shown(_root.Q("probe-panel")));
            Assert.IsNotNull(_root.Q("probe-panel").Q("probe-panel-close"), "The Probe Panel has no close button.");

            _probes.SetPanelOpen(false);
            yield return null;
            Assert.IsFalse(Shown(_root.Q("probe-panel")), "The close button must hide the Probe Panel.");
            Assert.IsTrue(_probes.PanelClosed);
            Assert.IsFalse(_probes.PanelVisible);
            Assert.AreEqual(1, _probes.Count, "A close of the Probe Panel must keep the Probe.");
            // The panel stays closed through the updates of the readback.
            _probes.RefreshNow();
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.IsFalse(Shown(_root.Q("probe-panel")), "A readback must not open a closed Probe Panel.");
            Assert.AreSame(a, _probes.Selected);

            // A click on the pin of the selected Probe opens the panel again.
            Assert.IsTrue(_probes.MainScreenPosition(a, out Vector2 pin), "The pin of Probe A is not in the Main View.");
            Mouse mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pin });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pin }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, true));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pin });
            yield return null;
            Assert.IsTrue(Shown(_root.Q("probe-panel")), "A click on a Probe pin must open the Probe Panel.");
            Assert.IsFalse(_probes.PanelClosed);
            Assert.AreEqual(1, _probes.Count, "The click on the pin must not place a Probe.");

            // A new Probe opens a closed panel.
            _probes.SetPanelOpen(false);
            yield return null;
            _probes.Place(new Vector2(extent * 0.6f, extent * 0.5f));
            yield return null;
            Assert.IsTrue(Shown(_root.Q("probe-panel")), "A new Probe must open the Probe Panel.");

            // With no Probe, the panel is hidden.
            _probes.Remove(_probes.Slots[0]);
            _probes.Remove(_probes.Slots[1]);
            yield return null;
            Assert.IsFalse(Shown(_root.Q("probe-panel")));
        }

        // ---- the Resource Panel ----

        // Lesson Mode: off at the start, then on, then off.
        [UnityTest]
        public IEnumerator ResourcePanel_IsOnShowInLessonModeOnly()
        {
            Assert.IsNotNull(_suppression, "The scene has no Suppression component.");
            yield return null;
            yield return null;
            Assert.IsFalse(_app.LessonMode);
            Assert.IsFalse(Shown(_root.Q("resource-panel")), "The Resource Panel must be closed with Lesson Mode off.");
            Assert.IsFalse(_suppression.Ui.PanelVisible);

            _app.LessonMode = true;
            for (int k = 0; k < 5; k++) yield return null;
            Assert.IsTrue(_app.LessonMode);
            Assert.IsTrue(Shown(_root.Q("resource-panel")), "The Resource Panel must open with Lesson Mode on.");

            _app.LessonMode = false;
            for (int k = 0; k < 5; k++) yield return null;
            Assert.IsFalse(Shown(_root.Q("resource-panel")), "The Resource Panel must close when Lesson Mode goes off.");
        }
    }
}
