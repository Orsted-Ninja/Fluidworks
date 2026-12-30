using UnityEngine;

// The study solver remains suspended. This grid owns its buffers and a stationary
// copy of the visual geometry in vehicle coordinates, with flow toward -Z.
namespace AeroFlow.TrackTest
{
    sealed class TrackWake : System.IDisposable
    {
        readonly CircuitRun run;
        readonly NavierStokesGridSolver grid;
        readonly WindTunnelSettings settings=new WindTunnelSettings();
        readonly Transform mesh;
        readonly ComputeShader program;
        readonly Bounds body;
        readonly Vector3 origin=new Vector3(0,-7000,0);
        public readonly Texture2D Map=new Texture2D(32,16,TextureFormat.RGBA32,false);
        readonly Color32[] pixels=new Color32[512];
        public string Status {get;private set;}="Waiting for speed";
        int version, iterations;
        float referenceSpeed, convected;
        Vector3 referenceDirection;
        float sampledAt=-1, next;
        Vector3 Direction => new Vector3(-run.SideSpeed,0,-run.Speed).normalized;
        public TrackWake(Transform source,CircuitRun car)
        {
            run=car;
            Map.filterMode=FilterMode.Point;
            mesh=Object.Instantiate(source,origin,source.localRotation);
            mesh.localScale=source.localScale;
            mesh.gameObject.SetActive(true);
            Bounds bounds=new Bounds(origin,Vector3.zero);
            foreach(var r in mesh.GetComponentsInChildren<MeshRenderer>())
            {
                bounds.Encapsulate(r.bounds);
                r.enabled=false;
            }
            body=bounds;
            grid=mesh.gameObject.AddComponent<NavierStokesGridSolver>();
            // Shader bindings are mutable. Leave the suspended tunnel's buffers intact.
            program=Object.Instantiate(Resources.Load<ComputeShader>("Compute/WindTunnel/NavierStokes3D"));
            grid.navierShader=program;
            grid.gridSizeX=32; grid.gridSizeY=16; grid.gridSizeZ=64;
            grid.FixedObstacle=true;
            settings.turbulenceIntensity=0;
            settings.vehicle.useWheelRotationProxies=false;
            settings.airDensity=car.Density;
            Clear("Drive above 18 km/h");
        }

        void Clear(string reason)
        {
            run.WakeArea=0;
            if(Status==reason) return;
            Status=reason;
            System.Array.Clear(pixels,0,pixels.Length);
            Map.SetPixels32(pixels); Map.Apply(false);
        }

        public void Advance()
        {
            if(run.Speed<5 || -Direction.z<.96f)
            {
                if(iterations>0) { grid.ResetGrid(); iterations=0; convected=0; referenceSpeed=0; }
                Clear(run.Speed<5?"Drive above 18 km/h":"High slip / baseline drag");
                return;
            }
            if(run.WakeArea>0 && (Mathf.Abs(new Vector2(run.Speed,run.SideSpeed).magnitude-grid.WakeSample.speed)>.08f*grid.WakeSample.speed ||
                                    Vector3.Dot(Direction,grid.WakeSample.direction)<.995f))
                Clear("Transient / baseline drag");
            if(run.Clock-sampledAt>.75f) Clear("Waiting for fresh grid");
            if(run.Clock<next) return;
            next=run.Clock+.04f;
            settings.inletVelocity=new Vector2(run.Speed,run.SideSpeed).magnitude;
            if(Mathf.Abs(settings.inletVelocity-referenceSpeed)>.08f*referenceSpeed ||
               Vector3.Dot(Direction,referenceDirection)<.995f)
            {
                referenceSpeed=settings.inletVelocity;
                referenceDirection=Direction;
                convected=0;
                Clear("Filling grid / baseline");
            }
            grid.Step(settings,null,null,origin+new Vector3(0,2,-1),new Vector3(8,4,16),
                body.center,body.size,mesh,Direction,Vector3.up,false,default,.04f);
            iterations++;
            // Count inlet travel on the CFD clock, not wall time. Allow two full
            // domain transits after a speed or direction change before feedback.
            convected+=settings.inletVelocity*Mathf.Min(.04f,.225f/Mathf.Max(settings.inletVelocity,1));
            if(grid.ObstacleMaskSolidCount==0) { Clear("Mesh unresolved / baseline"); return; }
            if(convected<32) { Clear("Filling grid / baseline"); return; }
            if(!grid.TryGetDiagnostics(out _) ||
               !grid.TryGetVelocityFieldSnapshot(out var v,out _,out _,out _,out _,out _,out int id) ||
               id==version) return;
            version=id;
            var sample=grid.WakeSample;
            float u=sample.speed;
            if(iterations<15 || !(u>0) || Mathf.Abs(settings.inletVelocity-u)>.08f*u ||
               Vector3.Dot(sample.direction,Direction)<.995f)
            {
                Clear("Transient / baseline drag");
                return;
            }
            // Plane z=-4.125 m. Integrate axial momentum deficit including overspeed.
            // No static pressure correction. Use only as an opt-in sensitivity test.
            float area=0;
            for(int i=0;i<512;i++)
            {
                Vector3 flow=v[19*512+i];
                float ratio=Vector3.Dot(flow,sample.direction)/u;
                if(!float.IsFinite(ratio) || Mathf.Abs(ratio)>3) { Clear("Invalid grid / baseline"); return; }
                area+=2*(-flow.z/u)*(1-ratio)*.0625f;
                pixels[i]=ratio<1?Color.Lerp(Color.cyan,new Color(.96f,.28f,.08f),1-ratio):
                                  Color.Lerp(Color.cyan,new Color(.12f,.2f,.6f),(ratio-1)*3);
            }
            sampledAt=run.Clock;
            Map.SetPixels32(pixels); Map.Apply(false);
            if(area>2*run.CdA) { run.WakeArea=0; Status="High proxy / baseline"; return; }
            run.WakeArea=Mathf.Max(0,area);
            Status=area>0?$"Wake proxy {area:F2} m2":"No net deficit / baseline";
        }
        public void Dispose()
        {
            run.WakeArea=0;
            Object.Destroy(mesh.gameObject);
            Object.Destroy(program);
            Object.Destroy(Map);
        }
    }
}
