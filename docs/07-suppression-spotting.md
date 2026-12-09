# Suppression and Spotting

## TL;DR

- The class can pause the fire, place Resources on the Map View, and give Orders: build a Fireline, burn out, and drop retardant or water.
- Each Order takes a realistic time. Crews walk at slope-dependent speeds and build line at published production rates. Aircraft have a turnaround time and a fixed load.
- A new Fire Grid texture, the Treatment, holds the Firelines, the retardant, and the water. The Rothermel equations do not change. The Treatment changes the inputs.
- A Fireline can fail in two ways. A flame that is longer than the line can hold breaches the line. A Firebrand that flies over the line starts a Spot Fire on the far side.
- Firebrands are particles that the Wind Solver carries. The model now has spotting.
- The values marked **Assumption** have no measured source. Each one is a tunable with a name.

## Terms

Add each term to the Terms table of `00-overview.md`.

| Term | Meaning |
|---|---|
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

## Scope Change

`00-overview.md` lists "Spotting from embers" and "Suppression actions" as not in scope for the first six milestones. Milestones M13 and M14 bring both into scope. Crown fire and canopy sheltering stay out of scope.

## Treatment

| Property | Value |
|---|---|
| Grid | Fire Grid |
| Format | R8G8B8A8_UNorm |
| Channel R | Fireline type: 0 for none, 1/255 for a hand line, 2/255 for a dozer line |
| Channel G | Breach mark: 0 for intact, 1 for breached |
| Channel B | Retardant coverage ratio, 0 to 1 |
| Channel A | Water coverage ratio, 0 to 1 |
| Writer | Resource update |

1. The texture registry must create the Treatment with every channel at 0 when a Scenario loads.
2. Clear Fire must not clear the Treatment. The Tools tab must have a "Clear Treatment" button.
3. A Snapshot must hold the Treatment.

### Fireline in the Spread Solver

A Fireline cell has no fuel. The Spread Solver treats an intact Fireline cell as a cell that is not burnable.

1. The arrival pass and `pathIsBurnable` must treat a cell as not burnable when channel R is above 0 and channel G is 0.
2. The behavior pass must write zero to Spread A and Spread B for an intact Fireline cell.
3. A hand line must be 1 cell wide. A dozer line must be 2 cells wide.
4. The Resource update must rasterize a Fireline so that each cell of the line shares an edge with the next cell. A line with only corner contacts lets the fire through.
5. The ignite tool and a Burnout must not ignite an intact Fireline cell.

### Retardant and water in the Spread Solver

Retardant and water act as added fuel moisture. The behavior pass moves the dead fuel moisture values of a treated cell toward the moisture of extinction.

```text
k      = clamp(retardantStrength * retardant + waterStrength * water, 0, 1)
m1'    = lerp(m1,   mxDead, k)
m10'   = lerp(m10,  mxDead, k)
m100'  = lerp(m100, mxDead, k)
```

The behavior pass then runs the equations of `02-fire-spread.md` with `m1'`, `m10'`, and `m100'`.

| Tunable | Default | Basis |
|---|---|---|
| `retardantStrength` | 1.0 | **Assumption.** Full coverage stops spread in dead fuel. |
| `waterStrength` | 1.0 | **Assumption.** |
| `waterLifeS` | 1800 s | **Assumption.** Water coverage decays with this time constant. |

1. The behavior pass must apply the equations above in every cell where channel B or channel A is above 0.
2. The Resource update must multiply channel A by `exp(-dtWind / waterLifeS)` in each Tick.
3. Retardant coverage must not decay.
4. The coverage ratio of a Drop must be the applied amount divided by the required amount for the fuel code of the cell, from the coverage table below. The ratio must not exceed 1.
5. A second Drop on the same cell must add to the ratio.

A fuel with a live load still burns under full coverage, because the live fuel moisture does not change. The fire in such a cell is slow and has short flames.

### Required coverage

The table gives the retardant coverage level that each fuel model needs, in gallons per 100 square feet. One gallon per 100 square feet is 0.4075 liters per square meter.

| Fuel code | Coverage level | Fuel code | Coverage level |
|---|---|---|---|
| 1 | 1 | 8 | 2 |
| 2 | 2 | 9 | 2 |
| 3 | 3 | 10 | 4 |
| 4 | 6 | 11 | 3 |
| 5 | 3 | 12 | 8 |
| 6 | 6 | 13 | 8 |
| 7 | 4 | | |

