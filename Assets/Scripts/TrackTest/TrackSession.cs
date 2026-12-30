using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using AeroFlow.Core;
using AeroFlow.Managers;
using AeroFlow.Sim3D.PipeFlow;
using AeroFlow.Sim3D.RotatingMachinery;
using AeroFlow.UI;
using Object = UnityEngine.Object;

namespace AeroFlow.TrackTest
{
    sealed class TrackSession : IDisposable
    {
        readonly CircuitRun run = new CircuitRun();
        readonly VisualElement root = new VisualElement();
        readonly List<Behaviour> suspended = new List<Behaviour>();
        readonly Queue<string> log = new Queue<string>();
        readonly TrackWorld world;
        readonly Action close;
        readonly string source;
        TrackWake wake;
        Image image, wakeMap;
        Label chassis, wakeLabel, tyre;
        Button wakeButton;
        TextField curvePath;
        bool editingPath;
        VisualElement wakePanel;
        Chassis body=>run.Body;
        VisualElement map, fill, force;
        Label speed, condition, forces, timing, hint, status, driver;
        Button guide, pause, view;
        bool guided, paused;
        float accumulator, traveled, refresh;
        int steps;
        static readonly Color Blue = new Color32(64,211,244,255), Ink = new Color32(12,23,37,255),
            Muted = new Color32(166,191,209,255), Orange = new Color32(255,157,68,255),
            White = new Color32(235,245,250,255), Green = new Color32(87,231,176,255);

        public TrackSession(VisualElement host, bool useTunnel, Action exit)
        {
            close=exit;
            var wind=Object.FindFirstObjectByType<WindTunnelSimulation3D>();
            GameObject model=useTunnel && wind!=null && wind.isActiveAndEnabled ? RuntimeModelLookup.GetLoadedModel() : null;
            source="Test chassis   /   assumed inputs";
            if(model!=null && wind.settings.vehicle!=null)
            {
                var v=wind.settings.vehicle;
                body.Height=Mathf.Clamp(v.cgHeightMeters,.1f,1);
                body.Front=Mathf.Clamp(v.frontWeightDistribution,.25f,.75f);
                body.AeroFront=Mathf.Clamp01(v.frontAeroBalance);
                run.Mass=Mathf.Clamp(v.massKg,100,12000);
                run.Power=Mathf.Clamp(v.enginePowerKw,0,2000);
                run.Efficiency=Mathf.Clamp01(v.drivetrainEfficiency);
                run.Wheelbase=Mathf.Clamp(v.wheelbaseMeters,1,6);
                run.TrackWidth=v.trackWidthMeters>0?Mathf.Clamp(v.trackWidthMeters,.6f,3.5f):1.7f;
                run.Rolling=Mathf.Clamp(v.rollingResistanceCoeff,.001f,.08f);
                run.Density=Mathf.Clamp(wind.settings.airDensity,.01f,10);
                source="Tunnel setup   /   assumed CdA";
                var manager=SimulationManager.Instance;
                if(manager!=null && manager.TryEstimateRoadSpeed(wind,out _,out float area,out bool sampled))
                {
                    run.CdA=Mathf.Clamp(area,.01f,15);
                    source=sampled?"Tunnel setup   /   sampled CdA":"Tunnel setup   /   estimated CdA";
                }
            }
            run.Reset();
            world=new TrackWorld(run,model);
            try
            {
                // Keep the existing scenes loaded. Restore exactly the enabled components on exit.
                Suspend<WindTunnelSimulation3D>(); Suspend<PipeFlowSimulation3D>();
                Suspend<RotatingMachinerySimulation3D>(); Suspend<Simulation3D>();
                Suspend<SimulationManager>(); Suspend<PartMotionAnimator>();
                Suspend<CameraController>(); Suspend<ModelDragController>();
                Suspend<BoundaryConditionManager>();
                BuildPanel(host);
                Refresh();
            }
            catch { Dispose(); throw; }
        }
        void Suspend<T>() where T : Behaviour
        {
            foreach(var b in Object.FindObjectsByType<T>(FindObjectsSortMode.None))
                if(b.isActiveAndEnabled) { suspended.Add(b); b.enabled=false; }
        }

