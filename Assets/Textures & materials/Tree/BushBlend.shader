// Lostlight bushes shaded like the grass (URP 17, Unity 6.3, Forward+). Owner, 2026-12-10: the bushes were too
// bright; shade them the way "Lostlight/Grass Blend" shades the grass:
//   - the bottom of the bush takes the colour of the terrain under it (the same baked map as the grass,
//     Lostlight > Map > Bake Grass Terrain Colors), fading to the leaf colour higher up,
//   - darker bottom (fake ambient occlusion), lower saturation and brightness,
//   - normals bent toward world up, so the bush is lit more like the ground around it,
//   - a little light through the leaves when looking toward the sun or moon (as the grass).
// Height in the bush: world height above the renderer's pivot, divided by the object's scale, from _BaseOffset
// (the mesh bottom) over _BushHeight. Lostlight > Graphics > Bushes: Shaded measures both from the meshes.
// No wind and no distance fade: the original bush materials (URP Lit) had neither.
Shader "Lostlight/Bush Blend"
{
    Properties
    {
        [Header(Leaves)]
        [MainTexture] _BaseMap ("Leaf Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _Saturation ("Saturation", Range(0, 1.5)) = 0.7
        _Brightness ("Brightness", Range(0, 1.5)) = 0.8
        _Smoothness ("Smoothness", Range(0, 1)) = 0.06

        [Header(Bush Height (unscaled metres from the pivot))]
        _BaseOffset ("Bush Bottom (m from pivot)", Float) = 0
        _BushHeight ("Bush Height (m)", Float) = 1.5

        [Header(Blend With Terrain)]
        [NoScaleOffset] _TerrainColorMap ("Terrain Color Map (baked)", 2D) = "gray" {}
        _TerrainColorRect ("Terrain Map Rect (minX, minZ, 1/sizeX, 1/sizeZ)", Vector) = (0, 0, 0.001, 0.001)
        [Toggle] _HasTerrainMap ("Use Terrain Color Map", Float) = 0
        _RootColor ("Root Color (if no map)", Color) = (0.22, 0.2, 0.14, 1)
        _TerrainTint ("Terrain Color Multiplier", Color) = (1, 1, 1, 1)
        _BlendHeight ("Root Blend Height (0-1 of bush)", Range(0.01, 1)) = 0.35
        _TerrainBlend ("Root Blend Strength", Range(0, 1)) = 0.8
        _TerrainTintAll ("Tint Whole Bush Toward Terrain", Range(0, 1)) = 0.15

        [Header(Bottom Darkening)]
        _RootDarkness ("Bottom Brightness", Range(0, 1)) = 0.5
        _AOHeight ("Darkening Height (0-1 of bush)", Range(0.01, 1)) = 0.6

        [Header(Lighting)]
        _NormalUp ("Normals Toward Up", Range(0, 1)) = 0.6
        _Translucency ("Back-Light Translucency", Range(0, 2)) = 0.3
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
            half _Brightness;
            half _Smoothness;
            float _BaseOffset;
            float _BushHeight;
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
        CBUFFER_END

        // 0 at the bottom of the bush, 1 at the top. Uses world up, so it works for meshes imported Z-up.
        float BushHeight01(float3 positionWS)
        {
            float3 pivotWS = GetObjectToWorldMatrix()._m03_m13_m23;
            float scale = max(length(GetObjectToWorldMatrix()._m00_m10_m20), 1e-4);
            float metres = (positionWS.y - pivotWS.y) / scale;
            return saturate((metres - _BaseOffset) / max(_BushHeight, 0.01));
        }

        half BushAlpha(float2 uv)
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
            #pragma vertex BushVert
            #pragma fragment BushFrag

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
                float4 positionCS   : SV_POSITION;
                float2 uv           : TEXCOORD0;
                float3 positionWS   : TEXCOORD1;
                half3 normalWS      : TEXCOORD2;
                half3 groundColor   : TEXCOORD3;
                half height         : TEXCOORD4;
                half fogFactor      : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings BushVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionWS = pos.positionWS;
                output.positionCS = pos.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.height = BushHeight01(pos.positionWS);
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);

                // Ground colour under the bush (at its pivot, so the whole bush gets one colour).
                half3 ground = _RootColor.rgb;
                if (_HasTerrainMap > 0.5)
                {
                    float3 pivotWS = GetObjectToWorldMatrix()._m03_m13_m23;
                    float2 mapUV = saturate((pivotWS.xz - _TerrainColorRect.xy) * _TerrainColorRect.zw);
                    ground = SAMPLE_TEXTURE2D_LOD(_TerrainColorMap, sampler_TerrainColorMap, mapUV, 0).rgb;
                }
                output.groundColor = ground * _TerrainTint.rgb;
                return output;
            }

            half4 BushFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(tex.a * _BaseColor.a - _Cutoff);

                half height = input.height;

                // Leaf colour: tint, desaturate, darken, slight pull toward the ground colour.
                half3 leaf = tex.rgb * _BaseColor.rgb;
                half lum = dot(leaf, half3(0.299, 0.587, 0.114));
                leaf = lerp(lum.xxx, leaf, _Saturation) * _Brightness;
                leaf = lerp(leaf, input.groundColor, _TerrainTintAll);

                // Bottom takes the ground colour and fades into the leaves higher up.
                half rootMix = smoothstep(0.0, 1.0, saturate(height / _BlendHeight));
                half3 albedo = lerp(leaf, lerp(input.groundColor, leaf, rootMix), _TerrainBlend);

                // Darker bottom.
                albedo *= lerp(_RootDarkness, 1.0, smoothstep(0.0, 1.0, saturate(height / _AOHeight)));

                // Normals bent toward up so the bush shades more like the ground.
                half3 meshNormal = normalize(input.normalWS) * (IS_FRONT_VFACE(face, 1.0, -1.0));
                half3 normalWS = normalize(lerp(meshNormal, half3(0, 1, 0), _NormalUp));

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

                half4 color = UniversalFragmentPBR(inputData, surfaceData);

                // Light coming through the leaves when looking toward the moon or sun (as the grass).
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
            #pragma vertex BushShadowVert
            #pragma fragment BushShadowFrag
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings BushShadowVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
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

            half4 BushShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(BushAlpha(input.uv) - _Cutoff);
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
            #pragma vertex BushDepthVert
            #pragma fragment BushDepthFrag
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings BushDepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half BushDepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(BushAlpha(input.uv) - _Cutoff);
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
            #pragma vertex BushDepthNormalsVert
            #pragma fragment BushDepthNormalsFrag
            #pragma multi_compile_instancing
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

            Varyings BushDepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            void BushDepthNormalsFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC
                , out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(BushAlpha(input.uv) - _Cutoff);
                half3 meshNormal = normalize(input.normalWS) * (IS_FRONT_VFACE(face, 1.0, -1.0));
                half3 normalWS = normalize(lerp(meshNormal, half3(0, 1, 0), _NormalUp));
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
