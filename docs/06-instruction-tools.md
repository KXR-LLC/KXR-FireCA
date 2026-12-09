# Instruction Tools

## TL;DR

- The instruction tools turn KXR-FireCA from a display into a teaching tool. The setting is one instructor at one large display, in front of a class of college students.
- The **Map View** is a top-down map of the Scenario with a strong fire perimeter, contour lines, and its own Overlay. The user can exchange the Map View and the 3D view between the main screen and an inset.
- With the Map View on the main screen, the user has **measurement tools** and a **prediction tool**. The class draws where the fire will be at a later time, and the tool scores the drawing when the time comes.
- A **Probe** is a pin on the terrain. The Probe Panel shows the conditions and the fire behavior at the pin, with the reasons. The Graph Panel shows the history at the pin.
- **Lesson Mode** makes a run repeatable. **Snapshots** let the class return to one moment and try a different plan from the same start.
- `07-suppression-spotting.md` holds the suppression tools and the firebrands. `08-milestones-m10-m14.md` holds the build order and the acceptance criteria.

## Terms

The terms below are new. Add each term to the Terms table of `00-overview.md`.

| Term | Meaning |
|---|---|
| Main View | The view that fills the screen: the 3D view or the Map View. |
| Inset | The small frame at the bottom right of the screen that shows the view that is not the Main View. |
| Map View | The top-down map of the Scenario, drawn by the Map Shader. |
| Map Shader | The shader that draws the Map View from the simulation textures in one pass. |
| Map Overlay | The Overlay that the Map View shows. The Map Overlay is independent of the Overlay of the 3D view. |
| Annotation | One object that the user draws on the Map View: a Measurement, a Prediction, or an Order. |
| Measurement | An Annotation that reports a length, an area, or both. |
| Prediction | An Annotation that holds a drawn fire shape, a label, and a target time. |
| Score Card | The panel that shows the result of a Prediction or of a plan. |
| Probe | A pin at one Fire Grid cell. The app has at most four Probes: A, B, C, and D. |
| Probe Panel | The panel that shows the present values at one Probe. |
| Graph Panel | The panel that shows the history of values at the Probes. |
| Lesson Mode | The mode in which the Step Scheduler runs a fixed schedule, so that a run is repeatable. |
| Tick | One unit of the fixed schedule of Lesson Mode. One Tick is `dtWind` (2 s) of the Sim Clock. |
| Action Log | The list of user actions of a run, each with the Tick at which the action took effect. |
| Snapshot | A stored copy of the full simulation state at one Tick. |
| Ghost Run | The stored Arrival Time of an earlier run from a Snapshot, drawn as an outline for comparison. |
| Baseline Run | The Ghost Run of a run with no suppression actions. |
| Unit System | The setting that selects SI units or US fire units for every readout. |

## Presentation Rules

The audience reads the display from across a room. The rules below apply to every panel in this document and in `07-suppression-spotting.md`.

1. The UI must have a "Presentation scale" setting from 1.0 to 2.0 that scales every UI element. The default must be 1.0.
2. Every new control must be a custom control of `UiControls.cs`. The UI must use no control of the default theme of Unity (decision D35).
3. Every new color must come from the color table of decision D35, or from the Annotation colors table in this document.
4. Every tool must show one line of help text at the bottom center of the screen while the tool is active.
5. The Escape key must stop the active tool.
6. The user must be able to undo the last Annotation edit with Ctrl+Z.

### Unit System

| Quantity | SI | US fire units |
|---|---|---|
| Distance | m, km | ft, chains, miles |
| Area | ha | acres |
| Rate of spread | m/min | chains/h |
| Flame length | m | ft |
| Wind speed | m/s | knots (kt) |
| Temperature | deg C | deg F |
| Elevation | m | ft |

1. The Control Panel must have a Unit System switch on the Display tab. The default must be the US fire units (decision D47 in `decisions.md`).
2. Every readout of the Stats HUD, the Probe Panel, the Graph Panel, the Measurements, and the Score Card must follow the Unit System.
3. The simulation must stay in SI. The Unit System must change the display only.

The conversion values are: 1 chain = 20.1168 m, 1 acre = 0.404686 ha, 1 chain/h = 0.33528 m/min.

## Map View

The Map View is a map, not a camera. The Map Shader draws one screen-space quad and reads the simulation textures directly. The Map View therefore costs far less than a second render of the 3D scene, and the Map View can show data that the 3D view hides under smoke and Vegetation.

### Layers

The Map Shader composes the layers below, from bottom to top.

