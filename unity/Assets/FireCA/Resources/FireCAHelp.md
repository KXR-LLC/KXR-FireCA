# Start here

KXR-FireCA simulates the spread of a wildland fire over real terrain. The fire, the wind, and the weather run on the graphics card, so the simulation can run much faster than real time. You control the Sim Clock, start fires, change the weather, measure the fire, and send Resources to stop the fire.

The list on the left holds the topics of this document. The F1 key and the help button of the Tool Bar open and close the Help Panel. The Escape key closes the Help Panel.

## A first run

1. Wait until the clock of the Tool Bar shows a time. While the clock shows "WIND SPIN-UP", the Wind Solver prepares the wind field and the Sim Clock does not run.
2. Select the Ignite toggle of the Tool Bar. Click the terrain to start a fire. Select the toggle again to stop the tool.
3. Select the play button. Use the minus button and the plus button to change the time scale.
4. Drag with the right mouse button to turn the camera. Turn the mouse wheel to zoom.
5. Press the Tab key to exchange the 3D view and the Map View.
6. Select the Probe toggle and click the terrain. The Probe Panel shows why the fire behaves as it does at that place.
7. Select the gear button to open the Control Panel. The Control Panel holds every other control.

## A first lesson

1. In the Control Panel, on the Tools tab, turn the switch "Lesson Mode" on. The Scenario resets.
2. Start a fire and let the fire grow for some minutes of the Sim Clock.
3. Pause the Sim Clock. In the Control Panel, on the Tools tab, select "Take Snapshot".
4. Make the Map View the Main View. Select the prediction tool, and let each team draw the area that the team expects to burn.
5. Start the Sim Clock. The Sim Clock pauses at the target time, and the Score Card shows the result of each team.
6. Restore the Snapshot to try again from the same moment.

**Note:** The topics "Lesson Mode", "Snapshots and the Baseline Run", and "Resources and Orders" explain the tools of a lesson.

# The screen

| Part | Place | Function |
|---|---|---|
| Tool Bar | Top left | The tools that you use most |
| Stats HUD | Top right | The conditions and the performance of the simulation |
| Main View | Full screen | The 3D view or the Map View |
| Inset | Bottom right | The view that is not the Main View |
| Legend | Bottom left | The colors of the selected Overlay |
| Control Panel | Under the Tool Bar | Three tabs with every control. The gear button opens it. |
| Probe Panel | Left edge | The values at the selected Probe |
| Graph Panel | Bottom | The history of the values at the Probes |
| Resource Panel | Right edge, under the Stats HUD | The Resources and their Orders. On show in Lesson Mode only. |
| Help text | Bottom center | One line that explains the active tool |
| Help Panel | Center | This document |

## Panels that you can close

- The Control Panel, the Graph Panel, the Score Card, and the Help Panel each have a close button at the top right.
- The Control Panel, the Probe Panel, the Stats HUD, and the Resource Panel each have a slide tab, a small tab with an arrow at the side of the panel. A click on the slide tab slides the panel off the screen. The slide tab stays, and a second click brings the panel back.
- The Probe Panel has a close button at the top right. A click on a Probe pin or on the Probe toggle of the Tool Bar opens the Probe Panel again. A new Probe also opens it.
- The Resource Panel is on show only while Lesson Mode is on, because the Resources work in Lesson Mode only.
- The Inset toggle of the Tool Bar hides and shows the Inset.

# Tool Bar

The Tool Bar is at the top left of the screen. A toggle has a bright frame while its tool is on.

| Icon | Item | Function |
|---|---|---|
| {Gear} | Gear button | Opens and closes the Control Panel |
| {Help} | Help button | Opens and closes the Help Panel |
| {Flame} | Ignite toggle | While the tool is on, a click on the terrain ignites the cells within 6 m |
| {Play} | Play button | Starts and pauses the Sim Clock |
| {Minus} | Minus button | Selects the next lower time scale |
| {Plus} | Plus button | Selects the next higher time scale |
| {Orbit} | Orbit toggle | Turns the camera slowly around its look-at point |
| {Pin} | Probe toggle | While the tool is on, a click on the terrain places a Probe |
| {Swap} | Swap button | Exchanges the Main View and the Inset |
| {Inset} | Inset toggle | Hides and shows the Inset |