**Note:** The source table (USDA Forest Service airtanker drop guides) has merged cells, and the web copy does not show the spans. The values above are the usual reading of the table. The source gives "greater than 6" for fuel models 12 and 13, and the table above uses 8. Check the table against the printed guide before M13 closes, and record the result in `decisions.md`.

## Breach

A Fireline holds a fire that arrives with short flames and fails under long flames. The breach rule reads the flame length in the direction of the line, so a head fire is a far greater threat than a flanking fire or a backing fire. A wind that blows from the fire across the line therefore weakens the line, and a wind along the line does not.

The flame length in a direction follows from the rate of spread in that direction. Fireline intensity is proportional to the rate of spread, and flame length is proportional to intensity to the power 0.46 (`02-fire-spread.md`).

```text
for each Treatment cell L with a Fireline (G = 0) or with retardant (B > 0):
    for each of the 8 neighbors F of L that is flaming:
        d      = normalize(L - F)                               (X, Z)
        flame  = flameHead(F) * (rateAt(F, d) / Rhead(F))^0.46
        if flame > holdLimit(L):  breach L
```

| Treatment of cell L | `holdLimit` | Basis |
|---|---|---|
| Hand line | 1.2 m (4 ft) | Hauling chart: above 4 ft, a hand line cannot be relied on to hold the fire |
| Dozer line | 2.4 m (8 ft) | Hauling chart: equipment is effective up to 8 ft |
| Retardant | 2.4 m (8 ft) | Hauling chart: retardant aircraft are effective up to 8 ft |

1. The breach pass must run after the heat flux pass in each Fire step, on the active blocks only.
2. A breach of a Fireline cell must set channel G to 1. The cell must then burn with the fuel code of the Fuel texture.
3. A breach of a retardant cell must set channel B to 0.
4. The breach pass must count the breached Fireline cells for the Score Card.
5. The Map View must draw a breached Fireline cell in the Alert color.

**Note:** The hauling chart describes which tools work at the fire edge. The use of the chart limits as hold limits is a modeling choice. A breached Fireline cell burns with its old fuel code, although a real line has no fuel. The shortcut lets the fire cross at the place of the breach with no special code path.

## Resources

### Types

| Type | Work | Capacity |
|---|---|---|
| Hand crew, Type 1 | Hand line, Burnout | 20 persons |
| Hand crew, Type 2 | Hand line, Burnout | 20 persons |
| Dozer | Dozer line | Type 3 dozer |
| Air tanker | Retardant Drop | 3000 gallons (11,356 L) |
| Helicopter | Water Drop | 300 gallons (1136 L). **Assumption.** |

Engines are not in M13. An engine needs roads and water sources, and a Scenario has neither layer. Engines are on the roadmap.

### Scenario fields

A Scenario can state the Resources in `scenario.json`. The example below is normative, and the values are the defaults for a Scenario with no `resources` object.

```json
"resources": {
  "handCrewType1": 1,
  "handCrewType2": 2,
  "dozer": 1,
  "airTanker": 1,
  "helicopter": 1,
  "airTankerFirstDropMin": 20,
  "airTankerTurnaroundMin": 45,
  "helicopterFirstDropMin": 6,
  "helicopterTurnaroundMin": 6
}
```

The four time values are an **Assumption**. Each one stands for the distance to a tanker base or to a water source that the Scenario does not model.

### Placement and travel

1. The user must place each ground Resource on the Map View once, at no cost of time. After the placement, the Resource must move only by travel.
2. A ground Resource must travel along the line that the user draws for the Order, at the travel rate of the table below.
3. The Resource update must compute the slope of each 2 m step of the path from Elevation, as the absolute elevation change divided by the horizontal distance. The travel rate and the production rates must apply to the surface distance.
4. A ground Resource must not enter a cell with fuel code 98 (water).
5. A dozer must not travel or work on a slope above 55 percent.

