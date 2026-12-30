using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AeroFlow.Core;

namespace AeroFlow.TrackTest
{
    // A render-only world. No colliders, simulation components or shared material edits.
    sealed class TrackWorld : System.IDisposable
    {
        const int Layer = 30;
        readonly List<Object> owned = new List<Object>();
        readonly GameObject stage = new GameObject("Track Test");
        readonly Transform car, demo, imported;
        readonly Transform[] wheels = new Transform[4];
        readonly Camera camera;
        readonly Material paint, road;
        readonly CircuitRun run;
        public bool Overhead, UseImport;
        public bool HasImport => imported.childCount > 0;
        public RenderTexture Target { get; private set; }
        static readonly Vector3 Origin = new Vector3(0,-5000,0);
        static Vector3 V(Vector2 p, float height = 0) => new Vector3(p.x,height,p.y);
        static Color C(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);

        sealed class Batch
        {
            readonly List<Vector3> pts = new List<Vector3>();
            readonly List<Color32> colors = new List<Color32>();
            readonly List<int> indices = new List<int>();
            public void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int color)
            {
                int k = pts.Count;
                pts.Add(a); pts.Add(b); pts.Add(c); pts.Add(d);
                for(int i=0;i<4;i++) colors.Add(C(color));
                indices.Add(k); indices.Add(k+1); indices.Add(k+2);
                indices.Add(k); indices.Add(k+2); indices.Add(k+3);
            }
            public void Box(Vector3 center,Vector3 size,int color, float yaw=0)
            {
                var rot=Quaternion.Euler(0,yaw,0);
                Vector3 x=rot*Vector3.right*size.x*.5f, z=rot*Vector3.forward*size.z*.5f;
                Vector3 y=Vector3.up*size.y*.5f;
                var a=center-x-y-z; var b=a+2*x; var c=b+2*z; var d=a+2*z;
                Face(a,b,c,d,color);
                y*=2;
                Face(a+y,b+y,c+y,d+y,color);
                Face(a,b,b+y,a+y,color); Face(b,c,c+y,b+y,color);
                Face(c,d,d+y,c+y,color); Face(d,a,a+y,d+y,color);
            }
            public Mesh Bake()
            {
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(pts); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }

        Transform Node(string name, Transform parent)
        {
            var obj = new GameObject(name) { layer = Layer };
            obj.transform.SetParent(parent,false);
            return obj.transform;
        }
        void Attach(Transform node, Mesh mesh, Material material)
        {
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            var mats = new Material[mesh.subMeshCount];
            for (int i=0;i<mats.Length;i++) mats[i]=material;
            renderer.sharedMaterials=mats;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }
        void Finish(Transform node, Batch batch)
        {
            var mesh=batch.Bake();
            owned.Add(mesh);
            Attach(node,mesh,road);
        }
        public TrackWorld(CircuitRun physics, GameObject source)
        {
            run=physics;
            stage.transform.position=Origin;
            var shader=Resources.Load<Shader>("TrackSurface");
            road=new Material(shader);
            paint=new Material(shader);
            paint.SetFloat("_Body",1);
            paint.SetColor("_Tint",C(0x24b9e6));
            owned.Add(road); owned.Add(paint);
            camera=Node("Circuit camera",stage.transform).gameObject.AddComponent<Camera>();
            camera.cullingMask=1<<Layer;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=C(0x99c9e5);
            camera.farClipPlane=450;
            camera.nearClipPlane=.1f;
            camera.fieldOfView=56;
            camera.allowHDR=false;
            Resize(960,540);
            BuildCircuit();
            car=Node("Vehicle",stage.transform);
            demo=Node("Test chassis",car);
            imported=Node("Tunnel mesh",car);
            BuildCar();
            if (source!=null) CopyVisual(source);
            UseImport=HasImport;
            var shade=new Batch();
            shade.Box(new Vector3(0,.024f,0),new Vector3(1.85f,.008f,4.5f),0x161d27);
            Finish(Node("Contact shadow",car),shade);
            Render(0);
        }

