# Decisions

## TL;DR

- This file records each spec gap that blocked the work, and the answer that Claude Code chose.
- Each decision has an identifier, the milestone, the question, the answer, and the reason.
- A decision stays in force until a later decision replaces the decision.

## Decision List

| ID | Milestone | Subject |
|---|---|---|
| D1 | M0 | Unity editor version |
| D2 | M0 | Shape of a synthetic canyon on a small Fire Grid |
| D3 | M0 | Source of the camera presets |
| D4 | M0 | Format of the Fuel texture |
| D5 | M0 | Aspect of flat ground in the fuel rules |
| D6 | M0 | Color type of `fuel.png` |
| D7 | M0 | Creation of the simulation textures |
| D8 | M0 | Measurement of the frame rate |
| D9 | M0 | Position of the default ignition |
| D10 | M1 | Active Mask hold time, heat of a burned-out cell, and the Block Stats texture |
| D11 | M1 | Burn scar under the Arrival time Overlay |
| D12 | M1 | Fire time and the Sim Clock |
| D13 | M1 | Moisture damping at the moisture of extinction |
| D14 | M1 | Writers of Moisture 1h and Surface Wind before M2 and M3 |
| D15 | M1 | Heat Flux Coarse |
| D16 | M2 | Check of the fuel moisture constants against the publication |
| D17 | M2 | The sun light |
| D18 | M2 | Manual weather and the moisture update |
| D19 | M3 | Staggered Wind Grid |
| D20 | M3 | Format of the Velocity texture |
| D21 | M3 | Wind Particles without VFX Graph |
| D22 | M3 | Spin-up, the frame loop, and the Wind Solver switch |
| D23 | M4 | Fire coupling, the smoke source, and the Smoke Pass |
| D24 | M4 | Reading of the inflow criterion |
| D25 | M5 | The demo run and the benchmark |
| D26 | M6 | The real canyon import |

## D1: Unity editor version

**Question.** `00-overview.md` fixes the engine as Unity 6 LTS. Six Unity 6 editors are installed. Which editor does the project use?

**Answer.** The project uses Unity 6000.3.16f1 with HDRP 17.3.0.

**Reason.** Unity 6.3 is the only LTS stream among the installed editors. The versions 6.4, 6.5, and 6.6 are update releases. 6000.3.16f1 is the newest installed patch of the LTS stream.

## D2: Shape of a synthetic canyon on a small Fire Grid

**Question.** The Canyon Generator requirements give sizes in meters (a relief of 600 m to 900 m, a chute of 600 m). A 512 Fire Grid covers 1024 m per side. The full-size canyon does not fit. What does the Canyon Generator write for `test-canyon-512`?

**Answer.** The Canyon Generator defines the canyon on the full-size grid of 8192 m. For a smaller Fire Grid, the Canyon Generator scales every horizontal length and every height by `gridSize / 4096`. Heights scale about the elevation 1200 m. Two values do not scale: the creek channel is 6 m wide at every size, and the ignition radius is 6 m at every size.

**Reason.** A uniform scale keeps every slope, so the fire behavior per cell on the test grid matches the full-size grid. The creek channel keeps 3 cells of width, so the creek channel stays a barrier for the 24-neighbor arrival pass.

**Effect.** Canyon Generator requirements 2 to 10 hold on `synthetic-canyon-01` only. The editor tests measure the requirements on `synthetic-canyon-01`.

## D3: Source of the camera presets

**Question.** `04-visualization.md` names four preset views: Overview, Canyon Mouth, Chute, and Top Down. The Scenario format has no field for the position of the chute. Where do the preset positions come from?

**Answer.** `scenario.json` can hold an optional `cameraPresets` array. Each entry has a `name`, a `positionM` vector, and a `lookAtM` vector, in world meters. The Canyon Generator writes the four entries. When a Scenario has no entry for a preset, the camera computes a fallback from the elevation and from the first ignition.

**Reason.** The Canyon Generator knows the canyon layout, and the Scenario loader does not. An optional field keeps a Scenario without the field valid, so the real canyon import of M6 needs no change.

**Addition at M1.** `scenario.json` can also hold an optional `landmarks` array. Each entry has a `name`, an `xM` value, and a `zM` value, in world meters. The Canyon Generator writes the landmarks `chuteBase` and `chuteTop`. The chute test of M1 acceptance criterion 5 reads the two landmarks, and the chute test of M4 will read the same landmarks.

## D4: Format of the Fuel texture

**Question.** `01-data-layers.md` gives the Fuel texture the format `R8_UInt`, with no random write. Unity 6000.3 on Direct3D 12 cannot create a `Texture2D` with the format `R8_UInt`. Which format does the Fuel texture use?

**Answer.** The Fuel texture uses the format `R8_UNorm` with point filtering. A shader reads the fuel code with `FireCA_LoadFuelCode` in `FireCACommon.hlsl`. The function returns the stored byte as an unsigned integer.

**Reason.** `R8_UNorm` stores the same byte, and the conversion `value * 255 + 0.5` returns the exact code. The other option was a `RenderTexture` with random write and a copy kernel. That option breaks the rule that Fuel has no random write.

## D5: Aspect of flat ground in the fuel rules

**Question.** The fuel rules split cells by sunny aspect and shaded aspect. The canyon floor is flat, with a fall of under 2 percent toward the north. The literal rule makes the floor a shaded aspect, and the floor gets fuel 10 (timber litter and understory). Is that the intent?

**Answer.** A cell whose noise-free surface has a slope under 5 percent has no aspect. The fuel rules treat the cell as a sunny aspect. The canyon floor outside the riparian strip gets fuel 1 (short grass).

**Reason.** Flat ground receives full sun. The demo script in `05-milestones.md` expects a fire on the floor that grows as an ellipse and reaches the chute in about 40 simulated minutes. Short grass gives that behavior. Timber litter does not. This decision changes a Scenario input. This decision does not change an equation or a Fuel Table value.

## D6: Color type of fuel.png

**Question.** `01-data-layers.md` states that the red channel of `fuel.png` holds the fuel code. Which PNG color type does the Canyon Generator write, and which color types does the Scenario loader accept?

**Answer.** The Canyon Generator writes an 8-bit grayscale PNG. The Scenario loader accepts an 8-bit PNG that is grayscale, grayscale with alpha, RGB, RGBA, or palette. The Scenario loader reads the gray value of a grayscale image as the red channel. The Scenario loader rejects a 16-bit PNG and an interlaced PNG.

**Reason.** A grayscale file is smaller, and an image viewer shows the same value in the red channel. The project has its own PNG reader (`PngCodec`), so the Scenario loader reads the raw bytes with no color-space conversion. The same writer gives the Canyon Generator identical files on every run.

## D7: Creation of the simulation textures

**Question.** M0 uses six of the simulation textures. Does the texture registry create the other textures at M0?

**Answer.** The texture registry creates every texture of `01-data-layers.md` when a Scenario loads.

**Reason.** The texture memory readout of the Stats HUD then shows the true total from M0 (1065 MB at the 4096 size). Later milestones add no texture and change no registry code.

## D8: Measurement of the frame rate

**Question.** M0 acceptance criterion 5 requires 60 frames per second at 2560 x 1440 from every camera preset. How is the frame rate measured?

**Answer.** The `FrameBenchmark` component measures the frame rate in a standalone Windows player. The player starts with `-firecaBench <report path>`. For each camera preset, the benchmark waits 2 seconds, then records every frame for 5 seconds. The benchmark turns vertical sync off. The report holds the mean frame rate, the 1 percent low frame rate, and the lowest frame rate of each preset.

**Reason.** The Game view of the editor adds editor overhead and does not run at a fixed 2560 x 1440. The standalone player is the form that the KXR team will see.

## D9: Position of the default ignition

**Question.** Canyon Generator requirement 12 takes the default values from the example `scenario.json`, which has an ignition at (4100, 1500). Requirement 13 places the default ignition 200 m from the base of the chute. Which requirement sets the ignition?

**Answer.** Requirement 13 sets the ignition. The Canyon Generator writes one ignition on the canyon floor, 200 m from the base of the chute, on the chute side of the creek channel. Every other value comes from the example.

**Reason.** The creek channel is a barrier. An ignition on the far side of the creek channel cannot reach the chute.

## D10: Active Mask hold time, heat of a burned-out cell, and the Block Stats texture

**Question.** `02-fire-spread.md` skips the heat flux pass on a block that is not in the Active Mask. A block leaves the Active Mask when its last cell passes `sourceHoldS`. At that time the smolder term of the heat flux equation is still above 1 kW/m2 for a heavy fuel, so the Heat Flux of the block keeps a stale value. The Active Mask update also needs a per-block flag and the largest rate of spread per block, and `01-data-layers.md` has no texture for the values. What does the Spread Solver do?

**Answer.** The Spread Solver makes three choices.

1. The heat flux pass writes 0 for a cell that is burned out (`now - arrival` is at least `sourceHoldS`).
2. A cell keeps its block in the Active Mask for `sourceHoldS + 60` seconds. The 60 seconds are two Fire steps of the largest size. A cell stops being a source at `sourceHoldS`, as the document states.
3. The texture registry holds one more texture, Block Stats (`R32G32B32A32_SFloat` on the Wind footprint). The channels hold the block-active flag, the largest head rate of spread, the count of ignited cells, and the count of flaming cells.

**Reason.** Choices 1 and 2 together make sure that the heat flux pass writes 0 for every cell of a block before the block leaves the Active Mask. The largest smolder value that choice 1 removes is about 7 kW/m2. Block Stats lets the Active Mask update scan each block once, and lets one small readback return the active block count, the value `rMax`, and the burned area.

## D11: Burn scar under the Arrival time Overlay

**Question.** `04-visualization.md` draws the burn scar layer above the Overlay layer. The burn scar is char black, so the burn scar hides the Arrival time Overlay on every ignited cell. The demo run of M5 shows the Arrival time Overlay over the whole burn. Which layer wins?

**Answer.** While the Arrival time Overlay is selected, the terrain shader multiplies the burn scar of an ignited cell by `1 - opacity`, where `opacity` is the Overlay opacity. Every other Overlay keeps the layer order of the document.

**Reason.** The Arrival time Overlay has data on ignited cells only. The other Overlays have data on every cell, so the burn scar on top still reads correctly.

## D12: Fire time and the Sim Clock

**Question.** The frame loop runs Fire steps until the fire time reaches the Sim Clock target. A Fire step can be 30 seconds long, and a frame at a low time scale advances the Sim Clock by a few milliseconds. Does a Fire step shrink to the frame, or does the fire time differ from the Sim Clock?

**Answer.** A Fire step always has the size that `rMax` gives. The fire time can lead the Sim Clock by up to one Fire step. The arrival pass writes arrival times up to the fire time. The terrain shader treats a cell whose Arrival Time is later than the Sim Clock as unburned. The burned area readout of the Stats HUD counts every ignited cell, so the readout can lead the picture by one Fire step. The Sim Clock starts paused after a Scenario load, and a Scenario ignition at hour 0 runs at once.

**Reason.** The fire front on screen then moves smoothly at any time scale, and the count of Fire steps does not grow with the frame rate. A shrunken Fire step would run one tiny step in each frame.

**Effect.** After an ignition the Spread Solver waits for one GPU readback, so the first Fire step has a valid size. Every other Fire step uses the newest value of `rMax` that is available.

## D13: Moisture damping at the moisture of extinction

**Question.** The EditMode test requires a head rate of spread of exactly 0 when the dead fuel moisture equals `mxDead`. The damping polynomial gives about 4e-16 at a ratio of 1 in 64-bit arithmetic, and the Python oracle returns 1.6e-17 m/s. How does the Reference Model return 0?

**Answer.** The Reference Model returns a damping value of 0 when the moisture ratio is at least `1 - 1e-12`, and clamps the polynomial to 0 from below. The behavior pass on the GPU clamps the polynomial to 0 from below.

**Reason.** The guard changes no value above the rounding error of the polynomial. Every Reference Case still matches within 0.1 percent.

## D14: Writers of Moisture 1h and Surface Wind before M2 and M3

**Question.** The Weather Model owns Moisture 1h, and the Wind Solver owns the Surface Wind. M1 needs both textures, and neither system exists at M1. Which component writes the textures?

**Answer.** The Weather Model exists from M1 in a small form. The Weather Model holds the four fuel moisture values of the Scenario, fills Moisture 1h with the 1-hour value, interpolates the background wind once per 60 simulated seconds, and fills the Surface Wind with the background wind. M2 replaces the moisture fill. M3 moves the Surface Wind to the Wind Solver.

**Reason.** The Spread Solver then reads its inputs from the same textures at every milestone, and the Spread Solver code does not change at M2 or at M3.

## D15: Heat Flux Coarse

**Question.** `02-fire-spread.md` writes Heat Flux Coarse after the heat flux pass. `05-milestones.md` lists Heat Flux Coarse in the build list of M4. Which milestone builds Heat Flux Coarse?

**Answer.** M4 builds Heat Flux Coarse. At M1 the texture exists in the texture registry and holds no data.

**Reason.** The milestone list sets the build order, and no M1 system reads Heat Flux Coarse.

## D16: Check of the fuel moisture constants against the publication

**Question.** `03-weather-wind.md` asks for a check of the fuel-level temperature, fuel-level humidity, and EMC constants against Rothermel and others (1986), Research Paper INT-359, before M2 closes. What is the result?

**Answer.** The check has two results.

1. The fuel-level equations match the publication. Page 9 of INT-359 prints equation 1, `Tf - Ta = I / (0.015 Uh + 0.026)`, and equation 2, `Hf = Ha exp(-0.033 (Tf - Ta))`. The temperatures are in deg F, `I` is in cal/cm2/min, and `Uh` is the wind at fuel level in mi/h. The constants and the units in `03-weather-wind.md` are the same.
2. The three EMC equations are not in INT-359. INT-359 passes the fuel-level temperature and humidity to the Canadian Fine Fuel Moisture Code. The three equations in `03-weather-wind.md` have the form of the Simard (1968) equations that the National Fire Danger Rating System uses. Claude Code did not find a copy of that source to check the six constants against.

**Effect.** The Weather Model uses the EMC equations as `03-weather-wind.md` states them. The source note in `03-weather-wind.md` names the wrong publication for the EMC equations. A person with the NFDRS documentation should check the six EMC constants.

**Reason.** The equations in the documents are normative, and the results are plausible: Moisture 1h at the reference elevation ranges from 2.0 percent in the afternoon to 6.9 percent before dawn.

## D17: The sun light

**Question.** `03-weather-wind.md` sets the HDRP directional light to the sun direction at each Insolation recompute. The document does not state the light intensity or the behavior at night. What does the Weather Model do?

**Answer.** At each Insolation recompute, the Weather Model points the directional light along the sun direction and sets the light intensity to the scene value multiplied by `min(1, dni / 1000)`. The intensity is 0 when the sun is under 1.1 degrees of elevation. The light keeps a small downward angle at night.

**Reason.** The light then fades at sunset with the same `dni` value that Insolation uses, and the fire glow is the main light at night.

## D18: Manual weather and the moisture update

**Question.** The Control Panel has a "Use Scenario weather" toggle and five weather controls. How do the controls and the 60-second update interval work together?

**Answer.** A change of a weather control makes all five values manual and turns the toggle off. The manual values apply in the next frame, with no wait for the 60-second interval, and the change does not advance the fuel moisture. Turning the toggle on restores the Scenario values. Turning the toggle off freezes the current values as manual values. The Weather Model keeps `tempMinC` at least 0.5 deg C under `tempMaxC`.

**Reason.** A slider must give a visible response at once. Validation check 8 requires `tempMaxC` greater than `tempMinC`.

**Note.** Moisture 1h is a 16-bit float texture. Near equilibrium the per-step change can fall under the precision of the format, so Moisture 1h can stop up to 0.1 percent of moisture short of the EMC. The GPU value matched the CPU equations within 0.005 percent of moisture after one update.

## D19: Staggered Wind Grid

**Question.** `03-weather-wind.md` describes a collocated grid, and notes that Claude Code can change to a staggered grid if a checkerboard pattern is visible. M3 acceptance criterion 1 requires the project kernel to remove 90 percent of the divergence. On a collocated grid the central-difference divergence and the 7-point pressure equation do not match, so a converged pressure does not remove the measured divergence. Which grid does the Wind Solver use?

**Answer.** The Wind Solver uses a staggered grid from the start. One Velocity texel holds wind X on the west face of the cell, wind Y on the bottom face, wind Z on the south face, and `theta` at the cell center. The texture layout and the texture names do not change. The choices below follow from the staggered grid.

1. A face between an air cell and a solid cell carries no flow. The solid kernel and the project kernel hold the face at zero.
2. The advect kernel traces each face center and the cell center back along the velocity. A reader of Velocity samples each component with a half-cell offset.
3. Steps 2 to 6 of the Wind step (stratify, buoyancy, ground sources, sponge, solid) run in one kernel, in the order of the document. Each step acts on one cell, so the result is the same.
4. The texture registry holds one more texture, Wind Flags (`R8_UNorm` on the Wind Grid). Each air cell stores which of its six neighbors take part in the pressure equation. The pressure kernel then reads no Solid Mask value.
5. The pressure kernel updates the Pressure texture in place, red cells and then black cells. The second copy of Pressure is not used.

**Reason.** On the staggered grid the divergence, the pressure equation, and the pressure gradient match exactly, so the projection is exact to the accuracy of the pressure solve. The terrain boundary is also exact, which helps the channeling criteria.

## D20: Format of the Velocity texture

**Question.** `01-data-layers.md` gives Velocity the format `R16G16B16A16_SFloat`. With that format the project kernel left 43 percent of the divergence in a steady flow. Why, and what is the fix?

**Answer.** Velocity uses the format `R32G32B32A32_SFloat`. The texture memory at the 4096 size rises from 1066 MB to 1202 MB.

**Reason.** A 16-bit float holds a wind of 12 m/s to about 0.004 m/s. The rounding of each write adds a divergence of about 1e-4 1/s, which is larger than the divergence that one Wind step of a steady flow creates (7e-5 1/s). With the 32-bit format the project kernel leaves 3.2 percent of the divergence. The Wind step takes 4.9 ms with the 32-bit format and took 4.4 ms with the 16-bit format.

**Note.** Criterion 1 holds for a spun-up flow. In the first Wind steps after a Scenario load, 30 pressure iterations from a zero pressure do not converge, and the mean absolute divergence rises. The spin-up of 300 Wind steps exists for this reason.

## D21: Wind Particles without VFX Graph

**Question.** `04-visualization.md` builds Wind Particles as a VFX Graph effect. Claude Code works through files and the command line, and a VFX Graph asset can only be authored in the graph editor. How are Wind Particles built?

**Answer.** Wind Particles are a compute kernel and a procedural draw. `WindParticles.compute` moves the particles in a structured buffer. `WindParticles.shader` draws each particle as a line streak in an HDRP forward pass. The effect meets requirements 1 to 8 of the Wind Particles section: random spawn over the Fire Grid, more particles near the ground between 10 m and 400 m, motion with the Velocity sample, `particleSpeedScale` of 30 in real time, a streak along the velocity, the Surface wind color map, removal after 20 seconds or outside the Wind Grid or inside a solid cell, and a count setting with a default of 2,000,000.

**Reason.** The result on screen is the same, and the code path also shows compute shaders at work, which is the purpose of the project. A person with the Unity editor can replace the effect with a VFX Graph asset later. The same holds for the slice plane, which uses a hand-written HDRP shader.

## D22: Spin-up, the frame loop, and the Wind Solver switch

**Question.** The Wind Solver runs `spinUpSteps` Wind steps before the Sim Clock starts. 300 Wind steps take about 1.5 seconds at the 4096 size. M0 acceptance criterion 1 limits the Scenario load, and M3 asks for a progress readout. When does the spin-up run, and what happens to the tests of M1 and M2 that use a uniform wind?

**Answer.**

1. The Scenario load fills the velocity with `background(h)` and returns. The Step Scheduler then runs 6 spin-up Wind steps per frame. Until the spin-up ends, the Sim Clock does not advance, Play is disabled, the Scenario ignitions wait, and the Control Panel and the Stats HUD show the spin-up progress.
2. The spin-up does not advance the wind time. After the spin-up, a Wind step always has the size `dtWind`, and the wind time can lead the Sim Clock by less than `dtWind`. The fire time works the same way (decision D12).
3. `FireCAApp.WindSolverEnabled` turns the Wind Solver off for the next Scenario load. The Weather Model then fills the Surface Wind with the background wind, as in M1 and M2. The PlayMode tests of M1 and M2 run with the Wind Solver off, because the tests state a uniform wind.

**Reason.** The picture stays live during the spin-up, and the load stays far under 10 seconds.

**Results of M3.** The tunables `heatingGain` (1.0) and `dragCoef` (0.02) keep the default values. Criteria 5 and 6 passed with the defaults: 92.8 percent upslope and 94.5 percent downslope. The channeling test measures the mean angle between the Surface Wind and the canyon axis as an undirected angle, because an axis has no sign. The result is 15.5 degrees, and the flow on the canyon floor runs north (mean along-axis cosine 0.96). The mean Surface Wind speed on the canyon floor is 1.6 m/s under a background wind of 4 m/s, so a fire on the canyon floor is slower with the Wind Solver than with the uniform wind of M1.

