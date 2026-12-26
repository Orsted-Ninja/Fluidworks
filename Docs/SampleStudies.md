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

For a controlled comparison, hold the inlet at 30 m/s and change power from 180 to 360 kW. The road estimate increases while the inlet stays fixed. **Set tunnel to estimated speed** applies the current estimate once and resets the flow field. A subsequent change in drag can change the estimate again. The inlet accepts 1 to 150 m/s through this control. The numerical range does not establish physical validity at high speeds.

## Straight pipe

The example uses an open tube with a 0.375 m inlet radius and a uniform 2 m/s inlet. Green marks the inlet, red the outlet. The lines are overlaid on the wall so that the interior is visible. Change to **3D view** to see both ends. Use **Reverse flow** to swap the port assignments and observe the transient.

The inlet and outlet rates are signed surface estimates using each port's area and mean normal speed. Imbalance is the absolute difference in those rates divided by the absolute inlet rate. The display shows n/a for an effectively zero inlet. Watch it over time. A large persistent imbalance means that the field should not be used for pressure loss or sizing calculations. A small imbalance alone cannot establish accuracy.

### Calibrating a round pipe

In **Model**, enter a known diameter in metres and press Enter. FluidWorks uses the first assigned inlet, or the first detected port if there is no inlet. Check the displayed port before committing. Scaling changes all dimensions, including length and wall thickness. For example, changing the sample diameter from 0.75 to 0.60 m should set the scale to 0.8 and reduce the cross-sectional area to 64% of its original value. Recheck port positions and assignments after scaling.

## Rotating machinery

Select a preset first, then choose **Model** to identify which components rotate, the shaft axis and the rotating zone. Zone dimensions control the fluid region and are independent of mesh scale. The displayed zone edge speed equals `2 pi radius RPM / 60`. It equals blade tip speed only when the zone radius matches the blade tip radius. At constant RPM, changing radius or inlet speed changes the speed ratio. Entering a ratio explicitly sets a new RPM subject to shaft limits.

## Reading the view

The traveling highlights show direction. Their animation speed has no physical time scale. Color represents the average speed along a trace using a relative scale. The two bars in the top ribbon pause a run. Press F to refocus and Z to toggle panels. Open New Project for custom geometry. Review model scale, port assignments, mesh quality and convergence before interpreting physical results.
