# Roadmap

## TL;DR

- This document lists the work that is planned and not scheduled. No item here has a milestone.
- The milestones M0 to M15 are complete. The newest release is 0.7.0.
- Release 0.7.0 holds the changes of the review of release 0.6.1, the Scenario `rhea-fire`, and the Firebrands with Lesson Mode off.
- The section "Slower GPUs" holds the open work and the open tests from the releases 0.5.2 to 0.7.0.
- An item moves from this document to a milestone when the user asks for the item.

## Items

| Item | Summary | Depends on |
|---|---|---|
| Scenario library | Several Scenarios from different regions, each with a place on the globe | `tools/import_canyon.py` |
| Historical re-simulation | The South Canyon Fire of July 6, 1994, as a record layer and a model run | Scenario library, 1994 fuel map |
| Solver validation | A check of the Wind Solver and the Spread Solver against other models and field data. The Rhea Fire of 2018 is the first case against an observed fire (decision D54 in `decisions.md`). | Outside interest |
| Engines | A Resource type that works from roads and water sources | Road layer, water source layer |
| Direct attack | Line at the fire edge, at the higher direct production rates | M13 |
| Smooth perimeter | A fire perimeter length that follows the smooth outline, not the cell edges | M10 |
| Crown fire | Fire in the tree canopy, and Firebrands from torching trees. The canopy cover layer will also give the density of the Vegetation, which shows the fuel type only today. | Canopy layers of LANDFIRE |
| Firefighter tools | Time margin to a safety zone, lookout viewshed, and a spot weather forecast exercise | M11, M13 |
| Slower GPUs | The open tests and the open work for a GPU slower than the RTX 5090 | Reports from testers |
| Review of release 0.6.1 | The work groups A to H of `review-2026-12.md` are in release 0.7.0 (decisions D47 to D55). Open from the review: the Pagami Creek Fire, the River Fire, and the cause of the slow head of `rhea-fire`. | The answer of the reviewer on the River Fire |

## Slower GPUs

The app is sized for one RTX 5090. Three decisions make it usable on a slower GPU: the startup diagnostics (D43), the time budget of the Step Scheduler (D44), and the time budget of the spin-up with the slow GPU notice (D46). None of the three is tested on a slow GPU after release 0.5.2. Release 0.7.0 is run on the build computer only.

### State on 9 December 2026

| Computer | Newest release run | Result |
|---|---|---|
| RTX 5090, Windows (the build computer) | 0.7.0 | The benchmark runs. 517 frames/s paused, 179 frames/s at 60x. Release 0.6.1 gave 558 and 186. |
| RTX 5070 Ti Laptop GPU, Windows, on its power adapter | 0.5.2 | Runs. 138 frames/s paused, 22 frames/s at 60x, 10 frames/s in Lesson Mode at 240x. |
| The same laptop on a USB-C power supply of 100 W | 0.5.2 | Stops at startup with the default arguments. Runs with `-spinUpStepsPerFrame 1`, at 13 to 18 frames/s. |
| RTX PRO 4000 Blackwell, Linux | 0.5.1 | Runs at 1920 x 1080, at about 15 frames/s with the simulation in progress. |

### Open tests

1. Release 0.7.0 on the laptop, on its power adapter, with no arguments. The frame rate at 60x and in Lesson Mode at 240x shows whether the time budget of decision D44 works on a slower GPU.
2. Release 0.7.0 on the laptop, on the 100 W supply, with no arguments. The spin-up must end, and the slow GPU notice must be on show.
3. Release 0.7.0 on the Linux computer with the RTX PRO 4000 Blackwell GPU. No Linux player after release 0.5.1 has run on a Linux computer.
4. The Wind Particles with trails in motion, by a person (decision D45).
5. The Wind Nest in a standalone player. The benchmark turns the Wind Nest off.
6. The Scenario `rhea-fire` in a standalone player, and on a GPU slower than the RTX 5090. The Scenario is run in the Unity Editor only.
7. The Firebrands with Lesson Mode off at a time scale above 64, where the Step Scheduler skips firebrand updates (decision D55).

### Open work

The first four items are from the report of the tester of release 0.5.2.