        void BuildCircuit()
        {
            var batch=new Batch();
            batch.Box(new Vector3(0,-.16f,0),new Vector3(850,.2f,850),0x547850);
            const float w=CircuitRun.HalfWidth;
            var rng=new System.Random(814);
            for(int i=0;i<CircuitRun.Count;i++)
            {
                Vector3 p=V(run.Path[i]), q=V(run.Path[i+1]);
                Vector3 right=V(CircuitRun.Right((run.Path[i+1]-run.Path[(i+CircuitRun.Count-1)%CircuitRun.Count]).normalized));
                Vector3 next=V(CircuitRun.Right((run.Path[(i+2)%CircuitRun.Count]-run.Path[i]).normalized));
                void Strip(float a,float b,float h,int rgb)
                {
                    Vector3 dy=Vector3.up*h;
                    batch.Face(p+right*a+dy,p+right*b+dy,q+next*b+dy,q+next*a+dy,rgb);
                }
                Strip(-w,w,0,0x3a414b);
                for(int side=-1;side<=1;side+=2)
                {
                    Strip(side*1.4f,side*2.4f,.003f,0x363d46);
                    Strip(side*(w-.22f),side*w,.006f,0xeef4f4);
                    Strip(side*w,side*(w+1.15f),.009f,(i/2)%2==0 ? 0xe34c43 : 0xf2eddd);
                    Strip(side*(w+1.15f),side*10,.002f,0x198d87);
                    Strip(side*10,side*16,-.025f,(i/4)%2==0 ? 0x77994f : 0x73934e);
                    var a=p+side*right*17; var b=q+side*next*17;
                    batch.Face(a,b,b+Vector3.up*1.15f,a+Vector3.up*1.15f,(i/6)%2==0 ? 0x233344 : 0x334858);
                    batch.Face(a+Vector3.up*1.15f,b+Vector3.up*1.15f,b+Vector3.up*1.25f,a+Vector3.up*1.25f,0xb2c4cc);
                    if(i%8==0) batch.Box(p+side*right*10.5f+Vector3.up*.45f,new Vector3(.2f,.9f,.2f),0xf2efda);
                    if(i%3==0)
                    {
                        var basePoint=p+side*right*rng.Next(24,70);
                        float height=rng.Next(5,14);
                        batch.Box(basePoint+Vector3.up*1.5f,new Vector3(.55f,3,.55f),0x554839);
                        for(int j=0;j<7;j++)
                        {
                            Vector3 A(int k)=>basePoint+Vector3.up*2+Quaternion.Euler(0,k*360f/7,0)*Vector3.forward*(height*.28f);
                            Vector3 tip=basePoint+Vector3.up*height;
                            batch.Face(A(j),A(j+1),tip,tip,j%2==0 ? 0x295944 : 0x346950);
                        }
                    }
                }
                if (i%8==1) Strip(-.065f,.065f,.005f,0x8b949b);
                if (i%64==0)
                {
                    float yaw=Quaternion.LookRotation(q-p).eulerAngles.y;
                    batch.Box(p+right*12+Vector3.up*3,new Vector3(.18f,6,.18f),0x263645);
                    batch.Box(p+right*12+Vector3.up*5.3f,new Vector3(.13f,1.8f,1.2f),0xffb33b,yaw);
                }
            }
            Vector3 start=V(run.Path[0]);
            for(int x=-14;x<14;x++)
            for(int z=0;z<2;z++)
                batch.Box(start+new Vector3(x*.5f+.25f,.012f,z*.5f),new Vector3(.5f,.008f,.5f),(x+z)%2==0?0xffffff:0x202633);
            for(int i=-1;i<=1;i+=2)
                batch.Box(start+new Vector3(i*9,3.6f,0),new Vector3(.5f,7.2f,.6f),0x162333);
            batch.Box(start+Vector3.up*7,new Vector3(18.6f,1.6f,.8f),0x142c40);
            for(int i=-2;i<=2;i++)
                batch.Box(start+new Vector3(i*1.1f,7,-.45f),new Vector3(.65f,.65f,.15f),0x44edb4);
            for(int i=0;i<9;i++)
            {
                batch.Box(start+new Vector3(23+i*.95f,.35f+i*.55f,0),new Vector3(1,.7f+i*1.1f,94),i%3==0 ? 0x226893:0x92a8b8);
                batch.Box(start+new Vector3(31,5,i*11-44),new Vector3(.35f,10,.35f),0x273541);
            }
            batch.Box(start+new Vector3(26,10,0),new Vector3(14,.5f,98),0xd6e0e6);
            Finish(Node("Circuit",stage.transform),batch);
        }