| Slope along the path | Hand crew | Dozer |
|---|---|---|
| 0 to 10 percent | 1.3 m/s | 1.0 m/s |
| 10 to 20 percent | 0.9 m/s | 1.0 m/s |
| 20 to 40 percent | 0.6 m/s | 0.7 m/s |
| 40 to 60 percent | 0.3 m/s | 0.4 m/s (to 55 percent) |
| Over 60 percent | 0.15 m/s | No travel |

The hand crew rates for the first four rows come from GPS tracks of Type 1 crews (Sullivan and others 2020), for travel uphill. The use of the same rates downhill, the last row, and every dozer travel rate are an **Assumption**.

### Fireline production rates

A hand crew builds line at the rate of the fuel code under the crew. The rates are the sustained rates for indirect line of a 20-person crew, in chains per hour. One chain per hour is 20.1168 m/h.

| Fuel code | Type 1 crew (chains/h) | Type 1 crew (m/h) | Type 2 crew (chains/h) | Type 2 crew (m/h) |
|---|---|---|---|---|
| 1, 2, 3 | 9.5 | 191 | 4.2 | 84 |
| 4 | 5.0 | 101 | 4.2 | 84 |
| 5, 6 | 4.9 | 99 | 4.2 | 84 |
| 7 | 4 | 80 | 2 | 40 |
| 8, 9, 10 | 6.9 | 139 | 4.2 | 84 |
| 11 | 15 | 302 | 9 | 181 |
| 12 | 7 | 141 | 4 | 80 |
| 13 | 5 | 101 | 3 | 60 |

The source is the NWCG fireline production tables (2021), from San Dimas Technology and Development Center Tech Tip 1151-1805P (2011). The values for fuel models 7 and 11 to 13 come from sources before 1980, and the source gives one value per crew type for those models.

A line that the class draws ahead of the fire is indirect line, so the table uses the indirect rates. The source also has higher rates for direct line at the fire edge. Direct attack is on the roadmap.

A dozer builds line at the rate of the fuel code and the slope class under the dozer. The table gives the middle of each range of the source, in chains per hour, for a Type 3 dozer and a single pass.

| Fuel code | Direction | Slope class 1 | Slope class 2 | Slope class 3 | Slope class 4 |
|---|---|---|---|---|---|
| 1, 2 | Up | 72.5 | 42.5 | 19 | 4 |
| 1, 2 | Down | 100 | 100 | 55 | 10 |
| 3, 5, 8 | Up | 57.5 | 35 | 13.5 | 1 |
| 3, 5, 8 | Down | 75 | 72.5 | 32.5 | 0 |
| 4 | Up | 27.5 | 15 | 5 | 0 |
| 4 | Down | 37.5 | 32.5 | 12.5 | 0 |
| 6, 7, 9 | Up | 45 | 25 | 7.5 | 0 |
| 6, 7, 9 | Down | 57.5 | 50 | 20 | 0 |
| 11, 12 | Up | 20 | 11 | 3.5 | 0 |
| 11, 12 | Down | 27.5 | 20 | 5 | 0 |
| 10, 13 | Up | 11.5 | 5.5 | 1.5 | 0 |
| 10, 13 | Down | 12.5 | 7.5 | 2.5 | 0 |

| Slope class | Slope |
|---|---|
| 1 | 0 to 25 percent |
| 2 | 26 to 40 percent |
| 3 | 41 to 55 percent |
| 4 | 56 to 74 percent |

**Note:** The dozer rates come from the NWCG dozer page. The page does not state the slope range of each class. The ranges above are the usual ranges of the Fireline Handbook, from memory. Check the ranges before M13 closes, and record the result in `decisions.md`. Requirement 5 of "Placement and travel" stops a dozer at 55 percent, so slope class 4 has no use in M13.

1. A Resource must build a Fireline from the first point of the Order to the last point.
2. A Resource must cross a cell that is not burnable at the travel rate, and must not build line in the cell.
3. A dozer must use the "Up" row when the elevation rises along the build direction, and the "Down" row in every other case.
4. When the rate of a dozer is 0, the dozer must stop, and the Resource Panel must show "Too steep".
5. The Resource update must write each finished cell of the line to the Treatment in the Tick in which the Resource finishes the cell.

### Burnout

1. Only a hand crew can do a Burnout.
2. The crew must walk the line of the Order at half of the travel rate. Half of the travel rate is an **Assumption**.
3. The crew must ignite each burnable, unburned cell within 3 m of the line as the crew passes.
4. The Action Log must record a Burnout as one Order. A replay must repeat the ignitions at the same Ticks.

