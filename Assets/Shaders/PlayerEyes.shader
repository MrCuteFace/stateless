// Stateless/PlayerEyes (CHARACTER_PLAN 2.3 / 5.6). One rounded-rectangle eye drawn with a signed-distance function on a quad, so it stays
// crisp at any size. Unlit, transparent, no depth write, ZTest LEqual (walls hide the eyes, the blob and the cloud do not).
// All properties live in the single UnityPerMaterial CBUFFER (SRP Batcher compatible); PlayerEyes writes them per eye through a MaterialPropertyBlock.
Shader "Stateless/PlayerEyes"
{
    Properties
    {
        [HDR] _EyeColor("Eye colour (HDR)", Color) = (0.04, 0.78, 1.0, 1)
        _RimColor("Dark backing colour", Color) = (0.011, 0.016, 0.031, 1)
        _RimAlpha("Dark backing alpha", Range(0.0, 1.0)) = 0.0
        _Open("Openness (0..1.4)", Range(0.0, 1.4)) = 1.0
        _Glow("Glow (0 = invisible)", Range(0.0, 2.0)) = 1.0
        _Offset("Shape offset in the quad", Vector) = (0, 0, 0, 0)
        _Round("Corner radius / smaller half-size (C19a E1)", Range(0.0, 1.0)) = 0.45
        _HaloK("Halo falloff (higher = tighter)", Range(1.0, 12.0)) = 6.0
        _HaloA("Halo strength", Range(0.0, 1.0)) = 0.35
        _Fade("Visor-facing fade (C19a E2)", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        LOD 100

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _EyeColor;
                half4 _RimColor;
                half4 _Offset;
                half _RimAlpha;
                half _Open;
                half _Glow;
                half _Round;
                half _HaloK;
                half _HaloA;
                half _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 p = (i.uv * 2.0 - 1.0) - _Offset.xy;
                float2 b = float2(0.62, 0.78 * saturate(_Open / 1.4) * 1.4);
                b.y = max(b.y, 0.012);                                  // a closed eye stays a thin line, never a gap
                float  r = _Round * min(b.x, b.y);
                float  d = length(max(abs(p) - b + r, 0.0)) - r;       // < 0 inside
                float core = smoothstep(0.04, -0.04, d);
                float rim  = smoothstep(0.22, 0.14, d) * _RimAlpha;
                float halo = exp(-max(d, 0.0) * _HaloK) * _HaloA;
                float3 col = lerp(_RimColor.rgb, _EyeColor.rgb, saturate(core + halo * (1.0 - _RimAlpha)));
                float2 q   = abs(i.uv * 2.0 - 1.0);
                float  edge = smoothstep(1.0, 0.8, max(q.x, q.y));     // the halo fades out before the quad border: no square edge under bloom
                float  a   = saturate(max(core + halo, rim)) * saturate(_Glow) * edge * _Fade;
                col *= _Glow;
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
