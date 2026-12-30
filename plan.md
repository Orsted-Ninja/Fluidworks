# FluidWorks engineering plan

## What to borrow from F1 and CFD practice

Formula 1 and the FIA used a downstream instrument rake to compare wake velocities and pressure with CFD in [a wind tunnel study](https://www.formula1.com/es-ES/latest/article/first-look-formula-1s-2021-car-in-the-wind-tunnel.6ye3S7Pb8NRX1K7PjTBxtS). A virtual rake fits this GPU budget because FluidWorks already reads the solved field back. Comparing against independent tunnel or track measurements remains a separate task.

[NASA's drag equation](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/drag-equation/) makes reference area and dynamic pressure essential for a reproducible comparison. NASA distinguishes [iteration history](https://www.grc.nasa.gov/www/wind/valid/tutorial/iterconv.html) from [grid refinement](https://www.grc.nasa.gov/www/wind/valid/tutorial/spatconv.html). Record the actual grid and flow conditions. Never infer mesh independence from a steady display.

## First implementation on this machine

1. **Rotating machinery.** The animator already uses solver time. Fast rotation can look stationary between rendered frames. Show accumulated turns, actual simulated time and moving part count. Provide a slow inspection mode and an angular step while paused. Use the same signed rotation, pivot and time for the mesh and moving boundary. Limit time advance by shaft travel as well as inlet speed. Remove double forcing from synthetic swirl and moving walls.
2. **Torque.** Replacing measured torque with pressure drop times volume flow divided by shaft speed loses sign and includes the entire domain. Instead integrate the pressure moment on exposed moving voxel faces at the sampled pose. Report signed pressure torque and power. Mark unresolved cases unavailable. This excludes viscous torque and mechanical losses. Leave efficiency unavailable.
3. **External aerodynamics.** Add a virtual rake downstream with local velocity components, gauge pressure and signed axial speed deficit. Include position, grid, reference conditions and sample identity in CSV. Compare fixed-speed runs with one change at a time. Expose mesh warnings in Model and distinguish measured inputs from inferred CdA.
4. **Internal flow.** Preserve inlet and outlet conditions throughout the step. Track signed port balance, post-projection divergence and pressure variation over distinct samples. Clear history on a new setup. Keep the raw outlet measurement independent of inlet flow. Test the straight pipe against area times speed at two diameters and check reversal.
5. **Verification.** Add numerical tests for shaft kinematics, signed moments, wake deficit and stability checks. Run Unity grid and project checks, build on F, then manually exercise the player with the open-wheel, pipe and propeller models. Record observations and failures here.

## Qualification work that needs more evidence

Compare at least three systematically refined meshes and repeated smaller time steps with identical geometry and boundary conditions. Compare a low-Reynolds-number fully developed circular pipe against analytical pressure loss and profile. Compare aerodynamic forces and wake profiles to measurements at matching Reynolds number, yaw, ride height, wheel and road speeds. Compare rotor torque and thrust against a measured speed sweep. Quantify error and uncertainty before using results for design. A coarse Cartesian grid, approximate walls and missing turbulence validation limit this build.

## Implementation and verification log

The Windows player runs on the existing GPU. [Sample studies](Docs/SampleStudies.md) describes each control. The checks in [GridSolverChecks.cs](Assets/Editor/GridSolverChecks.cs) run before the Windows build.

* **Powertrain**. Follow powertrain updates the inlet on edits. At 360 kW, changing efficiency from 90% to 70% changed wheel power from 324 to 252 kW and the inlet from 112.70 to 103.13 m/s. A further change to 83% in Fixed airspeed mode kept the inlet at 103.13 m/s. These are control-path checks with estimated drag. They do not predict an actual car's top speed.
* **Wake**. Removed the prescribed wake and bounding-box blockage when a mesh mask exists. The first 30 m/s run sampled 28 of 35 positions. Seven positions fell outside the usable grid. The mean deficit calculated independently from the CSV was 13.696%, matching the display. The subsequent revision uses bin centers to avoid placing the bottom row directly on the ground.
* **Rotor**. The imported propeller moved during Play. At 1,500 rpm, 0.0611 s of simulation gave 1.527 signed turns in magnitude. Single-step advanced about 0.003 turn. The initial pressure spike and the mesh's flagged normals make a single-frame torque unsuitable for comparison. The final revision aligns the default inlet with the shaft for axial studies.
* **Pipe**. Reversal selected port 2 as inlet. Changing diameter from 0.75 to 0.60 m changed the prescribed flow from 0.884 to 0.565 m³/s at 2 m/s. A 4.5% imbalance on the resized pipe prompted a change to wall-normal flux and the one-sided outlet pressure derivative. No outlet value is normalized to force agreement.

### Final Windows player retest

* The 750 mm straight pipe reported 0.2% peak imbalance over eight samples before reversal. Reversal initially triggered the unsettled warning. The imbalance fell to 0.3–0.4%, then measured 0.6–0.7% after resizing to 600 mm. This is a single sample geometry.
* Switching through Home from that pipe loaded the open-wheel car and its vehicle settings. At 30 m/s on a 56 × 28 × 28 grid, all 35 probes returned data 0.5 m downstream. CSV snapshot 278 averaged 12.705% axial deficit against 12.7% displayed.
* Repeated the 360 kW test above. Domain mean speed changed from 110.4 to 101.0 m/s when efficiency fell from 90% to 70%. These runs establish input response and export consistency. Grid refinement and physical validation remain outstanding.

## Windmill and network follow-up

1. Identify elevated rotor discs independently of horizontal plinths. Use the hub as a shared pivot and isolate moving wall cells from stationary geometry. Check Windmill.glb in Play.
2. Exercise curved and branched fluid volumes through the real importer. Assign individual inlet speeds, allow multiple outlets at common gauge pressure and expose signed port readings. Mark a known escape path explicitly and compare it with a sealed branch. Never interpret numerical imbalance as a physical leak.
3. Review results, pressure units, flow conservation, stale measurements and diagram direction. Test a bend, a dividing tee and combining flow. Record actual limitations and build path below.

### NetworkCheck verification checkpoint

The local Windows build is in F:/CFD/FluidWorksBuilds/NetworkCheck. The grid, project, pipe mask and mounted rotor checks passed. See Docs/SampleStudies.md for operating steps. Dev/check_ports.py checks exported snapshots independently of the user interface.

* Windmill.glb has four generically named parts. Thinness selected the base before this change. An elevated rotor disc on a horizontal shaft now selects node_id95 and uses its hub for wall motion, rotation and torque. In the final player only part 4 moved, with −1.923 turns in 0.6410 simulated seconds at 180 rpm. The shaft speed is imposed. The tower and both base layers stayed fixed. Traces use sampled fluid cells and no synthetic fallback swirl.
* The original projection lost 48.7% through the elbow and about 60% when combining flow. Carrying the pressure solution across steps with dt rescaling and reducing the travel limit brought the elbow to 93.5710 L/s in and 93.5929 out in the NetworkB player. Separate feeds at 1 and 2 m/s gave 0.241 m³/s input. Tagging and closing an outlet changed the flow paths. The first tee grid still had unequal counts of 116, 116 and 120 cells across equal rims.
* Final NetworkCheck aligns shared transverse port coordinates with grid faces. All three tee rims had 120 cells. TeeSplit.csv measured 160.8494 L/s supplied and 160.8807 discharged. TeeMerge.csv measured 321.6988 supplied and 321.6669 discharged. TeeLeak.csv measured 80.3990 L/s tagged plus 80.4014 L/s at the ordinary outlet with a symmetric stem feed. These snapshots and Elbow90.csv are next to the executable. Flow estimates use fitted circular area and mean normal velocity. The leaked amount is included once. No outlet renormalization is used.
* The final Results panel showed the correct pipe headings, tagged rate and port measurements. Report generation now excludes disabled wind controllers and requests separate pressure and friction captures. The final PDF and HTML renderings have not been manually checked.

### Next verification work

The tee remains flagged Unsettled. Example peak mean absolute divergence scaled by D/U was about 0.013 for dividing flow and 0.037 for the symmetric stem feed, above the 0.01 screen. Good global balance does not qualify the pressure, local velocity or loss coefficients. Prioritize a consistent face-flux projection and a grid and time-step study on the elbow and tee. Compare with analytical laminar pipe flow and measured fitting losses. Check the report renderings, custom multi-port imports, and small openings on multiple grids. The current leak tag represents a modeled ambient outlet. Inferring an unknown leak requires independent data. Further wind, rotor and free-surface validation is still outstanding.

## Track Test checkpoint

The pre-track checkpoint on GitHub is 0023613. Keep track driving isolated from the study solvers. Copy setup and drag area at entry, integrate the car on a closed circuit, display grip and edge clearance, and compare runs using sampled telemetry. See Docs/TrackTest.md for controls and assumptions.

* Automated checks cover acceleration with and without drivetrain power, braking, a valid guided lap at 74 km/h and departure at a 170 km/h target.
* In the first Windows player the guided driver completed multiple laps. Manual steering overrode guidance and the car coasted off track. CSV inspection found 1,162 guided and 134 manual samples with minimum recorded clearance of -9.266 m. The open-wheel tunnel supplied a body and sampled drag area. On exit the running tunnel displayed its original 30 m/s setting.
* Next validation requires measured tyre curves, coastdown and cornering data for a specific vehicle. The rigid visual body, fixed drag area and assumed downforce and grip cannot establish real handling limits.
* TrackTestFinal passed grid and project checks. The Windows guided lap matched the 48.58 s automated test. GuidedLap.csv contains the 485 first-lap samples with 4.713 m minimum margin. Checked Home, chase camera, telemetry, slider visibility and exit in the rebuilt player.

## Track dynamics follow-up

* Add sprung body heave, pitch and roll, separate normal reactions, per-wheel combined friction limits, and a measured lateral curve input with a synthetic example. Keep a baseline test for total weight and the steady lateral and longitudinal load transfer. Test malformed and interpolated tyre inputs.
* Run the wind grid in its own vehicle frame, with a separate shader instance, immutable mesh and capped update rate. Show downstream velocity and make feedback optional. Compare CSV exports with and without feedback.
* First live run identified a transient wake area reaching 13.55 m^2 while the grid accelerated. Require two domain transits and reject oversized proxies. The native picker blocked desktop automation, so the revised player uses a path field and embedded example.
* Remaining validation requires independent measured tyre and vehicle data, wake pressure recovery and grid refinement. The reduced suspension excludes unsprung mass. Track controls never write back to the original study.
* Dynamics2 Windows player, 74 km/h target, 49% wake feedback and default brush tyres. Lap 48.76 s, minimum wheel margin 3.504 m. Tools/check_track.py passed all 487 first-lap samples. Feedback began at 9.1 s and applied to 325 samples. Peak accepted wake area was 1.06226 m^2. Automated baseline lap with feedback off took 48.77 s. This compares simulated runs only.
* The CSV path field paused driving and loaded table-FF532447 from the synthetic example. A reset produced a second guided lap of 48.74 s and 3.682 m minimum margin. All 487 samples carried the expected curve ID and passed the checker. With an open-wheel tunnel body and zero feedback, effective CdA stayed at the sampled 0.3412055 m^2 while the wake changed.
* The tunnel body completed the zero-mix lap in 48.99 s with a minimum recorded margin of 3.341 m. All 489 samples passed the checker and the wind tunnel resumed at 30 m/s after exit.
