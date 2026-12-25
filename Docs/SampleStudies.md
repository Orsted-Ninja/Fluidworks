# Run a study

On Home, select a sample. Each button loads a new model and starts the solver. Save any work you want to keep before switching.

## Open-wheel car

Start at 30 m/s (108 km/h). Select **Side view** to see the nose, front wing and rear wing in profile. Use **Run at 60 m/s** to reset the field and double the inlet speed to 216 km/h. The panel reports the current peak and mean grid speeds. They are field statistics, not a drag measurement. The geometry is a simplified original open-wheel model. It does not represent any specific racing team.

## Straight pipe

The example uses an open tube with a 0.375 m inlet radius and a uniform 2 m/s inlet. Green marks the inlet, red the outlet. The lines are overlaid on the wall so that the interior is visible. Change to **3D view** to see both ends. Use **Reverse flow** to swap the port assignments and observe the transient.

The inlet and outlet rates are signed surface estimates using each port's area and mean normal speed. Imbalance is the absolute difference in those rates divided by the absolute inlet rate. The display shows n/a for an effectively zero inlet. Watch it over time. A large persistent imbalance means that the field should not be used for pressure loss or sizing calculations. A small imbalance alone cannot establish accuracy.

## Reading the view

The traveling highlights show direction. Their animation speed has no physical time scale. Color represents the average speed along a trace using a relative scale. The two bars in the top ribbon pause a run. Press F to refocus and Z to toggle panels. Open New Project for custom geometry. Review model scale, port assignments, mesh quality and convergence before interpreting physical results.