| Order | Layer | Source | Behavior |
|---|---|---|---|
| 1 | Base | Ground Image, or fuel color when the Scenario has no Ground Image | Drawn at 60 percent saturation, so that the data layers stand out |
| 2 | Hillshade | Normal | Shading from a fixed light at azimuth 315 and elevation 45 degrees |
| 3 | Map Overlay | The selected Map Overlay | Blends over the base with the Map Overlay opacity |
| 4 | Contour lines | Elevation | A thin line each 20 m and a thicker line each 100 m |
| 5 | Burned area | Arrival Time, Enclosed Mask | A flat dark fill on each ignited cell and on each cell of the Enclosed Mask, at 55 percent opacity |
| 6 | Flaming cells | Arrival Time, Spread B | The Fire color of decision D35 on each flaming cell |
| 7 | Fire perimeter | Arrival Time, Enclosed Mask | A line 3 pixels wide with a dark edge, on the border between burned cells and cells that are not burned. The color is the rate of spread of the fire edge: black for an edge that stopped, then red, yellow, and white (decision D48 in `decisions.md`). |
| 8 | Ghost Run | Ghost Run texture | A dashed outline in the Ghost color |
| 9 | Treatment | Treatment (see `07-suppression-spotting.md`) | Firelines, retardant, and water |
| 10 | Surface wind arrows | Surface Wind | One arrow per 256 m at the default zoom. The arrow length is in proportion to the speed, up to the full length at 8 m/s. The shortest arrow has 20 percent of the full length (decisions D49 and D55 in `decisions.md`). |
| 11 | Annotations | Annotation list | Measurements, Predictions, Orders, Probes, and Resources |
| 12 | Map furniture | None | North arrow, scale bar, coordinate readout, and the footprint of the 3D camera |

1. The Map Shader must draw north at the top of the screen.
2. The Map Shader must compute the cell state from the Arrival Time and the Sim Clock, with the cell state table of `02-fire-spread.md`.
3. The fire perimeter line must keep a width of 3 pixels at every zoom level.
4. The Map Overlay list must hold every Overlay of `04-visualization.md` and the entry "None".
5. The Map View must not draw smoke, Vegetation, or Wind Particles.
6. The scale bar must show a round length in the Unit System and must change with the zoom level.
7. The footprint of the 3D camera must be a wedge that shows the position and the view direction of the 3D camera.
8. The Display tab of the Control Panel must have a "Map" group with a switch for each of layers 4, 8, 10, and 12, the Map Overlay list, and the Map Overlay opacity.

### Main View and Inset

1. At startup, the 3D view must be the Main View and the Map View must be in the Inset.
2. The Inset must sit at the bottom right of the screen. The Inset must be a square with a side of 28 percent of the screen height.
3. The Tool Bar must have a swap button. The swap button and the Tab key must exchange the Main View and the Inset.
4. A click on the Inset must also exchange the Main View and the Inset.
5. The Tool Bar must have an Inset toggle that hides and shows the Inset.
6. When the 3D view is in the Inset, the app must render the 3D view at the resolution of the Inset.
7. When the Map View is in the Inset, the Map View must show the whole Scenario.
8. When the Map View is the Main View, the mouse wheel must zoom the Map View around the pointer, and a drag with the right mouse button must pan the Map View.
9. The zoom range of the Map View must run from the whole Scenario to 1 screen pixel per Fire Grid cell.
10. A double click on the Map View must move the look-at point of the 3D camera to the clicked point.
11. The orbit tool, the ignite tool, and the Probe tool must work in both views.

### Coordinate readout

When the pointer is over the Map View as the Main View, the map furniture must show the values at the pointer: the position, the elevation, the slope in percent, and the fuel model name. For a Scenario with a georeference, the position is the latitude and the longitude in decimal degrees (decision D50 in `decisions.md`). For another Scenario, the position is East and North in meters, where East is the X coordinate and North is the Z coordinate. The readout must use the CPU copy of Elevation and a CPU copy of Fuel.

## Measurement Tools

The measurement tools work only while the Map View is the Main View. The Tool Bar shows the measurement group only in that state.

| Tool | The user draws | The Measurement reports |
|---|---|---|
| Distance | Two points | Horizontal distance, surface distance, elevation change, and mean slope |
| Path | A line of three or more points | Horizontal length and surface length |
| Rectangle | Two opposite corners | Perimeter and area |
| Polygon | Three or more corners, closed by a click on the first corner or by a double click | Perimeter and area |
| Freehand | A drag that the tool closes on release | Perimeter and area |
| Fire size | Nothing. One click reads the fire. | Perimeter and area of the ignited cells at the Sim Clock time |

