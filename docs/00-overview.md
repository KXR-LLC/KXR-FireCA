# KXR-FireCA Overview

## TL;DR

- KXR-FireCA simulates and renders a wildland fire in a canyon, in Unity 6 with HDRP, on one RTX 5090.
- A 4096 x 4096 Fire Grid at 2 m per cell carries the fire. A Scenario can set a larger cell, up to 32 m (decision D54 in `decisions.md`). A Rothermel surface spread model sets the rate of spread in every cell.
- A 256 x 128 x 256 Wind Grid at 32 m per cell carries a 3D wind field. The canyon shapes the wind, the sun drives slope winds, and the fire heats the air.
- A Weather Model drives temperature, humidity, sunlight, and fuel moisture across one simulated day.
- All simulation state lives in GPU textures. Compute shaders do every simulation step. The CPU schedules steps and loads files.
- The first Scenario is a synthetic canyon. A real canyon uses the same file format later.
- The build has six milestones. Each milestone runs as a demo.

## Terms

Each term has one meaning in the project. Use each term exactly as written.

| Term | Meaning |
|---|---|
| Fire Grid | The 2D grid of up to 4096 x 4096 cells that covers the terrain surface. A cell is 2 m by default. A Scenario can set 2, 4, 8, 16, or 32 m. |
| Wind Grid | The 3D grid of up to 256 x 128 x 256 cells that covers the air above the terrain. A Wind Grid cell has 16 times the size of a Fire Grid cell: 32 m by default. |
| Scenario | One folder of input files: an elevation file, a fuel file, and a `scenario.json` file. |
| Canyon Generator | The editor tool that writes a synthetic Scenario. |
| Ground Image | The optional color image of the ground of a Scenario. The terrain shows the Ground Image in place of the fuel color. |
| Fuel Table | The table of fuel model parameters and the constants computed from the parameters. |
| Spread Solver | The compute shader system that computes fire behavior and moves the fire across the Fire Grid. |
| Spread A, Spread B | The two Fire Grid textures that hold the per-cell fire behavior values. |
| Arrival Time | The Fire Grid texture that holds the simulation time at which each cell ignited. |
| Heat Flux | The Fire Grid texture that holds the heat release of each cell, in kW/m2. |
| Weather Model | The system that computes air temperature, relative humidity, sunlight, and fuel moisture. |
| Wind Solver | The compute shader system that advances the 3D wind field on the Wind Grid. |
| Surface Wind | The 256 x 256 texture that holds the horizontal wind at 6.1 m above the ground. |
| Wind Nest | The second grid of the Wind Solver, with cells of 8 m to 16 m, over a box around the fire. The Wind Grid feeds the Wind Nest at the faces of the box. |
| Turbulence | The Wind Grid texture that holds the vorticity and the turbulence speed of each cell. The turbulence speed is an estimate of the speed of the eddies that are too small for the Wind Grid. |
| Vegetation | The trees, shrubs, and dead wood that the display draws on the Terrain Mesh. The Fuel layer places the Vegetation. The Vegetation is a display only. |
| Plant | One tree, one shrub, or one pile of dead wood of the Vegetation. |
| Plant Model | One of the 11 shapes that a Plant can have. Each Plant Model has three levels of detail. A Blender script builds the Plant Models. |
| Leaf Atlas | The texture with the four leaf pictures that the foliage of the Plant Models uses. The Blender script renders the Leaf Atlas. |
| Sim Clock | The simulation time, in seconds from the start of the Scenario. |
| Step Scheduler | The CPU component that decides how many solver steps run in each frame. |
| Reference Model | The CPU implementation of the Rothermel equations in C#, used for tests. |
| Reference Cases | The 468 input and output pairs in `tools/reference_cases.json`. |
| Terrain Mesh | The rendered mesh of the canyon. |
| Overlay | One data layer drawn in color on the Terrain Mesh. |
| Wind Particles | The GPU particles that trace the wind field. |
| Smoke Pass | The HDRP Custom Pass that draws the smoke volume. |
| Tool Bar | The row of buttons at the top left of the screen: the gear button, the toggles for the ignite tool, the Sim Clock, and the orbit tool, the view buttons, and the tools of the Map View. |
| Control Panel | The runtime UI for Scenario, time, weather, ignition, and display controls. The gear button of the Tool Bar opens the Control Panel. |
| Help Panel | The panel that shows the help document of the app. The help button of the Tool Bar and the F1 key open the Help Panel. |
| Stats HUD | The runtime readout at the top right of the screen. One tab shows the conditions of the run, and one tab shows cell counts, step times, and time scale. |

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
| Record | The observed perimeters of a real fire, each with its time. A Scenario of a real fire can have one. |
| Enclosed Mask | The texture that marks each cell with no fuel that the burned ground surrounds. The display draws such a cell as burned. |
| Baseline Run | The Ghost Run of a run with no suppression actions. |
| Unit System | The setting that selects SI units or US fire units for every readout. |
| Treatment | The Fire Grid texture that holds the Firelines, the retardant coverage, and the water coverage. |
| Fireline | A strip of cells with the fuel removed, built by a hand crew or a dozer. |
| Breach | The failure of one Fireline cell or one retardant cell. A breached cell burns as if the cell had no Treatment. |
| Burnout | Fire that a crew sets on purpose along the fire side of a Fireline. |
| Drop | One load of retardant or water from an aircraft. |
| Resource | One unit that does suppression work: a hand crew, a dozer, an air tanker, or a helicopter. |
| Order | An Annotation that tells one Resource what to do and where. |
| Resource Panel | The panel that lists each Resource with its state and its Orders. |
| Firebrand | One burning particle that the fire launches and the wind carries. |
| Spot Fire | A fire that a Firebrand starts. |