The clock of the Tool Bar shows the calendar date and the solar time of the Sim Clock, for example "JUL 6" and "12:00".

Each control of the Tool Bar and of the Control Panel has a tooltip. Hold the pointer on a control for a moment, and a short text says what the control does.

The tools below are on show only while the Map View is the Main View.

| Icon | Item | Function |
|---|---|---|
| {Distance} | Distance | Measures the distance between two points |
| {Path} | Path | Measures the length of a line with three or more points |
| {Rectangle} | Rectangle | Measures the perimeter and the area of a rectangle |
| {Polygon} | Polygon | Measures the perimeter and the area of a polygon |
| {Freehand} | Freehand | Measures the perimeter and the area of a shape that you draw |
| {FireSize} | Fire size | Reads the perimeter and the area of the fire |
| {Predict} | Prediction tool | Draws the Prediction of a team |
| {FuelBreak} | Fuel break | Builds a fuel break along a line, with no Resource |
| {Pin} | Place | In Lesson Mode: places the selected ground Resource on the map |
| {OrderMove} | Move | Sends the selected ground Resource along a line |
| {OrderFireline} | Build Fireline | Orders the selected Resource to build a Fireline along a line |
| {Flame} | Burn out | Orders the selected hand crew to burn out along a line |
| {OrderDrop} | Drop | Orders the selected aircraft to drop retardant or water |

Only one tool is on at a time. The Escape key stops the active measurement tool or the prediction tool.

# Time

The Sim Clock is the time of the simulation. The clock shows the calendar date of the Scenario and the solar time, so noon is the time of the highest sun.

- The play button starts and pauses the Sim Clock.
- The time scale is the count of simulated seconds per real second. The two step buttons move through the values 1, 2, 5, 10, 30, 60, 120, 300, 600, and 1000.
- The Tools tab of the Control Panel has a time scale slider for any value from 1 to 1000.
- The Stats HUD shows the requested time scale and the achieved time scale. When the computer cannot keep up, the achieved value is lower.

The weather follows the Sim Clock. The air is warm and dry in the afternoon and cool and moist at night. A fire therefore spreads fast in the afternoon and slowly at night.

**Note:** In Lesson Mode, the simulation runs in Ticks of 2 seconds of the Sim Clock. A large fire with a high time scale can run below the requested time scale.

# 3D view and camera

The 3D view shows the terrain, the Vegetation, the flames, the smoke, and the Wind Particles. The camera has two modes. The F key switches the mode.

| Mode | Input | Effect |
|---|---|---|
| Orbit | Drag with the right mouse button | Turns the camera around the look-at point |
| Orbit | Drag with the middle mouse button | Moves the look-at point over the terrain |
| Orbit | Mouse wheel | Moves the camera toward or away from the look-at point |
| Fly | Drag with the right mouse button | Turns the view |
| Fly | W, A, S, D | Moves forward, left, back, and right |
| Fly | E and Q | Moves up and down |
| Fly | Left Shift | Moves four times faster |
| Fly | Mouse wheel | Changes the fly speed |

- The keys 1, 2, 3, and 4 select a camera preset. The Tools tab has a button for each preset.
- The orbit tool turns the camera around the look-at point. One orbit takes a set time of the Sim Clock. The slider "Time for one orbit" on the Tools tab sets that time.
- A double click on the Map View as the Main View moves the look-at point of the camera to that place.
- The slice tool on the Tools tab shows a vertical cut through the air with one field of the Wind Solver.

# Map View

The Map View is a map of the Scenario with north at the top. The Map View shows the fire perimeter as a line, the burned area as a dark fill, and the flaming cells in orange. The color of the fire perimeter is the rate of spread of the fire edge: black where the edge stopped, then red, yellow, and white where the edge is fastest. The legend shows the scale. Rock, water, and other ground with no fuel that the burned area surrounds draws as burned. The Map View does not draw smoke or Vegetation, so the Map View shows the fire where the 3D view hides it.

## Main View and Inset

- At startup, the 3D view is the Main View and the Map View is in the Inset.
- The swap button, the Tab key, and a click on the Inset each exchange the two views.
- The Map View in the Inset shows the whole Scenario.

## Map as the Main View

