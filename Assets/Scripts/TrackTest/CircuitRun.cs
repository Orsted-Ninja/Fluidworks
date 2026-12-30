using UnityEngine;

namespace AeroFlow.TrackTest
{
    // Horizontal coordinates are (world X, world Z). Positive steering turns right.
    public sealed class CircuitRun
    {
        public const float Step = 1f / 120f, HalfWidth = 7f, Gravity = 9.81f;
        public const int Count = 512;
        public readonly Vector2[] Path = new Vector2[Count + 1];
        readonly float[] arc = new float[Count + 1];
        public float Length => arc[Count];
        public float Mass = 850, Power = 350, Efficiency = .92f, Wheelbase = 3.2f, Rolling = .015f;
        public float Density = 1.225f, CdA = .85f, DownArea = 2.2f, Grip = 1.25f, TrackWidth = 1.7f;
        public readonly Chassis Body=new Chassis();
        public float WakeArea, WakeBlend, EffectiveArea;
        public float TargetKph = 74;
        public Vector2 Position;
        public Vector2 Forward => new Vector2(Mathf.Sin(Heading), Mathf.Cos(Heading));
        public float Heading, Speed, SideSpeed, YawRate, Steering, Drive, Brake;
        public float Offset, Clearance, Demand, LateralG, LongitudinalG, Drag, Downforce;
        public float Distance, Clock, LapStart, LastLap, BestLap;
        public bool InvalidLap, Lost, LastInvalid;
        public int Laps;
        public float Station { get; private set; }
        public static Vector2 Right(Vector2 dir) => new Vector2(dir.y, -dir.x);

        public CircuitRun()
        {
            for (int i = 0; i < Count; i++)
            {
                float t = i * 2f * Mathf.PI / Count;
                Path[i] = new Vector2(128 * Mathf.Cos(t) - 27 * Mathf.Cos(2*t),
                                      175 * Mathf.Sin(t) + 12 * Mathf.Sin(2*t));
            }
            Path[Count] = Path[0];
            for (int i = 1; i <= Count; i++) arc[i] = arc[i-1] + Vector2.Distance(Path[i-1], Path[i]);
            Reset();
        }

        public Vector2 At(float distance)
        {
            float d = Mathf.Repeat(distance, Length);
            int lo = 0, hi = Count;
            while (hi-lo > 1)
            {
                int mid = (hi+lo)/2;
                if (arc[mid] > d) hi = mid; else lo = mid;
            }
            return Vector2.Lerp(Path[lo], Path[hi], (d-arc[lo])/(arc[hi]-arc[lo]));
        }

        public void Reset()
        {
            Position = Path[0];
            Heading = Speed = SideSpeed = YawRate = Steering = Drive = Brake = 0;
            Offset = Demand = LateralG = LongitudinalG = Drag = Downforce = 0;
            Station = Distance = Clock = LapStart = LastLap = BestLap = 0;
            Lost = InvalidLap = LastInvalid = false;
            Laps = 0;
            Clearance = HalfWidth - TrackWidth/2;
            WakeArea=0; EffectiveArea=CdA;
            Body.Reset(this);
        }

        // Nearest projection is independent of the driver. Guidance never writes the pose.
        void Locate()
        {
            float best = float.PositiveInfinity, station = 0;
            Vector2 tangent = Vector2.up;
            for (int i = 0; i < Count; i++)
            {
                Vector2 ab = Path[i+1]-Path[i], ap = Position-Path[i];
                float t = Mathf.Clamp01(Vector2.Dot(ap,ab) / ab.sqrMagnitude);
                Vector2 delta = ap - t*ab;
                if (delta.sqrMagnitude >= best) continue;
                best = delta.sqrMagnitude;
                tangent = ab.normalized;
                Offset = Vector2.Dot(delta, Right(tangent));
                station = Mathf.Lerp(arc[i], arc[i+1], t);
            }
            float advance = station - Station;
            if (advance < -Length/2) advance += Length;
            if (advance > Length/2) advance -= Length;
            Station = station;
            Distance += advance;
            float along = Mathf.Abs(Vector2.Dot(tangent,Forward));
            float across = Mathf.Abs(Vector2.Dot(Right(tangent),Forward));
            Clearance = HalfWidth - Mathf.Abs(Offset) - (TrackWidth * along + Wheelbase * across) / 2;
            InvalidLap |= Clearance < 0;
            Lost = Mathf.Abs(Offset) > 15;
            if (Distance >= (Laps+1)*Length - .001f)
            {
                LastLap = Clock - LapStart;
                LastInvalid = InvalidLap;
                if (!InvalidLap && (BestLap <= 0 || LastLap < BestLap)) BestLap = LastLap;
                Laps++;
                LapStart = Clock;
                InvalidLap = Clearance < 0;
            }
        }