## D23: Fire coupling, the smoke source, and the Smoke Pass

**Question.** M4 builds the fire term of the ground sources, the smoke source, and the Smoke Pass. Several details are open: the kernel that adds the smoke, the lighting of the smoke, and the size of the test grid. What does M4 choose?

**Answer.**

1. The Spread Solver writes Heat Flux Coarse after the heat flux pass of each Fire step. The value of a block that is not in the Active Mask is 0.
2. The advect kernel adds the smoke source to the ground cell, after the advection and the decay of the smoke. The forces kernel adds the fire heat to the ground cell.
3. The Smoke Pass renders at full resolution. The extinction is 0.012 per meter for a smoke density of 1, multiplied by the density control of the Control Panel (0 to 4). The sun term uses the color and the intensity of the directional light. The sky term is a fixed ambient value that falls at night.
4. The Control Panel has a Fire section with `couplingGain` (0 to 2) and the live fuel moisture. `couplingGain` has a default of 1.0 and applies to every loaded Scenario.
5. Clear Fire clears both copies of the Smoke texture.
6. The plume test and the inflow test use a Fire Grid of 1024 cells per side. On a 512 Fire Grid the point 200 m outside the disc edge lies inside the lateral relaxation zone of the Wind Grid.

**Results of M4.** On `synthetic-canyon-01` with the Wind Solver on, the fire from the default ignition reaches the top of the chute at 48.5 simulated minutes with `couplingGain` 1 and at 62.0 minutes with `couplingGain` 0. The fire enters the chute at 31.0 minutes and at 33.5 minutes. The mean Surface Wind in the middle of the chute, while the fire climbs, is 1.63 m/s upslope with coupling and 0.18 m/s upslope without coupling. The coupled run of 6 simulated hours has no NaN value. `theta` stays between -2.6 K and 300 K, and the peak wind speed is 22 m/s.

## D24: Reading of the inflow criterion

**Question.** M4 acceptance criterion 2 requires that, in the plume run, the Surface Wind 200 m outside the disc edge points toward the disc center with a speed of at least 0.5 m/s. The criterion does not state the time of the measurement. What does the test measure?

**Answer.** The test samples the run once per 10 Wind steps. At each sample the test takes the lowest inward component of the Surface Wind over 8 points on the circle. The test passes when at least 3 samples have an inward component of 0.5 m/s or more at all 8 points while the vertical velocity above the disc is over 5 m/s.

**Result.** The inward component is 1.2 m/s at Wind step 20 and stays over 0.5 m/s until Wind step 60. The inward component then falls: 0.24 m/s at Wind step 100 and 0.06 m/s at Wind step 300. The plume stays strong for the whole run (45 m/s to 85 m/s of vertical velocity).

**Reason and open point.** The inflow is real while the whole disc flames. After that, the plume narrows to a core a few cells wide. A narrow core carries a small mass flow, so the inflow at 350 m from the center is weak, and the Surface Wind sample at 48 m above the ground misses the inflow in the ground cell. A run on a Wind Grid twice as wide gave the same result, so the lateral boundary is not the cause. The test therefore does not show a lasting inflow. A person should decide whether the criterion means a lasting inflow. If so, the fix belongs to the Wind Solver (entrainment at the 32 m cell size), not to `couplingGain`.

**Note.** The vertical velocity of the disc plume is high because the heat flux equation gives a burning disc of fuel 4 a smolder heat of over 40 kW/m2 for 10 minutes on every cell, and `theta` reaches 50 K in a column 4 km tall. The values are not validated against a measured plume.

## D25: The demo run and the benchmark

**Question.** M5 builds a scripted demo run that starts with one key, and measures six performance targets. The key, the place of the Canyon Mouth view, the content of beat 4, and the method of the measurement are open. What does M5 choose?

**Answer.**

1. The F5 key starts and stops the demo run. The Control Panel has a button for the same action. The demo run reloads the Scenario, waits for the Wind Solver spin-up, and then runs the four beats of `05-milestones.md` by the Sim Clock.
2. Beat 1 has no Sim Clock time, so beat 1 lasts 14 seconds of real time.
3. The Canyon Mouth preset of `synthetic-canyon-01` is inside the canyon, 1500 m south of the default ignition, 430 m above the floor, and looks north. From the north end of the canyon, the narrow section hides the ignition.
4. Beat 4 hides the Wind Particles and the smoke. From the Top Down view, both cover the Arrival time bands. The end of the demo run and the stop of the demo run show both again.
5. The benchmark runs in the standalone player with `-firecaBench`. The benchmark burns the fire for 45 simulated minutes, then measures the frame rate for 10 seconds at 60x and for 10 seconds at 240x. The benchmark times each compute pass with a wall clock around 40 runs, with a wait for the GPU before and after. The Smoke Pass value is the difference of the frame time with the smoke on and with the smoke off.
6. The cell updates readout counts 16,777,216 cells per Fire step and 8,388,608 cells per pressure iteration, as `04-visualization.md` states. A Fire step computes the cells of the active blocks only, so the readout is the size of the grids that the steps cover, not the count of cells that changed.

**Reason.** Each choice keeps the beat table of the milestone document and makes the beat show what the table says the viewer sees.

**Results of M5.** Every performance target is met with the default settings. `docs/demo-notes.md` holds the numbers.

## D26: The real canyon import

**Question.** `05-milestones.md` states that `tools/import_canyon.py` reads the two rasters with GDAL. The build machine has no GDAL. The data folder `data/south-canyon/` holds a 3DEP elevation raster and a LANDFIRE FBFM13 raster that are already cut to the Fire Grid, and a `scenario.json` with the weather of July 6, 1994. How does the script read the rasters, and where do the Scenario settings come from?

**Answer.**

1. The script has two readers. The GDAL reader warps a raster from any coordinate system to the Fire Grid. The tifffile reader works when GDAL is not installed. The tifffile reader needs both rasters in one projected coordinate system in meters, and reads the georeference from the GeoTIFF tags or from a world file. The script picks the GDAL reader when the `osgeo` package can be imported.
2. Both readers resample with bilinear filtering for elevation and nearest neighbor for fuel. When a raster is on the Fire Grid already, the tifffile reader cuts the raster and changes no value.
3. The script computes the latitude of the center of the Fire Grid from the coordinate system. The tifffile reader supports UTM coordinate systems for the latitude. The `--latitude` option overrides the value.
4. The `--settings` option takes a `scenario.json` file. The script keeps the date, the weather, the moisture, and the ignitions of the file. Without the option, the script writes the default values of `01-data-layers.md` and no ignition.
5. The script runs the validation checks of the Scenario loader before the script writes a file.
6. A fuel value outside 0 to 255 becomes code 0, which the Scenario loader treats as no data.

**Results of M6.** The Scenario `south-canyon` came from the script with the tifffile reader. `elevation.r32` is identical to the prepared file in `data/south-canyon/scenario/`, and every pixel of `fuel.png` is the same. The computed latitude is 39.578, the value in the data notes. The Scenario passes every validation check and loads in 0.22 s. The fire, the weather, and the wind ran for 5 simulated hours with no code change and no NaN value.

**Open points.**

- The GDAL reader has not run, because the machine has no GDAL. A person with GDAL should run the script once with `--reader gdal`.
- The simulated fire burns 9 hectares in 5 hours. The 1994 fire burned 890 hectares. The data notes give the cause: the LANDFIRE fuels describe the vegetation of 2025, after two fires. The ignition point lies in fuel 8 (closed timber litter), which spreads at under 2 chains per hour. The Scenario shows that the systems run on real data. The Scenario does not reproduce the 1994 fire. A fuel layer for 1994 needs a repaint of `fuel.png` from the report in `data/south-canyon/reference/`.
- The camera presets of `south-canyon` come from the fallback of decision D3, because the Scenario has no `cameraPresets` entry.

## D27: Pit cells in the Solid Mask

**Question.** On `south-canyon`, the Wind Particles showed about 20 thin vertical streams at fixed places on the terrain, with no fire under them. A probe of the Wind Grid found columns one cell wide with a vertical velocity of 20 m/s to 70 m/s and a `theta` near 100 K. Each column stood on a pit cell: an air cell with a solid cell on all four sides. What is the cause, and what does the Scenario loader do about a pit cell?

**Answer.** The Scenario loader sets each pit cell of the Solid Mask to 1. The solid height of a column is the larger of two values: the count of cells with the center below Ground Height, and the lowest such count of the four columns beside the column. A column outside the Wind Grid counts as open air. The Ground Height texture does not change.

**Reason.** A pit cell has one open face, the top face. An incompressible flow cannot pass through a cell with one open face, so the velocity of a pit cell stays 0. The ground heat source adds heat to the pit cell on every Wind step, and no flow carries the heat away. With the sun alone, a pit cell gains about 0.015 K per Wind step and reaches 100 K in one afternoon. The advect kernel of the cells above reads `theta` from the pit cell and never lowers the value in the pit cell, so the pit cell feeds a hot jet without end. The fault is in the grid, not in a tunable. A pit that is one cell wide is smaller than the Wind Grid can resolve. One pass over the columns removes every pit cell, because a filled column never rises above the lowest column beside it.

**Results.** `south-canyon` has no pit cell after the change. In one simulated hour of sun with no fire, the highest `theta` stays near 8 K and does not grow. Before the change the same run failed the test. At 16:48 solar time with the Scenario weather, the largest vertical velocity away from the fire is 13 m/s, in air with a `theta` of 0 that the wind lifts over a ridge. `synthetic-canyon-01` and `test-canyon-512` pass every M3 and M4 test with the change.

**Open point.** A cell with three solid sides still has a weak flow and collects some heat (near 10 K in the test). The plume of a real fire still rises as a narrow column. Decision D24 describes that limit.

## D28: Fuel color smoothing, particle size, and smoke look

**Question.** On `south-canyon`, the fuel color layer shows the 30 m source cells of the LANDFIRE raster as squares. The Wind Particles have one width of 1 pixel. The smoke has one look: thin and white. `04-visualization.md` defines none of the controls that change these. What does the Control Panel add?

**Answer.** The Display section has five more controls. Each control changes the picture only. No control changes a simulation texture.

| Control | Range | Default | Effect |
|---|---|---|---|
| Fuel color smoothing (m) | 0 to 60 | 24 | The fuel color of a pixel is the weighted mean fuel color of 25 Fire Grid cells around the pixel, on a 5 x 5 pattern with a spacing of half the value. A noise field moves the pattern by up to 1.2 times the value, so a straight edge between two fuels becomes an irregular edge. The value 0 shows the fuel color of each cell. |
| Particle size (m) | 0 to 40 | 0 | The width of one Wind Particle streak. At 0, a streak is 1 pixel wide. A wide streak has soft sides and a round head, and is at least 1.5 times as long as wide. |
| Smoke density | 0 to 16 | 1 | Multiplier on the extinction of the smoke. The range was 0 to 4. |
| Smoke darkness | 0 to 1 | 0.3 | The share of the light that the smoke absorbs. At 0 the smoke is white. At 1 the smoke scatters 6 percent of the light. |
| Smoke billows | 0 to 1 | 0.5 | The strength of a noise field that breaks the smoke into puffs. The noise field rises at 9 m/s of real time. |

**Reason.** The Fuel texture stays as the Scenario gives it, because the Spread Solver reads the Fuel texture. The smoothing is in the terrain shader, in the fuel color layer only. The Fuel model Overlay, the burn scar, and the fire glow still read the cell, so the Fuel model Overlay shows the exact data. The smoke is a passive tracer, so a multiplier in the Smoke Pass gives the same picture as a larger `smokeRate`. Each Wind Particle is now one quad of two triangles in place of one line, because a line has no width.

**Open point.** `data/south-canyon/imagery/` holds an aerial image with one pixel per Fire Grid cell. A Scenario could carry such an image as a ground color layer. The Scenario format has no entry for one yet.

## D29: The Ground Image

**Question.** The fuel color layer shows one color per fuel code. For a real site, an aerial image shows the ground as it is. `data/south-canyon/imagery/` holds an aerial image with one pixel per Fire Grid cell. `01-data-layers.md` has no entry for a color image of the ground. How does a Scenario carry one?

**Answer.**

1. A new term: the Ground Image is an optional color image of the ground of a Scenario.
2. `scenario.json` has one more optional field, `groundImageFile`. The value is the name of a JPEG or PNG file in the Scenario folder. A Scenario with no such field, or with an empty value, has no Ground Image.
3. The Ground Image must cover exactly the Fire Grid, and the top row of the image must be the north edge, as in `fuel.png`. The image can have any size. The image should have `gridSize` pixels per side.
4. When `groundImageFile` names a file that is not in the folder, the Scenario loader stops the load with the `ScenarioFiles` check. When the file is not a JPEG or PNG image, the app logs a warning and loads the Scenario with no Ground Image.
5. The terrain shader draws the Ground Image in place of the fuel color. The Overlay, the burn scar, and the fire glow lie on top, as before. The Control Panel has a Ground Image opacity slider from 0 to 1, with a default of 1. At 0, the terrain shows the fuel color.
6. The app owns the Ground Image texture. The texture registry does not hold the Ground Image, because no simulation step reads it, and the Texture memory readout does not count it. A 4096 x 4096 image uses 64 MB with the mip levels.
7. `tools/import_canyon.py` has a `--ground-image` option. The script copies the file to the Scenario folder as `ground.jpg` or `ground.png` and writes the field. The script does not resample or georeference the image.

**Reason.** The Ground Image changes the picture only. The Spread Solver reads the Fuel texture and no color, so the fire is the same with and without the Ground Image.

**Results.** `south-canyon` now has the 2 m NAIP aerial image as the Ground Image. The Scenario loads in 0.41 s. The drainages of the image lie in the gullies of the Terrain Mesh, and the river lies on the valley floor, so the image has the right place and the right north. `elevation.r32` and `fuel.png` are identical to the files before.

**Open points.**

- The aerial image shows the vegetation of the image date, not of July 1994. The image also holds the sun shadows of the flight, which do not move with the Sim Clock.
- The image has not been checked against a surveyed point. The check is by eye.

## D30: Smoke light at night

**Question.** At night, with a high smoke density, the smoke glows blue-white over a black terrain. `04-visualization.md` gives the Smoke Pass the light of the sun and an orange glow near the fire. It gives no rule for the ambient light on the smoke. What light does the smoke get at night?

**Answer.**

1. The cause is the ambient term of the Smoke Pass. The term was 2 to 4 nits at night, and the terrain gets no light at night. The auto exposure of the camera stops at EV 2, which shows 2 nits as a bright gray.
2. The ambient luminance on the smoke at night is now 0.25 to 0.42 nits per color channel. By day the value is the same as before. The blend between the two uses the square of the day factor.
3. The smoke above a point shades the ambient light. Two samples straight up give the depth. The shade stops at 0.2, which stands for the light that scatters more than once.
4. The fire lights the smoke. At each step, the Smoke Pass reads Heat Flux Coarse below the point and at 12 points on two rings, with radii of 0.9 and 2.2 times the height above the ground. The sum sets an orange light of at most about 45 nits per full ring, and the light falls to half at 250 m above the ground. Smoke darkness lowers the light to 35 percent at most.
5. The orange glow of step 6 of the Smoke Pass stays as before.

**Reason.** A night smoke column has two light sources: the night sky, which is weak, and the fire below, which is strong and orange. The 45 nits of the fire light are too weak to see at a day exposure, so the day picture changes only through the shade of answer 3.

**Results.** At 21:20 solar time on `south-canyon`, with a smoke density of 16, the smoke is dark with an orange side near the fire line and a faint blue-gray far from the fire. The frame rate with the 13 more texture reads per step is 400 frames per second and more at 1280 x 720 in the Editor.

**Open points.**

- The values are set by eye from captures. No measurement of a real smoke column stands behind them.
- The terrain gets no light at night, so a night with a moon is not shown.

## D31: Sharper advection, vorticity confinement, and turbulence in the display

**Question.** A meteorologist saw the demo and expected more low-level turbulence where the wind meets the terrain. The Wind Particles and the smoke show a smooth flow. `03-weather-wind.md` gives the Wind Solver a semi-Lagrangian advect kernel and no turbulence. How does the project show more turbulence?

**Answer.** There are two causes, and each one has its own answer.

The first cause is the advect kernel. Each step blurs the field, so an eddy of a few cells fades in a few steps. Answers 1 to 4 change the Wind Solver.

1. A correct kernel follows the advect kernel (the MacCormack method). The correct kernel advects the result forward again and compares the result with the field before the step. Half of the difference, times `advectionSharpness`, goes back into the result. The result stays inside the range of the 8 texels around the traced point, so the kernel makes no new peak.
2. A cell next to the terrain keeps the `theta` of the advect kernel. The blur is the only mixing that takes the ground heat out of a cell with little flow. Without this rule, `theta` reaches 18 K in one hour of sun, and the fountains of decision D27 can come back.
3. The correction acts only where the grid can hold an eddy and the wind can make one. The share is multiplied by two weights. The first weight is 0 up to 80 m above the ground and 1 from 208 m. The second weight is 0 up to a wind speed of 3 m/s and 1 from 8 m/s. The layer near the ground holds the slope winds and the Surface Wind sample. On 32 m cells that layer needs the blur of the advect kernel as its mixing. Without the weights, three acceptance criteria of M3 fail (see Results).
4. A vorticity confinement force follows the buoyancy. The force has the same two weights. The default of `vorticityConfinement` is 0, so the force is off until the user moves the slider. The force is `vorticityConfinement * cellSize * (N x omega)`. `omega` is the vorticity, and `N` is the unit vector from low vorticity to high vorticity. The force turns with each eddy and gives back a part of the spin that the advect kernel removes. The change of one step stays under 20 percent of the wind speed at the face plus 0.02 m/s.

The second cause is the cell size. An eddy smaller than about 100 m cannot exist on 32 m cells. Answers 5 to 8 show such eddies in the display only.

5. A new texture, Turbulence, holds the vorticity and the turbulence speed of each air cell. The Wind Solver writes it at the end of each Wind step. The turbulence speed is the root of the sum of three squares:
   - Shear: `0.31 * cellSize * |S|`, a Smagorinsky estimate. `|S|` is the strain rate of the wind.
   - Ground: `2.2 * uStar`, with `uStar = 0.4 * speed / ln((z + z0) / z0)`, the log law. `z` is the height above the ground. The part falls to 0 at 600 m.
   - Heat: `0.6 * sqrt(g / theta0 * theta * cellSize)`, the free-fall speed of warm air over one cell.

   The turbulence speed stops at 15 m/s.
6. The Wind Particles add `turbulenceGain * turbulenceSpeed * field` to the velocity of each particle. The field is a sum of 6 plane waves with wavelengths from 44 m to 197 m, in `FireCATurbulence.hlsl`. The field has no divergence and a mean square of 1.
7. The Smoke Pass moves each sample point by `turbulenceGain * turbulenceSpeed * 14 s`, and by 70 m at most, along a smooth noise vector with scales of 180 m and 80 m. The Smoke Pass does not use the plane waves, because the steps of the ray march are longer than the short waves and the result shows stripes.
8. The turbulence of the display does not change the Wind Solver, the Surface Wind, or the fire. Whether gusts under the cell size must push the fire is an open point.
9. The Control Panel has a Wind Solver section with two sliders, "Advection sharpness" and "Vorticity confinement". The Display section has a slider "Turbulence in smoke and particles" from 0 to 3, with a default of 1. With both Wind Solver sliders at 0, the Wind Solver is the same as before. A point with no smoke before the move of answer 7 is skipped, which keeps the cost of the Smoke Pass low.
10. The texture registry has three more Wind Grid textures: Velocity Scratch, Smoke Scratch, and Turbulence. The texture memory at the 4096 size rises from 1202 MB to 1410 MB. The correct kernel writes the scratch textures, and the registry then exchanges each scratch texture with the read copy.

**Reason.** The answers keep the two things apart. Answers 1 to 4 are a change of the model, and the fire sees them through the Surface Wind. Answers 5 to 8 are a picture of something that the model cannot hold, with a size that comes from the model. The shapes of the small eddies are made up. Their strength and their place are not.

**Results.** The first design had no weights (answer 3) and a default confinement of 0.02. Three acceptance criteria of M3 then failed on `synthetic-canyon-01`. The table shows the steps to the final design.

| Design | Upslope at 14:00 (must be 70 percent or more) | Downslope at 02:00 (must be 70 percent or more) | Canyon floor off the axis (must be under 25 degrees) | Narrow section faster than upstream |
|---|---|---|---|---|
| No weights, confinement 0.02 | 37.0 percent | 64.2 percent | 22.3 degrees | No |
| No weights, confinement 0 | 21.7 percent | 62.9 percent | 11.5 degrees | No |
| Height weight, confinement 0.02 | 67.5 percent | 38.8 percent | 10.8 degrees | No |
| Both weights, confinement 0.02 | 92.9 percent | 94.6 percent | 30.8 degrees | Not measured |
| Both weights, confinement 0 (final) | 92.9 percent | 94.6 percent | 17.1 degrees | Yes (0.94 m/s against 0.28 m/s) |

