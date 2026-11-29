# Roadmap

## TL;DR

- This document lists the work that is planned and not scheduled. No item here has a milestone.
- The scheduled work is M10 to M14 in `08-milestones-m10-m14.md`.
- An item moves from this document to a milestone when the user asks for the item.

## Items

| Item | Summary | Depends on |
|---|---|---|
| Scenario library | Several Scenarios from different regions, each with a place on the globe | `tools/import_canyon.py` |
| Historical re-simulation | The South Canyon Fire of July 6, 1994, as a record layer and a model run | Scenario library, 1994 fuel map |
| Solver validation | A check of the Wind Solver and the Spread Solver against other models and field data | Outside interest |
| Engines | A Resource type that works from roads and water sources | Road layer, water source layer |
| Direct attack | Line at the fire edge, at the higher direct production rates | M13 |
| Smooth perimeter | A fire perimeter length that follows the smooth outline, not the cell edges | M10 |
| Crown fire | Fire in the tree canopy, and Firebrands from torching trees | Canopy layers of LANDFIRE |
| Firefighter tools | Time margin to a safety zone, lookout viewshed, and a spot weather forecast exercise | M11, M13 |

## Scenario Library

The project has one synthetic canyon and one real canyon. A library of Scenarios from several regions gives an instructor a choice of terrain, fuel, and weather, and gives a scored exercise a place with no fatality history.

1. Each Scenario will come from USGS 3DEP elevation, LANDFIRE FBFM13 fuel, and NAIP imagery, through `tools/import_canyon.py`.
2. Each Scenario will state its latitude, its longitude, its UTM zone, and the corners of its box in `scenario.json`.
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

Level 1 would let the project state a number, for example "Surface Wind within X m/s of WindNinja on South Canyon", in place of "not validated".