The class draws a Burnout on the fire side of a Fireline. The burned strip then widens the line before the main fire arrives. With fire coupling on, the main fire pulls the Burnout toward itself.

### Drops

A Drop is a straight swath. The user gives the start point, the direction, and the coverage level. The length follows from the load.

```text
litersPerM2 = coverageLevel * 0.4075
lengthM     = capacityL * dropEfficiency / (litersPerM2 * swathWidthM)
```

| Tunable | Air tanker | Helicopter | Basis |
|---|---|---|---|
| `capacityL` | 11,356 | 1136 | A 3000-gallon tanker. The helicopter value is an **Assumption**. |
| `swathWidthM` | 20 | 8 | **Assumption** |
| `dropEfficiency` | 0.7 | 0.7 | **Assumption.** The part of the load that lands inside the swath. |

The equations give the swath lengths below.

| Coverage level | Air tanker | Helicopter |
|---|---|---|
| 1 | 975 m | 244 m |
| 2 | 488 m | 122 m |
| 3 | 325 m | 81 m |
| 4 | 244 m | 61 m |
| 6 | 163 m | 41 m |
| 8 | 122 m | 30 m |

1. The coverage level list must hold 1, 2, 3, 4, 6, and 8.
2. While the user draws a Drop, the tool must show the swath at its true length and width, and must show the required coverage level of the fuel under the swath.
3. The first Drop of an aircraft must land the "first drop" time of the Scenario after the Order. Each later Drop of the same aircraft must land no sooner than the turnaround time after the Drop before.
4. A Drop must write the coverage ratio to every cell of the swath in one Tick.
5. An air tanker must write channel B (retardant). A helicopter must write channel A (water).
6. The 3D view must show a Drop as a colored streak that falls on the swath, for 10 seconds of real time. The Map View must show retardant in red and water in blue.

### Safety states

The tool does not show harm to people. A Resource has two safety states.

1. A ground Resource must stop work and travel when a flaming cell is within 30 m. The Resource Panel must show "Stopped: fire close". The Resource must go on when no flaming cell is within 30 m.
2. A ground Resource is overrun when the cell of the Resource ignites. An overrun Resource must do no more work in the run, and the Resource Panel must show "Overrun".
3. The Score Card must count the overrun Resources.
4. An aircraft has no safety state.

### Orders and the Resource Panel

The user gives Orders on the Map View as the Main View. The Tool Bar shows the Order tools only in that state.

| Order | The user draws | Resource types |
|---|---|---|
| Place | One point | Hand crew, dozer |
| Move | A line | Hand crew, dozer |
| Build Fireline | A line | Hand crew, dozer |
| Burn out | A line | Hand crew |
| Drop | A start point and a direction | Air tanker, helicopter |

1. The Resource Panel must sit at the right edge of the screen, under the Stats HUD. The Resource Panel must list each Resource with an icon, a name, a state, and the queue of Orders.
2. The user must select a Resource in the Resource Panel or on the Map View before the user draws an Order.
3. Each Resource must do its Orders in the order given. A new Order must go to the end of the queue.
4. The user must be able to cancel each Order that the Resource has not finished.
5. While the user draws a Build Fireline Order, the tool must show the length of the line, the travel time to the start, the build time, and the clock time at which the line will be complete. The tool must compute the times from the tables in this document.
6. The tool must not show any value from the future of the simulation.
7. The Resource Panel must show the progress of a Build Fireline Order as built length over total length.
8. The Map View must draw each Resource as an icon, each Order as a dashed line, and each built Fireline as a solid line: brown for a hand line and a wider brown for a dozer line.
9. The 3D view must draw each built Fireline as a strip of bare soil on the terrain, and each ground Resource as a marker with a label.
10. The user must be able to give Orders while the Sim Clock runs and while the Sim Clock is paused.
11. In Lesson Mode, each Order must go to the Action Log.

The states of a Resource are: Not placed, Idle, Traveling, Building, Burning out, Inbound, Stopped: fire close, Too steep, and Overrun.

### Plan Score Card