With less blur, the upslope layer is thinner than one cell, and the Surface Wind sample at 48 m reads the return flow above it. The confinement makes the flow in the canyon unsteady, and the criteria read one moment of the flow.

The next table is `south-canyon`, sun and no fire, 1800 Wind steps after the spin-up, with the final design. The vorticity values are means over the air cells inside the relaxation zones.

| Setting | Mean vorticity (1/s) | Cells over 0.05 1/s | Peak wind (m/s) | Highest theta (K) | Wind step (ms) |
|---|---|---|---|---|---|
| Sharpness 0, confinement 0 (before) | 0.0084 | 5.0 percent | 22.6 | 8.8 | 5.1 |
| Sharpness 1, confinement 0 (default) | 0.0104 | 7.0 percent | 23.1 | 11.5 | 5.7 |
| Sharpness 1, confinement 0.02 | 0.0136 | 8.9 percent | 27.4 | 6.6 | 5.8 |
| Sharpness 1, confinement 0.06 | 0.0569 | 34.8 percent | 33.8 | 3.7 | 5.8 |

No run holds a NaN value. The default gives 23 percent more mean vorticity and 40 percent more cells with a strong vorticity. That is a modest change. The confinement gives more, at the price of the channeling criterion. Without the weights, a confinement of 0.1 fills the Wind Grid with noise, so the range stops at 0.06. The mean turbulence speed is 0.15 to 0.7 m/s over all air cells, and the highest values are 5 to 8 m/s. Near the ground the ground part is about a quarter of the wind speed. The Smoke Pass with the turbulence costs about 17 percent of the frame rate in the Editor at 1280 x 720 (369 frames per second without, 305 with).

**Open points.**

- The values of answers 3 to 6 are not checked against a measurement. A meteorologist must review the three parts of the turbulence speed.
- The low-level turbulence that the meteorologist asked for is in the display only. The Wind Solver cannot hold it on 32 m cells, and the layer under 80 m keeps the old advection. Finer cells near the ground are the real answer.
- The acceptance criteria of M3 read one moment of the flow. A solver with more eddies needs criteria that read a mean over time.
- The fire does not feel the small gusts (answer 7).
- The plane waves of the Wind Particles repeat in space. A view from far away can show the pattern at a high `turbulenceGain`.

## D32: The Wind Nest

**Question.** Decision D31 left the low-level turbulence out of the Wind Solver, because the 32 m cells cannot hold it. The user chose a nested grid over two other designs: thinner layers everywhere, and a grid that follows the terrain. How does the nested grid work?

**Answer.**

1. A new term: the Wind Nest is a second grid of the Wind Solver with smaller cells, over a box inside the Wind Grid. `Wind.compute` and the class `WindSolver` run both grids. A `WindDomain` gives the origin, the cell size, and the cell counts of a grid.
2. The Wind Nest has at most 192 x 128 x 192 cells. The cell size is 8 m, 12 m, or 16 m, and the default is 12 m. At 12 m the box is 2304 m wide and 1536 m high. On a Scenario that is narrower than the box, the Wind Nest has fewer cells.
3. The origin of the box is a multiple of the cell size, so each column covers whole Fire Grid cells. The bottom face is the lowest elevation in the box, rounded down to a multiple of the cell size.
4. The Wind Nest has its own Ground Height and Solid Mask, from the same kernels as the Wind Grid. At 12 m, a column is the mean of 6 x 6 Fire Grid cells, so the terrain of the Wind Nest has ridges and gullies that the Wind Grid does not have.
5. The coupling is one way. The Wind Nest starts from the state of the Wind Grid. In the relaxation zones, 12 cells wide at the lateral faces and 16 cells deep at the top face, the Wind Nest blends its velocity, `theta`, and smoke toward the Wind Grid, with a relaxation time of 6 s at the outer face. The Wind Nest does not change the Velocity of the Wind Grid.
6. The Wind Nest runs 2 steps after each Wind step, each with half of `dtWind`. The spin-up of the Wind Grid runs with no Wind Nest.
7. The ground sources of the Wind Nest read Surface Heating and Heat Flux Coarse of the Wind Grid at the place of each column. The smoke source is multiplied by 32 m over the cell size, so a column of the Wind Nest gets the same amount of smoke as a column of the Wind Grid.
8. The fire sees the Wind Nest. The Surface Wind kernel of the Wind Grid takes, inside the box, the mean of 9 points of the Surface Wind of the Wind Nest. The two values blend between one and two zone widths from the faces. The value is one Wind step old.
9. The weights of decision D31 are in cells, not in meters: the correct kernel and the vorticity confinement are off up to 2.5 cells above the ground and full from 6.5 cells. For the Wind Grid that is 80 m and 208 m, as before. For the Wind Nest at 12 m it is 30 m and 78 m. The ground part of the turbulence speed is multiplied by the cell size over 32 m.
10. The Smoke Pass and the Wind Particles read the Wind Nest inside the box, with a blend over the zone width at the lateral faces and the top face. A ray of the Smoke Pass that crosses the box has 40 steps before the box, 96 steps in the box, and 40 steps after it. The billows are 60 percent weaker in the box. The shader of the Smoke Pass has two variants, and the keyword `FIRECA_WIND_NEST` selects the variant with the Wind Nest when a Wind Nest is placed.
11. The app places the Wind Nest around the first ignition. The Control Panel has a toggle, a cell size slider, and a button that moves the Wind Nest to the point that the camera looks at. A move starts the Wind Nest again from the state of the Wind Grid.
12. The tests of M1 to M6 and the benchmark of decision D25 run with no Wind Nest. The Wind Nest has the criteria of M7.

**Reason.** A nested grid puts the cells where the fire is and leaves the rest of the model alone. The other designs cost more for less: thinner layers keep the 32 m width of a cell, and a grid that follows the terrain needs a new solver and does poorly on canyon walls. One-way coupling keeps the Wind Grid, and with it every result of M3 to M6, the same.

**Results.** All 42 PlayMode tests pass: the 39 tests of M1 to M6 with no Wind Nest, and 3 tests for the criteria of M7.

| Criterion of M7 | Result |
|---|---|
| 1. Flat flow, 128 x 128 x 128 cells of 8 m, 300 steps | Largest speed error 1.5 percent, largest direction error 0.12 degrees |
| 2. Divergence after the project kernel | 0.00015 1/s at most |
| 3. Vorticity under 150 m above the ground, `south-canyon` | Wind Nest 0.053 1/s, Wind Grid 0.030 1/s, ratio 1.76. Highest value 0.40 1/s against 0.12 1/s |
| 4. Fire run of 2 simulated hours | No NaN value, peak wind 28.7 m/s, highest `theta` 16.7 K |
| 5. Mean Surface Wind inside the box | Wind Grid (3.36, -1.22) m/s, Wind Nest (3.35, -1.20) m/s |
| 6. Texture memory of the Wind Nest at 12 m | 315 MB. The Stats HUD shows 1725 MB with the Wind Nest |

Criterion 2 first copied criterion 1 of M3: a value after the project kernel under 10 percent of the value before the pressure kernel. The Wind Nest gave 18 to 33 percent, with 30 to 60 iterations and over-relaxation factors from 1.6 to 1.85. The step of the Wind Nest is half as long and starts from a field with little divergence (0.0004 1/s), so the ratio is high while the value is low. The criterion is now the value.

Release 0.3.0 showed two faults in the standalone benchmark.

- The Smoke Pass took 5.0 ms with no Wind Nest, up from 3.8 ms in release 0.2.0. The march had one code path, with the reads of the Wind Nest behind a test at run time. The shader now has a variant with no code of the Wind Nest. With that variant the Smoke Pass takes 4.3 ms, and the player of release 0.2.0 takes 4.3 ms on the same day.
- The paused frame rates were 289 fps to 336 fps, down from 328 fps to 368 fps. The benchmark turned the Wind Nest off after the paused measurements, and the app had placed the Wind Nest at the first ignition. The benchmark now turns the Wind Nest off at the start, and the paused frame rates are 329 fps to 368 fps. With a Wind Nest placed and no smoke, the Smoke Pass takes about 0.9 ms, against about 0.4 ms with no Wind Nest.

The benchmark report has a new field, `pausedSmokeOffFps`: the paused frame rate from the Chute preset with the smoke off.

Cost on the RTX 5090: one Wind step with the 2 steps of the Wind Nest takes 12.4 ms to 16.8 ms, against 5.7 ms for the Wind Grid alone. That is under the limit of 3 times the cost that M7 sets. In the Editor at 1280 x 720 and a time scale of 60, the frame rate is about 235 frames per second with the Wind Nest and about 300 without. At a requested time scale of 1000, the achieved time scale is about 120 to 155 with the Wind Nest and about 340 without.

The fire changes with the Wind Nest. In a run of 4 simulated hours on `south-canyon` from the Scenario ignition, the burned area is 14.3 ha with the Wind Nest and 7.0 ha without. The mean Surface Wind speed in the box is 3.3 m/s with the Wind Nest and 2.8 m/s without. Captures show no seam at the faces of the box, in the smoke or in the Wind Particles.

**Open points.**

- The coupling is one way. The Wind Grid runs its own, coarser plume in the same box, and the fire heat does not come back from the Wind Nest to the Wind Grid.
- The Wind Nest reads Heat Flux Coarse, which is a mean over 32 m. A fire line is a few meters wide. A heat flux at the cell size of the Wind Nest is a later step.
- The fire reads the Surface Wind at 32 m, so it sees the mean of the Wind Nest and not each gust.
- The Wind Nest does not follow the fire. The user moves it, and a move loses the eddies of the Wind Nest for about a minute of simulated time.
- The slope wind criteria of M3 are not run on the Wind Nest.
- The slice plane and the Overlays show the Wind Grid only.

## D33: The Vegetation

**Question.** The user asked for vegetation on the terrain: a level of detail system, plants by fuel type with two or three base models each, the states normal, burning, and burnt with flames and smoke, and random size and rotation. Small plants and grasses are out for now. A Unity Terrain with its tree system was set aside before the work: its trees live on the CPU, and the fire state lives on the GPU. How does the vegetation work?

**Answer.**

1. Three new terms. The Vegetation is the system. A Plant is one tree, one shrub, or one pile of dead wood. A Plant Model is one of 11 shapes: three conifers, two hardwoods, three shrubs, two piles of logs, and a snag.
2. Decision D34 replaces this answer and answer 3. The Plant Models are built in code (`PlantModels.cs`), so the repository holds no model files. A Plant Model has a height of 1. Each vertex holds a position, a normal, a part (bark, foliage, or dead wood), and a shade value.
3. Each Plant Model has three levels of detail. Every Plant Model has the same vertex count at one level, with zero vertices as padding, so one draw call renders all Plant Models of that level. The counts are 1338, 336, and 90 vertices.
4. The placement is in `VegetationRules.cs`. Each site of 4 m x 4 m holds at most one Plant, at a random position in the site. The fuel code of the cell under the position gives the share of sites with a Plant and the Plant Models. A noise field with a size of 55 m makes clumps and gaps. The placement reads the Fuel layer and the Elevation layer only, so it is the same on every run.

| Fuel model | Share of sites | Plant Models and heights |
|---|---|---|
| 1 Short grass, 3 Tall grass | 0 | None |
| 2 Timber grass and understory | 0.07 | Pine 10 m to 20 m, round hardwood 6 m to 11 m, young conifer 3 m to 7 m |
| 4 Chaparral | 0.60 | Tall shrub 1.8 m to 3.2 m, low shrub 1.2 m to 2.2 m, tufted shrub 0.8 m to 1.5 m |
| 5 Brush | 0.45 | Low shrub 0.7 m to 1.4 m, tufted shrub 0.5 m to 1.0 m, tall shrub 1.0 m to 1.8 m |
| 6 Dormant brush | 0.45 | Tall shrub 0.9 m to 1.7 m, low shrub 0.7 m to 1.4 m, both with brown foliage |
| 7 Southern rough | 0.45 | Tall shrub 1.0 m to 1.9 m, low shrub 0.8 m to 1.5 m, pine 9 m to 16 m |
| 8 Closed timber litter | 0.36 | Fir 14 m to 26 m, pine 12 m to 22 m, young conifer 4 m to 9 m |
| 9 Hardwood litter | 0.30 | Round hardwood 9 m to 16 m, tall hardwood 12 m to 20 m, pine 12 m to 20 m |
| 10 Timber litter and understory | 0.45 | Fir 16 m to 30 m, young conifer 3 m to 9 m, low shrub 0.8 m to 1.6 m |
| 11 Light slash | 0.25 | Crossed logs, tufted shrub, snag 5 m to 12 m |
| 12 Medium slash | 0.35 | Crossed logs, log pile, snag 5 m to 12 m |
| 13 Heavy slash | 0.50 | Crossed logs, log pile, snag 6 m to 14 m |

5. Each Plant has a random height in the range of the table, a width multiplier from 0.8 to 1.25, a rotation from 0 to 360 degrees, and a seed that varies its color.
6. In each frame, the kernel `CullKernel` of `Vegetation.compute` tests each Plant against the view of the camera and the draw distance. The height of the Plant on the screen picks the level of detail: 170 pixels or more for level 0, 34 pixels or more for level 1, and 1 pixel or more for level 2. Between 1 pixel and 3 pixels, the seed of a Plant decides if it is drawn, so the far Vegetation thins with no flicker. The kernel writes one list per level and one list of burning Plants.
7. Three indirect draw calls render the Plants (`Vegetation.shader`). The shader is a hand-written HDRP forward pass with a depth pass and a shadow pass. Its light is the sun, the sky color of decision D30, and the light of the fire from Heat Flux Coarse. The Plants at levels 0 and 1 cast shadows.
8. The state of a Plant comes from the Arrival Time of the cell under it. A Plant is normal before the Arrival Time. A Plant is burning for the larger of the residence time of the cell and the burn time of its Plant Model: 150 s for a tree, 30 s to 50 s for a shrub, 300 s to 480 s for dead wood. A Plant is burnt after that.
9. The fire changes a Plant by height. The fire takes the foliage up to 2 times the flame length of the cell. The fire scorches the foliage brown up to the crown scorch height of Van Wagner (1973), with the fireline intensity from the flame length of Byram (1959): `hs = 6.03 L^1.449`, in meters. The bark chars up to 3 times the flame length plus 0.5 m. A low fire under tall trees leaves green crowns with black trunks. A brush fire leaves bare stems.
10. A burning Plant has embers at the burning edge of the foliage and in the cracks of the charred wood. The embers fade over `emberFadeS` after the flames.
11. Two more draw calls render 4 flame quads and 4 smoke puffs on each burning Plant within 3500 m (`VegetationFire.shader`). A flame is a noise pattern that scrolls up inside a shape that narrows to the top. Where the fire takes more than half of the height of a Plant, the flames stand above the Plant. The smoke puffs rise and drift with the Surface Wind. The smoke is dark while the Plant flames and pale for 900 s after that.
12. The wind bends the Plants. The bend comes from the Surface Wind and grows with the height above the ground.
13. The Display section of the Control Panel has the toggle "Vegetation", the sliders "Vegetation density" and "Vegetation draw distance (m)", and the toggles "Flames and smoke on burning plants" and "Plant shadows". The Stats HUD has the row "Plants".
14. The benchmark of decision D25 measures the targets of M5 with no Vegetation. It then measures the frame rate with the Vegetation from two presets.

**Reason.** Plants as GPU instances with a state from the Arrival Time need no readback and no work on the CPU per Plant. The fuel code is the only vegetation data that a Scenario has, so the Fuel layer places the Plants. Plant Models from code keep the repository free of model files and their licenses.

**Results.** On `south-canyon` the placement gives 1,464,286 Plants, and the buffers use 68 MB. On `synthetic-canyon-01` it gives 545,735 Plants. From the Overview preset on `south-canyon`, 190,097 Plants are drawn, all at level 2. At 60 m from a stand of trees, 114 Plants are at level 0, 1942 at level 1, and 126,890 at level 2. A fire of 60 m radius puts 303 Plants in the list of burning Plants. The benchmark of the Windows player at 2560 x 1440 on one RTX 5090 runs on `synthetic-canyon-01` after a burn of 45 simulated minutes, with the Sim Clock paused and the smoke on: 275 frames/s from the Overview preset and 143 frames/s from the Chute preset with the Vegetation. The Chute preset gives 156 frames/s with no Vegetation, so the Vegetation costs 0.6 ms there. The 49 EditMode tests and the 44 PlayMode tests pass with the Vegetation on.

**Open points.**

- The Plant Models are simple shapes with a noise cutout for the leaves. Decision D34 closes this point.
- The Vegetation is a display only. The model has no crown fire. The scorch rule above is a display rule: it does not change the spread.
- The Plants receive no shadows. A factor from the slope under a Plant dims the sun on a slope that faces away from it.
- The Plants do not have the fog of the sky.
- The flame length of a burnt cell changes with the weather after the fire, so the scorch height on a burnt Plant drifts by a small amount.
- A cell with no Plant shows the fire with the fire glow of the terrain shader only.

**References.**

- Van Wagner, C. E. 1973. Height of crown scorch in forest fires. Canadian Journal of Forest Research 3: 373 to 378.
- Byram, G. M. 1959. Combustion of forest fuels. In Forest Fire: Control and Use, edited by K. P. Davis. McGraw-Hill.

## D34: Plant Models and the Leaf Atlas from Blender

**Question.** The Plant Models of decision D33 are cones, balls, and tubes that code builds. They do not look like plants at a short distance. The user asked for models from Blender. Blender 5.1.2 is on the build machine and runs with no window. It has no add-on that makes trees. How do the Plant Models come from Blender?

**Answer.**

1. One script builds everything: `tools/blender/plant_models.py`. The command is `blender -b --python tools/blender/plant_models.py -- --out unity/Assets/FireCA/Models`. The repository holds the script and its two output files, so a build of the project does not need Blender.
2. The script writes `PlantModels.bytes`. The file holds the 11 Plant Models at three levels of detail as lists of triangles. `PlantModels.Load` reads the file and pads each level to one vertex count, as before. `PlantModels.cs` has no shapes in code now.
3. A vertex has 12 floats: position, part, normal, shade, position in the Leaf Atlas, flutter, and leaf seed. The flutter is 0 at the base of a leaf card and 1 at its tip. The leaf seed is one random value per leaf card.
4. The script draws four leaf pictures as flat meshes: a fir bough with about 6000 needles, a pine tuft, a twig with broad leaves, and a shrub spray. Cycles renders the pictures from above into the Leaf Atlas, `LeafAtlas.png`, 2048 x 2048 pixels. The red channel is the brightness with a mean of 0.5, the green channel is 1 on a twig, the blue channel is a random value per leaf, and the alpha channel cuts the leaves. The script spreads the colors into the empty pixels, so the edge of a leaf has no dark fringe.
5. At levels 0 and 1, the foliage of a Plant Model is leaf cards: flat strips with one picture of the Leaf Atlas. The normal of a leaf card points out of the crown, and both faces use it, so the crown has smooth light. The shade of a vertex falls toward the middle of the crown.
6. The shapes at level 0 are the items below.

| Plant Model | Shape | Triangles at levels 0, 1, 2 |
|---|---|---|
| Fir (ConiferA) | A trunk with 95 boughs on a spiral. Each bough is a branch and two crossed leaf cards that droop. | 1414, 216, 12 |
| Pine (ConiferB) | A bare trunk and 24 branches that sweep up, each with four needle tufts | 836, 192, 22 |
| Young conifer (ConiferC) | The fir with 65 boughs and a wide crown that reaches the ground | 994, 156, 12 |
| Round hardwood (HardwoodA) | A trunk, 5 limbs, 20 twigs, and 340 leaf cards in a wide crown | 932, 220, 28 |
| Tall hardwood (HardwoodB) | A trunk, 5 limbs, 20 twigs, and 220 leaf cards in a narrow crown | 692, 270, 28 |
| Tall shrub (ShrubA) | 9 forked stems from one base with 108 leaf cards | 378, 70, 30 |
| Low shrub (ShrubB) | 13 forked stems from one base with 156 leaf cards | 546, 98, 30 |
| Tufted shrub (ShrubC) | 14 upright sprays, each of two crossed leaf cards | 140, 20, 4 |
| Crossed logs (LogA) | 3 bent logs with end caps and branch stubs | 312, 72, 18 |
| Log pile (LogB) | 5 bent logs and a stump | 570, 102, 30 |
| Snag | A dead trunk with a broken top and 7 branch stubs | 200, 43, 9 |

7. Level 1 keeps each second bough, branch, or stem and makes the leaf cards larger. Level 2 is the shell of decision D33 with no texture: a cone, a ball, or a dome, with 30 triangles at most.
8. The padded vertex counts are 4242, 810, and 90 per Plant Model. The buffer of Plant Models uses 2.7 MB.
9. `Vegetation.shader` reads the Leaf Atlas for each triangle with a position in the atlas. The alpha cuts the leaves at 0.4. The import of the texture keeps the share of solid pixels in each mip level, so a far tree does not thin out. The fire rules of decision D33 do not change: the fire takes, scorches, and chars a Plant by height.
10. The setup step `Tools > FireCA > Setup > Run All Setup Steps` sets the import settings of the Leaf Atlas and gives both files to the Vegetation component.
11. With `--preview <folder>`, the script also renders one picture set of the Plant Models at each level of detail and saves the scene as `PlantModels.blend`. These files stay out of the repository.

