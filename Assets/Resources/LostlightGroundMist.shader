// Ground mist sheets for GroundMist (Assets/Scripts/Atmosphere/GroundMist.cs). URP, transparent, no shadows.
// Lit by the ambient light, the main light (moon or sun) and the additional lights (the flashlight, with its cookie),
// soft where it meets surfaces and near the camera, and faded into Unity's distance fog.
// In Resources so it is included in builds (loaded with Resources.Load, as the night sky shader is).
Shader "Lostlight/GroundMist"
{
    Properties
    {
        _MainTex ("Mist texture", 2D) = "white" {}
        _Color ("Colour and opacity", Color) = (0.62, 0.68, 0.72, 0.14)
        _AmbientGain ("Ambient light", Float) = 1
        _MainLightGain ("Moon or sun", Float) = 0.5
        _BeamGain ("Flashlight and other lights", Float) = 0.015
        _BeamMax ("Flashlight limit", Float) = 1.2
        _SoftDistance ("Soft edge on surfaces (m)", Float) = 1.5
        _CameraFadeNear ("Camera fade start (m)", Float) = 0.8
        _CameraFadeFar ("Camera fade end (m)", Float) = 4
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "GroundMist"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float _AmbientGain;
                float _MainLightGain;
                float _BeamGain;
                float _BeamMax;
                float _SoftDistance;
                float _CameraFadeNear;
                float _CameraFadeFar;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float3 positionWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.screenPos = ComputeScreenPos(p.positionCS);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half alpha = tex.a * _Color.a * i.color.a;

                // Soft where the sheet meets the ground or a trunk, and faded close to the camera.
                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float fragEye = i.screenPos.w;
                alpha *= saturate((sceneEye - fragEye) / max(_SoftDistance, 0.001));
                alpha *= saturate((fragEye - _CameraFadeNear) / max(_CameraFadeFar - _CameraFadeNear, 0.001));
                clip(alpha - 0.002);

                // Light: ambient from above, the main light unshadowed (mist is diffuse), then the other lights.
                half3 light = SampleSH(half3(0, 1, 0)) * _AmbientGain;
                Light mainLight = GetMainLight();
                light += mainLight.color * _MainLightGain;

                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.positionWS;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    half3 beam = 0;
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                        beam += l.color * l.distanceAttenuation;
                    LIGHT_LOOP_END
                    light += min(beam * _BeamGain, (half3)_BeamMax);
                #endif

                half3 col = _Color.rgb * i.color.rgb * light;
                col = MixFog(col, InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