| Input | Effect |
|---|---|
| Mouse wheel | Zooms around the pointer |
| Drag with the right mouse button | Moves the map |
| Double click with no active tool | Moves the look-at point of the 3D camera |
| Click on a Probe pin | Selects the Probe |
| Drag of a Probe pin | Moves the Probe |
| Click on a Resource icon | Selects the Resource |

The map furniture at the bottom left shows a north arrow, a scale bar, and the values at the pointer: the latitude and the longitude in decimal degrees, the elevation, the slope, and the fuel model. A Scenario with no place on the Earth gives East and North in meters from its corner. A wedge shows the position and the view direction of the 3D camera.

## Map layers

The "Map" group on the Display tab of the Control Panel has the controls below.

- The Map Overlay list selects the data layer of the map. The Map Overlay is independent of the Overlay of the 3D view.
- The Map Overlay opacity sets the strength of the data layer.
- Five switches show and hide the contour lines, the Ghost Run outlines, the Record perimeters, the Surface Wind arrows, and the map furniture. The switch of the map furniture has the label "Scale bar, north arrow, pointer readout".

While the Map View is the Main View, the legend at the bottom left has the part "MAP SYMBOLS". The part shows the fire perimeter, the flaming cells, and the burned cells. With the Firebrands on, it also shows the Spot Fire symbol. In Lesson Mode it also shows the Fireline, the Fireline that the fire crossed, the retardant, and the water.

The contour lines have a thin line each 20 m and a thicker line each 100 m.

# Scenario and ignition

A Scenario is one piece of terrain with its fuel, its weather, and its start time. The "Scenario" group on the Tools tab holds the controls.

- The Scenario list and the "Load" button load a Scenario.
- The "Reset" button loads the present Scenario again and sets the Sim Clock to the start.
- The sliders "Start date" and "Start time (solar)" set the day and the hour at which a run starts. The date sets the height of the sun and the length of the day. A change takes effect at the next Reset.
- The "Start demo run" button and the F5 key start and stop a demo run that needs no input.

## Scenario of a real fire

The Scenario `rhea-fire` is the Rhea Fire in Oklahoma, from 12 April 2018. Its box is 65.5 km wide, and one cell of the fire is 32 m. Its wind, its air temperature, and its humidity are the observed values of each hour. The fire starts at the observed origin when the Sim Clock starts.

A Scenario of a real fire has a Record: the observed perimeters of the fire, each with its time.

- The Map View draws each perimeter of the Record as a black line with a white edge. A perimeter with a time after the Sim Clock time has dashes. The switch "Record perimeters" in the "Map" group of the Display tab hides the lines.
- The "Record" group on the Tools tab lists the perimeters and their times.
- Run the fire past the time of a perimeter, then select "Compare with the Record". For each perimeter, the text gives the observed area, the area that the model burned at that time, the area that both hold, and the overlap. An overlap of 1 is the same area in the same place. An overlap of 0 is no shared area.

A time scale of 1000x runs 40 hours of the Rhea Fire in about 150 seconds on a fast GPU.

**Note:** A Scenario with a cell above 8 m has no Wind Nest. One road cell is 32 m wide and stops the fire of the model.

## Ignition

1. Select the Ignite toggle of the Tool Bar, or the "Ignite tool" switch on the Tools tab.
2. Click the terrain in either view. The cells within 6 m of the click ignite. In a Scenario with a cell above 8 m, the distance is three quarters of a cell.
3. Select the toggle again to stop the tool.

The "Clear Fire" button on the Tools tab removes the fire and the smoke. The button does not remove the Firelines, the retardant, or the water.

**Note:** A click has no effect on a cell that cannot burn, for example water, bare ground, or an intact Fireline. Place a Probe to see why a cell does not burn.

# Weather, wind, and fuel moisture

The tab "Weather, Wind, Fire" of the Control Panel holds the controls of the weather.

## Weather

- With "Use Scenario weather" on, the weather follows the values of the Scenario.
- A change of a weather slider turns the switch off. The manual values then apply until you turn the switch on again.
- The background wind speed and direction set the wind far from the terrain. The direction is the direction that the wind comes from.
- `tempMaxC` and `tempMinC` are the highest and the lowest air temperature of the day. `rhMinPct` is the lowest relative humidity of the day.

The terrain changes the wind. The Wind Solver computes the flow over ridges and through canyons, so the Surface Wind at one place can differ a lot from the background wind.