        public void Advance(float turn, float throttle, float brake, bool guided)
        {
            if (Lost) return;
            float u = Speed, v = SideSpeed, r = YawRate;
            float steerLimit = Mathf.Lerp(.50f, .085f, Mathf.InverseLerp(4, 36, u));
            float target = steerLimit * Mathf.Clamp(turn,-1,1);
            if (guided)
            {
                Vector2 goal = At(Station + 7 + .48f*u) - Position;
                float curvature = 2 * Vector2.Dot(goal,Right(Forward)) / Mathf.Max(1,goal.sqrMagnitude);
                target = Mathf.Clamp(Mathf.Atan(curvature*Wheelbase), -.5f, .5f);
                float error = TargetKph/3.6f - u;
                throttle = Mathf.Clamp01(error*.55f + .05f);
                brake = Mathf.Clamp01(-error*.28f);
            }
            Steering = Mathf.MoveTowards(Steering, target, Step * Mathf.Lerp(1.65f,.43f,Mathf.Clamp01(u/32)));
            Drive = Mathf.Clamp01(throttle);
            Brake = Mathf.Clamp01(brake);
            float q = .5f * Density * (u*u + v*v);
            EffectiveArea=WakeArea>0 ? Mathf.Lerp(CdA,Mathf.Clamp(WakeArea,.5f*CdA,1.5f*CdA),WakeBlend) : CdA;
            Drag = q * EffectiveArea;
            Downforce = q * DownArea;
            float grass = Mathf.Clamp01(-Clearance / .85f);
            Body.UpdateLoads(this);
            float a=Wheelbase*(1-Body.Front), b=Wheelbase*Body.Front;
            float mu=Mathf.Lerp(Grip,Mathf.Min(Grip,.36f),grass);
            float requested=Mathf.Min(Power*1000*Efficiency/Mathf.Max(u,5),Mass*12)*Drive-Brake*Mass*15;
            float fx=0, fy=0, moment=0, normal=0;
            Demand=Body.FrontSlip=Body.RearSlip=0;
            for(int i=0;i<4;i++)
            {
                float z=i<2?a:-b, x=(i%2==0?-.5f:.5f)*TrackWidth;
                float steer=i<2?Steering:0;
                float slip=steer*Mathf.Clamp01(u/5)-Mathf.Atan2(v+z*r,Mathf.Max(u-x*r,5));
                if(i<2) Body.FrontSlip+=.5f*slip; else Body.RearSlip+=.5f*slip;
                Vector2 f=Body.Force(i,slip,requested*.25f,mu,ref Demand);
                float forward=f.x*Mathf.Cos(steer)-f.y*Mathf.Sin(steer);
                float right=f.x*Mathf.Sin(steer)+f.y*Mathf.Cos(steer);
                fx+=forward; fy+=right;
                moment+=z*right-x*forward;
                normal+=Body.Load[i];
            }
            float resistance=normal*(Rolling+grass*.12f);
            float invSpeed=1/Mathf.Max(.01f,Mathf.Sqrt(u*u+v*v));
            float ax=(fx-resistance-Drag*u*invSpeed)/Mass;
            float ay=(fy-Drag*v*invSpeed)/Mass;
            float yawAccel=moment/(Mass*Wheelbase*Wheelbase*.22f);
            Speed = Mathf.Max(0, u+(ax+v*r)*Step);
            SideSpeed = v+(ay-u*r)*Step;
            YawRate = r+yawAccel*Step;
            if (Speed < .25f)
            {
                SideSpeed *= .83f;
                YawRate *= .83f;
            }
            LongitudinalG = (Speed-u)/Step/Gravity;
            LateralG = ay/Gravity;
            Heading += YawRate*Step;
            Position += (Speed*Forward + SideSpeed*Right(Forward))*Step;
            Clock += Step;
            Locate();
        }
    }
}
