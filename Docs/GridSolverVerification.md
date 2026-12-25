# Grid solver verification

Run from the project root with Unity 6000.3.1f1, a licensed editor and a GPU supporting compute shaders and asynchronous readback. Close other editor sessions for this project first. The checks load project scenes, so use a dedicated batch session.

```powershell
$editor = Join-Path $PWD 'UnityEditor/Editor/Unity.exe'
$arguments = "-batchmode -quit -force-d3d11 -projectPath `"$PWD`" -executeMethod GridSolverChecks.Run -logFile `"$PWD/Logs/GridSolverChecks.log`""
$process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode -ne 0) { throw "See Logs/GridSolverChecks.log" }
```

A successful log contains `Grid and project checks passed.` Use `GridSolverChecks.BuildVerifiedWindows` in place of `GridSolverChecks.Run` with `-buildOutput` and an absolute executable path to run the checks before packaging Windows. The tests deliberately wait for the GPU. Runtime diagnostics use asynchronous callbacks.

## Reference cases

The wind, pipe and rotor kernels each run on a 3 by 3 by 3 grid. Cell widths are (1, 1, 1) and (1, 2, 4). At the central cell, each velocity component is its coordinate plus the square of that coordinate. The pressure correction is 2 plus squared distance from the center. The checks use an absolute tolerance of 1e-5.

| Quantity | Expected center value |
| --- | --- |
| Divergence | 3 per second |
| Each diffused velocity component with viscosity 0.5 and time step 0.25 | 0.25 |
| One pressure Jacobi update on the uniform grid | 2.5 |
| One pressure Jacobi update on the stretched grid | 22/7 |
| Pressure correction after measuring residual divergence | 2 |
| Pressure in Pa for densities 1, 2 and 3 at time step 0.25 | 8, 16 and 24 |

A second check steps the wind solver from rest, changes the grid shape without changing the cell count, applies a 10 m/s inlet and resets the solver. It checks that still air has zero pressure difference, driven flow produces motion and reset invalidates samples.

The pipe advection check samples all 27 cell centers with a zero time step on both grids. It checks each velocity component against its input value. Grid sampling in all three compute shaders uses the cell-centered coordinate convention.

### Pipe geometry and directional flow

The editor check constructs an open cylinder 3 m long with radius 0.375 m. It tests a 64 ? 32 ? 32 grid with 15% total padding on each axis. It reverses the port list and sets both normals to the same sign to check that IDs follow the assignment order. It verifies that the bore and exterior have opposite classifications, the two openings are separate, and a missing second port fails.

For a player check, load an open cylindrical mesh in Internal Flow. Choose Boundary Conditions, detect openings and assign one inlet and one outlet. Verify dimensions after import because the viewer rescales geometry. With an inlet radius of 0.375 m and uniform normal velocity of 2 m/s, the imposed inlet rate is ? ? 0.375? ? 2 ? 0.88357 m?/s. Swap the inlet and outlet and verify that flow reverses and the reported inlet rate stays positive. This checks the inlet condition and area calculation. It cannot demonstrate conservation at the outlet.

### Reading streamlines

The bright pulse travels in the tracing direction. Its animation rate is illustrative. Color represents average speed along the trace relative to the current view?s speed range. Different studies and presets can use different ranges. The X-ray view draws pipe traces over the opaque wall. Use F to focus on geometry and Z to toggle panels. The wind tunnel?s Effects view is stylized. Select raw solver data for interpreting the computed field.

## Interpreting results

- The projection subtracts the gradient of a scalar potential from velocity. The displayed pressure estimate is that potential times density divided by the solver time step. It has no absolute pressure reference. Use SI inputs, including model dimensions in meters.
- The diagnostic divergence is measured after projection. It does not establish grid independence, convergence over time or agreement with experiment.
- Diffusion uses dynamic viscosity divided by fluid density. The diffusion passes share one time step. Explicit diffusion still requires a suitably small time step for the selected viscosity and cell widths.
- Rotor torque and power are estimates based on pressure difference and estimated flow. Efficiency requires independent shaft power. Its CSV field and the dependent rotor quality score are empty when unavailable.
- Pipe voxelization temporarily caps the detected circular ports and removes the exterior. The connected bore must touch every assigned port. The implementation supports 2 to 16 openings in a single connected passage. Check for gaps, noncircular openings, inadequate resolution or overlapping caps if detection fails. The signed pressure drop uses area-weighted inlet pressure minus area-weighted outlet pressure with a zero outlet reference. It does not resolve individual branch losses. The flow rate sums mean inward normal velocity times circular area over inlet ports.

Before using results for design decisions, compare against benchmark data at several grid resolutions and time steps. Check inlet and outlet mass fluxes, pressure differences and forces independently. The checks here cover numerical operations and data handling. They do not validate the aerodynamic load models, pipe geometry detection, rotor performance, or the separate dam-break particle solver.
