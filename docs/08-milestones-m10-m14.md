# Milestones M10 to M14

## TL;DR

- Five milestones add the instruction tools. Each milestone ends in a runnable build and a list of acceptance criteria.
- M10 adds the Map View, the measurement tools, and the prediction tool. M11 adds the Probe. M12 adds Lesson Mode and Snapshots.
- M13 adds the Resources and their Orders. M14 adds the breach rule and the Firebrands.
- `06-instruction-tools.md` and `07-suppression-spotting.md` hold the requirements. This document holds the build order and the tests.
- The last section lists the changes that the older documents need.

## Milestone Summary

| Milestone | Name | Result on screen |
|---|---|---|
| M10 | Map and prediction | A top-down map with measurement tools. The class draws a prediction and gets a score. |
| M11 | Probe | A pin on the terrain with the conditions, the reasons, and the graphs |
| M12 | Lesson Mode | A fire that repeats exactly, Snapshots, and a Ghost Run for comparison |
| M13 | Resources | Crews, a dozer, and aircraft that build line and drop retardant in realistic time |
| M14 | Breach and Firebrands | Lines that fail under long flames, and Spot Fires from Firebrands |

## Rules for M10 to M14

1. The working rules of `CLAUDE.md` apply.
2. Every PlayMode test of M1 to M9 must keep its present settings: Lesson Mode off, Treatment empty, Firebrands off.
3. Each new PlayMode test must state its Scenario, its Lesson Mode setting, and its Firebrands setting.
4. A value marked **Assumption** in `07-suppression-spotting.md` must be a named tunable in one settings asset. A test must not depend on the default of an **Assumption**, except where a criterion below states the value.
5. Each milestone must add its results to `decisions.md` and its measured costs to `demo-notes.md`.

## M10: Map and Prediction

Build:

1. Build the Map Shader and the Map View with layers 1 to 7 and layers 10 to 12.
2. Build the Main View and Inset exchange, the swap button, and the Inset toggle.
3. Build the pan, the zoom, and the coordinate readout of the Map View.
4. Build the Unit System and the "Presentation scale" setting.
5. Build the Annotation list, the six measurement tools, and the undo.
6. Build the prediction tool, the scoring, and the Score Card.
7. Add the Map group and the Annotations group to the Control Panel.

Acceptance criteria:

1. **Position.** At the smallest zoom, the largest zoom, and one zoom between, the coordinate readout at a known ignition cell equals the world position of the cell within 2 m.
2. **Perimeter line.** The fire perimeter line is 3 pixels wide, within 1 pixel, at the smallest zoom and at the largest zoom.
3. **Exchange.** The swap button, the Tab key, and a click on the Inset each exchange the Main View and the Inset. The 3D view in the Inset renders at the resolution of the Inset.
4. **Distance.** On a plane with a slope of 30 percent, two points 1000 m apart along the fall line give a horizontal distance of 1000 m, a surface distance of 1044 m, an elevation change of 300 m, and a mean slope of 30 percent, each within 0.5 percent.
5. **Rectangle.** A rectangle of 400 m by 250 m gives an area of 10.0 ha and a perimeter of 1300 m, each within 0.5 percent.
6. **Polygon.** A polygon of 512 points on a circle with a radius of 200 m gives an area of 12.57 ha within 1 percent.
7. **Fire size.** For the circle test fire of `02-fire-spread.md`, the Fire size tool gives the area of the circle within 2 percent.
8. **Score.** A Prediction that equals the actual growth scores 100. A Prediction that shares no cell with the actual growth scores 0. A Prediction that covers one half of the actual growth and no other cell scores 50, within 1 point.
9. **No credit for old fire.** Two Predictions that differ only inside the area that was burned at the creation time get the same score.
10. **Pause.** With "Pause at target time" on, the Sim Clock pauses within one Fire step of the target time, and the Score Card opens.
11. **Units.** With US fire units, a Measurement of 1000 m reads 49.7 chains, and an area of 10.0 ha reads 24.7 acres.
12. **Cost.** With the Map View as the Main View at 2560 x 1440, the Map Shader takes under 0.5 ms. The frame rate targets of M5 hold.
13. **Regression.** Every acceptance test of M1 to M9 passes.

## M11: Probe

