using RotorStudy = AeroFlow.Sim3D.RotatingMachinery.RotatingMachinerySimulation3D;
using UnityEngine.UIElements;
using System;
using UnityEngine;
using UnityEngine.Rendering;
using AeroFlow.Editor;

// Run with -batchmode -executeMethod GridSolverChecks.Run -quit (GPU required).
public static class GridSolverChecks
{
    public static void BuildVerifiedWindows()
    {
        Run();
        BatchBuild.BuildWindows64();
    }

    public static void Run()
    {
        if (!SystemInfo.supportsComputeShaders || !SystemInfo.supportsAsyncGPUReadback)
            throw new Exception("Compute shaders and asynchronous readback required.");
        foreach (string path in new[] { "WindTunnel/NavierStokes3D", "PipeFlow/PipeFlow3D", "RotatingMachinery/RotatingMachinery3D" })
        {
            var shader = Resources.Load<ComputeShader>("Compute/" + path);
            Check(shader, Vector3.one);
            Check(shader, new Vector3(1, 2, 4));
            Debug.Log("Grid checks passed for " + path);
        }
        // Analytic drag-only solution, rolling load and a speed above the old 120 m/s cap.
        Near(AeroFlow.Managers.SimulationManager.EstimateTopSpeed(1f, 1f, 2f, 0f, 0f, 1000000f), 100f);
        Near(AeroFlow.Managers.SimulationManager.EstimateTopSpeed(1f, 1f, 2f, 0f, 0f, 3375000f), 150f);
        Near(AeroFlow.Managers.SimulationManager.EstimateTopSpeed(1f, 1f, 2f, 1000f, 0.01f,
            (2500f + 10f * UnityEngine.Physics.gravity.magnitude) * 50f), 50f);
        Near(AeroFlow.Managers.SimulationManager.EstimateTopSpeed(1f, 1f, 2f, 1000f, 0.01f, 0f), 0f);
        CheckStudyPhysics();
        CheckTrack();
        CheckRotorSelection();
        CheckModelViews();
        CheckWindReset();
        CheckPipeMask();
        foreach (var shader in new[] { AeroFlow.Rendering.RuntimeShaderResolver.FindPressureShader(),
                                       AeroFlow.Rendering.RuntimeShaderResolver.FindLineShader(),
                                       AeroFlow.Rendering.RuntimeShaderResolver.FindSectionableShader() })
            if (shader == null || UnityEditor.ShaderUtil.ShaderHasError(shader))
                throw new Exception("Required visualization shader unavailable or has compilation errors.");
        var report = ProjectValidation.Run();
        foreach (var warning in report.Warnings) Debug.LogWarning(warning);
        if (report.HasErrors) throw new Exception(string.Join("\n", report.Errors));
        Debug.Log("Grid and project checks passed.");
    }

