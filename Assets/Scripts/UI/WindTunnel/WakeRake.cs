using System;
using System.IO;
using System.Text;
using AeroFlow.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace AeroFlow.UI
{
    public static class WakeRake
    {
        public static void ShowMeshCheck(Button import, RuntimeModelLoader loader)
        {
            if (import == null || loader == null || !loader.HasLoadedModel()) return;
            var report = loader.CurrentMeshValidationReport;
            if (report.meshCount == 0) return;
            var label = new Label($"{report.triangleCount:N0} triangles   |   {report.degenerateTriangleCount} degenerate\n" +
                $"{report.nonManifoldEdgeCount} non-manifold edges   |   {report.flippedNormalHintCount} normal flags\n{report.suggestions}");
            label.style.whiteSpace = WhiteSpace.Normal;
            if (!report.valid) label.style.color = new Color(1f, 0.68f, 0.4f);
            import.parent.Insert(import.parent.IndexOf(import) + 1, label);
        }

        public static float Deficit(float upstream, float axial)
            => upstream > 1e-5f ? 1f - axial / upstream : float.NaN;

        static float Extent(Vector3 e, Vector3 n)
            => Mathf.Abs(n.x)*e.x + Mathf.Abs(n.y)*e.y + Mathf.Abs(n.z)*e.z;

        public static void Bind(VisualElement root, WindTunnelSimulation3D sim)
        {
            var panel = root.Q<Foldout>("wake-panel");
            if (panel == null) return;
            var offset = panel.Q<Slider>("wake-offset");
            var value = panel.Q<Label>("wake-reading");
            var file = panel.Q<Label>("wake-file");
            var export = panel.Q<Button>("wake-export");

            void Measure(bool save)
            {
                if (sim == null || !panel.value) return;
                var solver = sim.navierStokesSolver;
                export.SetEnabled(false);
                if (solver == null || !solver.TryGetVelocityFieldSnapshot(out _, out var origin, out var h,
                    out int nx, out int ny, out int nz, out int version) || !RuntimeModelLookup.TryGetRenderableBounds(out _))
                {
                    value.text = "Load a model and run the tunnel.";
                    return;
                }
                var sample = solver.WakeSample;
                Vector3 axis = sample.direction;
                Vector3 side = Vector3.Cross(sample.up, axis).normalized;
                Vector3 vertical = Vector3.Cross(axis, side).normalized;
                if (sample.speed <= 1e-5f || side.sqrMagnitude < 0.5f || sample.body.size.sqrMagnitude < 1e-9f)
                {
                    value.text = "Requires nonzero flow, a horizontal component and a model.";
                    return;
                }
                Vector3 e = sample.body.extents;
                Vector3 plane = sample.body.center + axis * (Extent(e, axis) + offset.value);
                Vector3 size = Vector3.Scale(h, new Vector3(nx,ny,nz));
                Bounds interior = new Bounds(origin + size * 0.5f, size - h);
                var csv = save ? new StringBuilder("snapshot,nx,ny,nz,dx_m,dy_m,dz_m,dt_s,inlet_mps,density_kg_m3,viscosity_Pas,yaw_deg,disturbance_pct,ground_ratio,wheel_proxies,offset_m,column,row,x_m,y_m,z_m,axial_mps,lateral_mps,vertical_mps,pressure_Pa,axial_deficit_fraction\n") : null;
                int count = 0;
                float sum = 0, minimum = float.PositiveInfinity;
                for (int j = -2; j <= 2; j++)
                for (int i = -3; i <= 3; i++)
                {
                    Vector3 point = plane + side * (i/3.5f * Extent(e,side)) + vertical * (j/2.5f * Extent(e,vertical));
                    if (!interior.Contains(point) || solver.IsObstacle(point) || !solver.TrySampleFlow(point, out var velocity, out float pressure)) continue;
                    float axial = Vector3.Dot(velocity,axis);
                    float deficit = Deficit(sample.speed, axial);
                    if (!float.IsFinite(deficit + pressure + velocity.sqrMagnitude)) continue;
                    count++;
                    sum += deficit;
                    minimum = Mathf.Min(minimum, axial);
                    if (save) csv.AppendLine(FormattableString.Invariant($"{version},{nx},{ny},{nz},{h.x:R},{h.y:R},{h.z:R},{sample.dt:R},{sample.speed:R},{sample.density:R},{sample.viscosity:R},{sample.yaw:R},{sample.turbulence:R},{sample.ground:R},{sample.wheels},{offset.value:R},{i},{j},{point.x:R},{point.y:R},{point.z:R},{axial:R},{Vector3.Dot(velocity,side):R},{Vector3.Dot(velocity,vertical):R},{pressure:R},{deficit:R}"));
                }
                value.text = count == 0 ? "Outside the grid. Reduce distance." :
                    $"{count}/35 probes   |   Sample {version}\nMean axial deficit {sum/count:P1}\nMinimum axial speed {minimum:F2} m/s\nGrid {nx} x {ny} x {nz}\nStep {sample.dt:G3} s";
                export.SetEnabled(count > 0);
                if (!save || count == 0) return;
                try
                {
                    string path = Path.Combine(Application.persistentDataPath, $"Wake-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.csv");
                    File.WriteAllText(path, csv.ToString());
                    file.text = "Saved " + path;
                    Debug.Log("[Wake] " + path);
                }
                catch (Exception ex) { file.text = "Export failed. " + ex.Message; }
            }

            export.clicked += () => Measure(true);
            panel.schedule.Execute(() => Measure(false)).Every(400);
        }
    }
}
