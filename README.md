# KXR-FireCA

KXR-FireCA simulates and renders a wildland fire in a canyon. The project is a Unity 6 HDRP scientific visualization, and the simulation runs in compute shaders on one GPU. The purpose is to show what compute shaders can do.

## What the simulation does

- A Fire Grid of up to 4096 x 4096 cells carries the fire. A cell is 2 m in the canyon Scenarios, and a Scenario can set a cell of up to 32 m. A Rothermel surface spread model sets the rate of spread in every cell.
- A Wind Grid of up to 256 x 128 x 256 cells carries a 3D wind field. A Wind Grid cell has 16 times the size of a Fire Grid cell. The canyon shapes the wind, the sun drives slope winds, and the fire heats the air.
- A Weather Model drives temperature, humidity, sunlight, and fuel moisture across one simulated day.
- All simulation state lives in GPU textures. Compute shaders do every simulation step.
- A Map View, measurement tools, a prediction tool with a Score Card, and Probes with graphs turn the simulation into a tool for instruction.
- Lesson Mode makes a run repeatable. Snapshots, the Action Log, and the Baseline Run let a class try a plan, go back, and compare.
- The Help Panel explains each tool inside the app. The F1 key opens it.
- Resources (hand crews, a dozer, an air tanker, and a helicopter) build Firelines and drop retardant and water at published production rates.
- A Fireline fails under long flames, and Firebrands that the wind carries start Spot Fires across a line. The Firebrands work with Lesson Mode on and off.
- A Scenario of a real fire can hold a Record: the observed fire perimeters. The Map View draws the Record, and the app gives the overlap of the model fire with it.
- The app starts in US fire units (knots, degrees Fahrenheit, acres, chains per hour). The Control Panel changes the Unit System.

The project has three Scenarios.

| Scenario | Source |
|---|---|
| `synthetic-canyon-01` | The Canyon Generator of the project. |
| `south-canyon` | Storm King Mountain, Colorado. Elevation from USGS 3DEP, fuel models from LANDFIRE FBFM13, and the Ground Image from NAIP aerial imagery. |
| `rhea-fire` | The Rhea Fire of April 2018 in Oklahoma, on a box of 65.5 km with cells of 32 m. Elevation from USGS 3DEP, fuel models from LANDFIRE FBFM13, weather from two ASOS stations, and the observed perimeters from GeoMAC as the Record. |

## Download a build

The [Releases page](https://github.com/KXR-LLC/KXR-FireCA/releases) has a standalone player for Windows and for Linux. Each player holds the three Scenarios. The newest release is 0.7.0.

| Platform | Graphics API | Start |
|---|---|---|
| Windows 10 or 11, 64 bit | Direct3D 12 | Extract the archive and run `FireCA.exe`. |
| Linux, x86_64 | Vulkan | Extract the archive and run `./FireCA.x86_64`. |

The simulation is sized for one RTX 5090. A GPU with less memory can fail to load a Scenario. The Linux player is built on Windows, and no Linux player after release 0.5.1 has run on a Linux computer. Release 0.5.1 ran well on a Linux computer with an NVIDIA RTX PRO 4000 Blackwell GPU. Release 0.5.2 ran on a Windows laptop with an RTX 5070 Ti Laptop GPU.

On a laptop, connect the power adapter of the computer. A laptop on a weak power supply can hold the GPU at a low clock speed, and the app is then very slow. `docs/startup-diagnostics.md` tells how to find the cause of a crash at startup.

## Build from source

The project uses Unity 6000.3.16f1 and HDRP 17.3.0.

1. Open the `unity/` folder with Unity 6000.3.16f1.
2. Run `Tools > FireCA > Setup > Run All Setup Steps`. The step writes the generated assets and the elevation file of `synthetic-canyon-01`.
3. Run the EditMode tests and the PlayMode tests in the Test Runner window.

The scene loads `south-canyon` at startup. The elevation file of `south-canyon` is 64 MB and is not in the repository. Without the file, the scene loads `synthetic-canyon-01`. `data/south-canyon/README.md` describes how to fetch the source data, and `tools/import_canyon.py` writes the Scenario from the source data.

The elevation file of `rhea-fire` is 16.8 MB and is not in the repository. Without the file, the Scenario does not load. `data/rhea/README.md` gives the commands that fetch the source data and write the Scenario.

## Documentation

| File | Content |
|---|---|
| `docs/00-overview.md` | Terms, scope, architecture, and fixed decisions. |
| `docs/01-data-layers.md` | Grids, textures, Scenario files, and the Canyon Generator. |
| `docs/02-fire-spread.md` | The Fuel Table, the Rothermel equations, and the Spread Solver. |
| `docs/03-weather-wind.md` | The Weather Model, the Wind Solver, and the fire coupling. |
| `docs/04-visualization.md` | Terrain, fire, smoke, wind, Overlays, and the Control Panel. |
| `docs/05-milestones.md` | Build order, acceptance criteria, and performance targets. |
| `docs/06-instruction-tools.md` | The Map View, the measurement tools, the prediction tool, Probes, Lesson Mode, and Snapshots. |
| `docs/07-suppression-spotting.md` | Treatment, Resources, Orders, the breach rule, and Firebrands. |
| `docs/08-milestones-m10-m14.md` | Build order and acceptance criteria of M10 to M14. |
| `docs/09-milestone-m15.md` | Build order and acceptance criteria of M15, the Wind Particles with trails. |
| `docs/roadmap.md` | Planned work that has no milestone, and the open tests and open work. |
| `docs/review-2026-12.md` | The review of release 0.6.1 with a fire weather scientist, and the work groups that came from it. |
| `docs/startup-diagnostics.md` | The command line arguments and the tests for a crash at startup. |
| `docs/decisions.md` | The decisions made where the specification had a gap. |

`tools/rothermel_reference.py` and `tools/reference_cases.json` are the numeric reference for fire behavior. The tests compare the compute shaders with the reference.

## Limits

KXR-FireCA is a visualization and a demonstration. Do not use KXR-FireCA to predict a real fire or to make a safety decision. The run of `rhea-fire` against its Record is one case with assumed inputs. It is not a validation of the model.

## License

The code is under the MIT License. See `LICENSE`.
