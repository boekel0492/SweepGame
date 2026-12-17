Shader "Sweep/Sky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.20, 0.45, 0.85, 1)
        _HorizonColor ("Horizon", Color) = (0.62, 0.78, 0.94, 1)
        _GroundColor ("Ground", Color) = (0.50, 0.58, 0.64, 1)
        _SunColor ("Sun", Color) = (1, 0.96, 0.86, 1)
        _SunDirection ("Sun Direction", Vector) = (0.3, 0.7, 0.4, 0)
        _SunSize ("Sun Size", Range(0.0005, 0.02)) = 0.0025
        _SunGlow ("Sun Glow", Range(0, 2)) = 0.6
        _CloudColor ("Cloud", Color) = (1, 1, 1, 1)
        _CloudShade ("Cloud Shade", Color) = (0.66, 0.72, 0.82, 1)
        _CloudCover ("Cloud Cover", Range(0, 1)) = 0.45
        _CloudSharpness ("Cloud Sharpness", Range(0.02, 0.5)) = 0.14
        _CloudScale ("Cloud Scale", Float) = 1.6
        _CloudSpeed ("Cloud Speed", Float) = 0.004
        _MoonDirection ("Moon Direction", Vector) = (-0.3, 0.5, -0.4, 0)
        _MoonColor ("Moon", Color) = (0.82, 0.86, 0.95, 1)
        _MoonSize ("Moon Size", Range(0.0002, 0.01)) = 0.0016
        _StarIntensity ("Stars", Range(0, 3)) = 0
        _StarRotation ("Star Rotation", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _SunColor;
                float4 _SunDirection;
                float _SunSize;
                float _SunGlow;
                half4 _CloudColor;
                half4 _CloudShade;
                float _CloudCover;
                float _CloudSharpness;
                float _CloudScale;
                float _CloudSpeed;
                float4 _MoonDirection;
                half4 _MoonColor;
                float _MoonSize;
                float _StarIntensity;
                float _StarRotation;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Hash3(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            // Sharp point stars on a rotating sphere, with a little twinkle.
            float Stars(float3 dir)
            {
                float s = sin(_StarRotation);
                float c = cos(_StarRotation);
                float3 d = float3(dir.x * c - dir.z * s, dir.y, dir.x * s + dir.z * c);
                float3 p = d * 220.0;
                float3 cell = floor(p);
                float h = Hash3(cell);
                if (h < 0.9935)
                {
                    return 0.0;
                }

                float3 center = cell + 0.5 + (float3(Hash3(cell + 3.1), Hash3(cell + 7.7), Hash3(cell + 11.3)) - 0.5) * 0.6;
                float dist = length(p - center);
                float brightness = saturate((h - 0.9935) / 0.0065);
                float twinkle = 0.75 + 0.25 * sin(_Time.y * (1.5 + h * 4.0) + h * 80.0);
                return smoothstep(0.32, 0.0, dist) * (0.35 + brightness * brightness * 1.6) * twinkle;
            }

            float Fbm(float2 p)
            {
                float value = 0.0;
                float amplitude = 0.5;
                for (int i = 0; i < 5; i++)
                {
                    value += Noise(p) * amplitude;
                    p = p * 2.03 + float2(17.1, 9.3);
                    amplitude *= 0.5;
                }

                return value;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.direction);
                float3 sun = normalize(_SunDirection.xyz);
                float up = dir.y;

                float horizon = pow(saturate(1.0 - max(up, 0.0)), 4.0);
                half3 sky = lerp(_ZenithColor.rgb, _HorizonColor.rgb, horizon);
                sky = lerp(sky, _GroundColor.rgb, saturate(-up * 6.0));

                float3 moon = normalize(_MoonDirection.xyz);
                if (up > 0.0 && _StarIntensity > 0.001)
                {
                    float starFade = smoothstep(0.02, 0.25, up);
                    sky += Stars(dir) * _StarIntensity * starFade;
                }

                float moonDot = saturate(dot(dir, moon));
                sky += _MoonColor.rgb * pow(moonDot, 60.0) * 0.12 * step(0.0, moon.y + 0.05);

                float sunDot = saturate(dot(dir, sun));
                float glow = pow(sunDot, 24.0) * _SunGlow + pow(sunDot, 4.0) * _SunGlow * 0.15;
                sky += _SunColor.rgb * glow;

                if (up > 0.0)
                {
                    float2 uv = dir.xz / (up + 0.12) * _CloudScale;
                    float2 drift = float2(_Time.y, _Time.y * 0.4) * _CloudSpeed;
                    float density = Fbm(uv + drift);
                    float detail = Fbm(uv * 2.7 - drift * 1.6);
                    density = density * 0.8 + detail * 0.2;
                    float threshold = 1.0 - _CloudCover;
                    float cloud = smoothstep(threshold * 0.72, threshold * 0.72 + _CloudSharpness, density * 0.95);
                    float shade = smoothstep(threshold * 0.72, threshold * 0.72 + 0.35, Fbm(uv + drift + sun.xz * 0.08));
                    half3 cloudColor = lerp(_CloudColor.rgb, _CloudShade.rgb, shade * 0.75);
                    cloudColor += _SunColor.rgb * pow(sunDot, 8.0) * 0.35;
                    cloudColor += _MoonColor.rgb * pow(moonDot, 12.0) * 0.08;
                    float fade = smoothstep(0.0, 0.18, up);
                    sky = lerp(sky, cloudColor, cloud * fade);
                }

                float disc = smoothstep(1.0 - _SunSize, 1.0 - _SunSize * 0.6, sunDot) * step(-0.02, sun.y);
                sky = lerp(sky, _SunColor.rgb * 3.0, disc);

                // Moon disc with faint maria; hidden by thick cloud through the sky term above.
                float moonDisc = smoothstep(1.0 - _MoonSize, 1.0 - _MoonSize * 0.8, moonDot) * step(-0.02, moon.y);
                float maria = Noise(dir.xz * 900.0 + dir.y * 300.0) * 0.35 + Noise(dir.xz * 2300.0) * 0.15;
                sky = lerp(sky, _MoonColor.rgb * (1.25 - maria), moonDisc * saturate(_StarIntensity + 0.25));
                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
