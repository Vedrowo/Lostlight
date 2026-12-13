// Night sky: procedural stars and a moon disk (Documentation/DAY_NIGHT_PLAN.md L4, D41).
// Drawn on a large sphere around the camera by SunlightControl, after the sky and the opaque world (so terrain and
// trees hide it), added on top of the procedural sky. No textures. URP.
// Dusk haze (2026-12-12): the same pass first lays a fog-coloured haze over the sky, thickest at the horizon, so the sky
// darkens with the fogged forest and mountains (premultiplied alpha: the stars and the moon are added on top).
Shader "Lostlight/NightSky"
{
    Properties
    {
        _Visibility ("Visibility (0 day, 1 night)", Range(0, 1)) = 1
        _StarDensity ("Star grid density", Float) = 150
        _StarAmount ("Share of grid cells with a star", Range(0, 0.2)) = 0.03
        _StarSize ("Star size (grid cells)", Range(0.05, 0.5)) = 0.28
        _StarBrightness ("Star brightness", Float) = 1.5
        _MoonDir ("Direction to the moon", Vector) = (0, 1, 0, 0)
        _MoonColor ("Moon colour", Color) = (0.92, 0.94, 1, 1)
        _MoonSize ("Moon radius (degrees)", Float) = 1.3
        _MoonBrightness ("Moon brightness", Float) = 2
        _MoonGlow ("Glow around the moon", Float) = 0.15
        _HazeColor ("Haze colour", Color) = (0, 0, 0, 1)
        _HazeHorizon ("Haze opacity at the horizon", Range(0, 1)) = 0
        _HazeZenith ("Haze opacity overhead", Range(0, 1)) = 0
        _HazeFalloff ("Haze falloff with height", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-450" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Skybox" }
        Pass
        {
            Name "NightSky"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Visibility, _StarDensity, _StarAmount, _StarSize, _StarBrightness;
                float _MoonSize, _MoonBrightness, _MoonGlow;
                float4 _MoonDir, _MoonColor;
                float4 _HazeColor;
                float _HazeHorizon, _HazeZenith, _HazeFalloff;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dirWS : TEXCOORD0; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 w = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(w);
                o.dirWS = w - _WorldSpaceCameraPos;
                return o;
            }

            float Hash31 (float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float3 Hash33 (float3 p)
            {
                p = float3(dot(p, float3(127.1, 311.7, 74.7)), dot(p, float3(269.5, 183.3, 246.1)), dot(p, float3(113.5, 271.9, 124.6)));
                return frac(sin(p) * 43758.5453);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 d = normalize(i.dirWS);

                // Stars: a 3D grid; a few cells hold a star at a random point. Faded near the horizon (haze).
                float3 p = d * _StarDensity;
                float3 cell = floor(p);
                float h = Hash31(cell);
                float star = 0;
                if (h < _StarAmount)
                {
                    float3 c = cell + 0.2 + 0.6 * Hash33(cell);
                    float r = length(p - c) / _StarSize;
                    float brightness = lerp(0.25, 1.0, frac(h * 37.13 / max(_StarAmount, 1e-4)));
                    float twinkle = 0.8 + 0.2 * sin(_Time.y * (1.0 + 2.5 * frac(h * 91.7)) + h * 80.0);
                    float s = saturate(1.0 - r);
                    star = brightness * twinkle * s * s;
                }
                float horizon = saturate(d.y * 4.0);

                // Moon: a soft-edged disk with a faint glow.
                float3 md = normalize(_MoonDir.xyz);
                float angle = degrees(acos(clamp(dot(d, md), -1.0, 1.0)));
                float disk = saturate((_MoonSize - angle) / max(_MoonSize * 0.1, 1e-3));
                float shade = 0.85 + 0.15 * saturate(1.0 - angle / _MoonSize);   // slightly brighter towards the middle
                float glow = _MoonGlow * exp(-angle / max(_MoonSize * 2.5, 1e-3));

                float3 col = star * _StarBrightness * horizon * (1.0 - disk)
                           + _MoonColor.rgb * (disk * shade * _MoonBrightness + glow);
                // Haze: horizon opacity below and at the horizon, towards the overhead opacity higher up.
                float haze = lerp(_HazeHorizon, _HazeZenith, pow(saturate(d.y), max(_HazeFalloff, 0.05)));
                return half4(col * _Visibility + _HazeColor.rgb * haze, haze);
            }
            ENDHLSL
        }
    }
}