A plan is the set of Orders that the class gives after a Snapshot. The Score Card compares the run of the plan with the Baseline Run from the same Snapshot.

| Row | Value |
|---|---|
| Burned area with the plan | Hectares at the end time |
| Burned area of the Baseline Run | Hectares at the end time |
| Area saved | The difference, in hectares and in percent of the Baseline Run |
| Fireline built | Meters of hand line and meters of dozer line |
| Fireline breached | Meters |
| Drops | Count of retardant Drops and count of water Drops |
| Spot Fires | Count |
| Resources overrun | Count |

1. The Score Card must take the end time from the Baseline Run.
2. When the Sim Clock reaches the end time, the Sim Clock must pause and the Score Card must open.
3. The Score Card must show the values of each Ghost Run next to the values of the present run, so that two plans from the same Snapshot stand side by side.
4. The Map View must draw the outline of the Baseline Run while the Score Card is open.

## Firebrands

The model has a 3D wind field with a plume, so a Firebrand can be a real particle. A flaming cell launches Firebrands, the wind carries each one, and a Firebrand that lands on fuel can start a Spot Fire. A Fireline that stops the flames does not stop a Firebrand.

### Launch

In each Tick, each flaming cell with a head flame length of at least `brandMinFlameM` can launch one Firebrand. `flameM` is the head flame length of the cell from Spread B.

```text
p        = brandRate * fuelBrandFactor(fuel) * clamp(flameM / 3, 0, 3) * dtWind
launch   = random(seed, tick, cell) < p
height   = flameM * lerp(loftMin, loftMax, random(seed, tick, cell, 1))
life     = lerp(lifeMinS, lifeMaxS, random(seed, tick, cell, 2))
position = (cell center X, Elevation + height, cell center Z)
```

| Tunable | Default | Basis |
|---|---|---|
| `brandRate` | 0.0005 per cell per second | **Assumption** |
| `brandMinFlameM` | 1.2 m | **Assumption** |
| `loftMin`, `loftMax` | 1, 6 | **Assumption.** The start height as a multiple of the flame length. |
| `lifeMinS`, `lifeMaxS` | 20 s, 90 s | **Assumption.** The time for which a Firebrand burns. |
| `fallSpeed` | 6 m/s | **Assumption.** The fall speed of a new Firebrand in still air. |
| `brandTurbulenceGain` | 1.0 | **Assumption** |
| `brandCapacity` | 131,072 | Size of the Firebrand buffer |

| Fuel codes | `fuelBrandFactor` | Basis |
|---|---|---|
| 1, 2, 3 (grass) | 0.2 | **Assumption** |
| 4, 5, 6, 7 (brush) | 1.0 | **Assumption** |
| 8, 9 (litter) | 0.5 | **Assumption** |
| 10 (timber with understory) | 1.5 | **Assumption** |
| 11, 12, 13 (slash) | 2.0 | **Assumption** |

### Flight

```text
air      = Velocity sample at the position (Wind Nest inside the box, Wind Grid outside)
gust     = brandTurbulenceGain * turbulenceSpeed * unitVector(random(seed, tick, id))
fall     = fallSpeed * (1 - 0.7 * age / life)
velocity = air + gust - (0, fall, 0)
position = position + velocity * dtBrand
age      = age + dtBrand
```

1. The firebrand update must run 4 steps per Tick, each with `dtBrand` of 0.5 s.
2. The firebrand update must remove a Firebrand when `age` reaches `life`, when the Firebrand leaves the Wind Grid, or when the Firebrand lands.
3. A Firebrand lands when the height of the Firebrand is at or below the Elevation at its position.
4. The firebrand update must read `turbulenceSpeed` from the Turbulence texture of decision D31.
5. When the buffer is full, the launch must skip new Firebrands and must count the skipped Firebrands for the Stats HUD.
6. When the Wind Solver is off, `air` must be `background(h)` of `03-weather-wind.md`, and `gust` must be zero.

A Firebrand becomes lighter as the Firebrand burns, so the fall speed drops with age. A Firebrand in the updraft of the plume rises when the updraft is faster than the fall speed.

### Landing and ignition

A Firebrand that lands starts a Spot Fire with the probability of ignition. The probability rises with the fuel temperature and falls with the fine fuel moisture.