        static void Pad(VisualElement e,float value)
        {
            e.style.paddingLeft=e.style.paddingRight=value;
            e.style.paddingTop=e.style.paddingBottom=value;
        }
        static VisualElement Box(VisualElement parent,bool row=false)
        {
            var e=new VisualElement();
            parent.Add(e);
            e.style.flexDirection=row?FlexDirection.Row:FlexDirection.Column;
            e.style.flexShrink=0;
            return e;
        }
        static Label Text(VisualElement parent,string text,int size,Color color,bool bold=false)
        {
            var e=new Label(text);
            parent.Add(e);
            e.style.color=color;
            e.style.fontSize=size;
            e.style.flexShrink=0;
            e.style.unityFontStyleAndWeight=bold?FontStyle.Bold:FontStyle.Normal;
            e.style.whiteSpace=WhiteSpace.Normal;
            return e;
        }
        static Button ButtonFor(VisualElement parent,string text,Action action)
        {
            var b=new Button(action){text=text,focusable=false};
            parent.Add(b);
            b.style.height=30;
            b.style.flexShrink=0;
            b.style.fontSize=12;
            b.style.color=White;
            b.style.backgroundColor=(Color)new Color32(32,64,89,255);
            b.style.paddingLeft=b.style.paddingRight=12;
            return b;
        }
        static void Pin(VisualElement e,float left,float top)
        {
            e.style.position=Position.Absolute;
            e.style.left=left;
            e.style.top=top;
        }
        void Control(VisualElement parent,string label,float low,float high,float initial,Action<float> change,int decimals=2)
        {
            var row=Box(parent,true);
            row.style.alignItems=Align.Center;
            row.style.height=30;
            var note=Text(row,label,12,Muted);
            row.style.width=224;
            note.style.width=98;
            note.style.marginLeft=note.style.marginRight=0;
            var slider=new Slider(low,high){ value=initial,focusable=false };
            slider.style.flexGrow=1;
            slider.style.width=62;
            slider.style.minWidth=50;
            slider.style.marginLeft=slider.style.marginRight=3;
            row.Add(slider);
            var value=Text(row,initial.ToString("F"+decimals),12,White,true);
            value.style.width=48;
            value.style.marginLeft=value.style.marginRight=0;
            value.style.unityTextAlign=TextAnchor.MiddleRight;
            slider.RegisterValueChangedCallback(evt=>
            {
                float f=(float)Math.Round(evt.newValue,decimals);
                change(f);
                value.text=f.ToString("F"+decimals);
                if (run.Clock>0 && label!="Guide km/h") run.InvalidLap=true;
            });
        }
        void BuildPanel(VisualElement host)
        {
            root.name="track-test";
            Pin(root,0,0);
            root.style.right=root.style.bottom=0;
            root.style.backgroundColor=Ink;
            root.focusable=true;
            root.RegisterCallback<NavigationMoveEvent>(evt=>evt.StopPropagation());
            root.RegisterCallback<NavigationSubmitEvent>(evt=>evt.StopPropagation());
            host.Add(root);
            root.Focus();
            var bar=Box(root,true);
            Pad(bar,10);
            bar.style.alignItems=Align.Center;
            var title=Text(bar,"TRACK TEST",17,Blue,true);
            title.style.flexGrow=1;
            wakeButton=ButtonFor(bar,"Live CFD",()=>SetWake(wake==null));
            guide=ButtonFor(bar,"Guided lap",()=>SetGuided(!guided));
            pause=ButtonFor(bar,"Pause",TogglePause);
            view=ButtonFor(bar,"Overhead",ToggleCamera);
            ButtonFor(bar,"Reset",Reset);
            ButtonFor(bar,"Save CSV",Export);
            ButtonFor(bar,"Exit track",close);
            var main=Box(root,true);
            main.style.flexGrow=1;
            main.style.minHeight=0;
            main.style.flexShrink=1;
            var viewport=Box(main);
            viewport.style.flexGrow=1;
            viewport.style.minWidth=0;
            viewport.style.overflow=Overflow.Hidden;
            image=new Image { image=world.Target, scaleMode=ScaleMode.StretchToFill };
            Pin(image,0,0); image.style.right=image.style.bottom=0;
            viewport.Add(image);
            viewport.RegisterCallback<GeometryChangedEvent>(evt=>
            {
                if(disposed || evt.newRect.width<2 || evt.newRect.height<2) return;
                float scale=Mathf.Min(1.25f,1600f/evt.newRect.width);
                world.Resize(Mathf.RoundToInt(evt.newRect.width*scale),Mathf.RoundToInt(evt.newRect.height*scale));
                image.image=world.Target;
            });
            Color glass=new Color32(9,20,33,219);
            map=Box(viewport); Pin(map,14,14);
            map.style.width=133; map.style.height=144;
            map.style.backgroundColor=glass;
            map.generateVisualContent+=PaintMap;
            wakePanel=Box(viewport); Pin(wakePanel,14,164);
            wakePanel.style.backgroundColor=glass; Pad(wakePanel,6);
            wakePanel.style.display=DisplayStyle.None;
            wakeMap=new Image();
            wakeMap.style.width=144; wakeMap.style.height=72;
            wakePanel.Add(wakeMap);
            wakeLabel=Text(wakePanel,"",11,White);
            var info=Box(viewport); info.style.position=Position.Absolute;
            info.style.right=14; info.style.top=14; info.style.backgroundColor=glass; Pad(info,12);
            driver=Text(info,"",12,Blue,true);
            timing=Text(info,"",13,White);
            var hud=Box(viewport,true); hud.style.position=Position.Absolute;
            hud.style.bottom=14; hud.style.left=hud.style.right=14;
            hud.style.backgroundColor=glass; Pad(hud,11);
            hud.style.alignItems=Align.Center;
            speed=Text(hud,"",29,White,true); speed.style.width=158;
            var traction=Box(hud); traction.style.flexGrow=1;
            condition=Text(traction,"",14,Green,true);
            var meter=Box(traction); meter.style.height=6; meter.style.marginTop=7;
            meter.style.backgroundColor=(Color)new Color32(59,79,97,255);
            fill=Box(meter); fill.style.height=6;
            force=Box(hud); force.style.width=72; force.style.height=66;
            force.generateVisualContent+=PaintForce;
            var side=new ScrollView(ScrollViewMode.Vertical);
            main.Add(side); side.style.width=281; side.style.flexShrink=0;
            side.horizontalScrollerVisibility=ScrollerVisibility.Hidden;
            side.contentContainer.style.width=Length.Percent(100);
            Pad(side,12);
            Text(side,"LIVE TELEMETRY",12,Blue,true);
            forces=Text(side,"",14,White);
            forces.style.marginTop=7;
            chassis=Text(side,"",12,Muted);
            chassis.style.marginTop=6;
            hint=Text(side,"",12,Muted); hint.style.marginTop=7; hint.style.height=40;
            var setup=Text(side,"VEHICLE   /   LOCAL COPY",12,Blue,true);
            setup.style.marginTop=15;
            Text(side,source,12,White);
            if(world.HasImport)
            {
                var models=Box(side,true);
                Button toggle=null;
                toggle=ButtonFor(models,"Test chassis",()=>
                {
                    world.UseImport=!world.UseImport; RestartWake();
                    toggle.text=world.UseImport?"Test chassis":"Tunnel body";
                });
                ButtonFor(models,"Flip body",()=>{ world.UseImport=true; world.Flip(); RestartWake(); toggle.text="Test chassis"; });
            }
            Control(side,"Guide km/h",30,175,run.TargetKph,v=>run.TargetKph=v,0);
            Control(side,"Wake mix %",0,100,0,v=>run.WakeBlend=v*.01f,0);
            Control(side,"Tyre grip",.35f,2,run.Grip,v=>run.Grip=v);
            Control(side,"Downforce m2",-1,6,run.DownArea,v=>run.DownArea=v);
            Control(side,"Drag CdA m2",.01f,Mathf.Max(2,run.CdA),run.CdA,v=>run.CdA=v);
            Control(side,"Power kW",0,Mathf.Max(900,run.Power),run.Power,v=>run.Power=v,0);
            Control(side,"Efficiency %",0,100,run.Efficiency*100,v=>run.Efficiency=v*.01f,0);
            Control(side,"Mass kg",100,Mathf.Max(2600,run.Mass),run.Mass,v=>run.Mass=v,0);
            Text(side,$"Wheelbase {run.Wheelbase:F2} m   /   Track {run.TrackWidth:F2} m\nAir {run.Density:G4} kg/m3   /   Crr {run.Rolling:G3}",12,Muted);
            Text(side,"SUSPENSION   /   PER WHEEL",12,Blue,true).style.marginTop=12;
            Control(side,"Spring kN/m",15,160,body.Spring,v=>body.Spring=v,0);
            Control(side,"Damp kNs/m",.5f,12,body.Damping,v=>body.Damping=v,1);
            Control(side,"CG height m",.1f,1,body.Height,v=>body.Height=v);
            Control(side,"Front mass %",25,75,100*body.Front,v=>body.Front=.01f*v,0);
            Control(side,"Front aero %",0,100,100*body.AeroFront,v=>body.AeroFront=.01f*v,0);
            Text(side,"LATERAL TYRE CURVE",12,Blue,true).style.marginTop=12;
            tyre=Text(side,"Brush estimate",12,White);
            Text(side,"Paste local CSV path or try example",12,Muted);
            curvePath=new TextField { maxLength=1024 };
            curvePath.style.width=218;
            curvePath.RegisterCallback<FocusInEvent>(_=>{
                editingPath=true;
                if(!paused) TogglePause();
            });
            curvePath.RegisterCallback<FocusOutEvent>(_=>editingPath=false);
            side.Add(curvePath);
            var actions=Box(side,true);
            ButtonFor(actions,"Load",LoadTyre);
            ButtonFor(actions,"Example",()=>{
                if(!paused) TogglePause();
                ApplyTyre(new TyreTable(Resources.Load<TextAsset>("TrackTyreExample").text.Trim().Replace("\r","").Split('\n')));
                tyre.text+="   /   synthetic";
                status.text="Example curve loaded. Press P to resume.";
            });
            ButtonFor(actions,"Brush",()=>{ ApplyTyre(null); ShowKeys(); });
            Text(side,"CSV header  slip_deg,fy_over_fz\nStart at 0,0. Grip caps both models.\n\nLive CFD samples a frozen body. Orange indicates slower air. Wake mix blends an experimental drag proxy limited to 0.5-1.5 times baseline CdA. Zero keeps baseline. Downforce and grip are assumptions.",12,Muted).style.marginTop=10;
            var footer=Box(root);
            Pad(footer,9);
            status=Text(footer,"",13,White,true);
            ShowKeys();
        }
        void ApplyTyre(TyreTable table)
        {
            body.Table=table;
            tyre.text=table?.Id??"Brush estimate";
            if(run.Clock>0) run.InvalidLap=true;
        }
        void LoadTyre()
        {
            if(!paused) TogglePause();
            try
            {
                string path=curvePath.value.Trim().Trim('"');
                if(path.Length<4 || !char.IsLetter(path[0]) || path[1]!=':' ||
                   (path[2]!='\\' && path[2]!='/') || !path.EndsWith(".csv",StringComparison.OrdinalIgnoreCase))
                    throw new FormatException("Paste a full local .csv path.");
                if(new FileInfo(path).Length>65536) throw new FormatException("Maximum file size is 64 KiB.");
                ApplyTyre(new TyreTable(File.ReadAllLines(path)));
                root.Focus();
                status.text="Loaded "+tyre.text+"   /   Press P to resume";
            }
            catch(Exception ex) { status.text="Tyre unchanged. "+ex.Message; }
        }
        void RestartWake()
        {
            if(wake!=null) SetWake(true);
        }
        void SetWake(bool enable)
        {
            if(run.Clock>0 && run.WakeBlend>0) run.InvalidLap=true;
            wake?.Dispose(); wake=null;
            if(enable && SystemInfo.supportsComputeShaders)
            {
                world.Render(0);
                wake=new TrackWake(world.BodyMesh,run);
            }
            else if(enable) status.text="Live CFD needs GPU compute support.";
            wakeMap.image=wake?.Map;
            wakePanel.style.display=wake==null?DisplayStyle.None:DisplayStyle.Flex;
            wakeButton.text=wake==null?"Live CFD":"Stop CFD";
        }
        void ShowKeys()=>status.text="W  Accelerate     S  Brake     A / D  Steer     G  Guide     C  Camera     P  Pause     R  Reset     Esc  Exit";
        void SetGuided(bool enabled)
        {
            guided=enabled; paused=false;
            guide.text=guided?"Take control":"Guided lap";
            pause.text="Pause"; ShowKeys();
        }
        void TogglePause() { paused=!paused; pause.text=paused?"Resume":"Pause"; }
        void ToggleCamera() { world.Overhead=!world.Overhead; view.text=world.Overhead?"Chase":"Overhead"; }
        void Reset()
        {
            trial++; steps=0; run.Reset(); RestartWake(); accumulator=traveled=0;
            paused=false; pause.text="Pause"; refresh=0;
            ShowKeys();
        }
        void PaintMap(MeshGenerationContext ctx)
        {
            var p=ctx.painter2D;
            Vector2 Project(Vector2 pt)=>new Vector2(76+pt.x*.36f,72-pt.y*.36f);
            p.strokeColor=Muted; p.lineWidth=4;
            p.BeginPath(); p.MoveTo(Project(run.Path[0]));
            for(int i=4;i<=CircuitRun.Count;i+=4) p.LineTo(Project(run.Path[i]));
            p.Stroke();
            p.strokeColor=White; p.lineWidth=2;
            var start=Project(run.Path[0]);
            p.BeginPath(); p.MoveTo(start-Vector2.right*6); p.LineTo(start+Vector2.right*6); p.Stroke();
            Dot(p,Project(run.Position),5,run.Clearance<0?Orange:Green);
        }
        static void Dot(Painter2D p,Vector2 center,float r,Color color)
        {
            p.fillColor=color; p.BeginPath(); p.Arc(center,r,Angle.Degrees(0),Angle.Degrees(360)); p.Fill();
        }
        void PaintForce(MeshGenerationContext ctx)
        {
            var p=ctx.painter2D;
            var center=new Vector2(40,33);
            p.strokeColor=Muted; p.lineWidth=1.5f;
            p.BeginPath(); p.Arc(center,27,Angle.Degrees(0),Angle.Degrees(360)); p.Stroke();
            float g=run.Grip*(1+run.Downforce/(run.Mass*CircuitRun.Gravity));
            Vector2 delta=new Vector2(run.LateralG,-run.LongitudinalG);
            Dot(p,center+Vector2.ClampMagnitude(delta/Mathf.Max(.01f,g),1)*27,4,run.Demand>=1?Orange:Green);
        }