1. The surface distance must follow the terrain. The tool must sample Elevation each 2 m along the line.
2. Area must be horizontal area.
3. The Freehand tool must simplify the drawn line to at most 512 points with a tolerance of 2 m.
4. Each Measurement must show its values in a label next to the shape, in the Unit System.
5. Each Measurement must stay on the Map View until the user deletes the Measurement.
6. The user must be able to select a Measurement with a click, move a corner with a drag, and delete the Measurement with the Delete key.
7. The Tools tab of the Control Panel must have an "Annotations" group with a list of every Annotation, a visibility switch per Annotation, and a "Delete all Measurements" button.
8. The Fire size tool must read the area from the Block Stats texture and must compute the perimeter with a GPU count of border cell edges, multiplied by 2 m.
9. The 3D view must draw each visible Measurement as a line on the terrain.

**Note:** A count of cell edges gives a perimeter that is longer than the smooth outline, by up to 27 percent for a round fire. The label of the Fire size tool must state "cell edge perimeter". A smooth perimeter is on the roadmap.

### Annotation colors

| Annotation | Color |
|---|---|
| Measurement | `#E8F0F7` (Text) |
| Prediction, teams 1 to 4 | `#C77DFF`, `#7BE07B`, `#FFD23F`, `#FF8FB1` |
| Ghost Run | `#9FB4C8` (Dim text), dashed |
| Probe A, B, C, D | `#5CC8EA`, `#F6A63A`, `#7BE07B`, `#C77DFF` |

## Prediction Tool

The prediction tool is the core teaching loop: the class commits to a prediction, the simulation runs, and the tool shows the difference. The Arrival Time texture holds the full history of the fire, so the tool can score any Prediction at any later time.

### Flow

1. The instructor pauses the Sim Clock and makes the Map View the Main View.
2. The instructor selects the prediction tool, a team (1 to 4), and a horizon.
3. A student or the instructor draws a closed freehand shape: the area that the team expects to be burned at the target time.
4. The instructor repeats steps 2 and 3 for each team.
5. The instructor starts the Sim Clock. With "Pause at target time" on, the Sim Clock pauses at the first target time.
6. The Score Card opens with the result of each Prediction for that target time.

### Requirements

1. The horizon list must hold 10 min, 30 min, 1 h, 2 h, 6 h, and 10 h, and a custom value from 5 min to 24 h.
2. The target time of a Prediction must be the Sim Clock time at the start of the drawing plus the horizon.
3. The tool must draw the present fire perimeter in a strong line while the user draws, so that the user can start from the present fire.
4. A Prediction must be a closed shape. The tool must close the shape on release and must simplify the shape as the Freehand measurement tool does.
5. A Prediction must show a label with the team and the target time, for example "Team 2, 14:30".
6. The tool must have a "Hide other teams" switch. With the switch on, the Map View must show only the Prediction of the selected team.
7. The tool must have a "Pause at target time" switch. The default must be on.
8. The user must not be able to edit a Prediction after the Sim Clock passes the creation time of the Prediction by more than 60 seconds.
9. Each team must have at most one Prediction per target time. A new drawing for the same team and the same target time must replace the old one.

### Scoring

The scoring uses three cell sets at the target time `T`. `P` is the set of burnable cells inside the Prediction. `A` is the set of cells with an Arrival Time at or before `T`. `S` is the set of cells with an Arrival Time at or before the creation time of the Prediction.

```text
predictedGrowth = P minus S
actualGrowth    = A minus S
hit             = predictedGrowth intersect actualGrowth
over            = predictedGrowth minus actualGrowth      (predicted, did not burn)
under           = actualGrowth minus predictedGrowth      (burned, not predicted)
score           = 100 * area(hit) / area(hit + over + under)
```

The score compares growth, not total area. A team gets no credit for the area that was already burned when the team drew.

1. The tool must rasterize each Prediction into a Fire Grid mask and must count the sets on the GPU.
2. When `actualGrowth` and `predictedGrowth` are both empty, the score must be 100.
3. The Score Card must show, per team: the score, the predicted growth area, the actual growth area, the over area, and the under area.
4. The Score Card must rank the teams by score.
5. While the Score Card is open, the Map View must fill the hit cells, the over cells, and the under cells of the selected team in three different patterns: solid, hatch, and dots.
6. The Score Card must have a "Copy" button that writes the table as tab-separated text to the clipboard.
7. The Score Card must stay available from the Annotations group after the user closes the Score Card.

## Probe

A Probe answers the question "why is the fire doing that, here?". The Probe Panel shows the inputs of the Rothermel model at one cell next to the outputs, so the instructor can point at the cause.

### Placement