Build:

1. Build the Probe tool, the pins in both views, and the readback of the cell values.
2. Build the Probe Panel with the seven groups, the spread budget bar, and the compass.
3. Build the sample recorder and the Graph Panel.
4. Build the CSV export.

Acceptance criteria:

1. **Values.** For 20 random burnable cells of `south-canyon` with the Wind Solver on, each Probe Panel value equals the value of the simulation texture at the cell, within the precision of the texture format.
2. **Model match.** For the same 20 cells, the head rate of spread of the Reference Model matches the Spread A value within 1 percent, and the Probe Panel shows no "model mismatch" text.
3. **Budget.** The three parts of the spread budget bar sum to the head rate of spread within 1 percent. On flat ground, the slope part is 0. With no wind, the wind part is 0.
4. **Class.** Flame lengths of 1.0 m, 2.0 m, 3.0 m, and 4.0 m give the classes Low, Moderate, High, and Extreme.
5. **Not burnable.** A Probe on a cell with fuel code 99 shows "does not burn".
6. **Samples.** After 2 simulated hours, a Probe holds 120 samples, within 1 sample.
7. **Export.** The CSV file of a Probe has one header line and one line per sample, and the values equal the samples.
8. **Cost.** Four Probes with the Graph Panel open cost under 0.3 ms per frame.
9. **Regression.** Every acceptance test of M1 to M10 passes.

## M12: Lesson Mode

Build:

1. Build the fixed schedule of the Step Scheduler and the Tick counter.
2. Build the seeded random function as one shared HLSL include and one C# function with the same results.
3. Build the Action Log, the save, and the replay.
4. Build the Snapshots and the restore.
5. Build the Ghost Run, the Baseline Run, and layer 8 of the Map Shader.
6. Add the Lesson group and the Snapshots group to the Control Panel, and the step warning count to the Stats HUD.

Acceptance criteria:

1. **Repeat.** Two runs of 2 simulated hours on `south-canyon` in Lesson Mode, with the same seed and the Scenario ignition, give the same fire. One run has no frame rate limit and a time scale of 300. The other run has a limit of 30 frames per second and a time scale of 60. The burned areas differ by under 0.1 percent, and at least 99.9 percent of the Fire Grid cells have the same ignited state.
2. **Restore.** A Snapshot at 1 simulated hour, a run to 2 hours, a restore, and a second run to 2 hours give the same fire, by the limits of criterion 1.
3. **Replay.** A run with three manual ignitions and one change of the background wind, and the replay of its Action Log, give the same fire, by the limits of criterion 1.
4. **Seed.** With Firebrands off, two runs with different seeds give the same fire.
5. **Physics.** On `synthetic-canyon-01`, the burned area after 2 simulated hours in Lesson Mode is within 5 percent of the burned area in the normal mode.
6. **Warning.** The step warning count is 0 for a fire with a largest head rate under 4 m/s, and above 0 for a test fire with a head rate of 5 m/s.
7. **Speed.** A restore takes under 1 second. The Stats HUD reports the memory of each Snapshot.
8. **Memory.** Four Snapshots of `south-canyon` with a Wind Nest fit in the memory of one RTX 5090 next to the running simulation.
9. **Ghost.** The outline of a Ghost Run on the Map View matches the perimeter of the stored Arrival Time at the Sim Clock time.
10. **Baseline.** "Run Baseline" returns the simulation to the Snapshot, and the state after the return equals the state before the run, by the limits of criterion 1.
11. **Time scale.** In Lesson Mode with no Wind Nest, the achieved time scale at a requested 240 is at least 200.
12. **Regression.** Every acceptance test of M1 to M11 passes.

If criterion 1 fails, find the kernel that reads and writes one texture in the same pass, or the step that depends on the frame time. Do not widen the limits.

## M13: Resources

Build:

1. Build the Treatment texture and the changes to the behavior pass, the arrival pass, and `pathIsBurnable`.
2. Build the Resource types, the Scenario fields, and the Resource update.
3. Build the Orders, the Order tools, and the Resource Panel.
4. Build layer 9 of the Map Shader, the Resource icons, and the 3D display of Firelines, Resources, and Drops.
5. Build the plan Score Card.
6. Add each Order to the Action Log.

