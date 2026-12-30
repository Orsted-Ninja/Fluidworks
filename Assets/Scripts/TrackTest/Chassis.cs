using System;
using System.Globalization;
using UnityEngine;

namespace AeroFlow.TrackTest
{
    // Positive branch of a pure lateral tyre test. Mirror for negative slip.
    public sealed class TyreTable
    {
        readonly float[] degrees, ratios;
        public readonly string Id;
        public TyreTable(string[] rows)
        {
            if(rows.Length<4 || rows.Length>1001 || rows[0].Trim()!="slip_deg,fy_over_fz")
                throw new FormatException("Expected slip_deg,fy_over_fz and 3 to 1000 rows.");
            degrees=new float[rows.Length-1];
            ratios=new float[degrees.Length];
            uint hash=2166136261;
            for(int i=0;i<degrees.Length;i++)
            {
                string[] fields=rows[i+1].Split(',');
                if(fields.Length!=2 ||
                   !float.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture,out float a) ||
                   !float.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture,out float f) ||
                   !(a>=0 && a<=90 && f>=0 && f<=4) ||
                   (i==0 ? a!=0 || f!=0 : a<=degrees[i-1]))
                    throw new FormatException($"Invalid tyre row {i+2}. Start at 0,0. Increase angle.");
                degrees[i]=a; ratios[i]=f;
                foreach(char c in rows[i+1]+"\n") hash=unchecked((hash^c)*16777619);
            }
            if(Mathf.Max(ratios)<=0) throw new FormatException("No lateral grip in table.");
            Id="table-"+hash.ToString("X8");
        }
        public float At(float angle)
        {
            float a=Mathf.Abs(angle);
            int hi=Array.BinarySearch(degrees,a);
            if(hi>=0) return Mathf.Sign(angle)*ratios[hi];
            hi=~hi;
            if(hi>=degrees.Length) return Mathf.Sign(angle)*ratios[ratios.Length-1];
            return Mathf.Sign(angle)*Mathf.Lerp(ratios[hi-1],ratios[hi],
                Mathf.InverseLerp(degrees[hi-1],degrees[hi],a));
        }
    }

    // Small-angle sprung body about the static equilibrium. Positive pitch lifts
    // the nose. Positive roll compresses the left springs in a right turn.
    public sealed class Chassis
    {
        public float Height=.35f, Spring=60, Damping=4, Front=.5f, AeroFront=.5f;
        public float Roll, Pitch, Heave, FrontSlip, RearSlip;
        float rollRate, pitchRate, verticalRate;
        public readonly float[] Load=new float[4];
        public TyreTable Table;

        public void Reset(CircuitRun car)
        {
            Roll=Pitch=Heave=rollRate=pitchRate=verticalRate=FrontSlip=RearSlip=0;
            UpdateLoads(car);
        }

        public void UpdateLoads(CircuitRun c)
        {
            float h=c.TrackWidth*.5f, a=(1-Front)*c.Wheelbase, b=Front*c.Wheelbase;
            float weight=c.Mass*CircuitRun.Gravity;
            float k=Spring*1000, damper=Damping*1000;
            float vertical=c.Downforce, roll=c.Mass*c.LateralG*CircuitRun.Gravity*Height;
            float pitch=c.Mass*c.LongitudinalG*CircuitRun.Gravity*Height+
                        c.Downforce*(b-AeroFront*c.Wheelbase);
            for(int i=0;i<4;i++)
            {
                float x=i%2==0?-h:h, z=i<2?a:-b;
                float rest=.5f*weight*(i<2?Front:1-Front);
                float motion=k*(Heave-x*Roll-z*Pitch)+damper*(verticalRate-x*rollRate-z*pitchRate);
                Load[i]=Mathf.Max(0,rest+motion);
                float reaction=Load[i]-rest;
                vertical-=reaction;
                roll+=x*reaction;
                pitch+=z*reaction;
            }
            float dt=CircuitRun.Step;
            // Exact damping would require substeps on lightweight, narrow cars.
            // Bound the high-frequency response with implicit diagonal damping.
            verticalRate+=vertical*dt/(c.Mass+4*damper*dt);
            rollRate+=roll*dt/(c.Mass*(h*h*.55f+.08f)+4*h*h*damper*dt);
            pitchRate+=pitch*dt/(c.Mass*c.Wheelbase*c.Wheelbase*.22f+2*(a*a+b*b)*damper*dt);
            Heave=Mathf.Clamp(Heave+dt*verticalRate,-.08f,.08f);
            Roll=Mathf.Clamp(Roll+dt*rollRate,-.14f,.14f);
            Pitch=Mathf.Clamp(Pitch+dt*pitchRate,-.09f,.09f);
            if(Mathf.Abs(Heave)>=.08f) verticalRate=0;
            if(Mathf.Abs(Roll)>=.14f) rollRate=0;
            if(Mathf.Abs(Pitch)>=.09f) pitchRate=0;
        }

        public Vector2 Force(int i,float slip,float requested,float mu,ref float demand)
        {
            float load=Load[i];
            if(load<.01f) return Vector2.zero;
            float cap=load*mu;
            float linear=9*slip*load;
            float lateral;
            if(Table!=null) lateral=load*Table.At(slip*Mathf.Rad2Deg);
            else
            {
                // Cubic brush saturation with initial slope 9 Fz per radian.
                float t=Mathf.Clamp01(Mathf.Abs(linear)/(3*cap));
                lateral=Mathf.Sign(slip)*cap*t*(3-3*t+t*t);
            }
            float x=Mathf.Clamp(requested,-cap,cap);
            float remaining=Mathf.Sqrt(Mathf.Max(0,cap*cap-x*x));
            demand=Mathf.Max(demand,Mathf.Sqrt(requested*requested+lateral*lateral)/cap);
            return new Vector2(x,Mathf.Clamp(lateral,-remaining,remaining));
        }
    }
}