## Scope

KXR-FireCA will do the items in this list.

1. Load a Scenario and render the terrain in 3D.
2. Compute surface fire spread with the Rothermel model and the 13 Anderson fuel models.
3. Compute fuel moisture from temperature, relative humidity, and sunlight.
4. Compute a 3D wind field that responds to the terrain, to slope heating, and to fire heat.
5. Show the fire, the smoke, the wind, and the weather fields in one 3D view.
6. Show the size and speed of the computation on the Stats HUD.

KXR-FireCA will not do the items in this list in the first six milestones.

1. Crown fire.
2. Canopy sheltering of wind and sunlight.
3. VR or mixed reality output.
4. Operational fire forecasts.

Milestone M13 brings suppression actions into scope, and milestone M14 brings spotting from embers into scope (`07-suppression-spotting.md`).

**Note:** The Wind Solver is a visualization-grade fluid solver. The Wind Solver is not a validated atmospheric model. The Rothermel spread values are quantitatively checked against the Reference Cases. The wind values are plausible and are not validated against field data.

## Architecture

The simulation has three systems. Each system owns the textures that the system writes.

- The **Weather Model** reads the Scenario and the Sim Clock. The Weather Model writes air temperature, relative humidity, sunlight, and fuel moisture.
- The **Wind Solver** reads the terrain, the sunlight, and the Heat Flux. The Wind Solver writes the 3D velocity, the smoke density, and the Surface Wind.
- The **Spread Solver** reads the fuel, the slope, the fuel moisture, and the Surface Wind. The Spread Solver writes Spread A, Spread B, the Arrival Time, and the Heat Flux.

The edge list below is the normative data flow.

```text
Scenario        -> Elevation, Fuel, Slope, Normal, Solid Mask
Scenario        -> Weather Model (temperature range, humidity, background wind, date, latitude)
Weather Model   -> Insolation, Moisture 1h, global moisture values
Weather Model   -> Wind Solver (background wind, surface heating)
Wind Solver     -> Velocity, Smoke, Surface Wind
Surface Wind    -> Spread Solver
Moisture 1h     -> Spread Solver
Spread Solver   -> Spread A, Spread B, Arrival Time, Heat Flux
Heat Flux       -> Wind Solver (fire coupling)
All textures    -> Visualization (read only)
```

The loop from the Spread Solver to the Wind Solver and back is the fire coupling. The fire heats the air, the hot air rises, the rising air pulls wind toward the fire, and the new wind changes the spread.

## Frame Loop

The Step Scheduler runs the steps below in each frame, in the order given.

1. Read the time scale from the Control Panel. Compute the target Sim Clock advance: frame time multiplied by time scale.
2. Run Wind Solver steps until the wind time reaches the Sim Clock target, or until the wind step budget for the frame is spent.
3. If the wind step budget is spent, reduce the Sim Clock target to the wind time.
4. Run the Weather Model update if 60 simulated seconds have passed since the last update.
5. Run Spread Solver steps until the fire time reaches the Sim Clock target, or until the fire step budget for the frame is spent.
6. If the fire step budget is spent, reduce the Sim Clock target to the fire time.
7. Set the Sim Clock to the target.
8. Update the Wind Particles, then render.

The Stats HUD will show the requested time scale and the achieved time scale. The two values differ when a step budget is spent.