        void BuildCar()
        {
            var b=new Batch();
            const int body=0x0aaacf, dark=0x111b27, accent=0xff713f;
            void Part(float x,float y,float z,float w,float h,float l,int color)=>b.Box(new Vector3(x,y,z),new Vector3(w,h,l),color);
            Part(0,.15f,0,1.56f,.12f,3.7f,dark);
            Part(0,.42f,-.24f,.76f,.56f,3.15f,body);
            Part(0,.39f,1.55f,.41f,.3f,1.65f,body);
            Part(0,.6f,.25f,.55f,.34f,.92f,dark);
            Part(0,.83f,.12f,.36f,.33f,.4f,0xffcc4d);
            Part(0,.66f,-.57f,.49f,.67f,.72f,body);
            Part(0,.22f,2.31f,2.03f,.13f,.48f,dark);
            Part(0,.93f,-2.04f,1.92f,.16f,.45f,dark);
            Part(0,1.04f,-2.19f,1.91f,.07f,.13f,accent);
            Part(0,.48f,-1.95f,.18f,.12f,.12f,0xff2b2b);
            for(int s=-1;s<=1;s+=2)
            {
                Part(s*.59f,.4f,-.4f,.53f,.43f,1.56f,body);
                Part(s*.59f,.63f,-.4f,.16f,.03f,1.56f,accent);
                Part(s*.36f,.64f,-1.94f,.06f,.58f,.24f,dark);
                Part(s*.94f,.92f,-2.04f,.055f,.46f,.55f,body);
                Part(s*.97f,.27f,2.31f,.07f,.25f,.52f,accent);
            }
            for(int j=0;j<2;j++) Part(0,.35f,j==0?1.6f:-1.6f,1.8f,.09f,.18f,dark);
            Finish(demo,b);
            var wheel=new Batch();
            for(int j=0;j<24;j++)
            {
                Vector3 Rim(int k, float x,float r) => new Vector3(x,r*Mathf.Cos(k*Mathf.PI/12),r*Mathf.Sin(k*Mathf.PI/12));
                wheel.Face(Rim(j,-.19f,.36f),Rim(j,.19f,.36f),Rim(j+1,.19f,.36f),Rim(j+1,-.19f,.36f),j%12==0?0x363a42:0x191c23);
                for(int s=-1;s<=1;s+=2)
                {
                    float x=s*.19f;
                    wheel.Face(Rim(j,x,.36f),Rim(j+1,x,.36f),Rim(j+1,x,.23f),Rim(j,x,.23f),0x141923);
                    wheel.Face(Rim(j,x,.23f),Rim(j+1,x,.23f),Rim(j+1,x,0),Rim(j,x,0),j%3==0?0x94a7ae:0x28313c);
                }
            }
            Mesh tyre=wheel.Bake(); owned.Add(tyre);
            for(int j=0;j<4;j++)
            {
                wheels[j]=Node("Wheel",demo);
                wheels[j].localPosition=new Vector3(j%2==0?-.87f:.87f,.37f,j<2?1.6f:-1.6f);
                Attach(wheels[j],tyre,road);
            }
        }

