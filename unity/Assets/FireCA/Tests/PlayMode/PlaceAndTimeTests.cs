using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of decision D50 (docs/decisions.md): the latitude and the longitude of the pointer readout,
    /// the start day and the start hour of a run, and the switch of the night darkening. Each test runs on
    /// south-canyon, the startup Scenario, with Lesson Mode off.
    /// </summary>
    public sealed class PlaceAndTimeTests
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

        // ---- latitude and longitude ----

        [Test]
        public void Readout_SouthCanyonGivesTheLatitudeAndTheLongitude()
        {
            Assert.AreEqual("south-canyon", _app.Scenario.Id);
            Assert.IsTrue(_app.Scenario.Data.HasGeoreference, "south-canyon must have a georeference.");
            // The center of the Scenario is at 39.5780 N, 107.4100 W (data/south-canyon/README.md).
            MapReadout readout = _map.ReadoutAt(new Vector2(4096f, 4096f));
            Assert.IsTrue(readout.HasLatLon);
            Assert.AreEqual(39.5780, readout.LatitudeDeg, 1e-4);
            Assert.AreEqual(-107.4100, readout.LongitudeDeg, 1e-4);
            StringAssert.IsMatch(@"^39\.5780\d N   107\.4100\d W   elevation ", MapView.ReadoutLine(readout));
            // 1000 m to the north is 0.0090 degrees of latitude.
            MapReadout north = _map.ReadoutAt(new Vector2(4096f, 5096f));
            Assert.AreEqual(1000.0 / 111030.0, north.LatitudeDeg - readout.LatitudeDeg, 2e-5);
        }

        [Test]
        public void Readout_AScenarioWithNoGeoreferenceGivesEastAndNorth()
        {
            var readout = new MapReadout { Inside = true, XM = 2000f, ZM = 1500f, ElevationM = 1200f, SlopePct = 10f, FuelName = "Short grass" };
            StringAssert.StartsWith("East 2000 m   North 1500 m   elevation ", MapView.ReadoutLine(readout));
        }

        // ---- the start of a run ----

        [UnityTest]
        public IEnumerator Start_TheDayAndTheHourOfTheUserTakeEffectAtTheReset_AndAnotherScenarioClearsThem()
        {
            Assert.AreEqual(187, _app.ScenarioStartDay);
            Assert.AreEqual(12f, _app.ScenarioStartHour);
            Assert.IsFalse(_app.StartIsPending);
            _app.SetStart(100, 6.5f);
            Assert.IsTrue(_app.StartIsPending, "The start waits for the reset.");
            Assert.AreEqual(187, _app.Scenario.Data.dayOfYear, "The run that is on show keeps its day.");
            Assert.IsTrue(_app.ResetScenario());
            yield return null;
            Assert.IsFalse(_app.StartIsPending);
            Assert.AreEqual(100, _app.Scenario.Data.dayOfYear);
            Assert.AreEqual(6.5f, _app.Clock.StartSolarHour);
            Assert.AreEqual(6.5, _app.Clock.SolarHour, 1e-6);
            Assert.AreEqual("Apr 10", _panel.DateText(1));
            // The file of the Scenario keeps its values.
            Assert.AreEqual(187, _app.ScenarioStartDay);
            Assert.AreEqual(12f, _app.ScenarioStartHour);
            // The sun of the simulation follows the new start: at 06:30 on 10 April the sun is low in the east.
            Assert.Less(_app.Weather.SunDirection.y, 0.35f);
            Assert.Greater(_app.Weather.SunDirection.x, 0.5f);
            // The Action Log holds the start, so a replay gives the same run.
            ActionLogFile file = _app.BuildActionLogFile();
            Assert.AreEqual(100, file.startDay);
            Assert.AreEqual(6.5f, file.startHour);

            // A second reset keeps the start of the user.
            Assert.IsTrue(_app.ResetScenario());
            yield return null;
            Assert.AreEqual(100, _app.Scenario.Data.dayOfYear);

            // The values of the Scenario come back with null.
            _app.SetStart(null, null);
            Assert.IsTrue(_app.ResetScenario());
            yield return null;
            Assert.AreEqual(187, _app.Scenario.Data.dayOfYear);
            Assert.AreEqual(12f, _app.Clock.StartSolarHour);
            file = _app.BuildActionLogFile();
            Assert.AreEqual(0, file.startDay);
            Assert.AreEqual(-1f, file.startHour);

            // Another Scenario clears the start of the user.
            _app.SetStart(100, 6.5f);
            Assert.IsTrue(_app.LoadScenario("test-canyon-512"));
            yield return null;
            Assert.IsNull(_app.StartDay);
            Assert.IsNull(_app.StartHour);
            Assert.AreEqual(_app.ScenarioStartDay, _app.Scenario.Data.dayOfYear);
        }

        [UnityTest]
        public IEnumerator Start_TheControlPanelHasTheTwoSliders_AndSaysThatTheResetAppliesThem()
        {
            _panel.SetPanelOpen(true);
            yield return null;
            Assert.IsNotNull(_root.Q<VisualElement>("start-day"));
            Assert.IsNotNull(_root.Q<VisualElement>("start-hour"));
            Label note = _root.Q<Label>("start-note");
            Assert.IsNotNull(note);
            Assert.AreEqual("Jul 6", ControlPanel.DayOfYearText(187));
            Assert.AreEqual("Dec 31", ControlPanel.DayOfYearText(365));
            Assert.AreEqual("13:30", ControlPanel.HourText(13.5f));
            Assert.AreEqual("00:00", ControlPanel.HourText(0f));
            _app.SetStart(213, 14f);
            _app.ResetScenario();
            yield return null;
            StringAssert.Contains("next Reset", note.text);
            _app.SetStart(214, 14f);
            // The note changes with the next refresh of the Scenario text.
            _app.LoadScenarioFolder("no such folder");
            yield return null;
            _app.SetStart(214, 14f);
            _app.ResetScenario();
            yield return null;
            Assert.AreEqual(214, _app.Scenario.Data.dayOfYear);
        }

        // ---- the night darkening ----

        [UnityTest]
        public IEnumerator Night_WithTheSwitchOffTheDisplayKeepsTheLightOfTheDay_AndTheSimulationKeepsItsSun()
        {
            Assert.IsTrue(_app.NightDarkening, "The 3D view is dark at night by default.");
            Assert.IsNotNull(_root.Q<VisualElement>("night-darkening"));
            // 12 hours after the start at 12:00 is midnight.
            double midnight = 12.0 * 3600.0;
            Vector3 simulationSun = _app.Weather.SunDirection;
            _app.Weather.UpdateDisplaySun(midnight);
            Assert.Less(_app.Weather.DisplaySunDirection.y, 0f, "At midnight the sun is under the horizon.");
            Assert.AreEqual(0f, _app.Weather.Twilight, 1e-3f);

            _app.NightDarkening = false;
            _app.Weather.UpdateDisplaySun(midnight);
            float dayY = Mathf.Sin((float)WeatherModel.DaylightSunElevationDeg * Mathf.Deg2Rad);
            Assert.AreEqual(dayY, _app.Weather.DisplaySunDirection.y, 1e-4f);
            Assert.AreEqual(1f, _app.Weather.DisplaySunDirection.magnitude, 1e-4f);
            Assert.AreEqual(1f, _app.Weather.Twilight, 1e-3f);
            Assert.AreEqual(simulationSun, _app.Weather.SunDirection, "The sun of the simulation does not change.");
            // At noon the switch changes nothing.
            _app.Weather.UpdateDisplaySun(0.0);
            Vector3 noonOff = _app.Weather.DisplaySunDirection;
            _app.NightDarkening = true;
            _app.Weather.UpdateDisplaySun(0.0);
            Assert.AreEqual(noonOff, _app.Weather.DisplaySunDirection);
            // The switch stays after a reset of the Scenario.
            _app.NightDarkening = false;
            _app.ResetScenario();
            yield return null;
            Assert.IsFalse(_app.Weather.NightDarkening);
            _app.NightDarkening = true;
        }
    }
}