1. The Tool Bar must have a Probe toggle. While the Probe tool is on, a click on the terrain in either view must place the next free Probe, in the order A, B, C, D.
2. When four Probes exist, a click must move the selected Probe.
3. Both views must draw each Probe as a pin with the letter and the color of the Probe.
4. The user must be able to select a Probe with a click on the pin and to delete the selected Probe with the Delete key.

### Probe Panel

The Probe Panel sits at the left edge of the screen, under the Tool Bar. The Probe Panel shows the selected Probe and updates four times per second.

| Group | Readout |
|---|---|
| Place | Position (latitude and longitude, or East and North in meters for a Scenario with no georeference), elevation, slope in percent, aspect as a compass point |
| Fuel | Fuel code and name, fuel bed depth, dead moisture of extinction |
| Moisture | 1-h, 10-h, 100-h, and live fuel moisture in percent, and the Treatment of the cell |
| Weather | Air temperature, relative humidity, insolation, and "sun" or "shade" |
| Wind | Surface Wind speed and direction at 6.1 m, and midflame wind speed |
| Fire behavior | No-wind rate of spread, head rate of spread, head direction, flame length, reaction intensity, and the fire behavior class |
| State | Unburned, flaming, smoldering, or burned out, and the Arrival Time as a clock time |

1. The app must read the cell values of each Probe from the simulation textures with one small `AsyncGPUReadback` per update.
2. The Probe Panel must compute the wind factor `phiW`, the slope factor `phiS`, and the effective factor `phiE` with the Reference Model, from the values that the readback returns.
3. The head rate of spread of the Reference Model must match the Spread A value of the cell within 1 percent. If the two values differ by more, the Probe Panel must show the text "model mismatch" in the Alert color.
4. The Probe Panel must show a "spread budget" bar with three parts: the no-wind rate, the part that the wind adds, and the part that the slope adds. The length of the wind part and of the slope part must be `R0 * phiW` and `R0 * phiS`, each scaled so that the three parts sum to the head rate.
5. The Probe Panel must show a compass with three arrows: the wind direction, the upslope direction, and the head direction.
6. For a cell that is not burnable, the Fire behavior group must show "does not burn" and the reason: the fuel code or the Fireline.
7. The Probe Panel must show the fire behavior class from the table below.

| Class | Flame length | Meaning for people on the ground |
|---|---|---|
| Low | Under 1.2 m (4 ft) | Hand tools can work at the fire edge |
| Moderate | 1.2 m to 2.4 m (4 ft to 8 ft) | Too intense for hand tools at the head. Dozers, engines, and retardant can work. |
| High | 2.4 m to 3.4 m (8 ft to 11 ft) | Control at the head will probably fail |
| Extreme | Over 3.4 m (11 ft) | Control at the head fails |

The class limits come from the fire behavior hauling chart (Andrews and Rothermel 1982).

### Graph Panel

The Graph Panel sits at the bottom of the screen, to the left of the Inset. The Graph Panel is closed at startup. A button on the Probe Panel opens the Graph Panel.

1. The app must record one sample per Probe each 60 seconds of the Sim Clock, from the time of placement.
2. Each sample must hold: Sim Clock time, air temperature, relative humidity, 1-h fuel moisture, insolation, Surface Wind speed, Surface Wind direction, head rate of spread, and flame length.
3. The app must keep at most 2880 samples per Probe and must drop the oldest sample first.
4. The Graph Panel must show three strip charts, one above the other, with one shared time axis.
5. Each strip chart must show one variable, selected from the sample list. The defaults must be Surface Wind speed, 1-h fuel moisture, and head rate of spread.
6. Each strip chart must draw one line per Probe, in the color of the Probe.
7. Each strip chart must draw a vertical line at the Arrival Time of each Probe that has burned.
8. The time axis must show clock times of the Sim Clock. The user must be able to select a span of 1 h, 6 h, or 24 h.
9. The Graph Panel must draw the charts with the vector painter of UI Toolkit.
10. The Graph Panel must have an "Export CSV" button. The button must write one file per Probe to the `Exports` folder under `Application.persistentDataPath`, and must show the folder path.
11. A move of a Probe must clear the samples of the Probe.

The head rate of spread of a sample is the rate that a fire would have at the cell at that time. The value exists before the fire arrives, so the class can see the fire danger rise through the afternoon.

## Lesson Mode

A lesson needs the same fire each time. The normal frame loop cannot give that result, because the size of each Fire step and the order of the solver steps depend on the frame rate (decisions D12 and D22). Lesson Mode replaces the frame loop with a fixed schedule.

### Fixed schedule

