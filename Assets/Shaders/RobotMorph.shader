// Stateless/RobotMorph (CHARACTER_PLAN 5.6). Opaque + dissolve clip, lit like URP Lit (UniversalFragmentPBR) + emission.
// All four passes (ForwardLit, ShadowCaster, DepthOnly, DepthNormals) run the SAME vertex displacement (RobotMorphDisplace)
// and the SAME clip (RobotMorphDissolveD), so the shadow and the depth/normals texture have the holes and shape of the body.
// Every property is in the single UnityPerMaterial CBUFFER (SRP Batcher compatible); MaterialPropertyBlock overrides still work.
Shader "Stateless/RobotMorph"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.6
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        [HDR] _EmissionColor("Emission", Color) = (0.15,0.15,0.15,1)

        _Dissolve("Dissolve", Range(0.0, 1.0)) = 0.0
        _DissolveAxis("Dissolve axis (-1 top first, +1 feet first, 0 noise)", Range(-1.0, 1.0)) = 0.0
        [HDR] _EdgeColor("Edge colour", Color) = (0.58, 3.14, 3.8, 1)
        _EdgeWidth("Edge width", Range(0.0, 0.5)) = 0.10
        _NoiseScale("Noise cells per metre", Float) = 9.0

        _Sag("Sag", Range(0.0, 1.0)) = 0.0
        _Puff("Puff", Range(0.0, 1.0)) = 0.0
        _MorphOrigin("Morph origin (world feet)", Vector) = (0,0,0,0)
        _MorphHeight("Morph height", Float) = 1.65
        _MorphScale("Morph scale", Vector) = (1,1,1,0)

        _Tint("Tint", Color) = (0.145, 0.784, 0.949, 1)
        _TintAmount("Tint amount", Range(0.0, 1.0)) = 0.0
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

    TEXTURE2D(_BaseMap);
    SAMPLER(sampler_BaseMap);

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        half4 _EmissionColor;
        half4 _EdgeColor;
        half4 _Tint;
        float4 _MorphOrigin;
        float4 _MorphScale;
        half _Smoothness;
        half _Metallic;
        half _Dissolve;
        half _DissolveAxis;
        half _EdgeWidth;
        half _NoiseScale;
        half _Sag;
        half _Puff;
        half _MorphHeight;
        half _TintAmount;
    CBUFFER_END

    // ---- procedural 3D value noise, 0..1 ----
    float RM_Hash(float3 p)
    {
        p = frac(p * 0.3183099 + 0.1);
        p *= 17.0;
        return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
    }

    float RM_Noise(float3 x)
    {
        float3 i = floor(x);
        float3 f = frac(x);
        f = f * f * (3.0 - 2.0 * f);
        float n000 = RM_Hash(i);
        float n100 = RM_Hash(i + float3(1, 0, 0));
        float n010 = RM_Hash(i + float3(0, 1, 0));
        float n110 = RM_Hash(i + float3(1, 1, 0));
        float n001 = RM_Hash(i + float3(0, 0, 1));
        float n101 = RM_Hash(i + float3(1, 0, 1));
        float n011 = RM_Hash(i + float3(0, 1, 1));
        float n111 = RM_Hash(i + float3(1, 1, 1));
        return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                    lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
    }

    // Shared by all four passes. posWS / normalWS are the skinned world-space values; h0 = height fraction BEFORE displacement.
    float3 RobotMorphDisplace(float3 posWS, float3 normalWS, out float h0)
    {
        float3 rel = posWS - _MorphOrigin.xyz;
        float h = saturate(rel.y / max(_MorphHeight, 0.01));
        h0 = h;
        rel.y *= 1.0 - 0.88 * _Sag * smoothstep(0.0, 1.0, h + 0.15);
        rel.xz *= 1.0 + 1.7 * _Sag * (1.0 - h) + 0.5 * _Sag;
        // Puff pushes radially away from a point inside the chest, NOT along the vertex normal: split vertices (seams) have different
        // normals, so normal displacement tears them open (black cracks). A position-only direction is identical on both sides of a seam.
        float3 puffDir = normalize(rel - float3(0.0, 0.55 * _MorphHeight, 0.0) + 1e-4);
        rel += puffDir * (_Puff * 0.12) + (RM_Noise(posWS * 4.0 + _Time.y) - 0.5) * (_Puff * 0.10);
        rel *= _MorphScale.xyz;
        return _MorphOrigin.xyz + rel;
    }

    // Object-space noise coordinates in metres (the pattern sticks to the body; independent of the model's import scale).
    float3 RobotMorphNoiseCoord(float3 posOS)
    {
        float s = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
        return posOS * s * _NoiseScale;
    }

    // d >= 0 survives. Also used for the edge glow.
    float RobotMorphDissolveD(float3 noiseCoord, float h)
    {
        float n = RM_Noise(noiseCoord);
        float g = _DissolveAxis >= 0.0 ? h : 1.0 - h;
        float k = lerp(n, g, abs(_DissolveAxis) * 0.8);
        return k - (_Dissolve * 1.2 - 0.1);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off   // C09: back faces are shaded as glowing matter (see Frag) so partly dissolved pieces are not hollow white shells
            ZWrite On

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag

            // Universal Pipeline keywords (copied from Lit.shader, URP 17)
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _FORWARD_PLUS
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 texcoord   : TEXCOORD0;
                float2 staticLightmapUV  : TEXCOORD1;
                float2 dynamicLightmapUV : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half   fogFactor  : TEXCOORD5;
                float4 shade      : TEXCOORD6;   // xyz: noise coordinate, w: height fraction before displacement
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 8);
            #ifdef DYNAMICLIGHTMAP_ON
                float2 dynamicLightmapUV : TEXCOORD9;
            #endif
            #ifdef USE_APV_PROBE_OCCLUSION
                float4 probeOcclusion : TEXCOORD10;
            #endif
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                float h0;
                posWS = RobotMorphDisplace(posWS, nrmWS, h0);

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.normalWS = nrmWS;
                output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
                output.shade = float4(RobotMorphNoiseCoord(input.positionOS.xyz), h0);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);

                OUTPUT_LIGHTMAP_UV(input.staticLightmapUV, unity_LightmapST, output.staticLightmapUV);
            #ifdef DYNAMICLIGHTMAP_ON
                output.dynamicLightmapUV = input.dynamicLightmapUV.xy * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
            #endif
                OUTPUT_SH4(posWS, output.normalWS.xyz, GetWorldSpaceNormalizeViewDir(posWS), output.vertexSH, output.probeOcclusion);
                return output;
            }

            void Frag(Varyings input, FRONT_FACE_TYPE isFront : FRONT_FACE_SEMANTIC, out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out float4 outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float d = RobotMorphDissolveD(input.shade.xyz, input.shade.w);
                clip(d);

            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif

                half4 albedoAlpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = albedoAlpha.rgb * _BaseColor.rgb;
                albedo = lerp(albedo, _Tint.rgb, _TintAmount);
                // C19a W1: partly dissolved fragments read as glowing coloured matter, not blown-out white shells:
                // albedo drifts toward the edge HUE (orange death/reform, cyan liquid, violet gas) as the dissolve grows,
                // and front faces get a wider soft emissive falloff (about 3x the hard edge width) in the same hue.
                half3 edgeHue = _EdgeColor.rgb / max(max(_EdgeColor.r, max(_EdgeColor.g, _EdgeColor.b)), 1e-3);
                edgeHue = saturate((edgeHue - min(edgeHue.r, min(edgeHue.g, edgeHue.b)) * 0.85) / max(1.0 - min(edgeHue.r, min(edgeHue.g, edgeHue.b)) * 0.85, 1e-3));   // pale edges (violet-white) -> real violet, not white
                half dActive = step(0.001, _Dissolve);
                // C20: harder blend (0.5 -> 0.85, reached sooner) so fragments are never a pale lit shell
                albedo = lerp(albedo, edgeHue * 0.8, 0.85 * saturate(_Dissolve * 5.0) * dActive);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.occlusion = 1.0;
                surfaceData.alpha = 1.0;
                half edge = (1.0 - smoothstep(0.0, max(_EdgeWidth, 1e-4), d)) * step(0.001, _Dissolve);
                half soft = (1.0 - smoothstep(0.0, max(_EdgeWidth * 3.5, 1e-4), d)) * dActive;
                surfaceData.emission = _EmissionColor.rgb + _Tint.rgb * (0.6 * _TintAmount) + _EdgeColor.rgb * edge + edgeHue * (0.9 * soft);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
            #if defined(DEBUG_DISPLAY)
                inputData.positionCS = input.positionCS;
            #endif
                inputData.normalWS = NormalizeNormalPerPixel(input.normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
            #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
            #else
                inputData.shadowCoord = float4(0, 0, 0, 0);
            #endif
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
            #if defined(DYNAMICLIGHTMAP_ON)
                inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.dynamicLightmapUV, input.vertexSH, inputData.normalWS);
                inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
            #elif !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
                inputData.bakedGI = SAMPLE_GI(input.vertexSH, GetAbsolutePositionWS(inputData.positionWS), inputData.normalWS,
                    inputData.viewDirectionWS, input.positionCS.xy, input.probeOcclusion, inputData.shadowMask);
            #else
                inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV, input.vertexSH, inputData.normalWS);
                inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);
            #endif

            #if defined(_DBUFFER)
                ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
            #endif

                // C09: the inside of the hollow (back faces) reads as glowing matter: edge colour x 0.35, mostly unlit, plus a trace of the lit body.
                bool backFace = !IS_FRONT_VFACE(isFront, true, false) && _Dissolve > 0.001;
                if (backFace)
                {
                    inputData.normalWS = -inputData.normalWS;
                    surfaceData.emission = 0;
                }
                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                if (backFace)
                {
                    half midW = smoothstep(0.1, 0.25, _Dissolve) * (1.0 - smoothstep(0.8, 1.0, _Dissolve));   // C20: stronger back-face glow while the dissolve is mid-way
                    half3 glow = _EdgeColor.rgb * (0.35 + 0.55 * midW) + _Tint.rgb * (0.25 * _TintAmount);
                    color.rgb = color.rgb * 0.15 + glow * step(0.001, _Dissolve);
                }
                else
                {
                    // C20: front faces of a partly dissolved body keep their luminance but take the edge hue (no lit white/cream shell)
                    half midF = smoothstep(0.08, 0.25, _Dissolve) * (1.0 - smoothstep(0.85, 1.0, _Dissolve)) * dActive;
                    half lum = dot(color.rgb, half3(0.3, 0.55, 0.15));
                    color.rgb = lerp(color.rgb, edgeHue * lum * 0.95, 0.6 * midF);
                }
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1.0;
                outColor = color;
            #ifdef _WRITE_RENDERING_LAYERS
                uint renderingLayers = GetMeshRenderingLayer();
                outRenderingLayers = float4(EncodeMeshRenderingLayer(renderingLayers), 0, 0, 0);
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 shade      : TEXCOORD0;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                float h0;
                posWS = RobotMorphDisplace(posWS, nrmWS, h0);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - posWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                output.shade = float4(RobotMorphNoiseCoord(input.positionOS.xyz), h0);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(RobotMorphDissolveD(input.shade.xyz, input.shade.w));
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(input.positionCS);
            #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 shade      : TEXCOORD0;
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                float h0;
                posWS = RobotMorphDisplace(posWS, nrmWS, h0);
                output.positionCS = TransformWorldToHClip(posWS);
                output.shade = float4(RobotMorphNoiseCoord(input.positionOS.xyz), h0);
                return output;
            }

            half DepthFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(RobotMorphDissolveD(input.shade.xyz, input.shade.w));
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(input.positionCS);
            #endif
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3  normalWS   : TEXCOORD2;
                float4 shade      : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DNVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                float h0;
                posWS = RobotMorphDisplace(posWS, nrmWS, h0);
                output.positionCS = TransformWorldToHClip(posWS);
                output.normalWS = half3(nrmWS);
                output.shade = float4(RobotMorphNoiseCoord(input.positionOS.xyz), h0);
                return output;
            }

            void DNFrag(Varyings input, out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out float4 outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(RobotMorphDissolveD(input.shade.xyz, input.shade.w));
            #if defined(LOD_FADE_CROSSFADE)
                LODFadeCrossFade(input.positionCS);
            #endif
            #if defined(_GBUFFER_NORMALS_OCT)
                float3 normalWS = normalize(input.normalWS);
                float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                outNormalWS = half4(packedNormalWS, 0.0);
            #else
                outNormalWS = half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            #endif
            #ifdef _WRITE_RENDERING_LAYERS
                uint renderingLayers = GetMeshRenderingLayer();
                outRenderingLayers = float4(EncodeMeshRenderingLayer(renderingLayers), 0, 0, 0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
