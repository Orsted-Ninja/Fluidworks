# Building FluidWorks for Windows

Use Unity `6000.3.1f1` (revision `37142da19a94`) with Windows x86-64 support. The project uses the Built-in Render Pipeline. Leave the render pipeline asset unassigned. Optional Universal Render Pipeline shader passes are guarded by their package requirement.

## Open and verify

1. In Unity Hub, add the repository root containing `Assets`, `Packages` and `ProjectSettings`.
2. Select the editor version above. On the development workstation the editor is at `UnityEditor/Editor/Unity.exe` under the repository root on F:. The editor installation is local and separate from the tracked project.
3. Run the [GPU and scene checks](../Docs/GridSolverVerification.md) with a GPU that supports compute shaders and asynchronous readback.

## Windows player

Use the enabled scenes in `ProjectSettings/EditorBuildSettings.asset` in their saved order. The entry scene is `Assets/Scenes/SampleScene.unity`. Leave the existing scripting backend and graphics settings in place when comparing builds.

For an unattended Windows build, close the project in Unity and run PowerShell from the repository root. Adjust the editor path for other installations and choose an empty output folder.

```powershell
$editor = Join-Path $PWD 'UnityEditor/Editor/Unity.exe'
$output = Join-Path $PWD 'Builds/LocalReview/FluidWorks.exe'
$arguments = "-batchmode -quit -force-d3d11 -projectPath `"$PWD`" -executeMethod AeroFlow.Editor.BatchBuild.BuildWindows64 -buildOutput `"$output`" -logFile `"$PWD/Logs/WindowsBuild.log`""
$process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode -ne 0) { throw "See Logs/WindowsBuild.log" }
```

The build script validates assets, scenes and UI text before building. Review `build-summary.txt` beside the executable. Keep the player files and data directory together.

## Post-build checks

- For MP4 export, check that `FluidWorks_Data/StreamingAssets/Tools/ffmpeg.exe` was copied from `Assets/StreamingAssets/Tools/ffmpeg.exe`.
- Follow the [wind tunnel QA checklist](../Docs/WindTunnel-QA-Checklist.md) for model and visualization checks.
  - `Streamlines` should show focused lines around the body and not fill the whole tunnel when no model is loaded.
  - `Velocity` should show streamlines plus transparent slice planes, including a wake cut plane downstream of the model.
  - `Pressure` should show the model surface contour plus a transparent pressure slice, with no particle fog by default.
  - The particle overlay is optional/debug only and should remain off unless explicitly enabled.

## Common Build Issues
- **Compute shader errors**: Ensure GPU drivers are up to date.
- **UI missing**: Confirm `Assets/Resources/UI/UXML/MainLayout.uxml` is assigned to the `UIDocument` in `SampleScene`.
- **MP4 export not working**: Confirm `ffmpeg.exe` is present in `StreamingAssets/Tools`.
