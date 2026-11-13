// Stateless/LiquidBlob (CHARACTER_PLAN 2.4 / 5.6). Transparent, one forward pass, custom lighting:
// view-angle body colour (base -> deep), fresnel rim, a sharp specular spot that follows the main light, a wobbling surface
// (three travelling sines + boil noise along the radial direction, so split vertices never tear), evaporation clip.
// No ShadowCaster / DepthOnly / DepthNormals pass: the blob is transparent and casts no shadow.
// All properties live in the single UnityPerMaterial CBUFFER (SRP Batcher compatible); MaterialPropertyBlock overrides still work.
Shader "Stateless/LiquidBlob"
{
    Properties
    {
        _BaseColor("Body colour", Color) = (0.145, 0.784, 0.949, 1)
        _DeepColor("Deep colour", Color) = (0.055, 0.435, 0.561, 1)
        _RimColor("Rim colour", Color) = (0.624, 0.910, 1.0, 1)
        _Alpha("Alpha", Range(0.0, 1.0)) = 0.82
        _Wobble("Idle wobble (m)", Float) = 0.025
        _Boil("Boil", Range(0.0, 1.0)) = 0.0
        _Evap("Evaporation", Range(0.0, 1.0)) = 0.0
        _Tint("Tint", Color) = (0.714, 0.549, 1.0, 1)
        _TintAmount("Tint amount", Range(0.0, 1.0)) = 0.0
        _Gloss("Specular sharpness", Float) = 450.0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _DeepColor;
                half4 _RimColor;
                half4 _Tint;
                half _Alpha;
                half _Wobble;
                half _Boil;
                half _Evap;
                half _TintAmount;
                half _Gloss;
            CBUFFER_END

            // ---- procedural 3D value noise, 0..1 (same hash as RobotMorph) ----
            float LB_Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float LB_Noise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = LB_Hash(i);
                float n100 = LB_Hash(i + float3(1, 0, 0));
                float n010 = LB_Hash(i + float3(0, 1, 0));
                float n110 = LB_Hash(i + float3(1, 1, 0));
                float n001 = LB_Hash(i + float3(0, 0, 1));
                float n101 = LB_Hash(i + float3(1, 0, 1));
                float n011 = LB_Hash(i + float3(0, 1, 1));
                float n111 = LB_Hash(i + float3(1, 1, 1));
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                            lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            // Displacement (metres, along the radial direction from the object origin) at an object-space point.
            float LB_Wobble(float3 posOS)
            {
                float t = _Time.y;
                float spd = 1.0 + 2.5 * _Boil;
                float amp = lerp(_Wobble, 0.06, _Boil);
                float s = sin(dot(posOS, float3(5.0, 2.0, 3.0)) + t * 2.3 * spd)
                        + sin(dot(posOS, float3(-3.0, 4.0, 5.5)) + t * 3.1 * spd + 1.7)
                        + sin(dot(posOS, float3(2.5, -6.0, 3.5)) + t * 1.7 * spd + 3.9);
                float d = amp * s * 0.5;
                d += (LB_Noise(posOS * 9.0 + t * 4.0) - 0.5) * 0.06 * _Boil;
                return d;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 shade      : TEXCOORD2;   // xyz: object-space position scaled to metres, w: fog factor
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Uniform part of the object's world scale (for noise cells in metres regardless of the mesh/import scale).
            float LB_WorldScale()
            {
                return length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posOS = input.positionOS.xyz;
                float3 dirOS = normalize(posOS + 1e-5);
                float disp = LB_Wobble(posOS);
                float3 posWS = TransformObjectToWorld(posOS);
                posWS += normalize(TransformObjectToWorldDir(dirOS)) * disp;

                // Normal tilted by the surface slope of the wobble so the highlight shimmers with it.
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                float e = 0.05;
                float3 tA = normalize(cross(input.normalOS, float3(0.0, 1.0, 0.001)));
                float3 tB = cross(input.normalOS, tA);
                float dA = LB_Wobble(posOS + tA * e) - disp;
                float dB = LB_Wobble(posOS + tB * e) - disp;
                float3 nOS = normalize(input.normalOS - (tA * dA + tB * dB) / e * 0.6);
                nrmWS = TransformObjectToWorldNormal(nOS);

                output.positionWS = posWS;
                output.normalWS = nrmWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.shade = float4(posOS * LB_WorldScale(), ComputeFogFactor(output.positionCS.z));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Evaporation: noise + distance from the centre, the rim goes first.
                float rEdge = saturate(length(input.shade.xz) / 0.43);          // 0 centre .. ~1 rim (metres, blob half-width ~0.5)
                float n = LB_Noise(input.shade.xyz * 7.0 + float3(0.0, _Time.y * 0.5, 0.0));
                float k = lerp(n, 1.0 - rEdge, 0.5);
                float evapD = k - _Evap * 0.9;
                clip(evapD);
                half evapEdge = (1.0 - smoothstep(0.0, 0.08, evapD)) * step(0.001, _Evap);

                float3 N = normalize(input.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light light = GetMainLight();
                float3 L = normalize(light.direction);

                float ndv = saturate(dot(N, V));
                float fres = pow(1.0 - ndv, 2.4);

                // Body: bright cyan facing the viewer, deepening toward the silhouette, with a slow internal swirl so it reads as liquid.
                float swirl = LB_Noise(input.shade.xyz * 5.0 + float3(_Time.y * 0.35, _Time.y * 0.2, -_Time.y * 0.3));
                half3 body = lerp(_BaseColor.rgb, _DeepColor.rgb, saturate(pow(1.0 - ndv, 1.3) * 0.65 + (swirl - 0.5) * 0.35));
                half wrap = saturate(dot(N, L) * 0.5 + 0.5);
                half3 ambient = SampleSH(N);
                half3 lit = body * (0.5 + 0.55 * wrap) * (0.7 + 0.4 * light.color) + body * ambient * 0.3;
                // Light gathers just inside the silhouette (thin gel edge).
                lit += _BaseColor.rgb * pow(1.0 - ndv, 2.0) * 0.35;

                // Specular: a tight spot that follows the key light, a second tight window-like spot from the upper left of the camera,
                // and a faint broad sheen.
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(N, H)), _Gloss);
                float3 camRight = normalize(cross(float3(0.0, 1.0, 0.0), V) + 1e-4);
                float3 L2 = normalize(V * 0.45 + float3(0.0, 0.85, 0.0) - camRight * 0.55);
                float spec2 = pow(saturate(dot(N, normalize(L2 + V))), _Gloss * 1.6) * 0.9;
                float sheen = pow(saturate(dot(N, H)), 14.0) * 0.07;
                half3 col = lit;
                col += _RimColor.rgb * fres * 1.3 * (1.0 - _TintAmount * 0.7);
                col += half3(1.0, 1.0, 1.0) * (spec * 2.0 + spec2 + sheen);

                col = lerp(col, _Tint.rgb * (0.45 + 0.4 * wrap), _TintAmount * 0.9) + _Tint.rgb * (0.08 * _TintAmount);
                col += _RimColor.rgb * evapEdge * 1.5;

                half a = _Alpha;
                a = saturate(a + fres * 0.4 + spec * 0.9 + spec2 * 0.9 + evapEdge * 0.5) * smoothstep(0.0, 0.05, evapD + 0.05 * (1.0 - step(0.001, _Evap)));
                col = MixFog(col, input.shade.w);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
