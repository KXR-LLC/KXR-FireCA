# Milestone M15: Wind Particles With Trails

## TL;DR

- M15 replaces the 2,000,000 faint Wind Particles with 5,000 ribbons that show the direction of the wind by day and at night.
- Decision D45 in `decisions.md` holds the design. `04-visualization.md` holds the requirements.

## M15: Wind Particles With Trails

Build:

1. Keep a trail of 16 positions for each Wind Particle in a second buffer.
2. Draw each Wind Particle as a ribbon along its trail, bright at the head and faded at the tail, with a dark edge and a normal alpha blend.
3. Color a ribbon by wind speed, or by the vertical wind.
4. With a Wind Nest, spawn 25 percent of the Wind Particles over the box of the Wind Nest.
5. Dim the ribbons at night.
6. Update the Wind Particles controls of the Control Panel.

Acceptance criteria:

1. The default count is 20,000 or less, and the buffers of the Wind Particles use less than 8 MB.
2. For at least 80 percent of the Wind Particles that are old enough for a whole trail, the trail is longer than 5 m, and the newest entry of the trail is nearer to the particle than the oldest entry.
3. No segment of a trail is longer than 400 m. A new particle starts with a trail of no length.
4. With a Wind Nest, the share of the Wind Particles over the box is at least 12 percentage points higher than the share of the box in the area of the Scenario.
5. The brightness of a ribbon at night is lower than the brightness by day.
6. In a capture at 12:00 solar time and in a capture at 22:00 solar time, a viewer can see the ribbons and the direction of the wind from the Overview.
7. Every acceptance test of M0 to M14 passes with the new Wind Particles.

Criterion 6 is a check by eye. The tests of `WindParticleMilestoneTests.cs` cover criteria 1 to 5.