## Fuel moisture

Dry fuel burns faster. The simulation has four moisture values.

| Value | Meaning |
|---|---|
| 1-h fuel moisture | Fine dead fuel, such as grass and needles. The value follows the sun, the shade, the air temperature, and the humidity of each cell within about one hour. |
| 10-h and 100-h fuel moisture | Thicker dead fuel. The values change slowly and are the same in every cell. |
| Live fuel moisture | Living plants. The slider on the tab sets the value. |

## Fire and wind

- A fire heats the air, and the hot air rises. The Wind Solver then pulls air toward the fire. The slider `couplingGain` sets the strength of that effect, and a value of 0 turns the effect off.
- The Wind Nest is a box with a finer wind field around the fire. The Wind Nest shows the plume in more detail and costs frame rate.
- The two sliders of the "Wind Solver" group change the look of the turbulence. The default values are a good start.

# Overlays and display

An Overlay colors the terrain with one data layer. The legend at the bottom left shows the name, the unit, and the color scale. The Display tab of the Control Panel has the Overlay list.

| Overlay | Shows |
|---|---|
| Fuel model | The 13 fuel models and the cells that cannot burn, in the colors of LANDFIRE. The colors are fixed. |
| Fuel moisture | The 1-h fuel moisture of each cell |
| Rate of spread | The head rate of spread that a fire has, or would have, in each cell |
| Flame length | The head flame length that a fire has, or would have, in each cell |
| Arrival time | The time at which the fire reached each cell. The colors go from the first ignition to now, and a dark line shows where the fire was at each 6 hours. |
| Surface wind | The wind speed at 6.1 m above the ground The length of an arrow is in proportion to the wind speed. The legend gives the speed of the longest arrow and of the shortest arrow. The Overlay stays in view over the burned ground. |
| Air temperature | The air temperature of each cell |
| Relative humidity | The relative humidity of each cell |
| Insolation | The power of the sunlight on each cell |
| Slope | The slope of the terrain in percent |

The Overlays "Rate of spread" and "Flame length" show the fire danger before a fire exists. Watch them through one day to see the danger rise in the afternoon.

## Other display controls

- The "Vegetation" group shows and hides the Plants and sets their density and their draw distance.
- The "Smoke" group shows and hides the smoke and sets its look.
- The "Wind Particles" group shows and hides the particles that follow the wind.
- The switch "US fire units" is on at startup. The readouts are in feet, chains, acres, knots, and degrees Fahrenheit. With the switch off, the readouts are in SI units. The simulation does not change.
- The switch "Dark 3D view at night" is on at startup, so the 3D view is dark at night. With the switch off, the 3D view keeps the light of the day. The simulation does not change.
- The "Presentation scale" slider makes every part of the interface larger, for a class that reads the screen from a distance.

**Note:** One chain is 20.1 m. One chain per hour is 0.335 m/min. One acre is 0.405 ha.

# Measurement tools

The measurement tools are on the Tool Bar while the Map View is the Main View. Each tool shows one line of help text at the bottom of the screen.

| Tool | You draw | The Measurement reports |
|---|---|---|
| Distance | Two points | Horizontal distance, surface distance, elevation change, and mean slope |
| Path | Three or more points. A double click or the Enter key ends the line. | Horizontal length and surface length |
| Rectangle | Two opposite corners | Perimeter and area |
| Polygon | Three or more corners. A click on the first corner or a double click closes the shape. | Perimeter and area |
| Freehand | One drag. The tool closes the shape on release. | Perimeter and area |
| Fire size | One click | Perimeter and area of the fire at the present time |

- The surface distance follows the terrain. The area is the horizontal area.
- A Measurement stays on the map until you delete it. The 3D view draws each Measurement as a line on the terrain.
- A click selects a Measurement. A drag moves a corner. The Delete key deletes the selected Measurement.
- Ctrl+Z takes back the last edit.
- The "Annotations" group on the Tools tab lists the newest Annotations with a switch each, and has the button "Delete all Measurements".

**Note:** The Fire size tool counts the edges of the cells at the fire perimeter. That perimeter is longer than a smooth outline, by up to 27 percent for a round fire.

# Prediction tool

The prediction tool lets a team draw where the fire will be at a later time. The tool scores the drawing when the time comes.

## Flow