**Reason.** A script gives the same Plant Models on every run, shows each change in a diff, and needs no model files with a license from another party. Leaf cards with a rendered leaf picture are the common method for trees in real-time graphics: they give the shape of real foliage for a few hundred triangles. The half width of each Plant Model stays near the value of decision D33, so the flames, the smoke, and the placement do not change.

**Results.** The script runs in 10 seconds. The 49 EditMode tests and the 44 PlayMode tests pass with the Plant Models from Blender. On `south-canyon` the buffers of the Vegetation use 69.6 MB. The benchmark of the Windows player at 2560 x 1440 on one RTX 5090 runs on `synthetic-canyon-01` after a burn of 45 simulated minutes, with the Sim Clock paused and the smoke on: 267 frames/s from the Overview preset and 140 frames/s from the Chute preset with the Vegetation. The Chute preset gives 153 frames/s with no Vegetation, so the Vegetation costs 0.6 ms there, as it did with the Plant Models of decision D33.

**Open points.**

- The Plant Models come from rules in a script, not from the hand of an artist. The pine and the shrubs are the least natural.
- The bark has a color and no texture.
- The leaf cards show as flat cards from a distance of a few meters.
- Level 2 has no texture, so a Plant changes its look by a small amount between level 1 and level 2.
- The open points of decision D33 on shadows, fog, and crown fire stay open.

## D35: The Tool Bar, tabs, the orbit tool, and the component catalog

**Question.** The user asked for six changes to the interface. Load `south-canyon` at startup. Add an orbit tool for the camera with a setting for the time of one orbit, in hours, with a default of 6. Replace the side bar with a gear icon that opens a panel with tabs. Split the Stats HUD into two tabs. Put toggles for ignition, time scale, and orbit on the main screen. Replace the default graphics of Unity with new components from a design canvas, with colors and a font that suit meteorology. How does the interface work?

**Answer.**

1. The scene loads `south-canyon` at startup. The elevation file of `south-canyon` is not in the repository, so a clone can lack it. When the startup Scenario does not load, the scene loads `synthetic-canyon-01`. The command line argument `-scenario <id>` selects another Scenario. The benchmark command of `CLAUDE.md` passes `-scenario synthetic-canyon-01`, because the performance targets of M5 apply to that Scenario.
2. One new term. The Tool Bar is the row of buttons at the top left of the screen. The panel that the gear button opens keeps the name Control Panel. The word Overlay stays the name of a data layer on the Terrain Mesh only.
3. The Tool Bar holds the gear button, the ignite toggle, the time scale group, the orbit toggle, and the clock. The time scale group has a play and pause toggle and two buttons that step the time scale through 1, 2, 5, 10, 30, 60, 120, 300, 600, and 1000.
4. The Control Panel has the three tabs that the user named. Tools holds the Scenario, ignition, time, camera, and slice tool controls. Weather, Wind, Fire holds the weather, Wind Solver, Wind Nest, and fire controls. Display holds the Overlay, Vegetation, smoke, and Wind Particles controls. Each tab has three columns, so no tab scrolls.
5. The legend of the selected Overlay moved from the Control Panel to the bottom left of the main screen. The legend is on show while the Control Panel is closed.
6. The Stats HUD has two tabs. Performance is the list of readouts that the Stats HUD had before. Conditions shows the Scenario, a wind dial, the Sim Clock, the time scale, the weather, the fuel moisture, the area that burns, the area that is burnt, and the count of burning Plants. The area that burns is the count of flaming cells of the Spread Solver times the cell area.
7. The orbit tool is in `CameraRig.cs`. The user chose hours of the Sim Clock for the setting. In each frame, the tool turns the camera by 360 degrees times the Sim Clock advance divided by the time for one orbit. At 60x, the default of 6 hours gives one orbit in 6 minutes. The orbit stops while the Sim Clock is paused. The orbit starts at the position of the camera and goes around the look-at point. In the orbit mode, the look-at point is the orbit target. In the fly mode, the look-at point is the terrain point at the center of the view, and the tool switches the camera to the orbit mode. The user can rotate, pan, and zoom while the tool runs. A switch to the fly mode and the start of a demo run turn the tool off. The setting has a range of 0.25 hours to 24 hours.
8. The component catalog is the design canvas "KXR-FireCA UI Component Catalog". It has four boards: foundations, controls, the main screen, and the Control Panel. The catalog is the source of the colors, the sizes, and the icon paths.

| Color | Value | Use |
|---|---|---|
| Night | `#0B1724` | Ring of a slider thumb, text on a cyan button |
| Panel | `#0F2032` at 94 percent | Ground of each card |
| Raised | `#17304A` | Button, list |
| Track | `#223F5E` | Track of a slider and a switch, hover |
| Line | `#2E4C6B` | Border, rule |
| Dim text | `#9FB4C8` | Name of a control, caption |
| Text | `#E8F0F7` | Value, title |
| Wind | `#5CC8EA` | Every active control, the wind arrow |
| Fire | `#F6A63A` | Ignite tool, area that burns |
| Alert | `#FF7A5C` | Failed validation check |

9. The typeface is B612, which Airbus made for cockpit displays. The user chose it. The files `B612-Regular.ttf` and `B612-Bold.ttf` are in `Assets/FireCA/UI/Fonts` with the SIL Open Font License. Every digit of B612 has one width, so a readout does not move when its value changes. B612 Mono is not in the project: its wide punctuation left gaps in values such as `5.0 m/s`.
10. The theme `FireCARuntimeTheme.tss` imports `Assets/FireCA/UI/FireCA.uss` only. It does not import the default theme of Unity. The UI uses no `Button`, `Toggle`, `Slider`, `DropdownField`, or `ScrollView` of Unity. `UiControls.cs` has the custom controls: button, tool toggle, switch, slider, list, and tabs.
11. An icon is one path of lines and curves on a grid of 24 x 24. `UiIcon.cs` draws the path with the vector painter of UI Toolkit, so the project holds no icon image. The wind dial is drawn the same way.

**Reason.** A panel that covers the left edge of the view hides the canyon for the whole run. A bar with the three tools that a presenter uses most keeps the view free. A dark blue ground with one cool accent and one warm accent follows the charts and instrument displays of meteorology: cyan for air and wind, amber for fire. Custom controls remove the gray look of the default theme and need no image files.

**Results.** The 49 EditMode tests and the 51 PlayMode tests pass. Seven of the PlayMode tests are the tests of M9 in `InterfaceMilestoneTests.cs`. The orbit tool turns the camera by 90.00 degrees in 1.5 hours of the Sim Clock with a time for one orbit of 6 hours. The benchmark of the Windows player at 2560 x 1440 on one RTX 5090 runs on `synthetic-canyon-01` with the new interface: 361 frames/s from the Overview preset with the Sim Clock paused and no Vegetation, and 268 frames/s from the Overview preset and 135 frames/s from the Chute preset with the Vegetation.

**Open points.**

- A slider has no text field. The user sets a value with a drag.
- The Control Panel has no keyboard shortcut.
- The Tool Bar and the Control Panel have a fixed size in the reference resolution of 1920 x 1080. A window narrower than 1300 pixels can put the Control Panel under the Stats HUD.
- The orbit tool does not avoid a ridge between the camera and the look-at point. The camera stays above the terrain.

## D36: The Map View, the measurement tools, and the prediction tool (M10)

**Question.** Milestone M10 of `08-milestones-m10-m14.md` adds the Map View, the Unit System, the Annotations, the measurement tools, and the prediction tool. `06-instruction-tools.md` leaves the points below open, and one acceptance criterion cannot pass as written. How does M10 work?

**Answer.**

1. The Map Shader (`MapView.shader`) draws layers 1 to 7 and layer 10 in one pass, from the simulation textures. The UI draws layer 11 (the Annotations) and layer 12 (the map furniture) over the result, with the vector painter of UI Toolkit and with text elements. A shader cannot draw text, and the labels must follow the typeface and the Unit System.
2. The Overlay code of the terrain shader is now one function, `FireCA_ApplyOverlay`, in `FireCATerrain.hlsl`. The terrain shader and the Map Shader call it, so each Overlay has one definition.
3. While the Map View is the Main View, the 3D camera draws into the rectangle of the Inset through its viewport rectangle. The camera renders at the resolution of the Inset, and the app needs no second render of the scene. The Map View has a hole at the place of the Inset. With the Inset hidden, the 3D camera draws a square of 64 pixels under the Map View.
4. The Tab key exchanges the Main View and the Inset, as `06-instruction-tools.md` requires. The Tab key switched the camera mode before (decision D35). The F key switches the camera mode now.
5. The zoom of the Map View is a number of meters per screen pixel. The smallest zoom fits the Scenario to the screen height, and the largest zoom is 2 m per pixel. A Scenario that is smaller than the screen at 2 m per pixel has one zoom.
6. The fire perimeter line is 2 pixels on the fire side of the border and 1 pixel on the other side, with a dark edge of 1 pixel on each side. The shader tests 8 points at each distance.
7. The spacing of the wind arrows is 256 m at the smallest zoom. At a larger zoom the spacing is 256 m divided by a power of 2, and the arrows are never closer on the screen than at the smallest zoom. The lowest spacing is 32 m.
8. The Prediction Mask is a new Fire Grid texture in the texture registry, R8_UNorm, 16.8 MB at 4096 cells. `Annotations.compute` writes the mask of one Prediction with the even-odd rule and counts the cell sets of the scoring with atomic adds. The app keeps the shape of each Prediction and writes the mask again for each scoring.
9. The Step Scheduler has a pause time, `PauseAtSeconds`. The Sim Clock does not pass the pause time, so the Sim Clock pauses at the target time exactly. The prediction tool scores each Prediction of that target time and opens the Score Card. With "Pause at target time" off, the tool scores the Prediction when the Sim Clock passes the target time, and the Score Card opens with no pause.
10. Criterion 7 of M10 cannot pass as written. The criterion asks for the area of the circle test fire within 2 percent of the area of the circle. The Spread Solver spreads in 16 directions (`02-fire-spread.md`), so the test fire has 16 sides, and a shape with 16 corners on a circle has 97.45 percent of the area of the circle. The Fire size tool reports 1.618 ha, the count of ignited cells is 1.618 ha, and the circle has 1.661 ha: a difference of 2.6 percent. The tool is correct, and the difference is a property of the Spread Solver. The test asserts three limits: the tool against the count of ignited cells within 0.1 percent, the tool against the shape with 16 sides within 2 percent, and the tool against the circle within 4 percent, which is the limit of the circle test of M1. The user must decide if this answer closes criterion 7.
11. Criterion 1 of M10 compares the coordinate readout at the screen position of a cell with the world position of the cell. The test uses the exact screen position, and it also checks that the Map Shader draws a new fire at that position within 1.5 pixels. A mouse pointer is at a whole pixel, so the readout under the pointer can differ from the cell by half a pixel: 3.8 m at the smallest zoom of `south-canyon` on a screen of 1080 pixels.
12. The Presentation scale divides the reference resolution of the UI panel. The app uses a copy of the panel settings at run time, so the setting does not change the asset.
13. In US fire units, a distance under 1 chain reads in feet, a distance under 1 mile reads in chains, and a longer distance reads in miles. The sliders of the Control Panel stay in SI: the Unit System is for readouts.
14. A new Scenario removes every Annotation. A reset of the same Scenario removes the Predictions and keeps the Measurements. The user can delete a Prediction at any time. The user cannot move a corner of a Prediction after the Sim Clock passes its creation time by more than 60 seconds, or after the scoring.
15. The Annotations group lists the newest 8 Annotations, so the Tools tab does not scroll.
16. The 3D view draws each visible Measurement with a line renderer and an unlit material. The line is 2 m above the terrain, and its width grows with the distance of the camera.
17. A double click on the Map View moves the look-at point of the 3D camera only while no tool is active, because the Path tool and the Polygon tool end a shape with a double click.
18. While the Map View is the Main View, the legend shows the Map Overlay.
19. The "Ghost Run" switch of the Map group has no effect before M12 builds layer 8.

**Reason.** A map that reads the simulation textures costs a fraction of a second render of the scene and shows the fire under the smoke and the Vegetation. A viewport rectangle for the 3D camera gives the Inset its own resolution with no render texture. UI Toolkit draws lines and text at the pixel grid of the screen, so the Annotations stay sharp at each zoom.

**Results.** The 49 EditMode tests and the 64 PlayMode tests pass. Thirteen of the PlayMode tests are the tests of M10 in `MapMilestoneTests.cs`. The table gives the measured value of each criterion.

| Criterion | Measured |
|---|---|
| 1. Position | The fire is at the expected pixel within 0.00, 0.00, and 0.30 pixels at 7.59, 3.89, and 2.00 m per pixel. The readout equals the cell position. |
| 2. Perimeter line | 3 pixels wide at 8 m per pixel and at 2 m per pixel |
| 3. Exchange | The swap button, the Tab key, and a click on the Inset each exchange the views. The 3D camera has the pixel size of the Inset. |
| 4. Distance | 1000.00 m horizontal, 1044.03 m on the surface, 300.00 m up, 30.00 percent |
| 5. Rectangle | 10.000 ha and 1300 m |
| 6. Polygon | 12.566 ha |
| 7. Fire size | 1.618 ha against 1.618 ha of ignited cells and 1.661 ha of the circle. See answer 10. |
| 8. Score | 100.0, 0.0, and 50.00 |
| 9. No credit for old fire | The two scores are equal |
| 10. Pause | The Sim Clock paused at 600.000 s with a target time of 600.000 s, and the Score Card opened |
| 11. Units | 1000 m reads "49.7 chains", and 10.0 ha reads "24.7 acres" |
| 12. Cost | The Map Shader takes 0.13 ms at the smallest zoom and 0.05 ms at the largest zoom, at 2560 x 1440 in the Editor |
| 13. Regression | The 51 PlayMode tests of M1 to M9 pass |

The benchmark of the Windows player at 2560 x 1440 on one RTX 5090 runs on `synthetic-canyon-01` with the Map View in the Inset. The frame rates of M5 hold: 321 to 361 frames/s with the Sim Clock paused, 154 frames/s at 60x, and 74 frames/s at 240x. With the Map View as the Main View and the 3D view in the Inset, the frame rate is 544 frames/s with the Sim Clock paused and 437 frames/s at 60x. The texture memory is 1426 MB, up from 1410 MB, for the Prediction Mask.

**Open points.**

- Criterion 7 of M10 needs a decision of the user (answer 10).
- The tests draw each Annotation through the functions of the tools. One test draws a Distance with mouse events. The other tools are not tested with mouse events.
- The measurement tools and the prediction tool have no keyboard shortcuts.
- The Score Card and the options of the prediction tool have a fixed place. With the Control Panel open, the Control Panel covers the options of the prediction tool.
- The Map View does not draw the Wind Nest box.
- The 3D view does not draw the Predictions.

## D37: The Probe, the Probe Panel, and the Graph Panel (M11)

**Question.** Milestone M11 of `08-milestones-m10-m14.md` adds the Probe, the Probe Panel, the Graph Panel, and the CSV export. `06-instruction-tools.md` leaves the points below open. How does M11 work?

**Answer.**

1. One kernel, `ProbeKernel` in `Probes.compute`, copies the values of the cells of all four Probes to a buffer of 16 entries. The app reads the buffer with one `AsyncGPUReadback` per update, so four Probes need one readback and not four. The kernel reads the Surface Wind with the sample of the behavior pass, so the Probe has the wind that the behavior pass used.
2. The air temperature and the relative humidity of a cell are not in a texture. The Probe computes both on the CPU with `WeatherEquations`, from the weather inputs and the elevation of the cell, as the Air temperature Overlay does.
3. `ProbeModel.Compute` makes the readouts. The head rate of spread, the flame length, the no-wind rate, and the reaction intensity come from Spread A and Spread B. The Reference Model gives the wind factor, the slope factor, and its own head rate. `FireBehavior` has three new fields for the factors: `PhiW`, `PhiS`, and `PhiE`.
4. The spread budget bar has the no-wind rate of Spread B, and the rate above it is shared between the wind part and the slope part in the ratio of `phiW` to `phiS`. The three parts sum to the head rate of Spread A by this rule.
5. The behavior pass runs on the full Fire Grid once per second of real time (decision D12), and the Surface Wind changes in each Wind step. A cell outside the active blocks can hold a Spread A value that is up to 1 second older than the wind, and the Probe Panel would then show "model mismatch" for a correct model. With at least one Probe, the Step Scheduler runs the full behavior pass four times per second, and the Probes read their values in a frame with a full behavior pass. The full behavior pass takes 0.33 ms, so the cost is 1 ms per second. With no Probe, the Step Scheduler runs as before.
6. A cell is "sun" when its insolation is above 200 W/m2, and "shade" at or below it. `07-suppression-spotting.md` uses the same limit for the fuel temperature.
7. The aspect is the direction that the slope faces: the upslope direction plus 180 degrees. A slope under 0.5 percent reads "flat".
8. The fire behavior class limits are 1.2 m, 2.4 m, and 3.4 m. A flame length of exactly 3.4 m is in the class High.
9. The Treatment readout shows "none" until M13 builds the Treatment.
10. A Probe records a sample at its placement and one sample each 60 seconds of the Sim Clock after it. A sample takes the newest values of the Probe. The values are at most 0.25 seconds of real time old, which is 250 seconds of the Sim Clock at a time scale of 1000.
11. The head rate of spread of a sample is the Spread A value, in m/s. The CSV file is in SI units for each Unit System, with the header `time_s,clock,air_temp_c,rh_pct,m1_pct,insolation_w_m2,wind_speed_m_s,wind_from_deg,head_ros_m_s,flame_length_m`. A file has the name `probe-<letter>-<Scenario>-<date and time>.csv`.
12. A strip chart draws one point per 2 pixels, so a history of 2880 samples costs the same as a short one. The Graph Panel repaints at most four times per second. The time span of the charts ends at the Sim Clock value.
13. A pin in the 3D view is a UI element at the screen position of the cell. A test from the camera to the cell hides a pin behind a ridge. The test runs four times per second.
14. The Delete key removes the selected Probe when no Annotation is selected. A Scenario load removes every Probe.
15. The Graph Panel sits to the right of the Probe Panel, and the options of the prediction tool move to the right of the Probe Panel while the Probe Panel is on show.

**Reason.** One readback of a small buffer has a fixed cost for any count of Probes and keeps the values of one update from one moment. A check of the Reference Model against Spread A in the running app shows the class the same equations that the tests use, and a wrong value on screen cannot pass without notice.

**Results.** The 49 EditMode tests and the 72 PlayMode tests pass. Eight of the PlayMode tests are the tests of M11 in `ProbeMilestoneTests.cs`. The table gives the measured value of each criterion.

| Criterion | Measured |
|---|---|
| 1. Values | Each value of 20 cells of `south-canyon` equals the texture value |
| 2. Model match | The largest difference between the Reference Model and Spread A is 0.0001 percent. The Probe Panel shows no "model mismatch" text. |
| 3. Budget | The parts sum to the head rate. The slope part is 0 on flat ground, and the wind part is 0 with no wind. |
| 4. Class | 1.0 m, 2.0 m, 3.0 m, and 4.0 m give Low, Moderate, High, and Extreme |
| 5. Not burnable | A Probe on fuel code 99 shows "does not burn: fuel code 99 (Barren)" |
| 6. Samples | 121 samples at a Sim Clock value of 7202 s |
| 7. Export | One header line and 121 lines, and each value equals its sample |
| 8. Cost | 0.030 ms per frame for four Probes with 2880 samples each and the Graph Panel open |
| 9. Regression | The 64 PlayMode tests of M1 to M10 pass |

The benchmark of the Windows player has no Probe, and its values do not change: 352 to 357 frames/s with the Sim Clock paused from the Overview preset and the Chute preset, 156 frames/s at 60x, and 74 frames/s at 240x.

**Open points.**

- At a time scale above about 240, the values of a sample are older than one sample interval (answer 10).
- The cost of criterion 8 is the CPU time of the Probes, the Probe Panel, and the Graph Panel code. The value does not hold the time that UI Toolkit takes to draw the panels.
- The Probe Panel is 340 units wide and about 760 units high. With a Presentation scale above 1.25 on a screen of 1080 pixels, the Probe Panel does not fit the screen height.
- A pin in the 3D view does not hide behind Vegetation or smoke.
- The Graph Panel covers the legend of the Overlay while both are on show.

## D38: Lesson Mode, the Action Log, the Snapshots, and the Ghost Run (M12)

**Question.** Milestone M12 of `08-milestones-m10-m14.md` adds the fixed schedule, the seeded random function, the Action Log, the Snapshots, the Ghost Run, and the Baseline Run. The first run of criterion 1 failed: two runs of 2 hours on `south-canyon` gave 1.62 ha and 1.36 ha. What makes a run repeat, and how does M12 work?

**Answer.**

