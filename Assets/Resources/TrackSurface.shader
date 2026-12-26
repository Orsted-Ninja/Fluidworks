Shader "FluidWorks/TrackSurface" {
 Properties { _Tint ("Tint", Color) = (1,1,1,1) _Body ("Body", Float) = 0 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  Pass {
   Cull Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct Attributes { float4 p:POSITION; float3 n:NORMAL; float4 color:COLOR; };
   struct Varyings { float4 p:SV_POSITION; float3 world:TEXCOORD0; float3 n:TEXCOORD1; float3 color:COLOR; };
   float4 _Tint;
   float _Body;
   Varyings vert(Attributes v) {
     Varyings o;
     o.p=UnityObjectToClipPos(v.p);
     o.world=mul(unity_ObjectToWorld,v.p).xyz;
     o.n=UnityObjectToWorldNormal(v.n);
     o.color=lerp(v.color.rgb,_Tint.rgb,_Body);
     #ifndef UNITY_COLORSPACE_GAMMA
       o.color=lerp(GammaToLinearSpace(v.color.rgb),_Tint.rgb,_Body);
     #endif
     return o;
   }
   fixed4 frag(Varyings i):SV_Target {
     float3 eye=_WorldSpaceCameraPos.xyz-i.world;
     float3 n=normalize(i.n);
     float3 lightDir=normalize(float3(-.4,.84,.35));
     float3 color=i.color*(.54+.53*abs(dot(n,lightDir)));
     float shine=pow(saturate(dot(n,normalize(normalize(eye)+lightDir))),28);
     color+=shine*_Body*.34;
     float haze=smoothstep(60,395,length(eye));
     return float4(lerp(color,float3(.52,.69,.78),haze),1);
   }
   ENDCG
  }
 }
}