1. Pause the Sim Clock and make the Map View the Main View.
2. Select the prediction tool. The options card under the Tool Bar shows the team and the horizon.
3. Select a team from 1 to 4 and a horizon, for example 30 minutes.
4. Draw one closed shape with a drag: the area that the team expects to be burned at the target time.
5. Do steps 3 and 4 for each team. The switch "Hide other teams" hides the drawings of the other teams.
6. Start the Sim Clock. With "Pause at target time" on, the Sim Clock pauses at the target time.
7. The Score Card opens with the result of each team.

## Score

The score compares the growth of the fire, not the total area. A team gets no credit for the area that was already burned at the time of the drawing.

| Value | Meaning |
|---|---|
| Hit | Area that the team predicted and that burned |
| Over | Area that the team predicted and that did not burn |
| Under | Area that burned and that the team did not predict |
| Score | 100 times the hit area, divided by the sum of the hit, over, and under areas |

- The Score Card ranks the teams by score. A click on a row selects a team.
- The map fills the hit, over, and under areas of the selected team in three patterns.
- The "Copy" button writes the table to the clipboard.
- The "Score Card" button in the "Annotations" group of the Tools tab opens the Score Card again.
- A team cannot change a Prediction more than 60 seconds of the Sim Clock after the drawing.

# Probes and graphs

A Probe is a pin at one cell of the terrain. A Probe answers the question "why does the fire do that, here?". You can have four Probes: A, B, C, and D.

## Place and remove

- Select the Probe toggle and click the terrain in either view. Each click places the next free Probe.
- With four Probes, a click moves the selected Probe.
- A drag of a pin moves that Probe to another place. The move clears the samples of the Probe.
- A click on a pin, or on a letter in the head of the Probe Panel, selects a Probe.
- The Delete key removes the selected Probe.

## Probe Panel

The Probe Panel shows the selected Probe and updates four times per second.

| Group | Readouts |
|---|---|
| Place | Position, elevation, slope, and aspect |
| Fuel | Fuel model, fuel bed depth, and the dead moisture of extinction. Fuel that is wetter than the moisture of extinction does not carry a fire. |
| Moisture | The four fuel moisture values, and the Treatment of the cell |
| Weather | Air temperature, relative humidity, insolation, and sun or shade |
| Wind | Surface Wind at 6.1 m, and the midflame wind that reaches the flames |
| Fire behavior | The rates of spread, the head direction, the flame length, the reaction intensity, and the fire behavior class |
| State | Unburned, flaming, smoldering, or burned out, and the Arrival Time |

The spread budget bar shows three parts of the head rate of spread: the rate with no wind and no slope, the part that the wind adds, and the part that the slope adds. The compass shows the wind in blue, the upslope direction in white, and the head direction in orange.

The values exist before the fire arrives. They show how a fire would behave at the Probe now.

## Fire behavior class

| Class | Flame length | Meaning for people on the ground |
|---|---|---|
| Low | Under 1.2 m | Hand tools can work at the fire edge |
| Moderate | 1.2 m to 2.4 m | Too intense for hand tools at the head. Dozers and retardant can work. |
| High | 2.4 m to 3.4 m | Control at the head will probably fail |
| Extreme | Over 3.4 m | Control at the head fails |

## Close and open the Probe Panel

The close button at the top right of the Probe Panel hides the panel. The Probes stay in place and keep their samples. A click on a Probe pin or on the Probe toggle opens the Probe Panel again.

## Graph Panel

The "Graphs" button of the Probe Panel opens the Graph Panel at the bottom of the screen.

- Each Probe records one sample per minute of the Sim Clock, from the time of placement.
- The Graph Panel has three strip charts with one time axis. A list next to each chart selects the variable.
- Each chart draws one line per Probe in the color of the Probe, and a vertical line at the time the fire reached the Probe.
- The span list selects 1 hour, 6 hours, or 24 hours.
- The "Export CSV" button writes one file per Probe and shows the folder.
- A move of a Probe clears its samples.

# Lesson Mode

A lesson needs the same fire each time. In Lesson Mode, the simulation runs on a fixed schedule, so two runs with the same inputs give the same fire. Lesson Mode is off at startup.