The Step Scheduler also has a time budget for the solver steps of one frame, with a default of 24 ms. It measures the time of a Wind step and of a Tick on the GPU, and runs fewer of them in a frame when they need longer than the time budget (decision D44 in `decisions.md`). The spin-up has its own time budget of 250 ms for the Wind steps of one frame, and the Control Panel shows the slow GPU notice when one step needs longer than 100 ms (decision D46).

### Lesson Mode

In Lesson Mode, the Step Scheduler runs a fixed schedule in place of the steps above (`06-instruction-tools.md`, decision D38 in `decisions.md`). The Step Scheduler runs whole Ticks only, at most 4 Ticks per frame. One Tick is `dtWind` (2 s) of the Sim Clock, and one Tick runs the steps below, in the order given.

1. Apply each action of the Action Log with the number of the Tick, and each Scenario ignition that is due. Place the Wind Nest after the first ignition.
2. Run one Wind step. A placed Wind Nest runs its 2 steps.
3. Run the Weather Model update when the Tick number is a multiple of 30, and after a change of a manual weather value.
4. Run 4 Fire steps of 0.5 s each. The size of a Fire step does not come from the largest rate of spread.
5. Run the Resource update and the firebrand update (`07-suppression-spotting.md`).
6. Add `dtWind` to the Sim Clock.

After the Ticks of a frame, the app waits for the GPU. Lesson Mode is off at startup (decision D53 in `decisions.md`).

## Fixed Decisions

| Decision | Value |
|---|---|
| Engine | Unity 6 LTS |
| Render pipeline | HDRP |
| Target hardware | One RTX 5090 (32 GB), Windows, DirectX 12 |
| Target frame rate | 60 frames per second at 2560 x 1440 |
| Fire Grid | 4096 x 4096 cells, 2 m per cell, 8192 m per side. The cell size is a Scenario value from 2 m to 32 m (decision D54). |
| Wind Grid | 256 x 128 x 256 cells, 32 m per cell, 4096 m tall. The cell is 16 Fire Grid cells. |
| World axes | X is east, Y is up, Z is north. One Unity unit is 1 m. |
| World origin | The southwest corner of the Fire Grid, at elevation 0 m |
| Azimuth | Degrees clockwise from north. North is +Z. East is +X. |
| Wind direction in files | The direction the wind comes from (meteorological convention) |
| Wind direction in code | A vector that points where the wind goes |
| Simulation units | SI everywhere, except inside the Rothermel core |
| Moisture values | Fractions in code (0.06). Percent in `scenario.json` and in the UI (6). |
| Fuel models | The 13 Anderson (1982) fire behavior fuel models |
| UI framework | UI Toolkit (runtime) |
| Input | The Input System package |
| Tests | Unity Test Framework, EditMode and PlayMode |

## Repository Layout

```text
KXR-FireCA/
  CLAUDE.md
  docs/
    00-overview.md
    01-data-layers.md
    02-fire-spread.md
    03-weather-wind.md
    04-visualization.md
    05-milestones.md
    decisions.md
  tools/
    rothermel_reference.py
    reference_cases.json
  unity/
    Assets/
      FireCA/
        Runtime/
          Core/          (Sim Clock, Step Scheduler, texture registry)
          Scenario/      (Scenario loader, validation)
          Spread/        (Fuel Table, Reference Model, Spread Solver)
          Weather/       (Weather Model)
          Wind/          (Wind Solver)
          Viz/           (Terrain Mesh, Overlays, Smoke Pass, Wind Particles)
          UI/            (Control Panel, Stats HUD)
        Shaders/
          Compute/       (.compute files and shared .hlsl includes)
          Graphs/        (Shader Graph assets)
        Editor/          (Canyon Generator)
        Tests/
          EditMode/
          PlayMode/
      StreamingAssets/
        Scenarios/
          synthetic-canyon-01/
```

## Sources

- Rothermel, R. C. 1972. A mathematical model for predicting fire spread in wildland fuels. USDA Forest Service Research Paper INT-115.
- Albini, F. A. 1976. Estimating wildfire behavior and effects. USDA Forest Service General Technical Report INT-30.
- Anderson, H. E. 1982. Aids to determining fuel models for estimating fire behavior. USDA Forest Service General Technical Report INT-122.
- Rothermel, R. C., and others. 1986. Modeling moisture content of fine dead wildland fuels: input to the BEHAVE fire prediction system. USDA Forest Service Research Paper INT-359.
- Andrews, P. L. 2018. The Rothermel surface fire spread model and associated developments: a comprehensive explanation. USDA Forest Service General Technical Report RMRS-GTR-371.