In Lesson Mode, the Step Scheduler advances the simulation in Ticks. One Tick runs the steps below, in the order given.

1. Apply every action of the Action Log that has the number of the Tick.
2. Run one Wind step. If a Wind Nest is placed, run the 2 steps of the Wind Nest.
3. If the Tick number is a multiple of 30, run the Weather Model update.
4. Run `lessonFireSteps` Fire steps, each with a size of `dtWind / lessonFireSteps`.
5. Run the Resource update and the firebrand update of `07-suppression-spotting.md`.
6. Add `dtWind` to the Sim Clock.

| Tunable | Default |
|---|---|
| `lessonFireSteps` | 4 |
| `lessonTickBudget` | 4 Ticks per frame |
| `lessonSeed` | 1 |

1. In each frame, the Step Scheduler must run whole Ticks only, up to `lessonTickBudget` and up to the time budget of decision D44. The count of Ticks in a frame does not change the result of a run.
2. The spin-up must run exactly `spinUpSteps` Wind steps before Tick 0.
3. A Fire step in Lesson Mode must not use the value `rMax`.
4. The Stats HUD must show a warning count: the number of Fire steps in which a fire front could cross more than one cell (`rMax * step size` over 2 m).
5. Every random value of the simulation must come from a hash of `lessonSeed`, the Tick number, and a cell index or a particle index.
6. The app must stamp each user action with the number of the next Tick and must add the action to the Action Log. The actions are: ignition, Clear Fire, a change of a weather control, a change of `couplingGain`, a move of the Wind Nest, and every Order of `07-suppression-spotting.md`.
7. The app must be able to save the Action Log to a JSON file and to replay an Action Log from Tick 0.
8. The Tools tab must have a "Lesson" group with the Lesson Mode switch, the seed field, and the buttons "Save Action Log" and "Replay Action Log".
9. A change of the Lesson Mode switch must reset the Scenario.
10. Lesson Mode must be off at startup (decision D53 in `decisions.md`). The argument `-lessonMode 1` starts the player with Lesson Mode on.

With `lessonFireSteps` at 4, a Fire step is 0.5 s, and a fire front can move at up to 4 m/s with no warning. The fastest head rate in the Reference Cases is 5.5 m/s, in tall grass (fuel 3) under a 10 m/s midflame wind on a 70 percent slope. A warning means the front in that place moved slower than the model states.

**Note:** Two runs with the same Scenario, seed, build, and GPU give the same fire. Two different GPU models can differ in the last bits of a float, and a fire front can then differ by a few cells after hours of spread.

### Snapshots

A Snapshot holds every value that the next Tick reads. A restore of a Snapshot returns the simulation to that Tick exactly.

1. A Snapshot must hold: the Tick number, the Sim Clock, every two-copy texture and every state texture of the Spread Solver, the Weather Model, the Wind Solver, and the Wind Nest, the global moisture values, the manual weather values, the Treatment texture, the Resource states, the firebrand buffer, and the Action Log up to the Tick.
2. The app must keep Snapshots in GPU memory. The app must hold at most 4 Snapshots.
3. The app must take a Snapshot only while the Sim Clock is paused.
4. A restore must take less than 1 second.
5. The texture registry must report the memory of the Snapshots to the Stats HUD.
6. The Tools tab must have a "Snapshots" group with a "Take Snapshot" button and a list. Each list entry must show a name, the clock time, and the buttons "Restore" and "Delete".
7. Probes, Measurements, and Predictions must not be part of a Snapshot. A restore must keep them.
8. A restore must remove the samples of each Probe that are later than the Snapshot.

### Ghost Run and Baseline Run

1. Before a restore, the app must offer to keep the present run as a Ghost Run.
2. A Ghost Run must hold a copy of the Arrival Time, a name, and the Score Card values of the run.
3. The app must hold at most 3 Ghost Runs.
4. The Map View must draw the outline of each visible Ghost Run at the Sim Clock time, so that the outline moves with the clock.
5. The Snapshots group must have a "Run Baseline" button. The button must restore the selected Snapshot, turn every Resource off, run the simulation to the end time that the user enters, store the result as the Baseline Run, and restore the Snapshot again.
6. While the Baseline Run computes, the app must run Ticks with no frame budget, must render one frame per 30 Ticks, and must show a progress bar.

**Note:** Six simulated hours of coupled fire and wind take about 75 seconds of real time with no Wind Nest (see `demo-notes.md`). A Wind Nest makes the Baseline Run about three times slower.

## Sources

- Andrews, P. L., and Rothermel, R. C. 1982. Charts for interpreting wildland fire behavior characteristics. USDA Forest Service General Technical Report INT-131.