- The switch "Lesson Mode" is in the "Lesson" group on the Tools tab. A change of the switch resets the Scenario.
- The Resources, the Snapshots, and the Action Log work in Lesson Mode only. The Firebrands work in both modes.
- With Lesson Mode off, the simulation adapts its steps to the frame rate. A run is then smoother at a high time scale and is not repeatable.

## Seed

The "Seed" slider sets the random values of a run, for example the launch of each Firebrand. The same seed gives the same Spot Fires. Another seed gives a different, equally valid run.

## Action Log

The Action Log holds each action that changes the simulation, with the Tick at which the action took effect: an ignition, Clear Fire, a weather change, a move of the Wind Nest, and each Order.

1. Select "Save Action Log" to write the actions of the run to a file.
2. Select "Replay Action Log" to reset the Scenario and to repeat the actions at the same Ticks.
3. Start the Sim Clock. The run repeats.

## Step warnings

The Performance tab of the Stats HUD shows the Tick number and a count of step warnings. A warning means that a very fast fire front moved more than one cell in one step. The front then moved slower than the model states. A few warnings do not change the result much.

**Note:** Two runs with the same Scenario, seed, program version, and graphics card give the same fire. Two different graphics cards can give fires that differ by a few cells after hours of spread.

# Snapshots and the Baseline Run

A Snapshot is a stored copy of the whole simulation at one moment. A restore returns the simulation to that moment exactly. The class can then try a different plan from the same start.

## Snapshots

1. Pause the Sim Clock. The app takes a Snapshot only while the Sim Clock is paused.
2. Select "Take Snapshot" in the "Snapshots" group on the Tools tab.
3. To go back, select "Restore" next to the Snapshot.
4. The app asks "Keep the present run as a Ghost Run?". Select "Keep" to compare the present run with the next run.

- The app holds at most 4 Snapshots. "Delete" removes one.
- A restore keeps the Probes, the Measurements, and the Predictions. A restore removes the Probe samples that are later than the Snapshot.

## Ghost Run

A Ghost Run is the stored fire of an earlier run. The Map View draws a Ghost Run as a dashed outline that moves with the Sim Clock. The app holds at most 3 Ghost Runs, each with a switch in the "Snapshots" group.

## Baseline Run

The Baseline Run is the fire with no suppression. A plan is measured against it.

1. Select a Snapshot in the list with a click on its name.
2. Set the slider "Baseline Run, time after the Snapshot".
3. Select "Run Baseline". The app computes the fire with every Resource off, shows the progress, and returns to the Snapshot.

**Note:** Six simulated hours of a Baseline Run take about 75 seconds. A Wind Nest makes the Baseline Run about three times slower.

# Resources and Orders

A Resource is one unit that does suppression work. You give each Resource its Orders on the Map View. The Resource Panel at the right edge of the screen lists each Resource with its state and its Orders.

The Resources work in Lesson Mode only. The Resource Panel and the Order tools of the Tool Bar are on show only while Lesson Mode is on.

After you give an Order, the help text at the bottom of the screen says what happens: the length of the line and the time at which the work is complete, or the reason why the Resource cannot do the work.

| Resource | Code | Work |
|---|---|---|
| Hand crew, Type 1 | H1 | Builds a hand line. Burns out. The faster crew. |
| Hand crew, Type 2 | H2 | Builds a hand line. Burns out. |
| Dozer | DZ | Builds a dozer line, which is wider and holds longer flames. Cannot work on a slope above 55 percent. |
| Air tanker | AT | Drops retardant |
| Helicopter | HE | Drops water |

## Give an Order

1. Make the Map View the Main View. The Order tools show on the Tool Bar.
2. Select a Resource with a click on its row in the Resource Panel, or on its icon on the map.
3. For a hand crew or a dozer, select the Place tool and click the map. The placement takes no time. After the placement, the Resource moves only by travel.
4. Select an Order tool and draw. The table below gives the input of each tool.
5. The help text at the bottom of the screen shows the length of the line, the travel time, the work time, and the clock time at which the work will be complete. When an Order is not possible, the help text gives the reason, for example a slope that is too steep for the dozer.

| Order | You draw | Resources |
|---|---|---|
| Move | A line. A double click or the Enter key ends the line. | Hand crew, dozer |
| Build Fireline | A line | Hand crew, dozer |
| Burn out | A line | Hand crew |
| Drop | A start point and a second point in the direction of the swath | Air tanker, helicopter |

