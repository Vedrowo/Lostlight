// Lostlight grass for terrain detail meshes (URP 17, Unity 6.3).
// Makes the grass sit in the ground instead of on it:
//   - the bottom of each blade takes the colour of the terrain under it (baked by
//     Lostlight > Map > Bake Grass Terrain Colors), fading to the grass colour toward the tip,
//   - darker roots (fake ambient occlusion),
//   - normals bent toward world up, so the grass is lit like the ground under it,
//   - large-scale colour and brightness variation, desaturation, wind sway,
//   - a dithered fade before the detail distance so clumps do not pop in.
// Height along the blade is the texture V coordinate (0 at the root, 1 at the tip).
Shader "Lostlight/Grass Blend"
{
    Properties
    {
        [Header(Grass)]
        [MainTexture] _BaseMap ("Grass Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Grass Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _Saturation ("Saturation", Range(0, 1.5)) = 0.65
        _Smoothness ("Smoothness", Range(0, 1)) = 0.1
        _PivotOffset ("Lift Mesh (object-space Y, use when the mesh pivot is not at the blade base)", Float) = 0

        [Header(Blend With Terrain)]
        [NoScaleOffset] _TerrainColorMap ("Terrain Color Map (baked)", 2D) = "gray" {}
        _TerrainColorRect ("Terrain Map Rect (minX, minZ, 1/sizeX, 1/sizeZ)", Vector) = (0, 0, 0.001, 0.001)
        [Toggle] _HasTerrainMap ("Use Terrain Color Map", Float) = 0
        _RootColor ("Root Color (if no map)", Color) = (0.22, 0.2, 0.14, 1)
        _TerrainTint ("Terrain Color Multiplier", Color) = (1, 1, 1, 1)
        _BlendHeight ("Root Blend Height (0-1 of blade)", Range(0.01, 1)) = 0.45
        _TerrainBlend ("Root Blend Strength", Range(0, 1)) = 1
        _TerrainTintAll ("Tint Whole Blade Toward Terrain", Range(0, 1)) = 0.2

        [Header(Root Darkening)]
        _RootDarkness ("Root Brightness", Range(0, 1)) = 0.45
        _AOHeight ("Darkening Height (0-1 of blade)", Range(0.01, 1)) = 0.5

        [Header(Lighting)]
        _NormalUp ("Normals Toward Up", Range(0, 1)) = 0.85
        _Translucency ("Back-Light Translucency", Range(0, 2)) = 0.35

        [Header(Shade As One Mass)]
        [Toggle(_CLUMP_SHADING)] _ClumpShading ("Shade Clumps As One Mass", Float) = 1
        _ClumpRoundness ("Clump Roundness", Range(0, 2)) = 0.8
        _ClumpRadius ("Clump Radius (object units)", Float) = 0.5
        _ClumpCenter ("Clump Center (object X, Z)", Vector) = (0, 0, 0, 0)
        _Wrap ("Soft Light Wrap", Range(0, 1)) = 0.6

        [Header(Variation)]
        _DryColor ("Dry Patch Tint", Color) = (1.0, 0.85, 0.55, 1)
        _VariationStrength ("Dry Patch Strength", Range(0, 1)) = 0.35
        _BrightnessVariation ("Brightness Variation", Range(0, 1)) = 0.25
        _VariationScale ("Variation Scale (1/m)", Float) = 0.07
        [Toggle] _UseDetailColor ("Use Terrain Healthy/Dry Vertex Color", Float) = 0

        [Header(Wind)]
        _WindStrength ("Wind Strength (m)", Range(0, 0.5)) = 0.08
        _WindSpeed ("Wind Speed", Range(0, 5)) = 1
        _WindScale ("Wind Gust Size (1/m)", Float) = 0.15
        _WindDirection ("Wind Direction (XZ)", Vector) = (1, 0, 0.35, 0)

        [Header(Distance Fade)]
        _FadeStart ("Fade Start (m)", Float) = 60
        _FadeEnd ("Fade End (m)", Float) = 78
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);            SAMPLER(sampler_BaseMap);
        TEXTURE2D(_TerrainColorMap);    SAMPLER(sampler_TerrainColorMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half _Saturation;
            half _Smoothness;
            float _PivotOffset;
            float4 _TerrainColorRect;
            half _HasTerrainMap;
            half4 _RootColor;
            half4 _TerrainTint;
            half _BlendHeight;
            half _TerrainBlend;
            half _TerrainTintAll;
            half _RootDarkness;
            half _AOHeight;
            half _NormalUp;
            half _Translucency;
            half _ClumpShading;
            half _ClumpRoundness;
            float _ClumpRadius;
            float4 _ClumpCenter;
            half _Wrap;
            half4 _DryColor;
            half _VariationStrength;
            half _BrightnessVariation;
            float _VariationScale;
            half _UseDetailColor;
            float _WindStrength;
            float _WindSpeed;
            float _WindScale;
            float4 _WindDirection;
            float _FadeStart;
            float _FadeEnd;
        CBUFFER_END

        // Cheap value noise, 0..1.
        float GrassHash(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float GrassValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            float a = GrassHash(i);
            float b = GrassHash(i + float2(1, 0));
            float c = GrassHash(i + float2(0, 1));
            float d = GrassHash(i + float2(1, 1));
            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }

        // Terrain details ignore the prefab's transforms and put the mesh pivot on the ground, so a mesh whose
        // pivot is at its centre sinks half into the terrain. _PivotOffset lifts it in object space (it scales
        // with the instance height, so the base stays on the ground at every size).
        float3 GrassObjectPosition(float3 positionOS)
        {
            return float3(positionOS.x, positionOS.y + _PivotOffset, positionOS.z);
        }

        // "Shade as one mass": every blade of a clump gets the normal of a dome over the whole clump,
        // so light falls across the clump as if it were one soft object (the trick used for fur).
        // Uses the object origin, so it needs GPU instancing on the terrain detail (one object per clump).
        half3 GrassClumpNormal(float3 positionOS, float height)
        {
            float2 d = (positionOS.xz - _ClumpCenter.xy) / max(_ClumpRadius, 1e-3);
            float3 outward = TransformObjectToWorldDir(float3(d.x, 0, d.y), false);
            outward.y = 0;
            // Tips lean further out than roots, like the top of a dome.
            return normalize(float3(0, 1, 0) + outward * _ClumpRoundness * (0.5 + 0.5 * height));
        }

        // World position of the vertex with wind applied. Tips move, roots stay put.
        float3 GrassWindPosition(float3 positionWS, float height)
        {
            float2 dir = _WindDirection.xz;
            dir = dot(dir, dir) > 1e-4 ? normalize(dir) : float2(1, 0);
            float t = _Time.y * _WindSpeed;
            float phase = dot(positionWS.xz, dir) * _WindScale;
            float gust = sin(t - phase * 6.2831) * 0.6
                       + sin(t * 1.73 + positionWS.x * 0.37 + positionWS.z * 0.53) * 0.4;
            float bend = height * height * _WindStrength * gust;
            positionWS.xz += dir * bend;
            positionWS.y -= abs(bend) * 0.3;   // keep blade length roughly constant
            return positionWS;
        }

        // Dithered fade between _FadeStart and _FadeEnd. Same in every pass so depth matches colour.
        void GrassDistanceClip(float3 positionWS, float4 positionCS)
        {
            float range = max(_FadeEnd - _FadeStart, 0.01);
            float fade = saturate((_FadeEnd - distance(positionWS, _WorldSpaceCameraPos)) / range);
            float2 pixel = positionCS.xy;
            float dither = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
            clip(fade - dither * 0.999 - 0.0005);
        }

        half GrassAlpha(float2 uv)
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
            #pragma vertex GrassVert
            #pragma fragment GrassFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma shader_feature_local _CLUMP_SHADING

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half3 GrassWrapLight(Light light, half3 normalWS, half3 albedo)
            {
                half wrapped = saturate((dot(normalWS, light.direction) + _Wrap) / (1.0h + _Wrap));
                return albedo * light.color * (light.distanceAttenuation * light.shadowAttenuation * wrapped);
            }

            // Soft, diffuse-only lighting for the clump mode (no per-blade highlights).
            half3 GrassClumpLighting(InputData inputData, SurfaceData surfaceData)
            {
                half4 shadowMask = CalculateShadowMask(inputData);
                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData);
                uint meshRenderingLayers = GetMeshRenderingLayer();
                Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);

                half3 color = inputData.bakedGI * surfaceData.albedo * aoFactor.indirectAmbientOcclusion;
            #ifdef _LIGHT_LAYERS
                if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
            #endif
                    color += GrassWrapLight(mainLight, inputData.normalWS, surfaceData.albedo);

            #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
            #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
            #ifdef _LIGHT_LAYERS
                    if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
            #endif
                        color += GrassWrapLight(light, inputData.normalWS, surfaceData.albedo);
                }
            #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
            #ifdef _LIGHT_LAYERS
                    if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
            #endif
                        color += GrassWrapLight(light, inputData.normalWS, surfaceData.albedo);
                LIGHT_LOOP_END
            #endif
                return color;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float2 uv           : TEXCOORD0;
                float3 positionWS   : TEXCOORD1;
                half3 normalWS      : TEXCOORD2;
                half3 groundColor   : TEXCOORD3;   // terrain colour under this blade
                half4 variation     : TEXCOORD4;   // rgb = tint, a = brightness
                half fogFactor      : TEXCOORD5;
                half3 clumpNormalWS : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GrassVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 rootWS = TransformObjectToWorld(GrassObjectPosition(input.positionOS.xyz));
                float height = saturate(input.uv.y);
                float3 positionWS = GrassWindPosition(rootWS, height);

                // Ground colour under the blade.
                half3 ground = _RootColor.rgb;
                if (_HasTerrainMap > 0.5)
                {
                    float2 mapUV = (rootWS.xz - _TerrainColorRect.xy) * _TerrainColorRect.zw;
                    ground = SAMPLE_TEXTURE2D_LOD(_TerrainColorMap, sampler_TerrainColorMap, mapUV, 0).rgb;
                }
                output.groundColor = ground * _TerrainTint.rgb;

                // Large-scale patches: drier tint and brightness changes.
                float2 p = rootWS.xz * _VariationScale;
                half dry = GrassValueNoise(p) * _VariationStrength;
                half bright = lerp(1.0 - _BrightnessVariation, 1.0, GrassValueNoise(p * 2.7 + 17.0));
                half3 tint = lerp(half3(1, 1, 1), _DryColor.rgb, dry);
                if (_UseDetailColor > 0.5) tint *= input.color.rgb;
                output.variation = half4(tint, bright);

                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.clumpNormalWS = GrassClumpNormal(input.positionOS.xyz, height);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 GrassFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(tex.a * _BaseColor.a - _Cutoff);
                GrassDistanceClip(input.positionWS, input.positionCS);

                float height = saturate((input.uv.y - _BaseMap_ST.w) / max(_BaseMap_ST.y, 1e-4));

                // Grass colour: tint, desaturate, patch variation, slight pull toward the ground colour.
                half3 grass = tex.rgb * _BaseColor.rgb;
                half lum = dot(grass, half3(0.299, 0.587, 0.114));
                grass = lerp(lum.xxx, grass, _Saturation);
                grass *= input.variation.rgb * input.variation.a;
                grass = lerp(grass, input.groundColor, _TerrainTintAll);

                // Root takes the ground colour and fades into the grass toward the tip.
                half rootMix = smoothstep(0.0, 1.0, saturate(height / _BlendHeight));
                half3 albedo = lerp(grass, lerp(input.groundColor, grass, rootMix), _TerrainBlend);

                // Darker roots.
                albedo *= lerp(_RootDarkness, 1.0, smoothstep(0.0, 1.0, saturate(height / _AOHeight)));

                // Normals bent toward up so the grass shades like the ground.
                half3 meshNormal = normalize(input.normalWS) * (IS_FRONT_VFACE(face, 1.0, -1.0));
                half3 normalWS = normalize(lerp(meshNormal, half3(0, 1, 0), _NormalUp));
            #ifdef _CLUMP_SHADING
                normalWS = normalize(input.clumpNormalWS);
            #endif

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = 0.0;
                surfaceData.specular = half3(0, 0, 0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.occlusion = 1.0;

            #ifdef _CLUMP_SHADING
                half4 color = half4(GrassClumpLighting(inputData, surfaceData), 1.0h);
            #else
                half4 color = UniversalFragmentPBR(inputData, surfaceData);
            #endif

                // Light coming through the blades when looking toward the moon or sun.
                Light mainLight = GetMainLight(inputData.shadowCoord);
                half back = pow(saturate(dot(inputData.viewDirectionWS, -mainLight.direction)), 4.0);
                color.rgb += albedo * mainLight.color * (mainLight.shadowAttenuation * mainLight.distanceAttenuation)
                           * back * _Translucency * height;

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
            #pragma vertex GrassShadowVert
            #pragma fragment GrassShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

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
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings GrassShadowVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = GrassWindPosition(TransformObjectToWorld(GrassObjectPosition(input.positionOS.xyz)), saturate(input.uv.y));
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                output.positionWS = positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 GrassShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(GrassAlpha(input.uv) - _Cutoff);
                GrassDistanceClip(input.positionWS, input.positionCS);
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
            #pragma vertex GrassDepthVert
            #pragma fragment GrassDepthFrag
            #pragma multi_compile_instancing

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
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GrassDepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = GrassWindPosition(TransformObjectToWorld(GrassObjectPosition(input.positionOS.xyz)), saturate(input.uv.y));
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half GrassDepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(GrassAlpha(input.uv) - _Cutoff);
                GrassDistanceClip(input.positionWS, input.positionCS);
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
            #pragma vertex GrassDepthNormalsVert
            #pragma fragment GrassDepthNormalsFrag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _CLUMP_SHADING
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
                float3 positionWS : TEXCOORD1;
                half3 normalWS    : TEXCOORD2;
                half3 clumpNormalWS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GrassDepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = GrassWindPosition(TransformObjectToWorld(GrassObjectPosition(input.positionOS.xyz)), saturate(input.uv.y));
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.clumpNormalWS = GrassClumpNormal(input.positionOS.xyz, saturate(input.uv.y));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            void GrassDepthNormalsFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC
                , out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(GrassAlpha(input.uv) - _Cutoff);
                GrassDistanceClip(input.positionWS, input.positionCS);

                half3 meshNormal = normalize(input.normalWS) * (IS_FRONT_VFACE(face, 1.0, -1.0));
                half3 normalWS = normalize(lerp(meshNormal, half3(0, 1, 0), _NormalUp));
            #ifdef _CLUMP_SHADING
                normalWS = normalize(input.clumpNormalWS);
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
