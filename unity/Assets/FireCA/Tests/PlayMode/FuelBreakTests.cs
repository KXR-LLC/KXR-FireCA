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
    /// PlayMode tests of decision D53 (docs/decisions.md): Lesson Mode is off at startup, the fuel break tool works
    /// with no Resource and with Lesson Mode off, and the app says what happens to an Order.
    /// </summary>
    public sealed class FuelBreakTests
    {
        FireCAApp _app;
        ControlPanel _panel;
        MapView _map;
        Suppression _suppression;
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
            _suppression = Object.FindFirstObjectByType<Suppression>();
            Assert.IsNotNull(_app);
            Assert.IsNotNull(_suppression);
            _root = _panel.GetComponent<UIDocument>().rootVisualElement;
        }

        [UnityTearDown]
        public IEnumerator LessonModeOff()
        {
            if (_app != null && _app.LessonMode) _app.LessonMode = false;
            yield return null;
        }

        static bool Shown(VisualElement e) => e != null && e.resolvedStyle.display == DisplayStyle.Flex;

        [UnityTest]
        public IEnumerator WithLessonModeOff_TheToolBarHasTheFuelBreakToolAndNoOrderTool()
        {
            Assert.IsFalse(_app.LessonMode, "Lesson Mode must be off at startup.");
            _map.SetMapIsMain(true);
            yield return null;
            yield return null;
            Assert.IsTrue(Shown(_root.Q("fuel-break")), "The fuel break tool must be on the Tool Bar.");
            Assert.IsFalse(string.IsNullOrEmpty(UiTip.TextOf(_root.Q("fuel-break"))));
            foreach (string name in new[] { "order-place", "order-move", "order-fireline", "order-burnout", "order-drop" })
                Assert.IsFalse(Shown(_root.Q(name)), $"The Order tool '{name}' must be on show in Lesson Mode only.");

            _app.LessonMode = true;
            yield return null;
            yield return null;
            foreach (string name in new[] { "order-place", "order-move", "order-fireline", "order-burnout", "order-drop", "fuel-break" })
                Assert.IsTrue(Shown(_root.Q(name)), $"The tool '{name}' must be on show in Lesson Mode.");
        }

        [UnityTest]
        public IEnumerator TheFuelBreakTool_BuildsALineAtOnce_WithNoResource()
        {
            Assert.IsFalse(_app.LessonMode);
            _map.SetMapIsMain(true);
            yield return null;
            SuppressionUi ui = _suppression.Ui;
            ui.SetTool(OrderTool.FuelBreak);
            Assert.AreEqual(OrderTool.FuelBreak, ui.Tool);
            Assert.IsNull(ui.Selected, "The fuel break tool needs no Resource.");
            float extent = _app.Scenario.Grid.ExtentM;
            ui.Draft.Add(new Vector2(extent * 0.40f, extent * 0.50f));
            ui.Draft.Add(new Vector2(extent * 0.40f + 300f, extent * 0.50f));
            ui.Draft.Add(new Vector2(extent * 0.40f + 300f, extent * 0.50f + 200f));
            yield return null;
            StringAssert.StartsWith("Fuel break of", ui.HelpText);
            ui.CommitDraft();
            yield return null;
            yield return null;

            Assert.AreEqual(1, _suppression.FuelBreakCount);
            Assert.IsTrue(_app.Spread.TreatmentOn, "The Spread Solver must read the Treatment.");
            uint[] counts = _suppression.CountTreatment();
            // A line of 500 m has 250 cells along its length, and a dozer line is wider than one cell.
            Assert.Greater(counts[1], 250u, "The fuel break must be Fireline cells of the dozer type.");
            Assert.AreEqual(0u, counts[0], "The fuel break has no hand line cells.");
            StringAssert.Contains("is in place at", ui.Message);
            StringAssert.Contains("is in place at", ui.HelpText);
            Assert.AreEqual(0, ui.Draft.Count);

            // The button of the Tools tab removes the fuel break.
            _panel.SetPanelOpen(true);
            yield return null;
            Assert.IsNotNull(_root.Q("clear-treatment-tools"), "The Tools tab has no \"Clear Treatment\" button.");
            _suppression.ClearTreatment();
            yield return null;
            yield return null;
            Assert.AreEqual(0u, _suppression.CountTreatment()[1]);
        }

        [UnityTest]
        public IEnumerator AFireDoesNotCrossAFuelBreak_WithLessonModeOff()
        {
            Assert.IsFalse(_app.LessonMode);
            // The run has one fire: the ignition of the Scenario file is taken out.
            ScenarioFiles files = _app.Scenario;
            files.Data.ignitions = System.Array.Empty<ScenarioData.IgnitionData>();
            Assert.IsTrue(_app.LoadScenarioFiles(files));
            yield return null;
            yield return null;
            float extent = _app.Scenario.Grid.ExtentM;
            var center = new Vector2(extent * 0.5f, extent * 0.5f);
            // A closed square of 120 m around the ignition point.
            const float half = 60f;
            var square = new List<Vector2>
            {
                center + new Vector2(-half, -half), center + new Vector2(half, -half), center + new Vector2(half, half),
                center + new Vector2(-half, half), center + new Vector2(-half, -half),
            };
            Assert.Greater(_suppression.BuildFuelBreak(square), 400.0);
            yield return null;
            // The breach rule lets long flames cross a Fireline (docs/07-suppression-spotting.md, "Breach"), and it
            // did so in one of two runs of this case. The test is about the fuel break with Lesson Mode off, so the
            // breach rule is off here.
            _app.Spread.BreachEnabled = false;
            _app.IgniteAt(center.x, center.y);
            _app.Clock.SetTimeScale(600f);
            _app.Clock.Playing = true;
            double end = _app.Clock.Seconds + 2.0 * 3600.0;
            float wait = 0f;
            while (_app.Clock.Seconds < end && wait < 120f) { wait += Time.unscaledDeltaTime; yield return null; }
            _app.Clock.Playing = false;
            Assert.GreaterOrEqual(_app.Clock.Seconds, end, "The Sim Clock did not reach the end time.");
            yield return new WaitForSecondsRealtime(0.6f);
            double burnedM2 = _app.Spread.BurnedAreaHa * 10000.0;
            Assert.Greater(burnedM2, 100.0, "The fire must burn inside the fuel break.");
            Assert.LessOrEqual(burnedM2, (2.0 * half) * (2.0 * half), "The fire must stay inside the fuel break.");
            Assert.AreEqual(0u, _suppression.CountTreatment()[2], "With the breach rule off, no cell of the fuel break is breached.");
        }

        [UnityTest]
        public IEnumerator AnOrder_SaysWhatHappens()
        {
            _app.LessonMode = true;
            yield return null;
            yield return null;
            _map.SetMapIsMain(true);
            yield return null;
            SuppressionUi ui = _suppression.Ui;
            float extent = _app.Scenario.Grid.ExtentM;
            Resource tanker = null;
            foreach (Resource r in _suppression.Resources) if (r.Type == ResourceType.AirTanker) tanker = r;
            Assert.IsNotNull(tanker, "south-canyon has an air tanker.");
            ui.Select(tanker);
            ui.SetTool(OrderTool.Drop);
            ui.Draft.Add(new Vector2(extent * 0.5f, extent * 0.5f));
            ui.Draft.Add(new Vector2(extent * 0.5f + 100f, extent * 0.5f));
            Assert.IsNotNull(ui.CommitDraft());
            yield return null;
            StringAssert.Contains("has the Drop", ui.Message);
            StringAssert.Contains("Inbound", ui.HelpText);
        }
    }
}