- A Resource does its Orders in the order given. A new Order goes to the end of the queue.
- The small close button next to an Order in the Resource Panel cancels the Order.
- You can give Orders while the Sim Clock runs and while the Sim Clock is paused.
- A Resource travels on the line that you draw. The tool does not find a path around the fire.

## Time and rates

Each Order takes a realistic time. A crew walks slower on a steep slope, and builds line at the published rate for the fuel under the crew. A Type 1 crew builds about 190 m of line per hour in grass and about 80 m per hour in heavy brush.

An aircraft has a first drop time and a turnaround time. With the default values, the air tanker drops 20 minutes after its first Order and then each 45 minutes. The helicopter drops after 6 minutes and then each 6 minutes.

## Drop

The options card of the Drop tool sets the coverage level, in gallons per 100 square feet. A higher level gives a shorter swath from the same load. Heavy fuel needs a higher level than grass. The help text shows the level that the fuel under the pointer needs.

## States

| State | Meaning |
|---|---|
| Not placed | A ground Resource that is not on the map |
| Idle | The Resource has no Order |
| Traveling, Building, Burning out | The Resource works on an Order |
| Inbound | An aircraft is on the way to its Drop |
| Stopped: fire close | A flaming cell is within 30 m. The Resource goes on when the fire is farther away. |
| Too steep | A dozer cannot work on this slope |
| Overrun | The fire reached the Resource. The Resource does no more work in this run. |

## Plan Score Card

1. Take a Snapshot and run a Baseline Run from it.
2. Give the Orders of the plan and start the Sim Clock.
3. When the Sim Clock reaches the end time of the Baseline Run, the Sim Clock pauses and the plan Score Card opens.

The plan Score Card shows the burned area with the plan, the burned area of the Baseline Run, the area saved, the length of Fireline built and breached, the count of Drops, the count of Spot Fires, and the count of Resources overrun. The values of each Ghost Run stand next to the present run, so two plans from the same Snapshot can be compared. The "Score Card" button of the Resource Panel opens the card again.

# Firelines, retardant, and water

The work of the Resources is the Treatment of the terrain. The Map View draws a Fireline in brown, retardant in red, and water in blue. The 3D view draws a Fireline as a strip of bare soil.

## Fuel break

The fuel break tool of the Tool Bar builds a line with no Resource and no travel time. The tool works with Lesson Mode on or off.

- Make the Map View the Main View and select the fuel break tool.
- Click each point of the line. A double click ends the line.
- The fuel break is in place at once. To place a fuel break at a chosen time, pause the Sim Clock at that time first.
- A fuel break is a dozer line, 2 cells (4 m) wide. Long flames can cross it.
- The button "Clear Treatment" on the Tools tab removes each fuel break. A Reset also removes them.

## Fireline

A Fireline is a strip with the fuel removed. A fire does not spread into an intact Fireline. A hand line is 1 cell (2 m) wide. A dozer line is 2 cells wide.

## Burn out

A hand crew that burns out walks along the line and ignites the fuel next to it. Draw a Burnout on the fire side of a Fireline. The burned strip widens the line before the main fire arrives.

## Retardant and water

Retardant and water act as added fuel moisture. Full coverage stops the spread in dead fuel. Fuel with a live part still burns slowly under full coverage.

- Retardant stays until a fire breaches it.
- Water dries. Half of the water is gone after about 20 minutes.
- A Drop on cells that already burn has little effect. Drop ahead of the fire.

## Breach

A Fireline holds a fire with short flames and fails under long flames. The map draws a breached cell of a Fireline in the alert color.

| Treatment | Holds a flame length up to |
|---|---|
| Hand line | 1.2 m (4 ft) |
| Dozer line | 2.4 m (8 ft) |
| Retardant | 2.4 m (8 ft) |

The flame length that counts is the flame length toward the line. The head of a fire is a far greater threat than a flank. A line that stands across the wind in front of the head fails first, and a line along the flank often holds.

The "Clear Treatment" button of the Resource Panel removes every Fireline, the retardant, and the water.

# Firebrands and Spot Fires

A Firebrand is a burning particle that the fire throws up and the wind carries. A Firebrand that lands on fuel can start a Spot Fire. A Fireline that stops the flames does not stop a Firebrand.

