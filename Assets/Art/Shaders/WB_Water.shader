// Water Balloon War — cartoon pool water (own work). URP, unlit, transparent, mobile friendly:
// light-blue base, soft wave bob, two scrolling procedural caustic layers and a bright rim near the pool edge
// (the mesh's vertex colour alpha carries "distance to the edge": 0 at the rim, 1 in the middle).
Shader "WaterBalloonWar/Water"
{
    Properties
    {
        _Shallow ("Shallow", Color) = (0.55, 0.9, 0.98, 0.72)
        _Deep ("Deep", Color) = (0.18, 0.62, 0.92, 0.85)
        _Caustic ("Caustic highlight", Color) = (1, 1, 1, 0.55)
        _Scale ("Caustic scale", Float) = 0.55
        _Speed ("Speed", Float) = 0.35
        _WaveHeight ("Wave height", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Shallow, _Deep, _Caustic;
                float _Scale, _Speed, _WaveHeight;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; half edge : TEXCOORD1; half fog : TEXCOORD2; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 w = TransformObjectToWorld(v.positionOS.xyz);
                float t = _Time.y;
                w.y += (sin(w.x * 0.8 + t * 1.6) + sin(w.z * 1.1 + t * 1.3)) * _WaveHeight * v.color.a;
                o.world = w;
                o.edge = v.color.a;
                o.positionCS = TransformWorldToHClip(w);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // cheap caustic: folded sine interference, sharpened
            float caustic (float2 p, float t)
            {
                float2 q = p;
                float c = 0;
                [unroll] for (int i = 0; i < 3; i++)
                {
                    q += float2(sin(q.y * 1.7 + t), cos(q.x * 1.3 - t * 0.8)) * 0.45;
                    c += abs(sin(q.x + q.y * 0.6) * cos(q.y - q.x * 0.4));
                }
                c = 1.0 - c / 3.0;
                return pow(saturate(c), 6.0);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float t = _Time.y * _Speed;
                float2 p = i.world.xz * _Scale;
                float c = max(caustic(p, t * 2.0), caustic(p * 1.6 + 7.3, -t * 1.6) * 0.7);
                half4 col = lerp(_Shallow, _Deep, saturate(i.edge * 1.2));
                col.rgb += _Caustic.rgb * c * _Caustic.a;
                // bright foamy rim where the water meets the deck
                half rim = 1.0 - saturate(i.edge * 7.0);
                rim *= 0.75 + 0.25 * sin(i.world.x * 3.0 + i.world.z * 2.0 + _Time.y * 2.5);
                col.rgb = lerp(col.rgb, half3(1, 1, 1), rim * 0.8);
                col.a = saturate(col.a + rim * 0.3);
                col.rgb = MixFog(col.rgb, i.fog);
                return col;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
