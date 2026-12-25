Shader "AeroFlow/StreamlineFlowURP"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CompareFunction)] _DepthTest ("Depth test", Float) = 4
        _BaseColor ("Color", Color) = (0.5, 0.9, 1.0, 0.9)
        _DashCount ("Dash Count", Range(2, 80)) = 24
        _DashRatio ("Dash Fill Ratio", Range(0.2, 0.95)) = 0.55
        _FlowSpeed ("Flow Speed", Range(0, 8)) = 2.5
        _GlowIntensity ("Glow Intensity", Range(0, 3)) = 0.8
        _FadeStart ("Tail Fade Start", Range(0.2, 1.0)) = 0.5
        _FadeEnd ("Tail Fade End Alpha", Range(0.0, 0.5)) = 0.05
    }

    SubShader
    {
        PackageRequirements { "com.unity.render-pipelines.universal" }
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest [_DepthTest]
        Cull Off

        Pass
        {
            Name "StreamlineFlow"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                float  fogFactor  : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float  _DashCount;
                float  _DashRatio;
                float  _FlowSpeed;
                float  _GlowIntensity;
                float  _FadeStart;
                float  _FadeEnd;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.color = input.color;
                o.uv = input.uv;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Continuous path with a tapered travelling highlight.
                float u = saturate(i.uv.x);
                float phase = frac(u * _DashCount - _Time.y * _FlowSpeed);
                float head = smoothstep(0.0, _DashRatio, phase)
                           * (1.0 - smoothstep(_DashRatio, _DashRatio + 0.08, phase));
                float rim = smoothstep(0.0, 0.28, min(i.uv.y, 1.0 - i.uv.y));
                float fade = lerp(1.0, max(_FadeEnd, 0.45), smoothstep(min(_FadeStart, 0.99), 1.0, u));
                half4 col = i.color * _BaseColor;
                col.rgb = lerp(col.rgb, 1.0, saturate(0.36 * head * _GlowIntensity));
                col.a *= rim * fade * (0.48 + 0.52 * head);


                // Apply fog
                col.rgb = MixFog(col.rgb, i.fogFactor);

                return col;
            }
            ENDHLSL
        }
    }

    // Fallback for built-in render pipeline
    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest [_DepthTest]
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color  : COLOR;
                float2 uv     : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos    : SV_POSITION;
                float4 color  : COLOR;
                float2 uv     : TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };

            float4 _BaseColor;
            float  _DashCount;
            float  _DashRatio;
            float  _FlowSpeed;
            float  _GlowIntensity;
            float  _FadeStart;
            float  _FadeEnd;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Continuous path with a tapered travelling highlight.
                float u = saturate(i.uv.x);
                float phase = frac(u * _DashCount - _Time.y * _FlowSpeed);
                float head = smoothstep(0.0, _DashRatio, phase)
                           * (1.0 - smoothstep(_DashRatio, _DashRatio + 0.08, phase));
                float rim = smoothstep(0.0, 0.28, min(i.uv.y, 1.0 - i.uv.y));
                float fade = lerp(1.0, max(_FadeEnd, 0.45), smoothstep(min(_FadeStart, 0.99), 1.0, u));
                fixed4 col = i.color * _BaseColor;
                col.rgb = lerp(col.rgb, 1.0, saturate(0.36 * head * _GlowIntensity));
                col.a *= rim * fade * (0.48 + 0.52 * head);


                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }

    FallBack "Sprites/Default"
}
