// Lostlight tree leaves with light shining through them (URP 17, Unity 6.3, Forward+).
// URP has no subsurface scattering, so this is the usual cheap stand-in for thin leaves:
//   - light behind a leaf (sun, moon, flashlight, lanterns) shows through it, tinted yellow-green,
//     with a brighter glow when looking toward the light,
//   - leaves shadowed by other leaves still get a little of a nearby light (flashlight, lanterns),
//     because the leaf in front lets some of it through,
//   - some sky light comes through the canopy from above.
// Everything else is the same as the "Sway" Shader Graph that Leaves.mat uses (Lit, metallic 0, smoothness 0,
// alpha clip 0.5, both faces, the same vertex sway), so with Translucency switched off the leaves look as before.
// One difference with Translucency on: the back of a leaf is lit as the back (normal flipped toward the viewer);
// the Shader Graph lit both sides as the front.
Shader "Lostlight/Leaves Translucent"
{
    Properties
    {
        [Header(Leaves)]
        [MainTexture] _BaseMap ("Leaf Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _Smoothness ("Smoothness", Range(0, 1)) = 0
        _SwayAmount ("Sway (1 = as the Sway Shader Graph)", Range(0, 2)) = 1

        [Header(Translucency)]
        [Toggle(_LEAF_TRANSLUCENCY)] _LeafTranslucency ("Translucency (light through leaves)", Float) = 1
        _TransmissionColor ("Transmitted Light Tint", Color) = (0.85, 1, 0.45, 1)
        _Translucency ("Sun and Moon Through Leaves", Range(0, 2)) = 0.4
        _ForwardScatter ("Extra Glow Looking Into The Light", Range(0, 3)) = 1
        _TransmissionPower ("Glow Tightness", Range(1, 16)) = 4
        _TransmissionDistortion ("Glow Normal Distortion", Range(0, 1)) = 0.3
        _SkyTransmission ("Sky Light Through Leaves", Range(0, 1)) = 0.5
        _LocalTranslucency ("Flashlight and Lamps Through Leaves", Range(0, 2)) = 0.35
        _LeafShadowLeak ("Flashlight and Lamps Through Front Leaves", Range(0, 1)) = 0.2
        _LocalScatter ("Flashlight and Lamps Soft Glow In Leaves", Range(0, 1)) = 0.3
        _LocalTransmissionRange ("Flashlight and Lamps Range (m from camera)", Float) = 30

        [Header(Shading Like The Grass)]
        [Toggle(_GROUND_SHADING)] _GroundShading ("Shade Like The Grass", Float) = 0
        _Saturation ("Saturation", Range(0, 1.5)) = 0.75
        _Brightness ("Brightness", Range(0, 1.5)) = 0.85
        _CanopyDarkness ("Lower Canopy Brightness", Range(0, 1)) = 0.55
        _CanopyBottom ("Canopy Bottom (unscaled, from pivot)", Float) = 0
        _CanopyHeight ("Canopy Height (unscaled)", Float) = 10
        _NormalUp ("Normals Toward Up", Range(0, 1)) = 0.35
        [NoScaleOffset] _TerrainColorMap ("Terrain Color Map (baked)", 2D) = "gray" {}
        _TerrainColorRect ("Terrain Map Rect (minX, minZ, 1/sizeX, 1/sizeZ)", Vector) = (0, 0, 0.001, 0.001)
        _TerrainTintAll ("Tint Leaves Toward Ground Colour", Range(0, 1)) = 0.1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

        TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
        TEXTURE2D(_TerrainColorMap);    SAMPLER(sampler_TerrainColorMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half _Smoothness;
            float _SwayAmount;
            half _LeafTranslucency;
            half4 _TransmissionColor;
            half _Translucency;
            half _ForwardScatter;
            half _TransmissionPower;
            half _TransmissionDistortion;
            half _SkyTransmission;
            half _LocalTranslucency;
            half _LeafShadowLeak;
            half _LocalScatter;
            float _LocalTransmissionRange;
            half _GroundShading;
            half _Saturation;
            half _Brightness;
            half _CanopyDarkness;
            float _CanopyBottom;
            float _CanopyHeight;
            half _NormalUp;
            float4 _TerrainColorRect;
            half _TerrainTintAll;
        CBUFFER_END

        // ---- Vertex sway, the same as the Sway Shader Graph -------------------------------------------------
        // Graph: position (object) + (pow(SimpleNoise(worldXZ + time * 0.05, scale 25), 2), 0, 0)
        //                          + (sin(time) * 0.1, 0, cos(time) * 0.01)
        // Simple Noise uses the Shader Graph's deterministic hash (Tchou), copied here.
        uint LeafHashUint(uint2 v)
        {
            v.y ^= 1103515245u;
            v.x += v.y;
            v.x *= v.y;
            v.x ^= v.x >> 5u;
            v.x *= 0x27d4eb2du;
            return v.x;
        }

        float LeafHash(float2 p)
        {
            uint2 v = (uint2)(int2)round(p);
            return LeafHashUint(v) * (1.0 / 4294967295.0);
        }

        float LeafValueNoise(float2 uv)
        {
            float2 i = floor(uv);
            float2 f = frac(uv);
            f = f * f * (3.0 - 2.0 * f);
            float r0 = LeafHash(i);
            float r1 = LeafHash(i + float2(1.0, 0.0));
            float r2 = LeafHash(i + float2(0.0, 1.0));
            float r3 = LeafHash(i + float2(1.0, 1.0));
            return lerp(lerp(r0, r1, f.x), lerp(r2, r3, f.x), f.y);
        }

        float LeafSimpleNoise(float2 uv, float scale)
        {
            float n = 0.0;
            n += LeafValueNoise(uv * scale) * 0.125;
            n += LeafValueNoise(uv * (scale * 0.5)) * 0.25;
            n += LeafValueNoise(uv * (scale * 0.25)) * 0.5;
            return n;
        }

        float3 LeafSway(float3 positionOS)
        {
            float t = _TimeParameters.x;
            float3 positionWS = TransformObjectToWorld(positionOS);
            float noise = LeafSimpleNoise(positionWS.xz + t * 0.05, 25.0);
            float3 offset = float3(noise * noise, 0.0, 0.0) + float3(sin(t) * 0.1, 0.0, cos(t) * 0.01);
            return positionOS + offset * _SwayAmount;
        }

        half LeafAlpha(float2 uv)
        {
            return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LeafVert
            #pragma fragment LeafFrag

            #pragma shader_feature_local_fragment _LEAF_TRANSLUCENCY
            #pragma shader_feature_local _GROUND_SHADING

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS    : TEXCOORD2;
                half fogFactor    : TEXCOORD3;
            #if defined(_GROUND_SHADING)
                half4 ground      : TEXCOORD4;   // rgb = terrain colour under the tree, a = height in the canopy 0..1
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings LeafVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs pos = GetVertexPositionInputs(LeafSway(input.positionOS.xyz));
                output.positionWS = pos.positionWS;
                output.positionCS = pos.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);
            #if defined(_GROUND_SHADING)
                // As the bushes: world height above the pivot over the object's scale (the models are Z-up).
                float3 pivotWS = GetObjectToWorldMatrix()._m03_m13_m23;
                float scale = max(length(GetObjectToWorldMatrix()._m00_m10_m20), 1e-4);
                half canopy = saturate(((pos.positionWS.y - pivotWS.y) / scale - _CanopyBottom) / max(_CanopyHeight, 0.01));
                float2 mapUV = saturate((pivotWS.xz - _TerrainColorRect.xy) * _TerrainColorRect.zw);
                output.ground = half4(SAMPLE_TEXTURE2D_LOD(_TerrainColorMap, sampler_TerrainColorMap, mapUV, 0).rgb, canopy);
            #endif
                return output;
            }

        #if defined(_LEAF_TRANSLUCENCY)
            // Light from one source that comes through the leaf toward the viewer. N faces the viewer.
            half3 LeafLightTransmission(Light light, half3 N, half3 V, half strength, half leak, half scatter)
            {
                half3 L = light.direction;
                half back = saturate(dot(-N, L));                                  // light on the far side of the leaf
                half3 H = normalize(L + N * _TransmissionDistortion);
                half glow = PositivePow(saturate(dot(V, -H)), _TransmissionPower) * _ForwardScatter;   // looking into the light
                half3 radiance = light.color * light.distanceAttenuation;
                half3 result = radiance * light.shadowAttenuation * (back + glow) * strength;
                // A leaf in another leaf's shadow still gets some of a nearby light through that leaf.
                result += radiance * (1.0h - light.shadowAttenuation) * saturate(dot(N, L)) * leak;
                // Flashlight and lamps (scatter > 0): light spreading inside the leaves, whichever way they face,
                // so leaves in the beam get a soft green glow, edge-on and turned-away ones included. Needs no
                // shadows (the flashlight casts none without FlashlightLook, the lanterns none at all).
                result += radiance * lerp(leak, 1.0h, light.shadowAttenuation) * scatter;
                return result;
            }

            // Variable must be called inputData: the Forward+ light loop macros read it.
            half3 LeafTransmission(InputData inputData, half4 shadowMask)
            {
                half3 N = inputData.normalWS;
                half3 V = inputData.viewDirectionWS;
                half3 sum = 0;
            #if defined(_LIGHT_LAYERS)
                uint meshRenderingLayers = GetMeshRenderingLayer();
            #endif

                // Sun or moon: only the outer leaves it reaches glow (its shadows are kept, no leak).
                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, shadowMask);
            #if defined(_LIGHT_LAYERS)
                if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
            #endif
                    sum += LeafLightTransmission(mainLight, N, V, _Translucency, 0.0h, 0.0h);

            #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                // Flashlight and lanterns, only near the camera (the loop and its shadow lookups cost the most).
                float3 toCamera = _WorldSpaceCameraPos - inputData.positionWS;
                if (dot(toCamera, toCamera) < _LocalTransmissionRange * _LocalTransmissionRange)
                {
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light light = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask);
                    #if defined(_LIGHT_LAYERS)
                        if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
                    #endif
                            sum += LeafLightTransmission(light, N, V, _LocalTranslucency, _LeafShadowLeak, _LocalScatter);
                    LIGHT_LOOP_END
                }
            #endif
                return sum;
            }
        #endif

            half4 LeafFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(tex.a * _BaseColor.a - _Cutoff);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif

                half3 albedo = tex.rgb * _BaseColor.rgb;
                half3 normalWS = normalize(input.normalWS);
            #if defined(_LEAF_TRANSLUCENCY)
                normalWS *= IS_FRONT_VFACE(face, 1.0, -1.0);     // the back of a leaf faces the viewer too
            #endif
            #if defined(_GROUND_SHADING)
                // Like the grass and bushes: less saturated, dimmer, a touch of the ground colour, darker low in the
                // canopy, normals bent toward up.
                half lum = dot(albedo, half3(0.299, 0.587, 0.114));
                albedo = lerp(lum.xxx, albedo, _Saturation) * _Brightness;
                albedo = lerp(albedo, input.ground.rgb, _TerrainTintAll);
                albedo *= lerp(_CanopyDarkness, 1.0, smoothstep(0.0, 1.0, input.ground.a));
                normalWS = normalize(lerp(normalWS, half3(0, 1, 0), _NormalUp));
            #endif

                half4 shadowMask = half4(1, 1, 1, 1);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = shadowMask;
                inputData.bakedGI = SampleSH(normalWS);
            #if defined(_LEAF_TRANSLUCENCY)
                // Sky light from the far side of the leaf, through it (goes through the same ambient occlusion).
                inputData.bakedGI += SampleSH(-normalWS) * _TransmissionColor.rgb * _SkyTransmission;
            #endif

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = 0.0;
                surfaceData.specular = half3(0, 0, 0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.occlusion = 1.0;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);

            #if defined(_LEAF_TRANSLUCENCY)
                color.rgb += albedo * _TransmissionColor.rgb * LeafTransmission(inputData, shadowMask);
            #endif

                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1.0;
                return color;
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

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LeafShadowVert
            #pragma fragment LeafShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings LeafShadowVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(LeafSway(input.positionOS.xyz));
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 LeafShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(LeafAlpha(input.uv) - _Cutoff);
            #ifdef LOD_FADE_CROSSFADE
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

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LeafDepthVert
            #pragma fragment LeafDepthFrag
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings LeafDepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(LeafSway(input.positionOS.xyz)));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half LeafDepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(LeafAlpha(input.uv) - _Cutoff);
            #ifdef LOD_FADE_CROSSFADE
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

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LeafDepthNormalsVert
            #pragma fragment LeafDepthNormalsFrag
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_fragment _LEAF_TRANSLUCENCY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half3 normalWS    : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings LeafDepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(LeafSway(input.positionOS.xyz)));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            void LeafDepthNormalsFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC
                , out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(LeafAlpha(input.uv) - _Cutoff);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif
                half3 normalWS = normalize(input.normalWS);
            #if defined(_LEAF_TRANSLUCENCY)
                normalWS *= IS_FRONT_VFACE(face, 1.0, -1.0);
            #endif
                outNormalWS = half4(NormalizeNormalPerPixel(normalWS), 0.0);
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