Each test below runs in Lesson Mode with Firebrands off, on flat terrain unless the criterion states a slope, with the moisture values 8, 8, 8, and 100 percent.

Acceptance criteria:

1. **Hand line holds.** A hand line that crosses the grid at 30 degrees to the grid axis stops a fire in fuel 1 for 2 simulated hours.
2. **Hand crew rates.** In 1 hour, a Type 1 crew builds 191 m of line in fuel 1, and a Type 2 crew builds 84 m of line in fuel 5, each within 2 percent.
3. **Travel.** A hand crew travels 1000 m on flat ground in 769 s. On a plane with a slope of 30 percent, a hand crew travels 1000 m of horizontal distance along the fall line in 1740 s. Both times are within 2 percent.
4. **Dozer rate.** In 1 hour on flat ground in fuel 1, a dozer builds 1458 m of line, within 2 percent. The line is 2 cells wide.
5. **Dozer limit.** On a plane with a slope of 60 percent, a dozer does not move, and the Resource Panel shows "Too steep".
6. **Swath.** A retardant Drop at coverage level 4 covers a swath of 244 m by 20 m, within one cell. The coverage ratio is 1.0 in fuel 10 and 0.67 in fuel 4.
7. **Retardant stops spread.** In fuel 1, the head rate of spread is 0 in each cell with a retardant ratio of 1. A fire does not cross a swath of 20 m in 2 simulated hours.
8. **Water decay.** A water ratio of 1.0 falls to 0.37 after 1800 simulated seconds, within 0.02.
9. **Turnaround.** The second Drop of an air tanker lands no sooner than `airTankerTurnaroundMin` after the first Drop.
10. **Burnout.** A Burnout Order ignites the cells within 3 m of the line, and the crew moves at half of the travel rate, within 2 percent.
11. **Stop.** A hand crew stops when a flaming cell is within 30 m and goes on when the fire is out. A crew whose cell ignites shows "Overrun" and builds no more line.
12. **Estimate.** For a Build Fireline Order across three fuel codes, the completion time that the tool shows equals the measured completion time within 2 percent.
13. **Score.** The area saved on the Score Card equals the burned area of the Baseline Run minus the burned area of the plan.
14. **Replay.** The replay of the Action Log of a plan with five Orders gives the same fire and the same Score Card, by the limits of M12 criterion 1.
15. **Cost.** With an empty Treatment, the behavior pass and the arrival pass each cost no more than 10 percent above the M5 values.
16. **Regression.** Every acceptance test of M1 to M12 passes.

## M14: Breach and Firebrands

Build:

1. Build the breach pass and the breach display.
2. Build the Firebrand buffer, the launch, the flight, and the landing.
3. Build the probability of ignition function in HLSL and in C#.
4. Build the Firebrand display, the Spot Fire rings, the Firebrands group of the Control Panel, and the Stats HUD counts.
5. Add the Spot Fire count and the breached length to the plan Score Card.

Each test below runs in Lesson Mode on flat terrain with the Wind Solver off and the moisture values 8, 8, 8, and 100 percent. The stated wind is a uniform midflame wind toward the east. The Reference Model gives the flame lengths in the table.

| Fuel | Midflame wind | Head flame length | Flank flame length |
|---|---|---|---|
| 1 | 3 m/s | 1.65 m | 0.49 m |
| 3 | 2 m/s | 3.47 m | 1.30 m |
| 10 | 4 m/s | 2.11 m | 0.53 m |

Acceptance criteria:

1. **Head fire breaches a hand line.** Fuel 1, wind 3 m/s, Firebrands off. A hand line that crosses the grid from north to south, 150 m east of the ignition, is breached, and the fire burns east of the line.
2. **Flank fire does not.** In the same run, a hand line that crosses the grid from east to west, 40 m north of the ignition, has no breached cell after 1 simulated hour.
3. **Dozer line holds.** Fuel 1, wind 3 m/s, Firebrands off. A dozer line that crosses the grid from north to south, 150 m east of the ignition, has no breached cell after 1 simulated hour.
4. **Dozer line fails.** Fuel 3, wind 2 m/s, Firebrands off. The same dozer line is breached.
5. **Probability.** The probability of ignition function returns the 18 values of the table in `07-suppression-spotting.md`, each within 0.01, in HLSL and in C#.
6. **Spot Fire over a line.** Fuel 10, wind 4 m/s, Firebrands on with a rate of 4. A dozer line that crosses the grid from north to south, 100 m east of the ignition, has no breached cell, and at least one Spot Fire starts east of the line within 2 simulated hours.
7. **Downwind.** In the run of criterion 6, at least 90 percent of the Firebrands land east of their launch cells.
8. **Wind speed.** With fuel 10, the mean flight distance of the Firebrands at a wind of 4 m/s is larger than at a wind of 2 m/s.
9. **Retardant.** A Firebrand that lands on a cell with a retardant ratio of 1 starts a Spot Fire with a probability under 0.05.
10. **Seed.** Two runs with the same seed give the same Spot Fire cells. Two runs with different seeds give different Spot Fire cells.
11. **Full buffer.** A run with a Firebrand rate that fills the buffer holds no NaN value, and the Stats HUD shows the count of skipped Firebrands.
12. **Cost.** The firebrand update and the breach pass together cost under 0.5 ms per Tick on `south-canyon` with 139 hectares burned.
13. **Switch.** With the Firebrands switch off and an empty Treatment, every acceptance test of M1 to M13 passes.
14. **Report.** The test report states the median and the 95th percentile of the flight distance for fuel 10 at winds of 2 m/s, 4 m/s, and 8 m/s. The report is a record and has no pass limit.

**Note:** Criterion 14 gives the numbers that a reviewer needs to judge the spotting distances. If a person with fire experience finds the distances too short or too long, change `loftMin`, `loftMax`, `lifeMinS`, `lifeMaxS`, and `fallSpeed`, and record the new values in `decisions.md`.

## A Lesson With the Finished Tools

The steps below show how the five milestones work together in one class period. The steps are an example, not a requirement.

1. The instructor loads a Scenario in Lesson Mode, places Probe A in the canyon floor and Probe B in the chute, and lets the fire run for 30 simulated minutes.
2. The instructor pauses, takes a Snapshot, and makes the Map View the Main View.
3. Four teams each draw a Prediction for 1 hour ahead. "Hide other teams" keeps the teams independent.
4. The fire runs to the target time. The Score Card ranks the teams, and the class reads the Probes and the graphs to explain the misses.
5. The instructor runs the Baseline Run to 3 hours ahead and restores the Snapshot.
6. The class agrees on a plan: where the hand crews build line, where the dozer works, and where the tanker drops. The tool shows how long each Fireline takes.
7. The fire runs. The class watches whether the lines are complete in time, whether a line is breached, and where the Spot Fires start.
8. The Score Card shows the area saved. The instructor keeps the run as a Ghost Run, restores the Snapshot, and the class tries a second plan.

## Changes to Existing Documents

Claude Code must make the changes below when the related milestone starts.

| Document | Change | Milestone |
|---|---|---|
| `CLAUDE.md` | Add `06-instruction-tools.md`, `07-suppression-spotting.md`, `08-milestones-m10-m14.md`, and `roadmap.md` to the read order | M10 |
| `00-overview.md` | Add the terms of `06-instruction-tools.md` to the Terms table | M10 |
| `00-overview.md` | Add the terms of `07-suppression-spotting.md` to the Terms table. Remove "Spotting from embers" and "Suppression actions" from the list of items that are not in scope. | M13 |
| `00-overview.md` | Add the Lesson Mode schedule to the Frame Loop section | M12 |
| `01-data-layers.md` | Add the Treatment, the Ghost Run texture, and the Prediction mask to the texture registry tables. Add the `resources` object to the `scenario.json` section. | M12, M13 |
| `02-fire-spread.md` | Add the Treatment inputs to the behavior pass and the arrival pass. Add the breach pass. | M13, M14 |
| `04-visualization.md` | Add the Map View, the new Tool Bar items, the new Control Panel groups, the Probe Panel, the Graph Panel, and the Resource Panel | M10 to M13 |
| `05-milestones.md` | Add M10 to M14 to the Milestone Summary, with a reference to `08-milestones-m10-m14.md` | M10 |
| `README.md` | Add the instruction tools to "What the simulation does" | M14 |
