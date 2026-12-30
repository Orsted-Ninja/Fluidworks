# Track Test

Choose **Track Test** on Home for the supplied chassis. To bring a car from External Aero, first load it in the wind tunnel and check the model scale. Run the tunnel until you have a drag estimate, then open the **Track Test** ribbon tab. Exit returns to the previous study. Track controls only change the driving session.

## Drive and compare

* Hold **W** for power, **S** to brake and **A** or **D** to steer. Arrow keys work too. The car stops at zero speed.
* Press **G** to run the guided driver. It aims ahead along the centreline and uses throttle and brakes to approach the selected speed. It can miss a bend. A driving input returns control to you.
* Use **C** for a heading-up overhead view, **P** to pause, **R** for a fresh start with the current settings and **Esc** to exit. A run ends beyond the runoff area.
* Try a guided lap at 74 km/h. Increase the guide target on a new run and compare the edge margin, lateral acceleration and grip usage as you approach the first tight bend. Reset between runs and keep other inputs equal. A negative margin means a wheel centre has crossed the white line. An excursion or a vehicle edit during the lap excludes the time from the best lap.
* **Save CSV** writes up to one hour of session history at 10 samples per simulated second to the displayed path. Reset starts a new run number. Save before exiting. Time and lap numbers restart on reset. Position and speed use metres and seconds. Positive lateral acceleration and steering point right. Distance is station along the circuit. Grip demand above 1 indicates saturation.

## What the numbers mean

The car advances at 120 Hz. Four contact patches share throttle or brake force equally. At each wheel the remaining friction circle limits lateral force. A cubic brush approximation sets the default lateral response. Grip falls off the circuit. Wheel power is engine power times efficiency, with a finite launch force. Drag and signed downforce vary with horizontal airspeed squared. The grip dot shows acceleration relative to nominal grip and the bar caps at 100%.

### Suspension and tyres

Scroll down the right panel for spring rate and damping per wheel, centre-of-gravity height, static front weight and front aero share. The sprung body has heave, roll and pitch about static equilibrium. Normal reactions include spring and damper forces and cannot go negative. The four readouts show front and rear wheel loads in newtons, left then right from the driver's seat. A positive roll loads the left in a right turn. Positive pitch raises the nose. Check a steady turn at the same speed and change CG height between runs. Spring stiffness changes body roll. At equilibrium the overall transfer depends on CG height, acceleration and track width.

In **Lateral tyre curve**, paste a full local CSV file path and select **Load** or press Enter. Focusing the field pauses driving. Press P after loading to resume. Use **Example** to try a synthetic table. Use a plain comma-separated file with decimal points. The exact header is `slip_deg,fy_over_fz`. Supply 3 to 1000 rows starting with 0,0 and strictly increasing angles up to 90 degrees. Use positive lateral force magnitude divided by vertical load at each test point (0 to 4). The table is mirrored for negative angles, linearly interpolated and held at the last point beyond its range. Tyre grip remains an upper bound. The file limit is 64 KiB. **Brush** restores the default. The export records the curve identifier. Keep your input file with the export.

[Example CSV](TrackTyreExample.csv) contains invented data for checking the importer. For real comparisons use a measured curve at a documented load, pressure, temperature and camber. Validate on separate data. This implementation applies the same normalized curve to all four wheels and has no tyre temperature, load sensitivity, wheel inertia or longitudinal slip dynamics. See [MathWorks wheel modelling reference](https://www.mathworks.com/help/vdynblks/ref/fialawheel2dof.html) for the scope of a more detailed wheel model.

### Live CFD experiment

1. Select **Live CFD**, start a guided lap and allow speed to settle above 18 km/h. The map below the circuit outline samples a cross section downstream of the car. Orange indicates slower axial air, cyan represents freestream and dark blue shows overspeed.
2. Leave **Wake mix %** at zero for a baseline. Drag uses the setup CdA. Increase the mix and reset to compare the experimental feedback. Watch **Used CdA** and export the results. Mix is the percentage weight on the wake proxy after clipping that proxy to 50 to 150% of baseline. The model waits for two domain lengths of inlet travel on the CFD clock after a significant speed or direction change. Missing, stale, high-slip or transient samples revert to baseline. Nonpositive drag areas and estimates over twice baseline also revert to baseline. These screens reduce startup artefacts and do not establish convergence. Downforce remains a separate assumed area.
3. The independent 32 x 16 x 64 GPU grid uses 0.25 m cells, moving ground and a frozen mesh at activation. It takes at most one CFL-limited step per update, up to 25 updates per simulated driving second. The fluid clock can lag the vehicle. Vehicle speed and sideslip drive the inlet. Suspension motion, spinning wheels and steering geometry stay frozen in the solver. Reset refreshes the mesh.
4. The plane at vehicle z = -4.125 m estimates drag area by summing twice the normalized through-flow times fractional axial velocity deficit times cell area. Pressure recovery and flux across the other control surfaces are unverified. The near wake can be strongly biased. See [NC State wake-rake guidance](https://mae.ncsu.edu/wp-content/uploads/sites/21/2019/09/MAE253_Lab-3-4-5_Handout.pdf). Use this for sensitivity experiments only.

The tunnel supplies available mass, power, drivetrain efficiency, rolling resistance, wheelbase, front weight and aero shares, CG height, track width, air density and baseline drag area within setup bounds. Imported bodies are rigid and fitted to five metres. **Flip body** reverses a backward nose. The supplied chassis shows wheel motion and sprung body attitude. The track is flat. Travel limits are numerical stops, with no unsprung masses, gearing, engine map, gusts or barrier impacts. No real vehicle has been validated.

### Check an export

Run `python Tools/check_track.py path/to/run.csv` from the repository. Add `--live` for sessions in which every run should have active feedback. The script checks sample intervals, finite values, load signs, feedback limits and force consistency. Passing verifies internal consistency only.