1. A message and a clean stop after a loss of the device. With Direct3D 11, the window stays open and does not respond.
2. A time limit for the benchmark. On the 100 W supply, the benchmark did not end in 8 minutes.
3. The power state of the GPU in the log of the diagnostics, from `nvidia-smi` when the tool is available.
4. A diagnostic build with `d3d12SDKLayers.dll`, so `-force-d3d12-debug` works.
5. A time budget for the Fire steps outside Lesson Mode. They have a step budget of 8 only.
6. A place for the slow GPU notice that does not cover the Control Panel.
7. A cheaper far level of detail for the Vegetation, if a slower GPU has a low frame rate with the Sim Clock paused. The laptop does not show that: it gives 101 frames/s with the Vegetation.
8. A decision on the scheduled ignition of `south-canyon` at hour 0. A user who starts the Sim Clock with no ignition of their own sees a fire. The choices are a switch "Scenario ignition" and a Scenario with no scheduled ignition.
9. Five PlayMode tests that send mouse clicks, the mouse wheel, or keys to the Game view fail when the Unity Editor does not have the focus. They are `MapMilestoneTests.Criterion03_Exchange_SwapButtonTabKeyAndInsetClick`, `MapMilestoneTests.Mouse_TwoClicksOfTheDistanceToolMakeAMeasurement`, `ProbeMilestoneTests.Mouse_AClickWithTheProbeToolPlacesAProbe_AndAClickOnThePinSelectsIt`, `HelpPanelTests.HelpPanel_OpensFromTheToolBar_ShowsEachTopic_AndClosesTheControlPanel`, and `HelpPanelTests.ProbePanel_Closes_KeepsTheProbes_AndOpensAgain`. The cause is an inference and is not proven.
10. `LessonMilestoneTests.Criterion03_Replay_OfTheActionLogGivesTheSameFire` failed once in the full run before release 0.7.0: the burned areas of the two runs differed by 0.14 percent against a limit of 0.1 percent. The test passed when its class ran again with no change to the code. The cause is not known.
11. The benchmark of release 0.7.0 is 4 to 20 percent below release 0.6.1, with 491 frames/s against 616 for the Map View as the Main View at 60x. Each value is from one run. The cause is not examined.

## Scenario Library

The project has one synthetic canyon, one real canyon, and one real fire on flat ground (`rhea-fire`). A library of Scenarios from several regions gives an instructor a choice of terrain, fuel, and weather, and gives a scored exercise a place with no fatality history.

1. Each Scenario will come from USGS 3DEP elevation, LANDFIRE FBFM13 fuel, and NAIP imagery, through `tools/import_canyon.py`.
2. Each Scenario will state its latitude, its longitude, its UTM zone, and the corners of its box in `scenario.json`. Decision D50 in `decisions.md` adds the UTM zone and the origin as the object `georeference`, and `south-canyon` has it.
3. Each Scenario will have a short description for the Scenario list: the region, the terrain, the main fuels, and the typical fire weather.
4. Each Scenario will have a `resources` object that suits the region.
5. The Scenario list of the Control Panel will show a small map of the region with the place of each Scenario.

Candidates from the first search for a real canyon: the Feather River Canyon at Pulga, California, for strong down-canyon wind, Eaton Canyon in the San Gabriel Mountains, California, for a steep chaparral front, and the Columbia River Gorge at Eagle Creek, Oregon, for tall terrain in timber. Mann Gulch, Montana, is a second historical site and belongs with the historical re-simulation, not with the scored exercises.

The scored exercises of M13 and M14 should default to `synthetic-canyon-01` and to library Scenarios with no fatality history. `south-canyon` stays the site for the historical work.

## Historical Re-simulation

The aim is two layers on the Map View for the South Canyon Fire.

1. **The record.** An Arrival Time field that a person builds from the fire positions and times in RMRS-RP-9 (Butler and others 1998). The record plays back the same way each time.
2. **The model.** A run of the simulation from the documented fire position on the afternoon of July 6, 1994, with a 1994 fuel map and a scripted cold front.

The model will not match the record. The blowup was a canopy fire in Gambel oak, and the model has surface fire only. Suppression actions shaped the real perimeter. The difference between the two layers is the lesson.

The work needs a 1994 fuel map painted from the fuel descriptions of the report, a check of the estimated ignition point, and the weather values that `data/south-canyon/README.md` marks as assumptions.

## Solver Validation

The Rothermel equations of the Spread Solver are verified against the Reference Cases. Validation asks whether the models match the real world. The work has three levels.

| Level | Work | Effort |
|---|---|---|
| 1. Benchmark | Compare the Surface Wind with WindNinja on the same terrain. Compare the fire spread with FARSITE or FlamMap on the same landscape. | Days to weeks |
| 2. Field data | Compare the Wind Solver with tower measurements from public terrain wind campaigns, for example Askervein Hill, Big Southern Butte, and the Salmon River Canyon | Weeks to months |
| 3. Fire coupling | Compare the plume and the inflow with instrumented burns, for example FireFlux and RxCADRE | A research project |

A colleague of the user will lead the validation if the project gains outside interest. The dataset names come from memory and need a check before anyone cites them.

The Scenario `rhea-fire` is a first step outside the three levels: a run of the Spread Solver against the observed perimeters of one real fire. Decision D54 in `decisions.md` holds the scores and the open points. The next steps are the runs that separate the causes of the slow head, and the Pagami Creek Fire that the reviewer named. The River Fire that the reviewer named is set aside until it is known which fire was meant (decision D55).

Level 1 would let the project state a number, for example "Surface Wind within X m/s of WindNinja on South Canyon", in place of "not validated".