- A cell launches Firebrands while its flames are long. Brush, timber with understory, and slash launch more Firebrands than grass.
- The wind carries each Firebrand. A stronger wind carries a Firebrand farther.
- A landing starts a Spot Fire with the probability of ignition. The probability is high on warm, dry, sunlit fuel and low on moist or shaded fuel. Retardant and water lower the probability.
- The 3D view draws each Firebrand as a bright streak. A Firebrand flies for a few seconds, so the streaks are easiest to see at a time scale of 1.
- The Map View draws a red ring with a dot at its center at each new Spot Fire for 5 minutes of the Sim Clock. The symbol is the Spot Fire symbol of the NWCG map standard PMS 936.

The "Firebrands" group on the tab "Weather, Wind, Fire" has a switch and the "Firebrand rate" slider. A rate of 0 launches no Firebrand, and a rate of 4 launches four times the default count. The Stats HUD shows the count of Firebrands in flight and the count of Spot Fires.

**Note:** The Firebrands are on at startup and work with Lesson Mode on and off. With Lesson Mode off, a run does not repeat exactly, so the Spot Fires of two runs are not the same. The launch rate and the flight values are assumptions. The spotting distances are plausible and are not validated.

# Stats HUD

The Stats HUD is the panel at the top right. The Stats HUD has two tabs.

## Conditions

| Readout | Content |
|---|---|
| Scenario | Name, size, and elevation range |
| Background wind | Speed, direction, and a dial with an arrow that points the way the air moves |
| Sim Clock and Elapsed | The day and solar time, and the time from the start of the Scenario |
| Time scale | The requested value and the achieved value |
| Air temperature and relative humidity | The values at the reference elevation of the Scenario |
| Fuel moisture | The 10-h, 100-h, and live values |
| Area burning and area burnt | The flaming area and the total ignited area |
| Firebrands in flight and Spot Fires | The counts of the present run |

## Performance

The Performance tab shows the sizes of the grids, the count of simulation steps per second, the frame rate, the texture memory, the Tick number of Lesson Mode, and the memory of the Snapshots. The readout "Cell updates" is the count of cell computations per second, in billions.

# Keys and mouse

| Input | Effect |
|---|---|
| F1 | Opens and closes the Help Panel |
| Escape | Closes the Help Panel, or stops the active measurement tool or prediction tool |
| Tab | Exchanges the Main View and the Inset |
| F | Switches the camera between the orbit mode and the fly mode |
| 1, 2, 3, 4 | Selects a camera preset |
| W, A, S, D, Q, E | Moves the camera in the fly mode. Left Shift moves faster. |
| F5 | Starts and stops the demo run |
| Enter | Ends the line of a measurement tool or of an Order tool |
| Delete | Deletes the selected Measurement, or the selected Probe when no Measurement is selected |
| Ctrl+Z | Takes back the last Annotation edit |
| Left click | Uses the active tool. With no tool, selects a pin, an icon, or a Measurement. |
| Double click | Ends a line. On the map with no tool, moves the look-at point of the 3D camera. |
| Drag with the right mouse button | Turns the 3D camera, or moves the Map View |
| Drag with the middle mouse button | Moves the look-at point of the 3D camera in the orbit mode |
| Mouse wheel | Zooms the Main View, or scrolls the Help Panel |

# Limits of the model

The simulation is a teaching tool. Do not use it to plan a real operation.

- The fire is a surface fire that follows the Rothermel model with the 13 standard fuel models. The model has no crown fire. In a real fire, burning tree crowns launch most long-range Firebrands.
- The Firebrand values and several Resource values are assumptions with no measured source. The spotting distances are not validated.
- A hand crew builds line at one rate per fuel model. The rates do not include heat, night, or fatigue.
- Retardant and water act only as fuel moisture. A Drop does not cool a cell that already burns.
- The use of the flame length limits of 1.2 m and 2.4 m as hold limits of a Fireline is a modeling choice.
- The tool does not show harm to people. An overrun Resource only stops work.
- The run of `rhea-fire` is one case with assumptions in its inputs. The model head is slower than the real head on the first day, and the model flanks are wider. The result is not a validation of the model.
- The weather is one daily cycle from the Scenario values. A Scenario of a real fire has the observed values of each hour in place of the daily cycle. The model has no fronts, no rain, and no change of the background wind with time, unless you change the sliders.