    // Build an open tube in memory. A padded box used to be classified as
    // part of the bore, merging its two ports into one exterior opening.
    static void CheckPipeMask()
    {
        const int sides = 48, nx = 64, ny = 32, nz = 32;
        var tube = new GameObject("Tube check");
        var mesh = new Mesh();
        try
        {
            var vertices = new Vector3[2 * sides];
            var triangles = new int[6 * sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = 2f * Mathf.PI * i / sides;
                vertices[i] = new Vector3(-1.5f, 0.375f * Mathf.Cos(angle), 0.375f * Mathf.Sin(angle));
                vertices[i + sides] = vertices[i] + 3f * Vector3.right;
                int next = (i + 1) % sides;
                int[] quad = { i, next, i + sides, i + sides, next, next + sides };
                Array.Copy(quad, 0, triangles, 6 * i, 6);
            }
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            tube.AddComponent<MeshFilter>().sharedMesh = mesh;
            var ports = AeroFlow.Sim3D.PipeFlow.MeshOpeningDetector.DetectOpenings(tube);
            if (ports.Count != 2) throw new Exception("Expected two circular ports.");
            var wall = new int[nx * ny * nz];
            var ids = new int[wall.Length];
            var domain = new Bounds(Vector3.zero, new Vector3(3f, 0.75f, 0.75f) * 1.15f);
            for (int pass = 0; pass < 2; pass++)
            {
                ports.Reverse();
                foreach (var port in ports) port.normal = pass == 0 ? Vector3.left : Vector3.right;
                if (!ObstacleVoxelizer.BuildInvertedMask(tube.transform, domain, nx, ny, nz, wall, ids,
                        ports, out int fluid, out int count) || count != 2 || fluid < 20000 || fluid > 39000)
                    throw new Exception($"Unexpected bore size {fluid} or port count {count}.");
                int center = nx / 2 + nx * (ny / 2 + ny * (nz / 2));
                if (wall[center] != 0 || wall[0] != 1) throw new Exception("Bore or exterior misclassified.");
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i] == 0) continue;
                    float x = ((i % nx + 0.5f) / nx - 0.5f) * domain.size.x;
                    if (wall[i] != 0 || Mathf.Abs(ports[ids[i] - 1].centroid.x - x) > 2 * domain.size.x / nx)
                        throw new Exception("Opening ID no longer matches its assigned end.");
                }
            }
            ports.RemoveAt(1);
            if (ObstacleVoxelizer.BuildInvertedMask(tube.transform, domain, nx, ny, nz, wall, ids,
                    ports, out _, out _)) throw new Exception("Accepted a missing port.");
            Debug.Log("Pipe mask checks passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(tube);
            UnityEngine.Object.DestroyImmediate(mesh);
        }
    }

    static void CheckTrack()
    {
        var run = new AeroFlow.TrackTest.CircuitRun();
        var curve=new AeroFlow.TrackTest.TyreTable(new[]{"slip_deg,fy_over_fz","0,0","4,0.8","8,1.2","12,1"});
        Near(curve.At(-6),-1); Near(curve.At(18),1);
        bool rejected=false;
        try { new AeroFlow.TrackTest.TyreTable(new[]{"slip_deg,fy_over_fz","0,0","4,1","4,2"}); }
        catch(FormatException) { rejected=true; }
        if(!rejected) throw new Exception("Duplicate tyre angle accepted");
        run.Body.Table=curve;
        float demand=0;
        Near(run.Body.Force(0,6*Mathf.Deg2Rad,0,1.25f,ref demand).y/run.Body.Load[0],1);
        run.Body.Table=null;
        run.LateralG=.5f; run.LongitudinalG=.3f;
        for(int i=0;i<600;i++) run.Body.UpdateLoads(run);
        var loads=run.Body.Load;
        float weight=run.Mass*9.81f;
        if(Mathf.Abs(loads[0]+loads[1]+loads[2]+loads[3]-weight)>1 ||
           Mathf.Abs(loads[0]+loads[2]-weight*(.5f+.5f*run.Body.Height/run.TrackWidth))>1 ||
           Mathf.Abs(loads[0]+loads[1]-weight*(.5f-.3f*run.Body.Height/run.Wheelbase))>1)
            throw new Exception("Suspension load transfer");
        run.Reset();
        run.WakeArea=10; run.WakeBlend=.5f;
        run.Advance(0,0,0,false);
        Near(run.EffectiveArea,1.25f*run.CdA);
        run.Reset(); run.WakeBlend=0;
        var coast = new AeroFlow.TrackTest.CircuitRun { Efficiency = 0 };
        for (int i = 0; i < 240; i++)
        {
            run.Advance(0,1,0,false);
            coast.Advance(0,1,0,false);
        }
        Near(coast.Speed,0);
        if (!(run.Speed > 10 && run.Drag > 0 && run.Downforce > 0)) throw new Exception("Track acceleration");
        for (int i = 0; i < 360; i++) run.Advance(0,0,1,false);
        Near(run.Speed,0);
        run.Reset();
        float margin = 7;
        for (int i = 0; i < 10000 && run.Laps == 0 && !run.Lost; i++)
        {
            run.Advance(0,0,0,true);
            margin = Mathf.Min(margin, run.Clearance);
        }
        Debug.Log($"[Track] Guided lap {run.LastLap:F2}s, minimum margin {margin:F2} m");
        if (run.Laps != 1 || run.LastInvalid || !float.IsFinite(run.Speed)) throw new Exception("Track guide failed");
        run.Reset();
        run.TargetKph = 170;
        for (int i = 0; i < 4000 && !run.InvalidLap; i++) run.Advance(0,0,0,true);
        if (!run.InvalidLap) throw new Exception("Track grip was bypassed");
        Debug.Log("Track physics checks passed.");
    }

    static void CheckRotorSelection()
    {
        var root = new GameObject("Assembly");
        try
        {
            GameObject ComponentAt(Vector3 center, Vector3 size)
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                obj.transform.SetParent(root.transform);
                obj.transform.position = center;
                obj.transform.localScale = size;
                return obj;
            }
            var basePlate = ComponentAt(Vector3.zero, new Vector3(2f, 0.08f, 2f));
            ComponentAt(Vector3.up, new Vector3(0.5f, 2f, 0.5f));
            var rotor = ComponentAt(new Vector3(0, 2, 0.5f), new Vector3(2, 2, 0.4f));
            var registry = root.AddComponent<AeroFlow.Core.PartRegistry>();
            registry.Rebuild(root.transform, false);
            registry.AutoIdentifyParts();
            if (registry.DiscAxisLocal != Vector3.forward ||
                basePlate.GetComponent<AeroFlow.Core.PartMotionSettings>().motionType != AeroFlow.Core.PartMotionType.Static ||
                rotor.GetComponent<AeroFlow.Core.PartMotionSettings>().motionType != AeroFlow.Core.PartMotionType.ConstantRotation)
                throw new Exception("Mounted rotor selected the wrong part or axis");
            Near(registry.ShaftCenter.y, 2f);
            Debug.Log("Mounted rotor checks passed.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void CheckStudyPhysics()
    {
        Near(AeroFlow.UI.WakeRake.Deficit(30f, 24f), 0.2f);
        Near(AeroFlow.UI.WakeRake.Deficit(30f, 36f), -0.2f);
        if (!float.IsNaN(AeroFlow.UI.WakeRake.Deficit(0f, 1f))) throw new Exception("Zero speed deficit");
        Near(RotorStudy.FaceMoment(Vector3.right, Vector3.up, Vector3.forward, 20f, 0.25f), -5f);
        Near(RotorStudy.FaceMoment(Vector3.right, Vector3.down, Vector3.forward, 20f, 0.25f), 5f);
        Near(RotorStudy.LimitFrameTime(0.05f, -1500f, 1f, 0.2f, true) * 9000f, 1f);
        float dt = RotorStudy.LimitFrameTime(0.05f, 1500f, 1f, 0.04f, false);
        Near(dt * 1500f * Mathf.PI / 30f, 0.02f);
        var history = new AeroFlow.Sim3D.PipeFlow.PipeFlowSimulation3D.FlowHistory();
        string status = "";
        for (int i = 0; i < 8; i++) status = history.Record(1, 1, 2, 100, 0);
        if (!status.StartsWith("Stable") || !history.Record(1, 0.94f, 2, 100, 0).StartsWith("Unsettled"))
            throw new Exception("Port imbalance history");
        history.Clear();
        if (!history.Record(1,1,2,100,0).StartsWith("Collecting")) throw new Exception("Stale flow history");
        Debug.Log("Study physics checks passed.");
    }

    static void CheckModelViews()
    {
        var root = new VisualElement();
        var panel = new VisualElement { name = "properties-container" };
        root.Add(panel);
        var views = new AeroFlow.UI.PropertiesPanelController(root);
        foreach (var (key, control) in new[] { ("windtunnel", "apply-road-speed"),
            ("pipeflow", "port-diameter"), ("machinery", "machinery-zone-radius-slider") })
        {
            views.SetActiveView(key);
            var first = panel.Q(control);
            if (first == null || (panel.Q("vehicle-mass-slider") != null) != (key == "windtunnel"))
                throw new Exception("Incorrect model controls in " + key);
            views.SetActiveView(key);
            if (panel.Q(control) == null || panel.Q(control) == first)
                throw new Exception("Reused model bindings in " + key);
        }
    }

    static void CheckWindReset()
    {
        var root = new GameObject("Grid check");
        try
        {
            var solver = root.AddComponent<NavierStokesGridSolver>();
            solver.gridSizeX = 16;
            solver.gridSizeY = 8;
            solver.gridSizeZ = 12;
            var settings = new WindTunnelSettings { inletVelocity = 0, turbulenceIntensity = 0 };
            void Step() => solver.Step(settings, null, null, Vector3.zero, new Vector3(8, 2, 6),
                Vector3.zero, Vector3.zero, null, Vector3.right, Vector3.up, false, default, 0.01f);
            int completed = 0;
            solver.OnSimulationCompleted += () => completed++;
            Step();
            AsyncGPUReadback.WaitAllRequests();
            if (!solver.TryGetDiagnostics(out var result)) throw new Exception("Missing still-air snapshot");
            Near(result.pressureDrop, 0);
            Near(result.maxVelocity, 0);
            Near(result.divergenceL1, 0);
            Near(completed, 1);

            // Equal cell counts with different strides must invalidate the old grid.
            solver.gridSizeY = 12;
            solver.gridSizeZ = 8;
            settings.inletVelocity = 10;
            Step();
            AsyncGPUReadback.WaitAllRequests();
            if (!solver.TryGetDiagnostics(out result) || !(result.maxVelocity > 0))
                throw new Exception("Missing driven-flow snapshot");
            Near(completed, 2);
            solver.ResetGrid();
            if (solver.TryGetDiagnostics(out _) || solver.TrySampleFlow(Vector3.zero, out _, out _))
                throw new Exception("Reset exposed old data");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void Near(float actual, float expected)
    {
        if (!(Mathf.Abs(actual - expected) < 1e-5f))
            throw new Exception($"Expected {expected}, received {actual}");
    }

    static void Check(ComputeShader shader, Vector3 h)
    {
        const int n = 27, center = 13;
        using var v = new ComputeBuffer(n, 12);
        using var vt = new ComputeBuffer(n, 12);
        using var p = new ComputeBuffer(n, 4);
        using var pt = new ComputeBuffer(n, 4);
        using var d = new ComputeBuffer(n, 4);
        using var mask = new ComputeBuffer(n, 4);
        mask.SetData(new int[n]);
        var velocity = new Vector3[n];
        var pressure = new float[n];
        for (int i = 0; i < n; i++)
        {
            var pos = Vector3.Scale(h, new Vector3(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1));
            velocity[i] = pos + Vector3.Scale(pos, pos);
            pressure[i] = 2 + pos.sqrMagnitude;
        }
        v.SetData(velocity);
        p.SetData(pressure);
        foreach (var axis in "XYZ") shader.SetInt("gridSize" + axis, 3);
        shader.SetInt("gridCount", n);
        shader.SetVector("cellSize", h);
        shader.SetFloat("deltaTime", 0.25f);
        shader.SetFloat("viscosity", 0.5f);
        if (!shader.IsSupported(shader.FindKernel("AdvectVelocity"))) throw new Exception("Advection kernel unavailable for " + shader.name);
        int diff = shader.FindKernel("DiffuseVelocity");
        int div = shader.FindKernel("ComputeDivergence");
        int jac = shader.FindKernel("JacobiPressure");
        foreach (int k in new[] { div, jac }) shader.SetBuffer(k, "ObstacleMask", mask);
        if (shader.name == "PipeFlow3D")
        {
            shader.SetFloat("pressureRescale", 0f);
            shader.SetBuffer(diff, "ObstacleMask", mask);
            foreach (int k in new[] { diff, div, jac }) shader.SetBuffer(k, "OpeningMask", mask);
            shader.SetBuffer(jac, "OpeningTypes", mask);

            // Zero-time advection must preserve every cell, including edge cells.
            int advect = shader.FindKernel("AdvectVelocity");
            foreach (var key in new[] { "ObstacleMask", "OpeningMask", "OpeningTypes" })
                shader.SetBuffer(advect, key, mask);
            shader.SetBuffer(advect, "GridVelocity", v);
            shader.SetBuffer(advect, "GridVelocityTmp", vt);
            shader.SetFloat("deltaTime", 0);
            shader.SetVector("boundsCenter", Vector3.zero);
            shader.SetVector("boundsSize", 3 * h);
            shader.Dispatch(advect, 1, 1, 1);
            var sampled = new Vector3[n];
            vt.GetData(sampled);
            for (int i = 0; i < n; i++)
                for (int axis = 0; axis < 3; axis++) Near(sampled[i][axis], velocity[i][axis]);
            shader.SetFloat("deltaTime", 0.25f);
        }
        shader.SetBuffer(diff, "GridVelocity", v);
        shader.SetBuffer(diff, "GridVelocityTmp", vt);
        shader.Dispatch(diff, 1, 1, 1);
        vt.GetData(velocity);
        for (int axis = 0; axis < 3; axis++) Near(velocity[center][axis], 0.25f);

        shader.SetBuffer(div, "GridVelocity", v);
        shader.SetBuffer(div, "GridPressure", p);
        shader.SetBuffer(div, "GridDivergence", d);
        shader.SetInt("preservePressure", 1);
        shader.Dispatch(div, 1, 1, 1);
        shader.SetInt("preservePressure", 0);
        shader.SetBuffer(jac, "GridPressure", p);
        shader.SetBuffer(jac, "GridPressureTmp", pt);
        shader.SetBuffer(jac, "GridDivergence", d);
        shader.Dispatch(jac, 1, 1, 1);
        pt.GetData(pressure);
        float weights = 1 / (h.x*h.x) + 1 / (h.y*h.y) + 1 / (h.z*h.z);
        Near(pressure[center], 2 + 3 / (2 * weights));

        int published = 0;
        var batch = new GridDiagnosticsReadback();
        for (int i = 1; i <= 3; i++)
        {
            batch.Request(vt, p, d, i, 0.25f, () => published++);
            AsyncGPUReadback.WaitAllRequests();
            Near(published, i);
            Near(batch.Velocity[center].x, 0.25f);
            Near(batch.Pressure[center], 8 * i);
            Near(batch.Divergence[center], 3);
        }
        batch.Request(v, p, d, 1, 1, () => published++);
        batch.Cancel();
        AsyncGPUReadback.WaitAllRequests();
        Near(published, 3);
        shader.Dispatch(div, 1, 1, 1);
        p.GetData(pressure);
        Near(pressure[center], 0);
    }
}
