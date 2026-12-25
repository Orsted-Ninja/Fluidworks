# Imported model workflows

Use the displayed dimensions of the fitted mesh when interpreting physical quantities. Auto-fit rescales geometry into the simulation domain. It cannot establish the full-scale dimensions of the original vehicle or machine.

## Reading the viewport

The overlay refreshes at most four times per second using the most recent completed GPU readback. A paused display can still contain the last field. A wind preview is a short solver run. The moving highlight indicates direction and does not measure particle transit time. A streamline may stop at a masked cell, a stagnation point or the integration limit. Inspect the vertical and horizontal views to distinguish foreground lines from intersections.

## Pipe flow

Load an open circular passage. Use Boundary Conditions and choose Inlet and Outlet on the numbered rows. Find highlights a rim. With 3D picking enabled the nearest intersected circular port wins, including when the mesh has a box collider. Use the rows for overlapping projections. After replacing geometry, assign ports again.

The detector checks welded boundary loops. For closed wall meshes it can also recognize concentric loops on axis-aligned end faces. Blind holes, flanges and bolts can produce ambiguous candidates. Detection alone does not establish a connected fluid passage.

Fine grid changes the default 64 × 32 × 32 grid to 96 × 48 × 96 and resets the field. It can help resolve narrow passages at higher GPU cost. The overlay highlights a flow mismatch above 5% as a prompt to investigate. This threshold is a display choice, not a convergence test.

Inlet Reynolds number uses absolute net inlet flow divided by inlet area, with an equivalent circular diameter derived from the total inlet area. For multiple unequal branches this is an aggregate indicator. Compare with the [DOE fluid flow handbook](https://engineeringlibrary.org/reference/laminar-and-turbulent-fluid-flow-doe-handbook). Pressure head difference excludes elevation and velocity-head changes. A pressure gradient based on domain size is only an estimate. Inspect the inlet and outlet imbalance over time. A completed GPU readback provides no convergence guarantee.

## Rotating machinery

In Model, choose a component and toggle Rotate with shaft. Check the rotation axis and zone center before playing, particularly for assemblies with a separate housing. Constant speed drives the selected components. RPM is a command. The animation advances by the solver time step and may appear slow or reversed at low frame rates. Power uses the magnitude of pressure difference times net volumetric flow through an inlet plane. Torque divides this estimate by shaft speed in radians per second. Neither quantity measures blade forces or mechanical efficiency.

## External aerodynamics

The displayed force estimates use dynamic pressure times reference area times the corresponding coefficient, following [NASA's drag equation](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/drag-equation/). Check the reference area, wind direction, dimensions, air density and viscosity. Surface sampling and fallback shape estimates require comparison with measured or benchmark data before design use. No numerical accuracy percentage is inferred from drag or divergence.

## Windows player review

The December 25 review used Direct3D 11 on Intel UHD Graphics. A temporary player driver imported the models in sequence through the runtime loader. This bypassed the native file picker. The driver assigned boundary types through the manager. This run preceded the final UI adjustments, validation changes and fine grid option.

| Models | Observations |
| --- | --- |
| BMW M3 and OpenWheel | Wind velocity readings available before and after mode changes |
| StraightPipe | At 2 m/s after 14 seconds of playback, inlet 0.88357 and outlet 0.87086 m³/s, about 1.4% imbalance |
| hollow_cylinder | Two ports and a connected flow field, inlet 14.13716 and outlet 14.13699 m³/s at the fitted size |
| PipeSpool | Two ports, no connected voxel passage on the default grid |
| rusty_pipe | No qualifying circular ports detected |
| fan, propeller, Rotating Jet Engine and wind-turbine | All four models retained centered bounds during playback. Component selection and physical shaft alignment still require inspection for each assembly. |
