# Run a study

On Home, select a sample. Each button loads a new model and starts the solver. Save any work you want to keep before switching.

## Open-wheel car

Start at 30 m/s (108 km/h). Select **Side view** to see the nose, front wing and rear wing in profile. Use **Run at 60 m/s** to reset the field and double the inlet speed to 216 km/h. The panel reports the current peak and mean grid speeds. They are field statistics, not a drag measurement. The geometry is a simplified original open-wheel model. It does not represent any specific racing team.

### Power and tunnel speed

Open **Model** and scroll to **Powertrain**. Engine power and drivetrain efficiency set wheel power. For a fixed drag area, the estimated level-road speed `v` solves

```
1000 P_kW efficiency = (0.5 density CdA v² + mass g Crr) v
```

The estimate assumes still air, constant rolling resistance and enough gearing and traction to deliver that power. The panel identifies whether CdA comes from the flow sample or a rough shape estimate. Even a sampled CdA depends on the grid and operating point. Confirm dimensions and compare against a known drag area before interpreting the estimate.

**Follow powertrain** is the default for a fresh open-wheel sample. The initial inlet remains 30 m/s until you edit power, efficiency, mass or rolling resistance. Each edit sets the inlet once using the latest available drag estimate and restarts the flow field. It preserves Play or Pause. The inlet is capped at 150 m/s. The estimate can drift as the drag sample changes. This is a level-road equilibrium calculation, with no acceleration, gear shifts or engine speed curve.

Choose **Fixed airspeed** before comparing geometry at constant speed. Setting the inlet manually or using the sample speed button also selects fixed speed. In this mode **Set tunnel to estimated speed** applies one estimate. Compare at matched air density, speed, yaw and ride height. Interpret estimates at high speeds cautiously because this solver assumes incompressible flow.

### Wake rake

In **Wind Tunnel**, expand **Wake rake** and run the study. Distance is measured downstream from the projected rear of the model bounding box along the inlet direction. The 7 by 5 points span the width and height of that projected box. Samples outside the grid or inside solids are skipped. Positive axial deficit means slower flow than the inlet, negative means faster. A clipped rake is unsuitable for direct comparison to a full rake.

**Save wake CSV** writes the current snapshot to the application's persistent data directory and displays the file path. The sample contains local velocity components and solver pressure in Pa with an arbitrary reference. Compare pressure differences, never absolute pressure. These probes interpolate the grid, so increasing the number of probes cannot resolve features smaller than a grid cell.

## Straight pipe

The example uses an open tube with a 0.375 m inlet radius and a uniform 2 m/s inlet. Green marks the inlet, red the outlet. The lines are overlaid on the wall so that the interior is visible. Change to **3D view** to see both ends. Use **Reverse flow** to swap the port assignments and observe the transient.

The inlet and outlet rates are signed surface estimates using each port's area and mean normal speed. Imbalance is the absolute difference in those rates divided by the absolute inlet rate. The display shows n/a for an effectively zero inlet. Watch it over time. A large persistent imbalance means that the field should not be used for pressure loss or sizing calculations. A small imbalance alone cannot establish accuracy.

The eight-sample window screens the largest relative imbalance (2%), pressure span divided by inlet dynamic pressure (2%) and peak mean absolute divergence scaled by equivalent inlet diameter and speed (0.01). These are practical warning thresholds. A stable window does not certify convergence or pressure accuracy.

### Calibrating a round pipe

In **Model**, enter a known diameter in metres and press Enter. FluidWorks uses the first assigned inlet, or the first detected port if there is no inlet. Check the displayed port before committing. Scaling changes all dimensions, including length and wall thickness. For example, changing the sample diameter from 0.75 to 0.60 m should set the scale to 0.8 and reduce the cross-sectional area to 64% of its original value. Recheck port positions and assignments after scaling.

## Rotating machinery

Select a preset first, then choose **Model** to identify which components rotate, the shaft axis and the rotating zone. Zone dimensions control the fluid region and are independent of mesh scale. The displayed zone edge speed equals `2 pi radius RPM / 60`. It equals blade tip speed only when the zone radius matches the blade tip radius. At constant RPM, changing radius or inlet speed changes the speed ratio. Entering a ratio explicitly sets a new RPM subject to shaft limits.

In **Model**, enable **Rotate with shaft** on each blade assembly. Play advances the shaft using the same simulated time as the flow. The rate on screen can be much slower than the RPM setting. **Slow inspection** caps the frame advance at one degree. **Step shaft while paused** advances by up to one degree and also steps the fluid. Both respect the grid travel limit. Signed turns count rotation since reset, independent of wall time.

The rotating surface load is a pressure-only estimate from moving voxel faces. Positive pressure power means fluid work on the shaft. The estimate omits viscous traction and bearing losses. Overlapping part bounds, coarse cells and mesh defects can misattribute moving faces. Unresolved pressure loads and efficiency are unavailable. A preset alone does not assign a blade.

## Reading the view

The traveling highlights show direction. Their animation speed has no physical time scale. Color represents the average speed along a trace using a relative scale. The two bars in the top ribbon pause a run. Press F to refocus and Z to toggle panels. Open New Project for custom geometry. Review model scale, port assignments, mesh quality and convergence before interpreting physical results.
