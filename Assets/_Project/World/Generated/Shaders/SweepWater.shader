// Water for the sea, lakes and rivers: refraction of what lies below, depth-based colour and
// absorption, two scrolling normal maps, sky reflection with fresnel, sun glints and a soft shoreline.
// Rivers use the mesh UV (x across in metres, y downstream in metres) so the ripples flow downstream;
// the sea and lakes use world-space UVs with a slow drift.
Shader "Sweep/Water"
{
    Properties
    {
        _NormalMap ("Normal map", 2D) = "bump" {}
        _ShallowColor ("Shallow tint", Color) = (0.72, 0.84, 0.80, 1)
        _DeepColor ("Deep colour", Color) = (0.05, 0.16, 0.18, 1)
        _DepthDistance ("Visibility (m)", Float) = 2.5
        _Tiling ("Ripple size", Float) = 0.12
        _NormalStrength ("Ripple strength", Range(0, 2)) = 0.6
        _FlowSpeed ("Flow speed", Float) = 0.0
        _DriftSpeed ("Drift speed", Float) = 0.03
        _WorldUV ("World UV (1) or mesh UV (0)", Float) = 1
        _Refraction ("Refraction", Range(0, 0.1)) = 0.03
        _Smoothness ("Smoothness", Range(0, 1)) = 0.93
        _ShoreFade ("Shore fade (m)", Float) = 0.35
        _FoamColor ("Foam", Color) = (0.85, 0.88, 0.86, 1)
        _FoamAmount ("Foam amount", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _NormalMap_ST;
                float4 _ShallowColor;
                float4 _DeepColor;
                float _DepthDistance;
                float _Tiling;
                float _NormalStrength;
                float _FlowSpeed;
                float _DriftSpeed;
                float _WorldUV;
                float _Refraction;
                float _Smoothness;
                float _ShoreFade;
                float4 _FoamColor;
                float _FoamAmount;
            CBUFFER_END

            float4 _SweepSkyTint;

            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.uv = input.uv;
                output.screenPos = ComputeScreenPos(positions.positionCS);
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            float3 SampleRipple(float2 uv)
            {
                float3 n = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv));
                return n;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float2 baseUV = lerp(input.uv, input.positionWS.xz, step(0.5, _WorldUV)) * _Tiling;
                float2 flow = float2(0, _FlowSpeed * _Tiling);
                float2 drift = float2(_DriftSpeed, _DriftSpeed * 0.6) * _Tiling;
                float3 n1 = SampleRipple(baseUV - flow * t + drift * t);
                float3 n2 = SampleRipple(baseUV * 1.73 + float2(0.37, 0.11) - flow * 1.35 * t - drift.yx * 1.4 * t);
                float3 n3 = SampleRipple(baseUV * 0.31 + float2(0.71, 0.53) - flow * 0.6 * t + drift * 0.5 * t);
                float2 slope = (n1.xy + n2.xy * 0.7 + n3.xy * 0.8) * _NormalStrength;
                float3 normalWS = normalize(float3(slope.x, 1.0, slope.y));

                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float surfaceDepth = input.screenPos.w;
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float thickness = max(0, sceneDepth - surfaceDepth);

                // Refract, but never pick up something that is in front of the water.
                float2 offset = slope * _Refraction * saturate(thickness * 0.5);
                float2 refractUV = screenUV + offset;
                float refractedDepth = LinearEyeDepth(SampleSceneDepth(refractUV), _ZBufferParams);
                if (refractedDepth < surfaceDepth)
                {
                    refractUV = screenUV;
                    refractedDepth = sceneDepth;
                }

                float refractedThickness = max(0, refractedDepth - surfaceDepth);
                float3 below = SampleSceneColor(refractUV);

                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                // Approximate the vertical water column from the view ray length.
                float column = refractedThickness * saturate(abs(viewDir.y) + 0.15);
                float absorb = exp(-column / max(0.05, _DepthDistance));
                float scatter = exp(-refractedThickness / max(0.05, _DepthDistance * 3.0));

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float3 ambient = SampleSH(float3(0, 1, 0));
                float3 deep = _DeepColor.rgb * (ambient + light.color * saturate(light.direction.y) * 0.55 * light.shadowAttenuation);
                float3 water = lerp(deep, below * _ShallowColor.rgb, absorb * 0.85 + scatter * 0.15);

                float ndv = saturate(dot(normalWS, viewDir));
                float fresnel = 0.02 + 0.98 * pow(1.0 - ndv, 5.0);
                float perceptualRoughness = 1.0 - _Smoothness;
                float3 reflected = GlossyEnvironmentReflection(reflect(-viewDir, normalWS), perceptualRoughness, 1.0);
                // The reflection cubemap is baked from the day sky; the day/night cycle supplies a tint (alpha 1 when set).
                reflected *= _SweepSkyTint.a > 0.5 ? _SweepSkyTint.rgb : float3(1, 1, 1);
                float3 color = lerp(water, reflected, saturate(fresnel));

                float3 halfDir = normalize(light.direction + viewDir);
                float glint = pow(saturate(dot(normalWS, halfDir)), 420.0) * 6.0 + pow(saturate(dot(normalWS, halfDir)), 60.0) * 0.25;
                color += light.color * glint * light.shadowAttenuation * light.distanceAttenuation;

                // Foam where the water gets shallow against the bank (rivers get a little more).
                float edge = 1.0 - saturate(thickness / 0.9);
                float foamNoise = saturate(n2.x * 0.5 + n1.y * 0.5 + 0.5);
                float foam = saturate(edge * edge * (foamNoise * 1.4 - 0.25)) * _FoamAmount;
                color = lerp(color, _FoamColor.rgb * (ambient + light.color * 0.6), foam);

                float alpha = saturate(thickness / max(0.01, _ShoreFade));
                // Per pixel: the sea is made of triangles kilometres long, so fog per vertex shows as hard bands.
                color = MixFog(color, ComputeFogFactorZ0ToFar(max(surfaceDepth - _ProjectionParams.y, 0.0)));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
