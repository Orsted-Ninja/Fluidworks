# Flow visualization review ? 25 December 2026

## Reading a study

1. Check the model dimensions after import. FluidWorks fits imported geometry into the study. The displayed size controls the areas used in calculations.
2. Press **F** to center the model between the panels. Press **Z** to toggle the interface.
3. Choose **Streamlines** to see direction. Color shows average speed along a trace, from blue to warm colors. The traveling highlight is a direction cue. Do not derive velocity or residence time from its animation.
4. For **Internal Flow**, select **Boundary Conditions**, detect openings, assign a green inlet and a red outlet, then press Play. The X-ray view draws the lines through the wall for visibility. A line stops when integration reaches a wall or a stagnant region.
5. Change to a pressure or friction view for surface results. Return to streamlines before comparing directions. Compare the numerical results as well as colors, since color ranges are relative.

## What was exercised

Tests ran in a Windows player with Direct3D 11 on Intel UHD Graphics. The controller-driven runs generated 41 screenshots. A desktop inspection covered wind, pipe and rotor views. Programmatic changes can bypass dropdown updates. Use the logged mode and preset for each captured frame.

| Study | Coverage | Observation |
| --- | --- | --- |
| Straight tube | Port detection, assignment, reversal, X-ray, surface pressure and surface friction | Two ports and 29,160 bore cells out of 65,536. The imposed flow was 0.8835729 m?/s in either direction. |
| Four-blade fixture | Windmill, fan, propeller, axial turbine and radial turbine | The five presets produced diagnostics. The fan used the surface pressure view. The other presets used streamlines. |
| Front wing | Streamlines, vertical and horizontal streamlines, velocity, pressure, surface pressure, surface friction, smoke, effects and off | All ten selected modes were reported by the solver. |
| AMG One and W14 | Model import, streamlines, surface pressure, velocity and changed scale/angle | Both loaded. Complex car meshes reduced the interactive frame rate. |
| Project archive | Save a front wing at 12 m/s, 8? and 0.8 scale, change inputs and reopen | The archive and restored inputs agreed. This check covers wind settings and scale. It does not certify all project state or simulation restart from a saved field. |
| Exports | CSV, JSON, HTML, PNG and MP4 | Both MP4 files were probed as H.264 video at 640 ? 360. PDF export used the HTML fallback because wkhtmltopdf was unavailable. |

## Model control checks on 25 and 26 December

These Windows player checks cover the path from an edited setting to a displayed result. The numbers depend on the sample, grid and time of observation.

| Test | Observation | Interpretation |
| --- | --- | --- |
| Open-wheel car, 30 m/s inlet, 90% drivetrain efficiency | Changing 180 to 360 kW changed the road estimate from 87.81 to 112.40 m/s. Applying it changed the inlet to 112.40 m/s and the displayed domain mean from 27.8 to 102.8 m/s. | Applying the estimate takes one sample. The next drag sample changed the estimate to 113.91 m/s while the inlet held its commanded value. |
| Straight pipe, 2 m/s inlet, 750 to 600 mm diameter | Inlet flow changed from 0.884 to 0.565 m³/s. Both masks had 27,000 fluid cells and two openings. Flow continued without reversing the ports. | Uniform scaling changed physical area. The grid followed the bore. Outlet flow was 0.540 m³/s shortly after resizing, a 4.5% imbalance. This check only verifies inlet scaling and port connectivity. |
| Shaft controls, paused, 1,500 rpm | Reducing zone radius from 1 to 0.5 m changed edge speed from 157.08 to 78.54 m/s. | This tests the kinematic calculation and constant-speed control independently of blade geometry. |
| Car to propeller, Windows player | Cancelled the picker, reopened it, imported `rotatory/propeller.glb` and selected Propeller. The refreshed model showed a rotating component, 1.1 m zone radius and 0.45 m half-height. Play and pause worked with a 2,200 rpm setpoint. | Motion and live diagnostics were visible. The importer recommended merging duplicate vertices and checking normals. Shaft speed was a prescribed input. No thrust or torque reference was tested. |

## Engineering limits

The car and wing imports triggered mesh warnings. Repair the geometry before using it for quantitative comparisons. The tube check tests the imposed inlet condition. It does not demonstrate that the outlet flux matches. Pressure and residual divergence varied during the short runs. The rotor fixture is a visualization check only. Force, pressure loss, power and torque require independent benchmarks, a grid and time-step study, and a mass balance before design use.

See [Grid solver verification](GridSolverVerification.md) for the executable numerical checks and the pipe geometry regression.
