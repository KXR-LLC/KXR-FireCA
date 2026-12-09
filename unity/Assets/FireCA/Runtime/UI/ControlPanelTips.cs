using System.Collections.Generic;

namespace FireCA
{
    /// <summary>
    /// The tooltips of the controls of the Control Panel, by the name of the control (docs/decisions.md,
    /// decision D47). A tooltip says what the control does in words that a fire practitioner knows.
    /// </summary>
    public static class ControlPanelTips
    {
        public static readonly Dictionary<string, string> ByName = new Dictionary<string, string>
        {
            // Tools tab
            { "scenario-list", "The Scenario: the terrain, the fuel, and the weather of one place." },
            { "start-day", "The date at which a run starts. The date sets the height of the sun and the length of the day. The Reset button starts a run with the new date." },
            { "start-hour", "The solar time at which a run starts. At 12:00 the sun is at its highest. The wind table of the Scenario counts its hours from the start of the run." },
            { "demo-run", "A run of four scenes with no input, for a show." },
            { "ignite-switch", "While the ignite tool is on, a left click on the terrain starts a fire there." },
            { "lesson-mode", "Lesson Mode runs the simulation on a fixed schedule, so a run repeats exactly. The Resources, the Orders, the Firebrands, and the Snapshots work in Lesson Mode only." },
            { "lesson-seed", "The seed of the random numbers of Lesson Mode. The same seed and the same actions give the same run." },
            { "lesson-save", "Save the actions of this run to a file." },
            { "lesson-replay", "Run the saved actions again from the start." },
            { "time-scale-slider", "The time scale: the simulated seconds in one second of real time." },
            { "orbit-switch", "The camera turns around the look-at point while the Sim Clock runs." },
            { "orbit-period", "The simulated time in which the camera turns one time around the look-at point." },
            { "snapshot-take", "A Snapshot keeps the whole state of the run. A restore goes back to it." },
            { "baseline-hours", "The length of the Baseline Run after the Snapshot." },
            { "baseline-run", "The Baseline Run computes the fire from the Snapshot with no action of the user, for a comparison with your run." },
            { "slice-plane", "A vertical cut through the air that shows one value of the Wind Solver." },
            { "slice-position", "The place of the cut, from one edge of the Scenario to the other." },
            { "delete-measurements", "Remove each Measurement from the Map View. The Predictions stay." },
            { "score-card-open", "Open the Score Card of the last scored Prediction." },

            // Weather, Wind, Fire tab
            { "use-scenario-weather", "On: the weather follows the Scenario through the day. Off: the sliders below set the weather." },
            { "wind-speed", "The speed of the wind far from the terrain. The Wind Solver bends it around the terrain." },
            { "wind-direction", "The direction that the background wind comes from." },
            { "temp-max", "The highest air temperature of the day, at the reference elevation." },
            { "temp-min", "The lowest air temperature of the day, at the reference elevation." },
            { "rh-min", "The lowest relative humidity of the day." },
            { "advection-sharpness", "How sharp the Wind Solver keeps small features of the wind. 0 gives a smoother wind." },
            { "vorticity-confinement", "A force that keeps eddies from fading. 0 turns it off." },
            { "sim-budget", "The GPU time for the simulation in one frame. A lower value gives a higher frame rate and a lower time scale." },
            { "wind-nest", "The Wind Nest: a finer grid of the Wind Solver around the fire." },
            { "wind-nest-cell-size", "The cell size of the Wind Nest. The value applies at the next placement." },
            { "wind-nest-move", "Put the Wind Nest at the look-at point of the camera." },
            { "coupling-gain", "How strongly the heat of the fire changes the wind. 0 means that the fire does not change the wind." },
            { "live-moisture", "The moisture of the live fuel, in percent of its dry weight." },
            { "firebrands-switch", "Firebrands: embers that the wind carries from the fire. A Firebrand that lands on fuel can start a Spot Fire. Lesson Mode only." },
            { "firebrand-rate", "How many Firebrands the fire sends up. A higher value gives more Firebrands." },

            // Display tab
            { "overlay-list", "The Overlay: one value of the simulation as colors on the 3D terrain." },
            { "overlay-opacity", "How much the Overlay covers the terrain." },
            { "fuel-color-smoothing", "Blends the fuel colors of the 3D terrain over this distance. The slider has an effect only with no Ground Image and no Overlay." },
            { "ground-image-opacity", "How much the aerial image covers the fuel colors of the 3D terrain." },
            { "vegetation", "The Plants on the 3D terrain. A Plant shows the fuel model of its place." },
            { "vegetation-density", "The share of the Plants that the 3D view draws." },
            { "vegetation-distance", "The distance from the camera to the farthest Plant. A lower value gives a higher frame rate." },
            { "smoke", "The smoke of the fire in the 3D view." },
            { "turbulence-gain", "How much the small eddies move the smoke and the Wind Particles." },
            { "unit-system", "On: deg F, knots, feet, chains, acres. Off: deg C, m/s, meters, hectares." },
            { "night-darkening", "On: the 3D view is dark at night, as the place is. Off: the 3D view keeps the light of the day. The simulation does not change." },
            { "presentation-scale", "The size of the lines and the text of the Map View, for a projector." },
            { "wind-particles", "Ribbons that follow the wind. The bright end of a ribbon is its front." },
            { "wind-particle-vertical", "On: blue for sinking air and orange for rising air. Off: the color is the wind speed." },
            { "map-overlay-list", "The Overlay of the Map View." },
            { "map-overlay-opacity", "How much the Map Overlay covers the map." },
            { "map-contours", "Lines of equal elevation on the Map View." },
            { "map-ghost", "The dashed outlines of the Ghost Runs on the Map View. A Ghost Run is a past run that you kept at the restore of a Snapshot." },
            { "map-record", "The observed perimeters of the Record on the Map View, as black lines with a white edge. A perimeter with a time after the Sim Clock time has dashes. Only a Scenario of a real fire has a Record." },
            { "map-wind-arrows", "Arrows of the Surface Wind on the Map View. A longer arrow is a faster wind." },
            { "map-furniture-switch", "The scale bar, the north arrow, the wedge of the camera, and the readout of the place under the pointer." },
        };
    }
}
