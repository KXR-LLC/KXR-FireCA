# Startup diagnostics

This document tells a tester how to find the cause of a crash at the start of the KXR-FireCA player. Decision D43 in `decisions.md` holds the design.

## When to use these steps

Use these steps when the player stops in the first minute, and the log shows a GPU device error such as `887a0006` (`DXGI_ERROR_DEVICE_HUNG`).

## Check the power supply first

On a laptop, connect the power adapter of the computer before the tests. One known cause of this crash is a laptop on a USB-C power supply of 100 W (decision D46). The laptop holds the GPU at a low clock speed on that supply, one frame of the spin-up needs more than 2 seconds of GPU time, and Windows resets the GPU driver.

The command below shows the state of an NVIDIA GPU while the player runs. A power state of `P8` and a low clock at a utilization near 100 percent show a GPU that the computer limits.

```text
nvidia-smi --query-gpu=pstate,power.draw,clocks.gr,utilization.gpu,temperature.gpu --format=csv
```

From release 0.6.1, the spin-up has a time budget, and the Control Panel shows the slow GPU notice when one step of the simulation needs longer than 100 ms.

## The log file

Add `-logFile <path>` to each command, so each test has its own log file. Without the argument, the player writes this file on Windows:

```text
%USERPROFILE%\AppData\LocalLow\DefaultCompany\unity\Player.log
```

## Arguments

| Argument | Effect |
|---|---|
| `-firecaDiag 1` | Writes one log line for each frame of the spin-up, and for the first 900 frames after the spin-up. The app waits for the GPU before each line. |
| `-firecaDiag 2` | Does the work of level 1. Also writes one line after each compute kernel of the Wind Solver, for the first 400 kernels. |
| `-spinUpStepsPerFrame <N>` | Sets the largest count of Wind steps in each frame of the spin-up, from 1 to 60. The default is 6. The spin-up budget of 250 ms can lower the count (decision D46). |
| `-simBudgetMs <N>` | Sets the time budget for the solver steps of one frame, from 8 to 100 ms. The default is 24 (decision D44). |
| `-lessonMode 0` | Starts with Lesson Mode off. This is the default (decision D53 in `decisions.md`). |
| `-lessonMode 1` | Starts with Lesson Mode on. |
| `-windSolver 0` | Starts with the Wind Solver off. The spin-up does not run. |
| `-smoke 0` | Starts with the smoke off. |
| `-vegetation 0` | Starts with the Vegetation off. |
| `-windParticles 0` | Starts with the Wind Particles off. |
| `-force-d3d11` | A Unity argument. The Windows player uses Direct3D 11. |
| `-scenario <id>` | Loads the Scenario with that name. |

## Tests

Do the tests in the order below. Keep the log file of each test.

1. Start the player with the diagnostics at level 2 and one Wind step in each frame.

```text
FireCA.exe -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -scenario synthetic-canyon-01 -firecaDiag 2 -spinUpStepsPerFrame 1 -logFile diag1.log
```

2. Start the player with Direct3D 11.

```text
FireCA.exe -force-d3d11 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -scenario synthetic-canyon-01 -firecaDiag 1 -logFile diag2.log
```

3. If test 1 failed, start the player with the Wind Solver off.

```text
FireCA.exe -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -scenario synthetic-canyon-01 -firecaDiag 1 -windSolver 0 -logFile diag3.log
```

4. If test 3 failed, start the player with the smoke, the Vegetation, and the Wind Particles off also.

```text
FireCA.exe -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -scenario synthetic-canyon-01 -firecaDiag 1 -windSolver 0 -smoke 0 -vegetation 0 -windParticles 0 -lessonMode 0 -logFile diag4.log
```

## How to read the log

Each line of the diagnostics starts with `[FireCA diag]`. The last such line before the error shows the last work that the GPU finished.

| Last line before the error | Meaning |
|---|---|
| `Wind kernel <name> ... done` | The kernel after that one in the Wind step failed, or the GPU needed too long for it. The order in a Wind step is advect, correct, forces, divergence, pressure (many times), project, surfaceWind, turbulence. |
| `Spin-up N of 300 Wind steps` | The spin-up failed after N Wind steps. The times on the line show how long a frame and the GPU work needed. |
| `Spin-up done` or `Frame N after the spin-up` | The Wind Solver is not the cause. The failure is in the display, or in a part that starts after the spin-up. |
| `The diagnostics stop here` | The startup is complete. The crash did not occur in this run. |

A `GPU wait` of more than 1000 ms on a line shows that the GPU is near the limit of Windows. Windows resets a GPU driver that does not answer for about 2 seconds.

If test 2 runs and test 1 fails, the cause is in the Direct3D 12 path of the GPU driver or of Unity. The player is then usable with `-force-d3d11`.

`-force-d3d11` does not help when the GPU is slow. With Direct3D 11, the log shows `887a0005`, and the window stays open and does not respond.

A `LiveKernelEvent` with code `141` in the Reliability Monitor of Windows, or event 153 of `nvlddmkm` in the System log, at the time of the crash confirms a GPU timeout.

## What to send back

Send the log file of each test, the model of the GPU, and the version of the GPU driver.