        void CopyVisual(GameObject source)
        {
            // Copy only shared mesh references and transforms. Never clone physics or scripts.
            var frame=Node("Body",imported);
            Bounds bounds=default;
            bool found=false;
            foreach(var f in source.GetComponentsInChildren<MeshFilter>())
            {
                if(f.sharedMesh==null || f.GetComponentInParent<RuntimeSimulationProxy>()!=null ||
                    !f.TryGetComponent<MeshRenderer>(out var mr) || !mr.enabled) continue;
                var part=Node(f.name,frame);
                part.localPosition=f.transform.position-source.transform.position;
                part.localRotation=f.transform.rotation;
                part.localScale=f.transform.lossyScale;
                Attach(part,f.sharedMesh,paint);
                Bounds b=mr.bounds;
                b.center-=source.transform.position;
                if(found) bounds.Encapsulate(b); else bounds=b;
                found=true;
            }
            float longest=Mathf.Max(bounds.size.x,bounds.size.z);
            if (!found || !(longest>.001f) || !float.IsFinite(longest))
            {
                frame.SetParent(null); Object.Destroy(frame.gameObject);
                return;
            }
            frame.localPosition=new Vector3(-bounds.center.x,-bounds.min.y+.04f*longest/5,-bounds.center.z);
            imported.localScale=Vector3.one*(5f/longest);
            imported.localRotation=Quaternion.Euler(0,bounds.size.x>bounds.size.z?90:180,0);
        }
        public Transform BodyMesh => UseImport ? imported : demo;
        public void Flip()=>imported.Rotate(0,180,0);
        public void Resize(int width,int height)
        {
            if(Target!=null && Target.width==width && Target.height==height) return;
            camera.targetTexture=null;
            if(Target!=null) { Target.Release(); Object.Destroy(Target); }
            Target=new RenderTexture(width,height,24);
            camera.targetTexture=Target;
            camera.aspect=(float)width/height;
        }
        float spin;
        public void Render(float distance)
        {
            demo.gameObject.SetActive(!UseImport);
            imported.gameObject.SetActive(UseImport);
            car.localPosition=V(run.Position);
            car.localRotation=Quaternion.Euler(0,run.Heading*Mathf.Rad2Deg,0);
            var pose=Quaternion.Euler(-run.Body.Pitch*Mathf.Rad2Deg,0,run.Body.Roll*Mathf.Rad2Deg);
            demo.localRotation=pose;
            demo.localPosition=Vector3.down*run.Body.Heave;
            spin=(spin+distance/.36f*Mathf.Rad2Deg)%360;
            for(int j=0;j<4;j++)
            {
                var inverse=Quaternion.Inverse(pose);
                wheels[j].localPosition=inverse*(new Vector3(j%2==0?-.87f:.87f,.37f,j<2?1.6f:-1.6f)-demo.localPosition);
                wheels[j].localRotation=inverse*Quaternion.Euler(0,j<2?run.Steering*Mathf.Rad2Deg:0,0)*Quaternion.Euler(spin,0,0);
            }
            Vector3 forward=V(run.Forward);
            camera.orthographic=Overhead;
            camera.orthographicSize=30;
            camera.transform.localPosition=car.localPosition+(Overhead ? Vector3.up*58+forward*12 : Vector3.up*3.45f-forward*8.4f);
            camera.transform.localRotation=Overhead?Quaternion.LookRotation(Vector3.down,forward):
                Quaternion.LookRotation(forward-Vector3.up*.285f,Vector3.up);
        }
        public void Dispose()
        {
            stage.SetActive(false);
            camera.targetTexture=null;
            Target.Release();
            Object.Destroy(Target);
            Object.Destroy(stage);
            foreach(var item in owned) Object.Destroy(item);
        }
    }
}