        public void Tick()
        {
            if(editingPath)
            {
                if(Input.GetKeyDown(KeyCode.Return)) LoadTyre();
                if(Input.GetKeyDown(KeyCode.Escape)) root.Focus();
                return;
            }
            if(Input.GetKeyDown(KeyCode.Escape)) { close(); return; }
            if(Input.GetKeyDown(KeyCode.R)) Reset();
            if(Input.GetKeyDown(KeyCode.G)) SetGuided(!guided);
            if(Input.GetKeyDown(KeyCode.C)) ToggleCamera();
            if(Input.GetKeyDown(KeyCode.P)) TogglePause();
            bool Held(KeyCode a,KeyCode b)=>Input.GetKey(a)||Input.GetKey(b);
            float steer=(Held(KeyCode.D,KeyCode.RightArrow)?1:0)-(Held(KeyCode.A,KeyCode.LeftArrow)?1:0);
            float throttle=Held(KeyCode.W,KeyCode.UpArrow)?1:0;
            float brake=Held(KeyCode.S,KeyCode.DownArrow)?1:0;
            if(steer!=0 || throttle>0 || brake>0)
            {
                if(guided && !paused) SetGuided(false);
                if(brake>0) throttle=0;
            }
            if(!paused && !run.Lost && (run.Clock>0 || throttle>0 || guided))
            {
                if(wake!=null)
                {
                    try { wake.Advance(); }
                    catch(Exception ex) { SetWake(false); status.text="CFD stopped. "+ex.Message; Debug.LogException(ex); }
                }
                accumulator+=Mathf.Min(Time.unscaledDeltaTime,.1f);
                while(accumulator>=CircuitRun.Step && !run.Lost)
                {
                    run.Advance(steer,throttle,brake,guided);
                    traveled+=run.Speed*CircuitRun.Step;
                    accumulator-=CircuitRun.Step;
                    if(++steps%12==0) Sample();
                }
            }
            world.Render(traveled); traveled=0;
            if(Time.unscaledTime>=refresh) Refresh();
        }
        void Refresh()
        {
            refresh=Time.unscaledTime+.08f;
            driver.text=run.Lost?"RUNOFF   /   RESET":paused?"PAUSED":guided?"GUIDED LAP":"MANUAL";
            timing.text=$"Lap {run.Laps+1}    {run.Clock-run.LapStart:F1} s\n{run.Station:F0} / {run.Length:F0} m";
            if(run.Laps>0) timing.text+=$"\nLast {run.LastLap:F2} s"+(run.LastInvalid?"  *":"");
            if(run.BestLap>0) timing.text+=$"\nBest {run.BestLap:F2} s";
            speed.text=$"{run.Speed*3.6f:F0} km/h";
            Color color=run.Clearance<0||run.Demand>=1?Orange:Green;
            string state=run.Lost?"RESET REQUIRED":run.Clearance<0?"OFF TRACK":run.Demand>=1?"GRIP LIMIT":"ON TRACK";
            condition.text=$"{state}    {Mathf.Min(100,100*run.Demand):F0}% grip used";
            condition.style.color=color; fill.style.backgroundColor=color;
            fill.style.width=Length.Percent(Mathf.Clamp01(run.Demand)*100);
            forces.text=$"Lateral   {run.LateralG:+0.00;-0.00;0.00} g     Accel   {run.LongitudinalG:F2} g\nDrag   {run.Drag:F0} N      Down   {run.Downforce:F0} N\nEdge margin   {run.Clearance:F2} m\nSteer   {run.Steering*Mathf.Rad2Deg:F1} deg     Brake   {run.Brake:P0}";
            var loads=body.Load;
            chassis.text=$"Roll {body.Roll*Mathf.Rad2Deg:F1} deg    Pitch {body.Pitch*Mathf.Rad2Deg:F1} deg\nWheel N      L        /        R\nFront     {loads[0]:F0}        /     {loads[1]:F0}\nRear      {loads[2]:F0}        /     {loads[3]:F0}";
            if(wake!=null) wakeLabel.text=$"{wake.Status}\nUsed CdA {run.EffectiveArea:F2} m2";
            hint.text=run.Lost?"Beyond runoff. Reset to the start.":run.Clearance<0?"Wheel outside the white line. Reduced grip.":run.InvalidLap?"Lap excluded after an excursion or setup edit.":run.Demand>=1?"Tyre limit reached. Ease off and straighten.":run.Clock==0?"Press W to drive or choose Guided lap.":"Grip circle shows lateral and forward acceleration.";
            map.MarkDirtyRepaint(); force.MarkDirtyRepaint();
        }
        const string Header="run,time_s,lap,distance_m,x_m,z_m,speed_mps,steer_deg,throttle,brake,lateral_g,longitudinal_g,edge_margin_m,grip_demand,drag_N,downforce_N,guided,mass_kg,power_kW,efficiency,mu,CdA_m2,downforce_area_m2,rho_kgm3,Crr,wheelbase_m,track_width_m,roll_deg,pitch_deg,heave_m,FL_N,FR_N,RL_N,RR_N,front_slip_deg,rear_slip_deg,spring_kNm,damper_kNsm,cg_height_m,front_mass_fraction,front_aero_fraction,tyre,cfd_on,wake_area_m2,wake_mix,effective_CdA_m2";
        int trial=1;
        void Sample()
        {
            if(log.Count>=36000) log.Dequeue();
            log.Enqueue(FormattableString.Invariant($"{trial},{run.Clock:F3},{run.Laps+1},{run.Station:F3},{run.Position.x:F4},{run.Position.y:F4},{run.Speed:F4},{run.Steering*Mathf.Rad2Deg:F3},{run.Drive:F3},{run.Brake:F3},{run.LateralG:F4},{run.LongitudinalG:F4},{run.Clearance:F3},{run.Demand:F3},{run.Drag:F3},{run.Downforce:F3},{guided},{run.Mass},{run.Power},{run.Efficiency},{run.Grip},{run.CdA},{run.DownArea},{run.Density},{run.Rolling},{run.Wheelbase},{run.TrackWidth},{body.Roll*Mathf.Rad2Deg:F4},{body.Pitch*Mathf.Rad2Deg:F4},{body.Heave:F5},{body.Load[0]:F2},{body.Load[1]:F2},{body.Load[2]:F2},{body.Load[3]:F2},{body.FrontSlip*Mathf.Rad2Deg:F3},{body.RearSlip*Mathf.Rad2Deg:F3},{body.Spring},{body.Damping},{body.Height},{body.Front},{body.AeroFront},{body.Table?.Id??"brush"},{wake!=null},{run.WakeArea},{run.WakeBlend},{run.EffectiveArea}"));
        }
        void Export()
        {
            if(log.Count==0) { status.text="Drive for at least 0.1 simulated seconds before exporting."; return; }
            try
            {
                string path=Path.Combine(Application.persistentDataPath,$"Track-{DateTime.Now:yyyyMMdd-HHmmss-fff}.csv");
                File.WriteAllLines(path,new[]{Header}.Concat(log));
                status.text="Saved "+path;
                Debug.Log("[Track] "+path);
            }
            catch(Exception e) { status.text=e.Message; }
        }
        bool disposed;
        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            root.RemoveFromHierarchy();
            foreach(var b in suspended) if(b!=null) b.enabled=true;
            wake?.Dispose();
            world.Dispose();
        }
    }
}