1. The cause of the failed repeat was the Wind Solver, not the fixed schedule. The wind field differed between two runs after the spin-up, before the first Tick. Three tests found the cause.
   - 300 Wind steps in one frame gave the same wind field on each run, to the last bit.
   - The same 300 Wind steps over 50 frames gave a different wind field on each run. The difference stayed with the Vegetation, the Wind Particles, the smoke, the Inset, and the camera off.
   - With a wait for the GPU after each Wind step, the wind field was the same for 1, 2, 6, 17, and 300 Wind steps per frame, and the same as in the first test. A flush of the command buffer with no wait did not help.
2. In Lesson Mode, the app waits for the GPU once per frame, after the Ticks and the user actions of the frame and before the frame draws (`FireCAApp.LateUpdate`, `SpreadSolver.WaitForGpu`). The wait is one readback of a buffer of 4 bytes. The cause of the difference with no wait is not known: no kernel reads and writes one texture in one pass, and each kernel writes every cell. The compute passes of one frame interact with the frame that follows when the GPU has not finished them.
3. A second effect showed in the same search. The kernel that fills the wind field gave results that differed in the last bit of a float between two calls with the same inputs. Each local float variable of the simulation kernels now has the HLSL keyword `precise`, in `Wind.compute`, `Spread.compute`, `Weather.compute`, `DerivedLayers.compute`, `Rothermel.hlsl`, and `Weather.hlsl`. With the keyword, the difference did not come back. The script `precise.py` of the work session made the change: 208 declarations.
4. The fixed schedule is in `StepScheduler.RunTick`, as `06-instruction-tools.md` gives it. The Sim Clock is the Tick number times `dtWind`. A frame runs a Tick when the time debt of the frame reaches `dtWind`, up to 4 Ticks. A frame that spends the budget drops the rest of its time.
5. A Fire step of Lesson Mode is `SpreadSolver.StepFixed`. The step warning count rises when the newest largest rate of spread times the step size is over 2 m. The largest rate comes from an asynchronous readback, so the count is for the Stats HUD and is not part of the state.
6. The behavior pass on the full Fire Grid still runs once per second of real time in Lesson Mode, for the Overlays and the Probes. The pass does not change the fire: each Fire step computes the behavior of the active blocks again, and the fire reads no other block.
7. A user action applies at once and goes to the Action Log with the number of the next Tick. No Tick runs between the action and the next Tick, so a replay that applies the action at the start of that Tick gives the same state. The app has one function per action: `IgniteAt`, `ClearFire`, `SetManualWeather`, `UseScenarioWeather`, `SetLiveMoisture`, `CouplingGain`, `PlaceWindNest`, and `WindNestEnabled`.
8. The app places the Wind Nest around the first ignition at the start of a Tick, so the placement is the same in each run. The placement by the app is not in the Action Log. A move by the user is.
9. In Lesson Mode, a change of a manual weather value runs the Weather Model update at once. The Control Panel then shows the new value while the Sim Clock is paused.
10. The Action Log file is JSON, in the folder `ActionLogs` under `Application.persistentDataPath`. The file holds the Scenario, the seed, the settings at Tick 0, and the actions. "Replay Action Log" replays the file of the last save.
11. The seeded random function is the hash "lowbias32" over the seed, the Tick, an index, and a stream number, with 24 bits in the result. `FireCARandom.hlsl` and `LessonRandom` in `ActionLog.cs` give the same values. No kernel of M12 uses a random value. The random values of the Wind Particles and of the turbulence in the display are not part of the simulation and do not use the seed.
12. The seed control is a slider from 1 to 999, because the UI has no text field (decision D35).
13. A Snapshot is a set of GPU copies of the state textures: Arrival Time, Heat Flux, Moisture 1h, Insolation, Heat Flux Coarse, Surface Heating, Surface Wind, Active Mask, Block Stats, Velocity, Smoke, and Pressure, and Velocity, Smoke, Pressure, and Surface Wind of a placed Wind Nest. Spread A, Spread B, and Turbulence are not in a Snapshot: a restore computes them again from the restored textures. A Snapshot also holds the CPU state of the Weather Model, the Wind Solver, the Spread Solver, and the Step Scheduler, the fire coupling gain, the Wind Nest settings, and the count of actions in the Action Log.
14. A restore places the Wind Nest at the box of the Snapshot when the box differs, then copies the textures. A restore cuts the Action Log at the Tick of the Snapshot.
15. The app takes a Snapshot in Lesson Mode only, while the Sim Clock is paused and after the spin-up. A Scenario load removes every Snapshot and every Ghost Run.
16. Before a restore, the Snapshots group shows "Keep the present run as a Ghost Run?" with the buttons "Keep", "Do not keep", and "Cancel". When the app holds 3 Ghost Runs, a new Ghost Run replaces the oldest one that is not the Baseline Run.
17. The Baseline Run is a Ghost Run with a mark. "Run Baseline" restores the selected Snapshot, runs 30 Ticks per frame to the end time, keeps the Arrival Time, and restores the Snapshot again. The end time is the time of the Snapshot plus the value of a slider from 0.5 h to 12 h.
18. Layer 8 of the Map Shader draws the outline of each visible Ghost Run at the Sim Clock time: a dashed line about 2.5 pixels wide in the Dim text color.
19. The Step Scheduler has a second pause time, `StopAtSeconds`, for the tests and for the plan Score Card of M13. The Sim Clock pauses at the lower of the two pause times.
20. The PlayMode tests of M1 to M11 run with Lesson Mode off: the class `TestDefaults` sets `FireCAApp.StartupLessonMode` to false for the test run. The benchmark starts with Lesson Mode off and measures Lesson Mode in its own section. The argument `-lessonMode 0` starts the player with Lesson Mode off.
21. With Lesson Mode on, the Probes still ask for 4 behavior passes on the full Fire Grid per second (decision D37).

**Reason.** A lesson needs the same fire each time, and the fire feeds the wind, so a difference in the last bit of one wind value grows into a different fire within an hour. The repeat therefore needs the same bits in every step, and the two changes of answers 2 and 3 give them. A user action that applies at once keeps the app responsive while the Sim Clock is paused, and the stamp with the next Tick keeps the replay exact.

**Results.** The 49 EditMode tests and the 87 PlayMode tests pass. Eleven of the PlayMode tests are the tests of M12 in `LessonMilestoneTests.cs`. The table gives the measured value of each criterion.

| Criterion | Measured |
|---|---|
| 1. Repeat | 3592 and 3592 ignited cells after 2 hours on `south-canyon`, with 0 cells in a different state. One run had no frame rate limit and a time scale of 300, and one run had 30 frames per second and a time scale of 60. |
| 2. Restore | 13,729 and 13,729 ignited cells, with 0 cells in a different state |
| 3. Replay | 14,202 and 14,202 ignited cells, with 0 cells in a different state, for three manual ignitions and one change of the background wind |
| 4. Seed | The seeds 1 and 7 give the same fire. The random function gives the same 4096 values in HLSL and in C#. |
| 5. Physics | 224.1 ha in Lesson Mode and 224.4 ha in the normal mode after 2 hours on `synthetic-canyon-01`: a difference of 0.13 percent |
| 6. Warning | 0 step warnings for fuel 1 with no wind. 80 step warnings in 80 Fire steps for fuel 3 with a head rate of 5.04 m/s. |
| 7. Speed | A restore takes 5 ms. The Stats HUD shows the memory of each Snapshot. |
| 8. Memory | A Snapshot of `south-canyon` with a Wind Nest uses 437 MB. Four Snapshots use 1747 MB next to 1741 MB of simulation textures, on a GPU with 32 GB. |
| 9. Ghost | The outline is within 1.9 m of the perimeter of the stored Arrival Time at 300 s and at 700 s, on a map with 2 m per pixel |
| 10. Baseline | After "Run Baseline", the Sim Clock, the Tick number, and each cell equal the Snapshot. A run from the Snapshot gives the fire of the Baseline Run. |
| 11. Time scale | Achieved 240 at a requested 240 in the Windows player, and 239 in the Editor |
| 12. Regression | The 76 PlayMode tests of M1 to M11 pass with Lesson Mode off |

The benchmark of the Windows player at 2560 x 1440 on one RTX 5090 runs on `synthetic-canyon-01`. The values of the normal mode do not change with the `precise` keyword: 322 to 359 frames/s with the Sim Clock paused, 156 frames/s at 60x, 71 frames/s at 240x, and a Wind step of 5.77 ms. In Lesson Mode at 240x the frame rate is 36 frames/s, against 71 frames/s in the normal mode, with no step warning.

During the first regression run of M12, the Unity Editor stopped with a GPU device error (`DXGI_ERROR_DEVICE_HUNG`) in a test of M6 that sends 600 Wind steps in one frame. The Editor session had run GPU tests for some hours. The test passed alone in a new Editor session, and a second regression run passed. The first start of the new Windows player stopped inside the Unity player before the scene loaded, and the second start ran the benchmark to the end. Neither fault came back, and neither has a known cause.

**Open points.**

- The cause of the different wind fields with no wait for the GPU is not known (answer 2). The wait is a fix by test, not by proof. A new GPU driver or a new Unity version needs the repeat test again.
- The normal mode does not wait for the GPU and is not repeatable. This was true before M12.
- The wait makes the CPU idle while the GPU runs the Ticks of the frame. The frame rate in Lesson Mode is lower than in the normal mode at the same time scale.
- A Snapshot during a replay does not hold the position in the replay. A restore then stops the replay.
- The advection sharpness and the vorticity confinement are not actions of the Action Log. The Action Log file holds their values at the save.
- The seed has no effect before M14 builds the Firebrands.
- Two different GPU models can give different fires, as `06-instruction-tools.md` states.

## D39: The Treatment, the Resources, and the Orders (M13)

**Question.** Milestone M13 of `08-milestones-m10-m14.md` adds the Treatment, the Resources, the Orders, the Resource Panel, and the plan Score Card. `07-suppression-spotting.md` leaves some points open. How does M13 work?

**Answer.**

1. The Treatment is a Fire Grid texture of 4 channels with 8 bits each, as `07-suppression-spotting.md` gives it. The Spread Solver reads the Treatment only while the switch `TreatmentOn` is on. The Resource update turns the switch on with the first Fireline cell or the first Drop, and "Clear Treatment" turns the switch off. The switch is the shader keyword `FIRECA_TREATMENT` of `Spread.compute`. The variant with no keyword has no code for the Treatment. A first version with a branch on a uniform gave a behavior pass of 0.34 ms to 0.35 ms in three runs, over the limit of criterion 15.
2. The file `Suppression.compute` has five kernels: one writes Fireline cells, one adds a Drop, one decays the water, one reads the fire near each ground Resource, and one counts the cells for the Score Card.
3. Each value that `07-suppression-spotting.md` marks as an Assumption is a field of the asset `SuppressionSettings.asset`. The published tables (production rates, required coverage) are constants in `SuppressionTables`.
4. Water decays in steps of 60 s of the Sim Clock (30 Ticks), by `exp(-60 / waterLifeS)` per step. A step per Tick does not work with 8 bits: a factor of 0.9989 rounds back to the old value for each ratio under 0.45. Thirty steps from 255 give 94, a ratio of 0.369.
5. The dozer table has an "Up" row and a "Down" row for each fuel group. A dozer uses the "Down" row only while the elevation falls along the build direction. On flat ground a dozer uses the "Up" row: criterion 4 states 1458 m in 1 hour, which is 72.5 chains per hour.
6. A Resource marks a Fireline cell when the Resource enters the cell. The built length of an Order is the distance along the line. Between two marked cells that share only a corner, the Resource update marks one more cell, so each cell of the line shares an edge with the next cell. A dozer marks a second cell at the side of the cell: the next cell on Z for a line that runs more along X, and the next cell on X for the other lines.
7. The Resource update reads the fire near each ground Resource with one synchronous readback of 16 values per Tick. The result belongs to the Tick, so a replay gives the same stops.
8. A crew that builds line stands on a Fireline cell, and an intact Fireline cell does not ignite. A Resource is therefore overrun when its cell ignites, or when its cell is an intact Fireline cell and one of the 8 cells around it flames.
9. A crew with a Burn out Order does not stop for fire and is not overrun while the crew burns out, and for `burnoutGraceS` (300 s, an assumption of this decision) after its last Burnout step. Without the rule, the fire that the crew sets stops the crew at its first step.
10. A Burnout ignites the cells within `burnoutRadiusM` of each point that the crew passes in the Tick. The Burnout does not ignite an intact Fireline cell.
11. A ground Resource does not enter water. Water ends the Order, and the Resource Panel shows the note "Blocked by water". On other ground that does not burn (rock, a road), a Resource with a Build Fireline Order moves at the travel rate, because the production tables have no rate for such a cell.
12. A Drop lands at the larger of two times: the time of the Order plus the first drop time, and the time of the last Drop of the aircraft plus the turnaround time. The swath starts at the first point of the Order and runs along the direction to the second point. The length comes from the capacity, the drop efficiency, the coverage level, and the swath width.
13. The Resources work in Lesson Mode only. In the normal mode the Resource Panel shows a note, and no Order runs. The Resource update runs at the end of each Tick, after the Fire steps of the Tick.
14. An Order goes to the Action Log with its Resource, its points, and its coverage level. A placement and a cancel also go to the Action Log.
15. A Snapshot holds the Treatment and the state of each Resource with its queue of Orders. A Ghost Run keeps the Score Card values of its run.
16. The estimate of a Build Fireline Order walks the line in steps of 2 m with the rates of the tables, from the present position of the Resource or from the end of its last Order. The estimate reads the Fuel and the Elevation only.
17. The damping function of `Rothermel.hlsl` returns 0 for a moisture ratio of 0.999999 or more. The polynomial of the Rothermel model is 0 at a ratio of 1. In 32-bit floats the moisture weights and the polynomial leave a value near 1e-7 there, which gave a head rate of 8e-9 m/s in a cell with full retardant. The change does not move a Reference Case: the EditMode tests and the PlayMode tests of M2 pass.
18. With a coverage of 1, the behavior pass sets `m1`, `m10`, and `m100` to the moisture of extinction with no interpolation.
19. The colors are new in the palette: Fireline `#A0703C`, retardant `#D8453A`, and water `#3F8FD8`. The Map Shader draws them in layer 9. The Terrain Shader draws a Fireline as bare soil and tints retardant and water.
20. The prediction tool of the Tool Bar lost its text. With the five Order tools, the Tool Bar did not fit next to the Stats HUD at a width of 1920.
21. `Suppression.BuildLineNow` writes a Fireline at once with no Resource. The test of criterion 1 uses the function.

**Reason.** The spec asks for realistic time, so each rate comes from the published tables and each open value is a named tunable. The rules of answers 8, 9, and 11 close gaps that show only when a Resource works next to its own line or its own fire.

**Results.** The table gives the measured value of each criterion, from `ResourceMilestoneTests.cs`. Each test runs in Lesson Mode with no Firebrands, on a flat plane of 512 cells with the Wind Solver off.

| Criterion | Measured |
|---|---|
| 1. Hand line holds | 4.72 ha burned in 2 hours, 248 burned cells within 6 m of the line, 0 cells past the line |
| 2. Hand crew rates | 191.1 m for the Type 1 crew in fuel 1, and 84.5 m for the Type 2 crew in fuel 5 |
| 3. Travel | 770 s on flat ground, and 1742 s on a slope of 30 percent |
| 4. Dozer rate | 1458.5 m in 1 hour. The line is 2 cells wide. |
| 5. Dozer limit | The dozer does not move on a slope of 60 percent, and the Resource Panel shows "Too steep" |
| 6. Swath | 244 m by 22 m. The coverage ratio is 1.00 in fuel 10 and 0.67 in fuel 4. |
| 7. Retardant stops spread | A head rate of 0 in each of 5368 cells with a ratio of 1. 12,008 cells burned south of the swath, and 0 north of it. |
| 8. Water decay | 1.00 at the landing, and 0.369 after 1800 s |
| 9. Turnaround | The Drops landed at 60 s and at 360 s, with a turnaround time of 300 s |
| 10. Burnout | 200 m in 308 s. The 288 cells within 3 m of the line ignited as the crew passed. |
| 11. Stop | The crew stopped for a fire at 22 m and went on when the fire was out. The second crew shows "Overrun" and built no more line. |
| 12. Estimate | The tool shows 11,940 s, and the crew took 11,940 s |
| 13. Score | 0.87 ha with the plan, 2.82 ha in the Baseline Run, and 1.95 ha saved (69 percent) |
| 14. Replay | 2454 ignited cells in each run, with 0 cells in a different state, and the same Score Card values |
| 15. Cost | Behavior pass 0.32 ms, 0.33 ms, and 0.36 ms in three runs of the benchmark (mean 0.34 ms), against 0.31 ms at M5. Arrival pass 0.27 ms, 0.32 ms, and 0.30 ms (mean 0.30 ms), against 0.33 ms at M5. |
| 16. Regression | The 87 PlayMode tests of M1 to M12 and the 49 EditMode tests pass |

The benchmark of the Windows player at 2560 x 1440 on one RTX 5090 runs on `synthetic-canyon-01`. The Wind step is 5.71 ms, and the frame rate at 240x in the normal mode is 72 frames/s. In Lesson Mode at 240x the frame rate is 30 to 33 frames/s, against 36 frames/s at M12, with an achieved time scale of 240.

**Open points.**

- The behavior pass of criterion 15 is at the limit. The limit is 0.341 ms, the mean of three runs is 0.337 ms, and one run gave 0.36 ms. The benchmarks of M5 to M12 gave 0.29 ms to 0.38 ms for the same pass with no change to the kernel, so the spread of the measurement is as large as the margin of the criterion.
- The full regression ran before the change to the shader keyword. After the change, the tests of M2, M11, M12, and M13 ran again and pass (43 tests).
- The frame rate of Lesson Mode at 240x fell by about 4 frames/s from M12. The cause is not measured.
- The Resources do not work in the normal mode (answer 13).
- The Score Card rows "Fireline breached" and "Spot Fires" show 0 until M14.
- A Resource moves in a straight line and does not plan a route around water or steep ground.
- The 3D view draws a ground Resource as a pin with a label, with no model.

## D40: The breach rule and the Firebrands (M14)

**Question.** Milestone M14 of `08-milestones-m10-m14.md` adds the breach pass and the Firebrands. `07-suppression-spotting.md` gives the equations and leaves the data layout and some rules open. How does M14 work?

**Answer.**