```text
tFuelC  = airTempC + (Insolation > 200 ? 14 : 3)
m       = m1' of the cell (the 1-h moisture with the Treatment), as a fraction
q       = 144.51 - 0.266 * tFuelC - 0.00058 * tFuelC^2 - tFuelC * m
          + 18.54 * (1 - exp(-15.1 * m)) + 640 * m
P       = q >= 400 ? 0 : clamp(0.000048 * (0.1 * (400 - q))^4.3 / 50, 0, 1)
```

The equations give the values below for a sunlit cell.

| 1-h moisture | 15 deg C | 25 deg C | 35 deg C |
|---|---|---|---|
| 2 percent | 0.93 | 0.98 | 1.00 |
| 4 percent | 0.70 | 0.75 | 0.80 |
| 6 percent | 0.53 | 0.56 | 0.61 |
| 8 percent | 0.39 | 0.43 | 0.46 |
| 10 percent | 0.29 | 0.32 | 0.35 |
| 15 percent | 0.13 | 0.14 | 0.16 |

1. A landing must start a Spot Fire only in a cell that is burnable, is not ignited, and is not an intact Fireline cell.
2. A landing must start a Spot Fire when `random(seed, tick, id, 3)` is less than `P`.
3. A Spot Fire must set the Arrival Time of the cell to the fire time and must update the Active Mask.
4. The firebrand update must count the Spot Fires.

**Note:** The probability of ignition equations follow Schroeder (1969) in the form that the BEHAVE programs use. The equations and the fuel temperature offsets come from memory. Check the table above against the Probability of Ignition table of NWCG PMS 437 before M14 closes, and record the result in `decisions.md`.

### Display and controls

1. The 3D view must draw each Firebrand as a bright streak that fades with age.
2. The Map View must draw a ring with a dot at its center at each new Spot Fire for 5 minutes of the Sim Clock. The symbol is "Hot Spot - Spot Fire" of NWCG PMS 936 (decision D52 in `decisions.md`).
3. The Weather, Wind, Fire tab must have a "Firebrands" group with a switch and a "Firebrand rate" slider from 0 to 4 that multiplies `brandRate`.
4. The Conditions tab of the Stats HUD must show the count of Firebrands in flight and the count of Spot Fires.
5. The Firebrands switch must be on at startup. The Firebrands run with Lesson Mode on and off. With Lesson Mode off, the Step Scheduler runs one firebrand update for each `dtWind` of the Sim Clock, at most 32 in one frame (decision D55 in `decisions.md`).
6. Every acceptance test of M1 to M13 must run with the Firebrands switch off.

## Known Approximations

- The launch rate, the start height, and the burn time of a Firebrand are assumptions. The spotting distances of the model are plausible and are not validated.
- The model has no crown fire. In a real fire, torching trees launch most long-range Firebrands.
- A hand crew builds line at one rate per fuel code. The source rates do not include slope, heat, night, or fatigue.
- A Resource travels on the drawn line. The tool does not find a path.
- Retardant and water act only as fuel moisture. The model has no cooling of a flaming cell, so a Drop on a flaming cell has little effect.

## Sources

- Andrews, P. L., and Rothermel, R. C. 1982. Charts for interpreting wildland fire behavior characteristics. USDA Forest Service General Technical Report INT-131.
- National Wildfire Coordinating Group. Fireline production tables (2021), from San Dimas Technology and Development Center Tech Tip 1151-1805P, Fireline Production Rates (2011).
- National Wildfire Coordinating Group. Dozers: dozer fireline construction rates (single pass). `nwcg.gov/page/dozers`.
- National Wildfire Coordinating Group. Fire Behavior Field Reference Guide, PMS 437: Probability of Ignition, and Interpreting Expected Surface Fire Behavior.
- Schroeder, M. J. 1969. Ignition probability. USDA Forest Service, Rocky Mountain Forest and Range Experiment Station, Office Report 2106-1.
- Sullivan, P. R., Campbell, M. J., Dennison, P. E., Brewer, S. C., and Butler, B. W. 2020. Modeling wildland firefighter travel rates by terrain slope: results from GPS-tracking of Type 1 crew movement. Fire 3(3), 52.
- USDA Forest Service, Technology and Development Program. Airtanker drop guides: retardant coverage levels needed for specific fuel models.