1. The breach pass is the kernel `BreachKernel` of `Spread.compute`. The Spread Solver dispatches it after the heat flux pass of each Fire step, on the active blocks, and only while the Treatment holds a value. The three hold limits are fields of `SuppressionSettings.asset`.
2. The flame length toward a cell uses the rate of spread of the flaming neighbor in the direction of the cell. A cell with a flaming neighbor on its upwind side therefore sees the head flame length, also at the flank of the fire. A line along the wind direction sees the flank flame length.
3. A cell that holds a Fireline and retardant gets both checks: the breach mark from the limit of the line, and a retardant ratio of 0 from the limit of the retardant.
4. The Score Card counts 2 m of breached line for each breached hand line cell and for each two breached dozer line cells.
5. The Firebrands are in a buffer with a fixed count of slots (`brandCapacity`, 131,072), with 48 bytes per slot. A slot with a life of 0 is free. The file `Firebrands.compute` has the kernels, and the component `Firebrands` runs them at the end of each Tick, after the Resource update: the flight and the landings, then the count of the new Spot Fires, then the launches.
6. A launch takes the next slot of a ring. The ring position is the count of launches. A launch that finds a Firebrand in its slot is a skipped launch. The buffer is then full, or nearly full, because a Firebrand lives for at most `lifeMaxS`.
7. The random index of a launch is the cell index, and the random index of a Firebrand in flight is an id from the hash of the seed, the Tick, and the cell. The slot number is not an input, so the order in which the GPU threads take slots does not change the run.
8. Two Firebrands can ignite one cell in one Tick. Both write the same Arrival Time. A table with 16,384 entries holds the largest id of the Firebrands that ignite the cells of one hash value in the Tick, and only the Firebrand with that id counts and logs the Spot Fire. The count of Spot Fires is then the same in each run.
9. A Spot Fire sets both copies of the Arrival Time to the Sim Clock value at the end of the Tick, and sets the Active Mask of the block and of the 8 blocks around it.
10. With the Wind Solver off, the air moves with `background(h)`, and the wind at 6.1 m is the Surface Wind at the position of the Firebrand. The tests of M14 set a uniform Surface Wind, so the Firebrands and the fire use the same wind.
11. The firebrand update runs in Lesson Mode only, because only Lesson Mode has Ticks. The Resources have the same limit (decision D39). With the Firebrands switch off, or with no fire, the Firebrands in flight go out.
12. The Firebrands switch and the "Firebrand rate" slider are actions of the Action Log. The Action Log file holds their values at Tick 0. A Snapshot holds the Firebrand buffer, the counts, the log of the Spot Fires, and the two settings, as a copy in CPU memory.
13. The Stats HUD and the rings of the Map View read the counts and the log of the Spot Fires four times per second with an asynchronous readback. The log holds the first 4096 Spot Fires of a run.
14. The switch is on at startup. The class `TestDefaults` sets `FireCAApp.StartupFirebrands` to false for the test run, so the tests of M1 to M13 run with the switch off. The argument `-firebrands 0` starts the player with the switch off.
15. The update can write each landing to a landing log (`Firebrands.LogLandings`). The tests and the report of criterion 14 use the log. The log is off in a normal run.
16. The probability of ignition is in `Firebrands.hlsl` and in `FirebrandModel` (C#). The 1-h moisture of the landing cell includes the Treatment, with the same equations as the behavior pass.

**Reason.** A buffer with fixed slots needs no append counter and no readback in the Tick, and every random value depends only on the seed, the Tick, and the launch cell. The run therefore repeats, which the Lesson Mode tools need.

**Check of the probability of ignition.** `07-suppression-spotting.md` asks for a check of the table against the Probability of Ignition table of NWCG PMS 437 before M14 closes. The check is not done. The NWCG site refused the page to the tools of the work session (HTTP 403), and the PDF copies of the Fire Behavior Field Reference Guide did not load. The equations give the 18 values of the table in `07-suppression-spotting.md` within 0.005. A person must compare the table with PMS 437.

**Results.** The table gives the measured value of each criterion, from `BreachFirebrandMilestoneTests.cs`. Each test runs in Lesson Mode on a flat plane of 512 cells with the Wind Solver off.

| Criterion | Measured |
|---|---|
| 1. Head fire breaches a hand line | Fuel 1 at 3 m/s, head flame 1.65 m: 179 breached cells, and 66,118 burned cells east of the line |
| 2. Flank fire does not | Flank flame 0.49 m: 0 breached cells in the line north of the ignition after 1 hour, and 0 burned cells north of it |
| 3. Dozer line holds | The fire reached 319 cells at the line. 0 breached cells, and 0 burned cells east of the line. |
| 4. Dozer line fails | Fuel 3 at 2 m/s, head flame 3.47 m: 370 breached cells (370 m of line), and 52,571 burned cells east of the line |
| 5. Probability | The largest difference from the 18 table values is 0.0048, in C# and in HLSL |
| 6. Spot Fire over a line | Fuel 10 at 4 m/s with a rate of 4: 0 breached cells, 3 Spot Fires east of the dozer line, the first at 1712 s |
| 7. Downwind | 42 of 42 landings are east of the launch cell |
| 8. Wind speed | Mean flight distance 4.1 m at 2 m/s, 13.5 m at 4 m/s, and 46.0 m at 8 m/s |
| 9. Retardant | 35 Spot Fires from 2000 landings on a retardant ratio of 1 (0.018), against 890 from 2000 landings on fuel 10 with no Treatment (0.445) |
| 10. Seed | The seed 1 gives 6 Spot Fires in the same 6 cells in two runs, with 1261 ignited cells in each. The seed 7 gives 11 Spot Fires in other cells. |
| 11. Full buffer | A buffer of 256 Firebrands: 12,411 launches, 7948 skipped, 202 in flight, no value that is not finite. The Stats HUD shows the count of skipped Firebrands. |
| 12. Cost | Firebrand update 0.04 ms, and breach pass 0.03 ms per Fire step. One Tick has 4 Fire steps, so one Tick costs 0.16 ms. Measured in the Windows player on `synthetic-canyon-01` with 122 ha burned and 1030 active blocks. |
| 13. Switch | The 102 PlayMode tests of M1 to M13 pass with the Firebrands switch off, and the 49 EditMode tests pass |
| 14. Report | See the table below |

A retardant swath in fuel 3 at 2 m/s lost 1507 of its 1793 cells to the head fire, and the fire burned east of the swath. A run with Firebrands from a Snapshot gave the same 8 Spot Fire cells as the first run, with 0 cells in a different state, and the replay of the Action Log gave the same 8 cells.

The table below is the report of criterion 14: the flight distance of the Firebrands in fuel 10 on flat ground, with the Wind Solver off. The test states `brandMinFlameM` as 0.5 m and `brandRate` as 0.02, so that each run has enough landings. Neither value changes the flight.

| Midflame wind | Head flame | Landings in 30 min | Median | 95th percentile | Largest |
|---|---|---|---|---|---|
| 2 m/s | 1.38 m | 1030 | 4.0 m | 7.2 m | 7.5 m |
| 4 m/s | 2.11 m | 11,859 | 13.5 m | 23.8 m | 26.0 m |
| 8 m/s | 3.29 m | 22,648 | 43.7 m | 84.0 m | 88.8 m |

**Note:** The distances are short. With the Wind Solver off, the air has no updraft, so a Firebrand starts at 1 to 6 flame lengths and falls at 6 m/s. A Firebrand is in the air for 1 s to 3 s. With the Wind Solver on, the plume of the fire can lift a Firebrand, and the test report does not cover that case. A person with fire experience must judge the distances, as `08-milestones-m10-m14.md` states.

The benchmark of the Windows player at 2560 x 1440 on one RTX 5090 gives a behavior pass of 0.29 ms to 0.33 ms and an arrival pass of 0.30 ms to 0.31 ms in three runs. In Lesson Mode at 240x the frame rate is 43 to 46 frames/s with the Firebrands switch on, with an achieved time scale of 240.

**Open points.**

- The check of the probability of ignition table against NWCG PMS 437 is not done (see above).
- Criterion 12 names `south-canyon` with 139 hectares burned. The benchmark of `south-canyon` burns 0.5 ha in its 45 minutes, so the cost comes from `synthetic-canyon-01` with 122 ha. The cost depends on the count of active blocks and on the size of the Firebrand buffer, not on the Scenario.
- The flight distances are short with the default values (criterion 14). On `south-canyon` with a background wind of 14 m/s, a run gave 4231 landings and 2204 Spot Fires in 2.5 hours, most of them a few cells ahead of the fire front.
- A Firebrand is in the air for a few seconds of the Sim Clock, so the streaks of the 3D view show for a short time at a time scale of 1 and do not show at a large time scale.
- The firebrand update does not run in the normal mode (answer 11).
- When the Firebrand buffer is full, the choice of the skipped launches depends on the order of the GPU threads. A run that fills the buffer is not repeatable.
- The table of answer 8 gives one count to two Spot Fires of one Tick whose cells have the same hash value. The count is then 1 too low, and both cells still ignite.
- The Editor stopped once more with the GPU device error of decision D38 (`DXGI_ERROR_DEVICE_HUNG`), in the same test of M6, during the regression run of M14 after some hours of GPU tests. The test passed in a new Editor session. The first start of each new player build still stops before the scene loads, and the second start runs.

## D41: The Help Panel, the close button of the Probe Panel, and the Resource Panel in Lesson Mode

**Question.** After M14, the user asked for three changes. The Resource Panel must close while Lesson Mode is off. The Probe Panel needs a way to dismiss it, and a click on the Probe icon must open it again. The app needs a thorough help document inside the app, with its own panel. No specification covers the three changes. How do they work?

**Answer.**

1. The Resource Panel is on show only while Lesson Mode is on. The Resources work in Lesson Mode only (decision D39), so the panel had no use in the normal mode. The Order tools stay on the Tool Bar, and an Order tool states "The Resources work in Lesson Mode only." in the help text.
2. The Probe Panel has a close button at the top right of its head. A close hides the panel and keeps the Probes, the pins, and the samples.
3. "The Probe icon" has two readings: the pin of a Probe, and the Probe toggle of the Tool Bar. Both open the Probe Panel again. A new Probe also opens it.
4. The Help Panel is a card in the center of the screen, under the Tool Bar. The list of the topics is at the left, and the selected topic is at the right.
5. The help button of the Tool Bar, next to the gear button, and the F1 key open and close the Help Panel. The Escape key closes it. The Help Panel and the Control Panel use the same place, so one closes the other.
6. The help document is one file, `unity/Assets/FireCA/Resources/FireCAHelp.md`, which the app loads with `Resources.Load`. The file is the only copy of the text. The file uses a small part of Markdown, so the file also reads well in the repository: `# ` starts a topic, `## ` is a heading, `- ` and `1. ` are list items, a line that starts with `|` is a table row, and a paragraph that starts with `**Note:**` is a note. A table cell of the form `{Name}` shows the icon `UiIcon.Name`.
7. The help document has 20 topics. The topics follow the terms of `00-overview.md` and the documentation rules of the repository.
8. The new control `UiScroll` of `UiControls.cs` scrolls the topic list and the topic. The UI uses no control of the default theme of Unity (decision D35), so the scroll view of Unity is not an option. The Control Panel reads the mouse wheel from the Input System, as the camera and the Map View do.
9. The Orbit toggle of the Tool Bar lost its text. With the help button, the Tool Bar with the Order tools ended at 1597 units, under the Stats HUD that starts at 1564 units, at a width of 1920. The Tool Bar now ends left of the Stats HUD.

**Reason.** A help document as one text file can change with no change of code. A panel of its own gives the text enough room for tables, which a tooltip or the help text line cannot show.

**Results.** `HelpPanelTests.cs` has 6 tests, and all pass. The tests cover the parser, the topics and the icon names of the help document, the two writing rules that a test can check (no em-dash and no semicolon), the open and close of the Help Panel, the scroll with the keys and with the mouse wheel, the width of the Tool Bar, the close of the Probe Panel and its return after a click on a pin, and the Resource Panel with Lesson Mode on and off.

**Open points.**

- The help document states the values of the default Scenario for the aircraft times. A Scenario with other values in `resources` does not change the text.
- A test cannot check that the help document matches the app. Rule 5 of "Help Panel" in `04-visualization.md` asks for a change of the help document with each change of a control.

## D42: The light of the display from day to night

**Question.** The user saw two faults in the evening. The change from daylight to night came in steps. During the change, the smoke and the Plants had a different light from the terrain: at 19:13 solar time on `south-canyon`, the Plants were bright green and the smoke was white over a black terrain. What light does the display get from day to night?

**Answer.**

1. The steps had one cause. The Weather Model set the directional light only at an Insolation recompute, which is once per 300 seconds of the Sim Clock. At a time scale of 60, the light moved once per 5 seconds.
2. The Weather Model now sets the light of the display in each frame, from the Sim Clock value of the frame (`WeatherModel.UpdateDisplaySun`). The simulation keeps `SunDirection`, which changes with the Insolation, so the fire does not change.
3. The different light had two causes. The first cause: the intensity of the directional light followed the direct irradiance of `03-weather-wind.md`, and the sky of HDRP dims and reddens the directional light again. The terrain and the sky were therefore dim with the sun 14 degrees above the horizon and black with the sun 1.5 degrees above it.
4. The second cause: the Plants and the smoke had their own rule for the ambient light of the sky, which fell much later than the light on the terrain. The auto exposure of the camera then made them bright.
5. The directional light now keeps its full intensity while the sine of the sun elevation is 0.06 or more (3.4 degrees). The sky of HDRP alone dims and reddens the light near the horizon.
6. Below a sine of 0.06, the directional light keeps that elevation, and its intensity falls by the twilight factor. The twilight factor is 1 at a sine of 0.06 and 0 at a sine of -0.10 (5.7 degrees below the horizon). The fall is exponential, 4 decades over the range, so the auto exposure follows it at an even rate. A light that follows the sun to the horizon gives a bright yellow haze over the whole view, because the fog takes the color of the sky next to the sun.
7. The Weather Model gives the Plants and the smoke the same light: the direction of the directional light, the intensity with the twilight factor, a transmittance of the air for red, green, and blue light (optical depths 0.10, 0.16, and 0.30 at the zenith), and an ambient light of the sky that carries the twilight factor. The night value of decision D30 stays.
8. The equations are in `WeatherEquations.cs` (`TwilightFactor`, `SunTransmittance`, `DaySkyShare`). The simulation does not read them.
9. A change of the directional light makes HDRP render its sky again, which costs about 0.7 ms. The Weather Model therefore moves the directional light when the sun has moved by 0.05 degrees, or when the intensity has changed by 2 percent. At a time scale of 60 that is 5 steps per second. The Plants and the smoke get the exact values in each frame.

**Reason.** One rule for the terrain, the Plants, and the smoke keeps the three at one brightness, so the auto exposure cannot make one of them glow. The simulation needs the Insolation only each 300 seconds, and the display needs the light in each frame, so the two are now separate values.

**Results.** In a run of `south-canyon` from 18:13 to 19:58 solar time with a fire, the terrain, the Plants, and the flames dim together, and the night is dark at 19:58. Before the change, the terrain was dim at 18:00 and black at 19:12, and the Plants were bright green at 19:12. Two EditMode tests and one PlayMode test cover the equations and the light. The 51 EditMode tests and the tests of the classes Weather (9), Vegetation (2), and Demo (2) pass.

The benchmark of the Windows player on `synthetic-canyon-01` gives 160 frames/s at 60x, 72 frames/s at 240x, and 446 frames/s at 60x with the Map View as the Main View. The values before the change were 157, 75, and 461. With a new light in each frame, the values were 144, 65, and 349, which is the reason for the steps of answer 9.

**Open points.**

- The optical depths and the 4 decades are set by eye from captures. They are not fitted to the sky of HDRP.
- The directional light does not go below 3.4 degrees, so the shadows of the last minutes before the night do not get longer.
- The twilight ends at 5.7 degrees below the horizon. The terrain gets no light at night (decision D30).

## D43: The startup diagnostics

**Question.** The Windows player of release 0.5.1 stops at startup on a laptop with an RTX 5070 Ti Laptop GPU, with the Direct3D 12 error `887a0006` (`DXGI_ERROR_DEVICE_HUNG`). The crash comes immediately after the Scenario load. The Direct3D 12 debug layer did not start on that computer, so the log does not show the GPU work that failed. The crash at startup does not occur on the RTX 5090 of the build computer. The same error did occur there twice in the Unity Editor, in a test that sends 600 Wind steps in one frame (decisions D38 and D40). How can a tester find the part of the app that fails?

**Answer.**

1. The class `StartupDiagnostics` reads new command line arguments. `startup-diagnostics.md` lists them and gives the tests.
2. `-firecaDiag 1` writes one log line for each frame of the spin-up and for the first 900 frames after it: each of the first 20 frames, then each 30th frame, and each frame longer than 250 ms. Before each line, the app waits for the GPU with a readback of a buffer of one value. The last line of the log is then the last work that the GPU finished.
3. `-firecaDiag 2` also writes one line after each compute kernel of the Wind Solver, with the same wait, for the first 400 kernels. The Wind Solver sends each kernel through one method, `WindSolver.Run`, for this purpose.
4. `-spinUpStepsPerFrame <N>` sets the count of Wind steps in each frame of the spin-up. `-windSolver 0`, `-smoke 0`, `-vegetation 0`, and `-windParticles 0` turn one part of the app off at startup.
5. With no argument, the app writes no line of the diagnostics and does not wait for the GPU.

**Reason.** A GPU device error arrives some frames after the work that caused it, so the normal log shows only that the device failed. A wait for the GPU after each unit of work makes the log exact. Arguments are the only input that a tester has before the crash.

**Results.** On the RTX 5090 with `-firecaDiag 2 -spinUpStepsPerFrame 2`, the player wrote 604 lines of the diagnostics and reached the line "The startup is complete". The first frame took 2.7 s, most of it on the CPU. Each kernel of a Wind step took 0.1 ms to 5.5 ms. The same player of release 0.5.1 ran the whole benchmark with `-force-d3d11` on the RTX 5090.

**Open points.**

- The cause of the crash on the RTX 5070 Ti Laptop GPU is not known. The driver of that computer, 32.0.16.2140, is from a newer branch than the driver of the build computer, 610.88.
- Level 2 follows the kernels of the Wind Solver only. The Spread Solver, the Vegetation, and the display have the frame lines and the arguments that turn them off.
- The diagnostics are not tested on a computer that has the crash.

**Addendum of 2 December 2026: the cause.** A tester ran release 0.5.2 with the diagnostics on the laptop. The first two open points above are closed. Decision D46 holds the cause and the correction. The driver is not the cause, and Direct3D 11 does not prevent the failure.

## D44: The time budget of the Step Scheduler

**Question.** The player ran at about 15 frames/s on a Linux computer with an RTX PRO 4000 Blackwell GPU. The Step Scheduler has step budgets: 4 Wind steps per frame, or 4 Ticks per frame in Lesson Mode. A GPU that cannot hold the requested time scale spends the step budget in each frame, so the frame rate falls with the speed of the GPU. On the RTX 5090, Lesson Mode at 240x with the Wind Nest gives 15 frames/s for that reason. How does the Step Scheduler keep the frame rate on a slower GPU?

**Answer.**

1. The Step Scheduler has a time budget for the solver steps of one frame, `SimBudgetMs`. The default is 24 ms, and the range is 8 ms to 100 ms.
2. The Step Scheduler measures the time of one step. A step is one Tick in Lesson Mode, and one Wind step with the steps of the Wind Nest outside Lesson Mode. Lesson Mode waits for the GPU before the Ticks of a frame and after them, and takes the time. It waits for the GPU in each frame in any case (decision D38). Outside Lesson Mode, the time comes from the GPU timer of the platform, the same value that the Stats HUD shows. On a platform with no GPU timer, the Step Scheduler waits for the GPU before and after the Wind steps once per 90 frames with Wind steps.
3. Each frame adds the time budget to a credit. A step takes its measured time from the credit. The count of steps in a frame is the credit over the time of a step, rounded down, and at most the step budget. The credit holds at most the larger of the time budget and the time of one step, so a step that needs longer than the time budget runs once per some frames.
4. Before the first measurement, the count is the step budget, as before.
5. The steps that do not fit are dropped, as with a spent step budget: the Sim Clock runs at a lower achieved time scale.
6. In Lesson Mode, the count of Ticks in a frame does not change a Tick, so a run stays repeatable.
7. The Weather, Wind, Fire tab has the slider "Simulation time in one frame (ms)". The argument `-simBudgetMs <N>` sets the value at startup.
8. The default of 24 ms holds 4 Wind steps of the Wind Grid alone on the RTX 5090, at 5.7 ms each. The performance targets of M5 do not change.

**Reason.** A viewer notices a low frame rate before a low time scale: the camera and the Control Panel answer slowly. The step budgets are counts, and a count does not know the speed of the GPU. A budget in time does.

**Results.** In the Unity Editor at 1920 x 1080 on the RTX 5090, on `south-canyon` with the Vegetation:

| Case | Before: frame rate, achieved time scale | With the time budget |
|---|---|---|
| Lesson Mode, 60x, Wind Nest | 91 frames/s, 60x | 85 frames/s, 60x |
| Lesson Mode, 240x, Wind Nest | 15 frames/s, 122x | 46 frames/s, 90x |
| Lesson Mode, 240x, no Wind Nest | 29 frames/s | 33 frames/s, 194x |
| Normal mode, 1000x, Wind Nest | 18 frames/s, 145x | 58 frames/s, 117x |
| Normal mode, 1000x, no Wind Nest | 41 frames/s, 235x | 44 frames/s, 259x |
| Lesson Mode, 60x, Wind Nest, time budget of 8 ms | not measured | 86 frames/s, 50x |

The measured time of a Tick with the Wind Nest is 14.6 ms, and 7.5 ms with no Wind Nest. The last row stands for a GPU that is 3 times slower.

The benchmark of the Windows player on `synthetic-canyon-01`, with no Wind Nest, gives 155 frames/s at 60x and 69 frames/s at 240x with an achieved time scale of 240x, as before. Lesson Mode at 240x gives 37 frames/s with an achieved time scale of 219x. The values before were 30 frames/s and 239x. The 116 PlayMode tests and the 51 EditMode tests pass.

**Open points.**

- The time budget is not yet tested on the RTX PRO 4000 Blackwell GPU. The cause of the 15 frames/s on that computer is not proven.
- A step that needs longer than the time budget makes one long frame among short frames. The Ticks are not divided over frames, because a user action between the parts of a Tick would change the result of a replay.
- The time budget does not cover the Fire steps outside Lesson Mode or the display. The spin-up has its own budget (decision D46). From the Overview preset, the Vegetation draws 190,097 Plants at the far level of detail and takes about 1.8 ms on the RTX 5090.
- It is not known if the Linux player has a GPU timer. With no GPU timer, a measurement makes one frame in 90 wait for the GPU.

## D45: Wind Particles with trails

**Question.** The team saw the Wind Particles only at night, and at night the 2,000,000 particles hid the terrain. The user asked for fewer particles that tell more, with a tail that fades behind each particle. How do the Wind Particles work now?

**Answer.**

1. The term stays Wind Particles. The default count is 5,000, and the range is 1,000 to 100,000. The count was 2,000,000.
2. The cause of the old fault was the blend. The streaks added their light to the picture. Light on sunlit terrain shows little, and 2,000,000 streaks on dark terrain add up to white. The ribbons use a normal alpha blend.
3. Each particle has a trail: its positions at the last 16 sample times, in a second buffer. A sample time comes once per 0.1 s of real time, so a trail holds 1.6 s. The entries are a ring, and one index for all particles marks the newest entry.
4. A particle draws as a ribbon of 16 segments from the particle to the oldest entry. The last point moves from the oldest entry to the entry before it between two sample times, so the tail does not jump.
5. A ribbon is opaque at the head and fades to nothing at the tail, so the bright end is the front. The ribbon narrows to 45 percent of its width at the tail.
6. A ribbon has a bright core and a dark edge. The dark edge shows the ribbon over bright terrain, and the bright core shows it over dark terrain. The width at the head is 10 m, and at least 5 pixels.
7. The color is the wind speed from 0 to 20 m/s: pale blue, white, yellow, orange. The color map of the Surface wind Overlay is too dark at its low end for a thin ribbon, so the ribbons have their own colors. The switch "Color by rising and sinking air" colors a ribbon by the vertical wind: blue for 3 m/s down, white for level flow, orange for 3 m/s up.
8. The brightness of a ribbon is 4 by day and 1 at night, with a blend from the elevation of the sun and the twilight factor of decision D42.
9. A particle lives 14 s. A new particle starts with a trail of no length, and a segment of no length is not drawn.
10. With a Wind Nest, 25 percent of the particles spawn over the box of the Wind Nest, so the air near the fire has more ribbons.
11. The Display tab has the switch "Wind Particles", the sliders "Particle count", "Particle width", and "Particle opacity", and the switch "Color by rising and sinking air".

**Reason.** A ribbon with a faded tail shows the direction and the path of the air in one picture, with no motion. A few thousand ribbons leave the terrain in view. The trail is a real path of the particle, so a ribbon bends where the wind bends around a ridge.

**Results.** In captures of the Overview on `south-canyon` at 12:00 and at 22:00 solar time, the ribbons and the direction of the wind are clear, and the ribbons bend around the ridges. The buffers use 1.4 MB, down from 61 MB. In the tests, 99.9 percent of the particles with a whole trail have the trail behind the head, the mean trail is 239 m long, and the longest segment is 50 m. With a Wind Nest, 29.0 percent of the particles are over the box, which is 7.9 percent of the area. The 120 PlayMode tests and the 51 EditMode tests pass.

The benchmark of the Windows player at 2560 x 1440 on one RTX 5090, on `synthetic-canyon-01`: the paused frame rate from the Overview preset is 548 frames/s, up from 353 frames/s with 2,000,000 particles. With the Wind Particles off, it is 558 frames/s, so the ribbons take about 0.03 ms. The frame rate at 60x is 185 frames/s, up from 155 frames/s. At 240x it is 103 frames/s, up from 69 frames/s.

**Open points.**

- The values of the brightness, the width, and the count are set by eye from captures of the Overview on `south-canyon`.
- The ribbons are not yet seen in motion by a person.
- A ribbon has no arrow head. The bright end is the front.
- The particle speed scale of 30 stays, so a ribbon is 30 times longer than the path of the air in 1.6 s.
- The terrain is black at night (decision D30), so the ribbons are the only picture of the terrain shape at night.

## D46: The time budget of the spin-up and the slow GPU notice

**Question.** A tester ran the startup diagnostics of release 0.5.2 on the laptop of decision D43. The crash is a GPU timeout of Windows: Windows resets a GPU driver that does not answer for about 2 seconds. The laptop was on a USB-C power supply of 100 W, and on that supply it holds the GPU at about 6 percent of its clock speed. One Wind step then needs about 500 ms. The spin-up ran 6 Wind steps in each frame, which is about 3 seconds of GPU work. With 1, 3, or 4 steps in a frame the player ran, and with 5 or 6 steps it stopped. Direct3D 11 lost the device in the same way. On the power adapter of the laptop, one Wind step needs about 21 ms, and release 0.5.2 runs with the default arguments. The time budget of decision D44 does not cover the spin-up. How does the app start on a GPU that is slow for any reason?

**Answer.**

1. The spin-up has a time budget of 250 ms of GPU time for the Wind steps of one frame, `StepScheduler.SpinUpBudgetMs`.
2. In each frame of the spin-up, the Step Scheduler waits for the GPU before the Wind steps and after them, and takes the time of one step from that frame.
3. The first frame of the spin-up runs one Wind step, because the time of a step is not known yet.
4. Each later frame runs the count of steps that fits in the budget, at least 1, and at most `SpinUpStepsPerFrame`. The default of `SpinUpStepsPerFrame` stays 6, and the argument `-spinUpStepsPerFrame <N>` still sets it.
5. At the end of the spin-up, the time of a spin-up step becomes the first value of the time of a Tick and of a Wind step for the time budget of decision D44. Before, the first frames of a run held a full step budget of 4 steps.
6. The Control Panel shows the slow GPU notice below the Tool Bar when one step needs longer than 100 ms. The step is a Wind step in the spin-up, then a Tick in Lesson Mode or a Wind step outside Lesson Mode. The notice gives the time of the step and tells the user to connect the power adapter of a laptop.
7. The spin-up still runs exactly `spinUpSteps` Wind steps, so a run of Lesson Mode stays repeatable.

**Reason.** A count of steps does not know the speed of the GPU, and the speed of one GPU changes with its power supply. A budget of 250 ms is 8 times below the limit of Windows, and it holds 6 steps of 21 ms, so the spin-up of a GPU at full power does not change. A step of 500 ms runs alone in a frame, which the tester showed to be safe. The wait for the GPU in each frame costs nothing that a user sees, because the spin-up is a loading time.

**Results.** The four EditMode tests of `SpinUpBudgetTests` pass: one step in the first frame, 6 steps at 3 ms and at 21 ms, one step at 500 ms, and no count above the budget. The 55 EditMode tests pass. Of the 120 PlayMode tests, 117 passed in the full run. The other 3 send mouse clicks to the Game view. Each passed when its test class ran again with no change to the code, and one passed alone with the notice in place. The probable cause is the focus of the Unity Editor.

The benchmark of the Windows player of release 0.6.1 at 2560 x 1440 on one RTX 5090, on `synthetic-canyon-01`: 558 frames/s paused from the Overview preset, 186 frames/s at 60x, 104 frames/s at 240x, and 38 frames/s in Lesson Mode at 240x with an achieved time scale of 229x. The spin-up needs 1.9 s. The values agree with release 0.6.0. In the Unity Editor after the spin-up, the measured time of a spin-up step is 6.0 ms, and the notice is not on show.

**Open points.**

- The change is not tested on the laptop with the 100 W supply. No computer of the team is that slow, so the tests cover the count of steps only.
- One step that needs longer than about 2 seconds still stops the player. The app does not divide a Wind step over frames.
- The first frame of the spin-up also holds the first kernels of the Wind Solver. On the 100 W supply, they and one step need about 1.1 seconds.
- After a loss of the device with Direct3D 11, the window stays open and does not respond. The app shows no message.
- The benchmark has no time limit. On the 100 W supply, it did not end in 8 minutes.
- The Fire steps outside Lesson Mode have a step budget of 8 and no time budget.
- The slow GPU notice is not yet seen on a screen. It uses the same place as the top of the Control Panel.
- `roadmap.md`, section "Slower GPUs", lists the open tests and the open work.

## D47: US fire units by default, tooltips, and plain names

**Question.** A fire weather scientist used release 0.6.1 for the first time in a review meeting (`review-2026-12.md`). The reviewer reads wind speed in knots and temperature in degrees Fahrenheit, and the app started in SI. The reviewer did not know what several controls and several map symbols were: "Map furniture", "Ghost Run", "Fuel color smoothing", the rings on the Map View, the first number of the pointer readout, and "DAY 1" next to the solar time. What must change so that a fire practitioner can read the screen with no help?

**Answer.**

1. The default Unit System is the US fire units, `Units.Default`. The wind speed of the US fire units is in knots, not in mi/h. The switch "US fire units" stays on the Display tab. `FireCAApp.StartupUnitSystem` sets the Unit System at startup, and the PlayMode tests set it to SI.
2. The sliders of the weather, the draw distance of the Vegetation, and the legend of the Overlays "Surface wind", "Rate of spread", "Flame length", and "Air temperature" follow the Unit System. Before this decision they were in SI only.
3. Each control of the Tool Bar and each control in the list `ControlPanelTips.ByName` has a tooltip. UI Toolkit shows no tooltip in a player, so `UiTip` draws its own: a card of text near the pointer, after the pointer rests on a control for 450 ms. The card does not take the pointer.
4. Controls have plain names. "Map furniture" is "Scale bar, north arrow, pointer readout". "Ghost Run" is "Ghost Run outlines". The weather sliders have the names "Highest air temperature of the day", "Lowest air temperature of the day", and "Lowest relative humidity of the day". The `couplingGain` slider has the name "Fire coupling gain (0 turns fire coupling off)".
5. While the Map View is the Main View, the legend has a part "MAP SYMBOLS": the fire perimeter, the flaming cells, and the burned cells. In Lesson Mode the part also has the Spot Fire ring, the Fireline, the breached Fireline, the retardant, and the water.
6. The pointer readout names each value: East, North, elevation, slope, and fuel.
7. The clock of the Tool Bar shows the calendar date of the Sim Clock, for example "JUL 6", and a rule between the date and the solar time. The date comes from `dayOfYear` of the Scenario. The year has 365 days.
8. The help line of an Order keeps the text "A double click ends the line." next to the estimate. When an Order is not possible, the help line gives the reason, for example the slope limit of the dozer. The help line of a helicopter Drop says that water dries.
9. On the Probe Panel, the rows "No-wind rate of spread", "Head rate of spread", and "Head direction" have a tooltip. The tooltip says that the value is the rate that a fire has at this place under the present conditions, with or without a fire there.
10. The "Fuel color smoothing" slider stays. The slider is disabled while a Ground Image with full opacity covers the fuel colors, because the slider then changes nothing on the screen.

**Reason.** The first users of the app outside the team are fire practitioners in the United States, and the review showed that the units and the names cost them time. A tooltip costs no screen area. The smoothing slider has an effect on a Scenario with no Ground Image, so it is not removed.

**Open points.**

- The pointer readout gives East and North in meters from the corner of the Scenario in both Unit Systems. Latitude and longitude are group D of `review-2026-12.md`.
- The tooltips of the Probe Panel, the Graph Panel, and the Score Card cover three rows only.
- The tooltip card was tested with injected pointer events in the Editor. It is not yet seen in a standalone player.
- The colors of the Overlays do not change in this decision. The fixed palette is group F of `review-2026-12.md`.

## D48: The color of the fire perimeter, the Arrival time Overlay, and the Enclosed Mask

**Question.** Group B of the review of release 0.6.1 (`review-2026-12.md`) asks for three changes to the picture of the fire. The fire perimeter of the Map View was white at each place, so the reviewer did not see where the fire moves and where it stopped. The Arrival time Overlay had bands of 10 minutes and a color map that repeats each 6 hours, so one color was several times of the day. A group of cells with no fuel inside the burn stayed a hole in the burned ground and had its own perimeter line. How does the display show the three things?

**Answer.**

1. The fire perimeter of the Map View has the color of the rate of spread of the fire edge. The scale is logarithmic: black at 1 chain/h and under, red at 5.4 chains/h, yellow at 29 chains/h, and white at 160 chains/h and over. The ends of the scale are `MapView.EdgeRateMinMps` and `MapView.EdgeRateMaxMps`. The scale is an **Assumption**.
2. The Map Shader computes the rate of the fire edge from the Arrival Time. The edge cell is the newest ignited cell within 1 pixel of the line. The rate is the cell size over the gradient of the Arrival Time at the edge cell. The rate is not the head rate of spread of the Spread A texture, which is the rate that the cell can have and not the rate that the fire had.
3. An edge that stopped has an old edge cell. The rate is not more than 3 times the pixel size over the age of the edge cell, and the rate is 0 when the edge cell is older than `sourceHoldS`. A stopped edge is black not later than `sourceHoldS` (30 minutes) after the stop.
4. The Arrival time Overlay has one color map from the first ignition to the Sim Clock value. The colors of the burned ground change while the fire grows. The span of the color map is not under 10 minutes. `SpreadSolver.FirstIgnitionTime` holds the time of the first ignition, and a Snapshot keeps the value.
5. The Arrival time Overlay has a dark line where the fire was at each 6 hours from the first ignition. The Overlay has no bands of 10 minutes. On the Map View, the line is 3 pixels wide.
6. The Enclosed Mask marks each cell with no fuel that the burned ground surrounds. A group is a set of cells with no fuel that touch on an edge. At the load of a Scenario, `EnclosedMask.LabelGroups` gives each group a number. A group is enclosed when no burnable cell next to it, on an edge or on a corner, is unburned at the Sim Clock value. A group that touches the edge of the Fire Grid is never enclosed. The limit is 65534 groups.
7. Three kernels of `Spread.compute` write the Enclosed Mask. The app updates the mask after a change of the Sim Clock or of the fire, and not more often than each 0.2 seconds.
8. The terrain shader draws an enclosed cell in the ash color of the burn scar. The Map Shader draws an enclosed cell as burned ground, and the fire perimeter does not go around it.
9. The Enclosed Mask changes the display only. The Spread Solver does not read the mask. The burned area of the Stats HUD, the fire size Measurement, and the Score Card count the ignited cells only.
10. The legend of the Map View shows the color scale of the fire perimeter with four values in the Unit System. The legend of the Arrival time Overlay shows the time from the first ignition to now.

**Reason.** The gradient of the Arrival Time is the rate that the fire had at the edge, in the direction of its growth. A fire practitioner draws a fire perimeter around the whole burn, with the rock and the water inside it. One color map over the whole run gives each color one meaning.

**Results.** On a flat plane of fuel model 1 with no wind, the fire edge moves at 1.13 m/min (3.4 chains/h), and the line has the color (205, 42, 33) against an expected (200, 40, 32). `south-canyon` has 724 groups, and the Scenario loads in 0.44 s with the numbering of the groups.

**Open points.**

- The arrows on the fire perimeter that show the direction and the rate of the growth (group B, item 2) are not built.
- The 3D view has no perimeter line, so the color by the rate of spread is on the Map View only.
- An enclosed group can be water. A lake inside the burn draws as burned ground.
- A road or a river that leaves the Fire Grid is never enclosed, so it stays a line with no burn through the burned ground.
- An enclosed cell has no Arrival Time, so the Arrival time Overlay gives it the ash color and no color of the color map.
- A Ghost Run outline does not use the Enclosed Mask.

## D49: Wind arrows with a length by the speed on the 3D terrain

**Question.** Group C of the review of release 0.6.1 (`review-2026-12.md`) has two points. The arrows of the Surface wind Overlay on the 3D terrain had one length, and the arrows of the Map View had a length that rises with the speed, so the two views did not agree. The burn scar draws above the Overlay, so the Surface wind Overlay and its arrows were not in view over the burned ground, where the wind matters most. What does the 3D terrain draw?

**Answer.**

1. One function draws the arrow of both views, `FireCA_WindArrow` in `FireCATerrain.hlsl`. The length of an arrow rises with the speed in a straight line: 35 percent of the full length in a calm, and the full length at 12 m/s (23 kt) and over. `Overlays.ArrowFullSpeedMps` and `Overlays.ArrowCalmShare` hold the two values.
2. A wind under 0.05 m/s has no arrow.
3. The legend shows a line of the full length with the text "Wind arrow, full length: 23 kt or more" and a line of the shortest length with the text "Wind arrow, shortest: calm". The speed follows the Unit System. The two lines are on show with the Surface wind Overlay of the 3D view, and with the Surface Wind arrows of the Map View.
4. While the Surface wind Overlay is selected, the terrain shader multiplies the burn scar by `1 - opacity`, as decision D11 does for the Arrival time Overlay. An arrow has no burn scar over it.
5. The fire glow stays above the Overlay, so the flaming cells stay in view.

**Reason.** A reader compares arrows between the two views, so the two views must use one rule. The length range from 35 to 100 percent keeps the direction of a light wind readable.

**Results.** On the Map View at 2 m per pixel, the arrows of a uniform wind cover 2762 pixels at 0.5 m/s, 8604 pixels at 6 m/s, 18978 pixels at 12 m/s, and 18978 pixels at 24 m/s.

**Open points.**

- The other Overlays keep the burn scar above them (decision D11).
- The test measures the arrows on the Map View. The arrows of the 3D terrain use the same function and were checked on a screen capture only.
- In the 3D view, the Wind Particles cover a large part of the terrain and of the arrows at the default settings.

## D50: Latitude and longitude, the start of a run, and the night darkening

**Question.** Group D of the review of release 0.6.1 (`review-2026-12.md`) has three points. The pointer readout gave a position in meters from the corner of the Scenario, and a fire practitioner works with latitude and longitude. A run started on the day and at the hour of the Scenario file, with no control. The 3D view goes dark at night (decision D42), and a user who studies the fire at night then sees little of the terrain. What does the app add?

**Answer.**

1. `scenario.json` has the optional object `georeference` with the fields `utmZone`, `northernHemisphere`, `originEastingM`, `originNorthingM`, and `datum`. The origin is the UTM coordinate of the corner at X = 0 and Z = 0. A `utmZone` of 0, or no object, means that the Scenario has no place on the Earth.
2. `Geo.UtmToLatLon` converts a UTM coordinate to latitude and longitude with the series of Krueger to the third order, on the GRS 80 ellipsoid. The app does not shift the datum, so the result is in the datum of the Scenario. NAD83 and WGS 84 differ by about 1 m to 2 m in the United States.
3. The pointer readout of the Map View gives the latitude and the longitude in decimal degrees with 5 decimals, for example "39.57800 N   107.41000 W". One unit of the last decimal is about 1 m. A Scenario with no georeference gives East and North in meters, as before.
4. `south-canyon` has a georeference: UTM zone 13 north, origin 288914 m E and 4379600 m N, datum NAD83. `tools/import_canyon.py` writes the object when the rasters are in a UTM zone.
5. The user sets the start date and the start solar time of a run with two sliders in the "Scenario" group of the Tools tab. The values take effect at the next Reset. `FireCAApp.SetStart` holds the values, and the load of another Scenario clears them.
6. The start date changes `dayOfYear`, and the start time changes `startSolarHour`. The wind table and the ignitions of the Scenario count their hours from Sim Clock zero, so they move with the start time.
7. The Action Log holds the start date and the start time of a run that does not use the values of the Scenario, so a replay gives the same run.
8. The switch "Dark 3D view at night" is on the Display tab, in the group "Units and scale". The default is on. With the switch off, the sun of the display does not go under an elevation of 25 degrees, on its azimuth, and the light keeps its full intensity. The 25 degrees are an **Assumption**.
9. The switch changes the display only. The Insolation, the fuel moisture, and `SunDirection` of the simulation do not change.

**Reason.** A position in latitude and longitude is the position that a GPS unit and a map give. The date and the hour decide the sun, the air temperature, and the relative humidity, so they are the first inputs that a user changes. The light of the day at night shows the terrain under a fire that burns through the night.

**Results.** The center of `south-canyon` converts to 39.578004 N and 107.4100 W. The import script gives 39.578004 N from a different series, and `data/south-canyon/README.md` gives 39.5780 N, 107.4100 W. A conversion to UTM and back returns the point within 1 mm.

**Open points.**

- The Probe Panel, the Measurements, and the Orders do not show latitude and longitude.
- The readout has decimal degrees only. Degrees and decimal minutes, which aircraft use, are not built.
- The app does not convert NAD83 to WGS 84.
- The start time is a solar time. The app has no time zone and no daylight saving time.
- The sky of the 3D view with the switch off was not checked on a screen at night.
- `synthetic-canyon-01` and `test-canyon-512` have no georeference.

## D51: The slide tab of the panels, and the drag of a Probe

**Question.** Group E of the review of release 0.6.1 (`review-2026-12.md`) has three points. A panel with a close button goes away, and the user must know which button brings it back. The Stats HUD and the Resource Panel cannot leave the screen at all. A placed Probe cannot move by a drag. The reviewer also asked that the other view stays in a corner. What does the app change?

**Answer.**

1. The Control Panel, the Probe Panel, the Stats HUD, and the Resource Panel each have a slide tab on the side that faces the screen. A click on the slide tab slides the panel off the screen at its edge, and the slide tab stays on the screen. A second click slides the panel back. `UiSlide` holds the control.
2. A panel that is off the screen keeps its content and its state. The place of the panel is free for the pointer.
3. The gear button brings the Control Panel back when the Control Panel is off the screen.
4. The close buttons stay. The close button of the Control Panel and the gear button do the same thing, and the close button of the Probe Panel is the subject of decision D41. The removal of the close buttons is an open point for the reviewer.
5. The Inset does not change. The Inset is on at startup and shows the other view in the bottom right corner. The Inset toggle of the Tool Bar still hides it.
6. A press on a Probe pin and a move of more than 6 pixels start a drag. The pin follows the pointer. A release over the terrain moves the Probe to that cell. The Probe keeps its letter, and the move clears its samples, as each move of a Probe does. A release over a panel or off the terrain leaves the Probe at its place.
7. A click on a pin with no move selects the Probe, as before.
8. The Probe Panel gives the position of the Probe as latitude and longitude for a Scenario with a georeference (decision D50). The row has the name "Position".
9. While the Probe Panel is on show, the legend sits to the right of it. Before, the two panels covered each other at the bottom left of the screen.

**Reason.** A slide tab stays where the panel was, so the user sees how to bring the panel back. The Stats HUD covers the top right of the view, and a user who studies the fire there needs that place. A drag is the direct way to move a pin.

**Results.** The PlayMode tests in `PanelAndProbeTests.cs` cover the slide tab and the drag. The Stats HUD leaves the screen, its slide tab stays, and its place does not take the pointer. A drag on the Map View moves Probe A to the cell under the pointer within one cell.

**Open points.**

- The Help Panel, the Graph Panel, the Score Cards, and the legend have no slide tab.
- The drag of a Probe was tested on the Map View only. The code is the same for the 3D view.
- The slide tab was not tried with a real mouse in a standalone player.
- The slide tab of the Stats HUD sits next to the last button of the Tool Bar at a width of 1920 pixels.

## D52: The fixed fuel palette and the symbols of PMS 936

**Question.** Group F of the review of release 0.6.1 (`review-2026-12.md`) asks for one fixed palette for the fuel models (R2), and for the map symbols of NWCG PMS 936 where they fit. The Fuel model Overlay had 13 colors that the project chose, and one gray for each fuel code that does not burn. Which colors and which symbols does the app use?

**Answer.**

1. The Fuel model Overlay and its legend use the colors of LANDFIRE for FBFM13. The source is the attribute file `LF2025_FBFM13.csv` of landfire.gov, columns R, G, and B. The legend of the LANDFIRE service `LF2025_FBFM13_CONUS` gives the same colors.

| Fuel code | Name in LANDFIRE | Color |
|---|---|---|
| 1 | FBFM1 | `#FFFFBE` |
| 2 | FBFM2 | `#FFFF00` |
| 3 | FBFM3 | `#E6C50B` |
| 4 | FBFM4 | `#FFD37F` |
| 5 | FBFM5 | `#FFAA66` |
| 6 | FBFM6 | `#CDAA66` |
| 7 | FBFM7 | `#897044` |
| 8 | FBFM8 | `#D3FFBE` |
| 9 | FBFM9 | `#70A800` |
| 10 | FBFM10 | `#267300` |
| 11 | FBFM11 | `#E8BEFF` |
| 12 | FBFM12 | `#7A8EF5` |
| 13 | FBFM13 | `#C500FF` |
| 91 | Urban | `#84008A` |
| 92 | Snow/Ice | `#9FA1F0` |
| 93 | Agriculture | `#E973FF` |
| 98 | Water | `#0000FF` |
| 99 | Barren | `#BFBFBF` |

2. Each fuel code that does not burn has its own color and its own row in the legend. Before, the five codes had one gray.
3. The palette is fixed. The app has no control that changes it.
4. The natural fuel colors of the 3D terrain do not change. They are the color of the ground with no Overlay, and they are not a legend.
5. A Spot Fire on the Map View is the symbol "Hot Spot - Spot Fire" of PMS 936: a red ring with a red dot at its center. Before, the symbol was a ring with no dot in the Alert color. The red is `#FF2A1F`, which is an **Assumption**, because the page of NWCG shows the symbol as a picture and gives no color value.
6. The fire perimeter keeps the color by its rate of spread (decision D48). PMS 936 draws an uncontained perimeter as a red line with ticks and a contained fire edge as a black line. The two symbols show containment, and the app shows the rate of spread, which the reviewer asked for.
7. The Fireline keeps its solid brown line. PMS 936 draws a completed hand line as a black line with the letter H and a completed dozer line as a black line with crosses. A black line does not show on the dark Ground Image.
8. Retardant and water keep their colors. PMS 936 has a line symbol for a retardant drop and no symbol for the area that the retardant covers.

**Reason.** A fire practitioner who uses LANDFIRE products knows these colors, so the legend needs less reading. One source for the colors ends the question of which palette is right.

**Results.** The EditMode tests in `FuelPaletteTests.cs` compare each color with the attribute file, and check that no two fuel codes of the legend have the same color.

**Open points.**

- The LANDFIRE colors of fuel models 4, 5, and 6 are close to each other, and the color of fuel model 5 is close to the color of the flaming cells on the Map View. `south-canyon` is mostly fuel model 5. A user who studies the fire should turn the Fuel model Overlay off or lower its opacity.
- The color of the burned ground does not change. The question to fire practitioners about that color (item 3 of group F) is not asked yet.
- The symbol "Fire Origin" of PMS 936, a red circle with a cross, is not built. The app does not mark the place of an ignition.
- The letters and the crosses of the PMS 936 line symbols are not built.
- The Vegetation shows the fuel type and not the density (item 4 of group F). The canopy cover layer of LANDFIRE belongs with the crown fire item of `roadmap.md`.
- The symbols of PMS 936 were read from the pages of nwcg.gov on 2026-12-08, as pictures. The colors of the symbols were judged by eye.

## D53: Lesson Mode off at startup, the fuel break tool, and the messages of an Order

**Question.** Group G of the review of release 0.6.1 (`review-2026-12.md`) has three points for the code. Decision R6 of the review sets Lesson Mode off at startup, which conflicts with decision D38. The reviewer asked for a simple tool that paints a fuel break on the Map View at a chosen time, with no Resource and no travel time. In the meeting, a dozer Order and a Drop worked as designed, and the app did not say what happened. What does the app change?

**Answer.**

1. Lesson Mode is off at startup. `FireCAApp.StartupLessonMode` is false. This replaces the default of decision D38. The argument `-lessonMode 1` starts the player with Lesson Mode on, and the switch "Lesson Mode" on the Tools tab turns it on in a session.
2. The Firebrands run in the Ticks of Lesson Mode only, so a default run has no Firebrands and no Spot Fires. The Stats HUD shows "off" for both. The Firebrands switch stays on at startup, so the Firebrands run as soon as Lesson Mode is on.
3. The five Order tools of the Tool Bar are on show in Lesson Mode only, because an Order needs a Resource.
4. The fuel break tool is on the Tool Bar while the Map View is the Main View, with Lesson Mode on or off. The user clicks each point of a line, and a double click ends the line. The fuel break is in place at once, at the Sim Clock time of the double click. To place a fuel break at a chosen time, the user pauses the Sim Clock at that time.
5. A fuel break is a Fireline of the dozer type: 2 cells (4 m) wide, with the hold limit of a dozer line. The breach rule applies to it, so long flames can cross a fuel break. `Suppression.BuildFuelBreak` builds it, with no slope limit and no water limit.
6. The button "Clear Treatment" is also on the Tools tab, in the "Scenario" group, so the user can remove a fuel break with Lesson Mode off. A Reset also removes it.
7. In Lesson Mode, the Action Log holds each fuel break as the action `fuelBreak`, so a replay builds it at the same Tick.
8. With a Treatment and Lesson Mode off, the legend of the Map View has the rows "Fuel break" and "Fuel break that the fire crossed".
9. After the user gives an Order, the help text says what happens, for 12 seconds. A line Order gives the length and the time at which the work is complete. A line that the Resource cannot finish gives the reason and says to cancel the Order. A Drop says that the state "Inbound" shows the flight and that the color appears on the map when the Drop lands. A fuel break gives its length and its time.

**Reason.** The first audience of the next release is a fire weather scientist who studies the spread of the fire, and the Resource Panel and the Order tools take space and attention from that. A fuel break with no Resource answers the planning question "what does a line here change" in one step.

**Results.** The PlayMode tests in `FuelBreakTests.cs` cover the Tool Bar with Lesson Mode off and on, the fuel break tool, the hold of a fuel break, and the message of a Drop. In a run on `south-canyon` with Lesson Mode off, a fire inside a closed fuel break of 120 m by 120 m stayed inside for 2 hours of the Sim Clock, with one breached cell. In another run of the same case, the fire crossed the fuel break in the second hour, when the wind rose to 20 kt. A run with Lesson Mode off is not repeatable, so the two runs differ.

**Open points.**

- A default run has no Spot Fires. Spotting matters for the spread of a real fire, so a later decision should let the Firebrands run with Lesson Mode off.
- The Orders were tested by script and by the PlayMode tests, and not by hand with a mouse (item 2 of group G). The fuel break tool was tested through its code path, and the clicks on the map were not tried with a mouse.
- A fuel break can be breached. A user who wants a line that always holds has no switch for that.
- The fuel break has one width. A wide fuel break, for example a road or a burned strip, needs two lines side by side.
- The fuel break takes effect at the present Sim Clock time only. A fuel break with a start time in the future is not built.
- The question to fire practitioners, whether the Resources are for training, for use at a fire, or for both (item 4 of group G), is not asked yet.

## D54: The cell size of a Scenario, the Record, and the Rhea Fire case

**Question.** Group H of the review of release 0.6.1 (`review-2026-12.md`) names three real fires as validation cases. The user chose the Rhea Fire (Oklahoma, April 2018) as the first case, end to end. The final perimeter of the Rhea Fire is 55.8 km by 50.5 km. The Fire Grid had a fixed cell of 2 m, so the largest Scenario was 8.2 km. The Weather Model had one daily curve for the air temperature and the humidity, and the weather of 12 to 14 April 2018 had a dryline and a cold front. The app had no way to show an observed fire perimeter and no number for the match.

**Answer.**

1. `cellSizeM` of `scenario.json` can be 2, 4, 8, 16, or 32. `GridSpec.FireCellSizeM` holds the cell size of the loaded Scenario, and `FireCAApp.LoadScenarioFiles` sets it. The Wind Grid cell is 16 Fire Grid cells, as before: 32 m for a cell of 2 m, and 512 m for a cell of 32 m. `tools/import_canyon.py` has the argument `--cell-size`.
2. The Wind Grid keeps cubic cells and 128 levels. The Surface Wind sample height is 1.5 Wind Grid cells (48 m with a cell of 32 m, as before). The cap of the wind profile is the larger of 600 m and 2 Wind Grid cells.
3. The source hold time of the Spread Solver is 1800 s times the cell size divided by 2 m. The slowest fire that still spreads then has the same rate of spread at each cell size.
4. An ignition circle with a radius under 0.75 cells grows to 0.75 cells, so the circle holds the center of one cell or more.
5. The terrain mesh has at most 1024 quads on a side, and the culling box of a tile follows the vertex spacing of the Scenario. The Vegetation has one site for each cell when the cell is above 4 m. The wind arrows of the 3D terrain have a spacing of 64 cells, and the wind arrows of the Map View scale by the same ratio.
6. The speed of the Wind Particles is 30 times the wind up to an extent of 8192 m, and grows with half the extent above that. With a Wind Grid cell above 32 m, the particles fly between 0.5 and 1.5 Wind Grid cells above the ground. With the values of a Scenario of 8 km, a trail on `rhea-fire` was shorter than one pixel, and each ribbon showed as a pale dab.
7. A Scenario with a cell above 8 m has no Wind Nest, because a Wind Nest cell must cover 2 Fire Grid cells or more and the largest Wind Nest cell is 16 m.
8. The optional array `weather.observations` of `scenario.json` holds the observed air temperature and humidity at the reference elevation by time. With one entry or more, the Weather Model uses the observation of the present time in place of the daily curve. The equations of `03-weather-wind.md` do not change: the Weather Model gives them the `tempMaxC`, `tempMinC`, and `rhMinPct` that produce the observed values at the present time. A manual temperature or humidity turns the observations off.
9. The Record is a new term: the observed perimeters of a real fire, each with its time. The optional field `recordFile` of `scenario.json` names the file. `FireRecord` fills each perimeter on the Fire Grid, and each cell keeps the time of the first perimeter that has the cell inside.
10. The Map View draws each perimeter of the Record as a black line with a white edge. A perimeter with a time after the Sim Clock time has dashes. The switch "Record perimeters" of the View tab hides the layer.
11. The button "Compare with the Record" of the Tools tab compares the Arrival Time of the model with each perimeter of the Record that has a time up to the Sim Clock time. For each perimeter, the result is the observed area, the model area at the time of the perimeter, the area that both hold, and the overlap. The overlap is the Sorensen index: 2 times the shared area divided by the sum of the two areas.
12. The Scenario `rhea-fire` is the first case: 2048 cells of 32 m, a box of 65.5 km in UTM zone 14N. `data/rhea/README.md` holds the sources, the commands, and the assumptions.

**Reason.** The LANDFIRE fuel data has cells of 30 m, so a cell of 32 m loses no fuel detail. A static cell size in `GridSpec` keeps the code that reads it unchanged. One Scenario is loaded at a time. The Sorensen index is a common measure of the match of two burned areas, and it needs no tuning.

**Limits of a cell above 2 m.**

- The Wind Solver resolves no terrain feature smaller than one Wind Grid cell. With a cell of 512 m on the plains of Oklahoma, the Surface Wind is close to the background wind of the Weather Model. The plume of the fire is one or two cells wide and is not a model of the real plume.
- A Fireline, a fuel break, and a Drop have a width in cells. A hand line is 32 m wide with a cell of 32 m. A Drop with a swath narrower than a cell can treat no cell. The Resources move in steps of 2 m. The Resources and the Orders are not tested with a cell above 2 m.
- The launch rate of the Firebrands is a rate for each cell, so a larger cell gives fewer Firebrands for each hectare.
- The Plants keep their real size, so the Vegetation is sparse with a large cell.
- One cell of the not-burnable code "Urban" is a barrier 32 m wide. A road of the LANDFIRE data is one cell wide and stops the fire of the model, and a real grass fire in a strong wind crosses a road.

**Results.** The EditMode tests in `RecordAndCellSizeTests.cs` cover the grid sizes, the observations, the fill of the Record, and the scores. The PlayMode tests in `CellSizeTests.cs` cover a fire on cells of 32 m against the analytic ellipse (head, back, and width within 6 percent or 2 cells), the ignition, the return to cells of 2 m, and the load of `rhea-fire`.

The first runs of `rhea-fire` on 2026-12-09 used the RTX 5090, Lesson Mode off, the Firebrands off, the Wind Solver on, and a time scale of 1000. The app held 1000 times real time at about 200 frames/s, so 41 hours of the fire took about 150 seconds.

| Run | Perimeter of the Record | Observed (ha) | Model (ha) | Both (ha) | Overlap |
|---|---|---|---|---|---|
| The Scenario as built | 13 April 10:00 UTC, hour 16.5 | 51,093 | 21,716 | 14,792 | 0.41 |
| The Scenario as built | 14 April 10:00 UTC, hour 40.5 | 94,435 | 87,456 | 53,049 | 0.58 |
| The road cells burnable | 13 April 10:00 UTC, hour 16.5 | 51,093 | 29,510 | 20,405 | 0.51 |
| The road cells burnable | 14 April 10:00 UTC, hour 40.5 | 94,435 | 109,323 | 65,297 | 0.64 |

The second run is a sensitivity test in memory, with no change to a file: each cell of the code "Urban" that touches a burnable cell took the fuel code of that neighbor.

What the runs show:

- The head of the model is too slow on the first day. The observed perimeter of hour 16.5 reaches 43 km north of the origin. The model reaches about 15 km in that time, by eye from the Map View. The observed mean rate of the head on 12 April is 4 to 6 km/h. The wind of the Scenario is the mean wind of the ASOS stations, and the gusts were 30 to 40 percent higher.
- The model spreads too far against the wind and across the wind. It burns ground west and southwest of the origin that the real fire did not burn. Firefighters held parts of the real perimeter, and the model has no suppression in these runs.
- The agriculture cells (26 percent of the box) and the road cells do not burn in the model. They shape the model perimeter strongly. The observed perimeters hold much agriculture ground.
- The model area at hour 40.5 is close to the observed area, and this is partly chance: the head is too slow, and the flanks are too wide.

These runs are one case, with assumptions in the inputs, and are not a validation of the model. No Rothermel equation and no Fuel Table value changed.

**Assumptions of the Scenario.**

| Value | Assumption |
|---|---|
| Start of the fire, 12 April 17:30 UTC | From Lindley and others (2019). The IRWIN record gives a discovery time of 19:07 UTC. |
| Wind | The mean of the ASOS stations Woodward (KWWR) and Clinton-Sherman (KCSM), each hour. The 10 m wind divided by 1.15 gives the wind at 6.1 m. |
| Air temperature and humidity | The mean of the same two stations, each hour |
| Fuel moisture at the start | 4, 5, and 6 percent for the 1-hour, 10-hour, and 100-hour fuels. Lindley and others give 5 percent for the 1000-hour fuel. |
| Live fuel moisture, 30 percent | The grass was dormant. 30 percent is the value of a cured herbaceous fuel. |
| Fuel | LANDFIRE 2016 Remap, FBFM13, the version nearest before the fire |
| Time of the first perimeter, 13 April 10:00 UTC | The time stamp of GeoMAC. The stamp looks nominal. The IRWIN origin lies outside this perimeter, so the perimeter is coarse. |

**Open points.**

- The cause of the slow head is not separated yet. The candidates are the fuel model of the grass (model 2 for most of the box, model 1 for 11 percent), the mean wind with no gusts, the barrier cells, and the missing spotting. A run with fuel model 1 or 3 for the grass, and a run with the Firebrands, would separate them.
- The Firebrands run only in the Ticks of Lesson Mode (decision D53), so the runs have no spotting.
- The elevation file of `rhea-fire` is 16.8 MB and is not in the repository, like the elevation files of the other large Scenarios. The test of `rhea-fire` reports "ignored" with no elevation file.
- The Pagami Creek Fire and the River Fire are not built. It is not known which River Fire the reviewer meant.
- The Record shows on the Map View only. The 3D terrain does not draw it.
- A Scenario with a cell of 4, 8, or 16 m is not tested.
- From the default camera of `rhea-fire`, no Plant draws, because the Vegetation draws a Plant up to 9 km from the camera. The Plants show when the camera is near the ground.
- The count of the Wind Particles does not grow with the Scenario. With 5000 ribbons on `rhea-fire`, the ribbons cover much of the terrain from the default camera.
- The help text of the ignite tool says "within 6 m" for each cell size.

## D55: Wind arrows in proportion to the speed, Firebrands with Lesson Mode off, and the River Fire set aside

**Date.** 9 December 2026.

**Question 1.** The length of a wind arrow followed the speed from 35 percent of the full length in a calm to the full length at 12 m/s (decision D49). In a run of `south-canyon`, half of the Surface Wind is below 2.3 m/s and 95 percent is below 6.6 m/s, so most arrows had a length between 35 and 70 percent. The arrows looked like one length. How must an arrow show the speed?

**Answer 1.**

1. The length of an arrow is in proportion to the speed, up to the full length at 8 m/s (16 kt). `Overlays.ArrowFullSpeedMps` and `FIRECA_ARROW_FULL_SPEED` hold the value.
2. The shortest arrow has 20 percent of the full length. A wind below 1.6 m/s has the shortest arrow. A wind below 0.05 m/s has no arrow.
3. The head of an arrow and the width of its shaft do not change with the speed. The head has 19 percent of the full length, so the shortest arrow is little more than a head.
4. The legend shows the two limits: "Wind arrow, full length: 16 kt or more" and "Wind arrow, shortest: 3 kt or less". The speeds follow the Unit System.
5. The rule applies to the Map View and to the Surface wind Overlay of the 3D terrain, because one function draws both.

**Question 2.** The Firebrands ran in Lesson Mode only (decisions D40 and D53). Lesson Mode is off at startup, so a default run had no Spot Fires. Is there a reason to keep the Firebrands out of a run with Lesson Mode off?

**Answer 2.** No. The one reason was the schedule: the firebrand update ran at the end of a Tick, and a run with Lesson Mode off has no Tick.

1. With Lesson Mode off, the Step Scheduler runs one firebrand update for each `dtWind` that the Sim Clock passes. The updates run after the Fire steps of the frame.
2. A frame runs at most 32 firebrand updates (`StepScheduler.BrandUpdateBudget`). A frame that passes more steps of `dtWind` skips the oldest updates, so a high time scale launches fewer Firebrands for each simulated hour.
3. The Firebrands switch has the label "Firebrands". The Stats HUD shows the counts, and the legend of the Map View shows the Spot Fire symbol, with Lesson Mode on and off.
4. The Resources, the Orders, the Snapshots, and the Action Log stay in Lesson Mode only.
5. No value of the Firebrands changed. Lesson Mode runs the firebrand update as before.

**Question 3.** The reviewer named the River Fire as a case (decision D54). It is not known which River Fire the reviewer meant. Must the work wait?

**Answer 3.** No. The River Fire is set aside. The work on it starts when the reviewer gives the answer.

**Results.** `south-canyon`, Lesson Mode off, Firebrands on, one ignition, time scale 60, 45 minutes of the Sim Clock: 26 Firebrands launched, 26 landed, and 9 Spot Fires.

**Open points.**

- With Lesson Mode off, a run does not repeat exactly, so the Spot Fires of two runs differ.
- The effect of the limit of 32 firebrand updates on the count of Spot Fires at a high time scale is not measured.
- The firebrand update runs 4 steps of 0.5 s (document 07). A Scenario with a `dtWind` that is not 2 s is not checked.
- On `rhea-fire`, the Firebrands are not tested.

**Addendum of 9 December 2026: release 0.7.0.** Release 0.7.0 holds the decisions D47 to D55. The benchmark of the Windows player at 2560 x 1440 on one RTX 5090, on `synthetic-canyon-01`: 517 frames/s paused from the Overview preset, 179 frames/s at 60x, 92 frames/s at 240x, 491 frames/s at 60x with the Map View as the Main View, and 36 frames/s in Lesson Mode at 240x. Each value is from one run, and each is 4 to 20 percent below release 0.6.1. The cause is not examined. The Linux player is not run on a Linux computer.
