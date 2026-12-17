// Weathered metal for wrecks: base paint colour with object-space triplanar rust, dirt toward the
// bottom and a rough, faded finish. Works on models without useful UVs.
Shader "Sweep/Wreck"
{
    Properties
    {
        _BaseColor ("Paint", Color) = (0.5, 0.5, 0.5, 1)
        _RustMap ("Rust (RGB) mask (A)", 2D) = "white" {}
        _RustAmount ("Rust amount", Range(0, 1)) = 0.5
        _RustScale ("Rust scale", Float) = 0.6
        _DirtHeight ("Dirt height", Float) = 0.6
        _Smoothness ("Smoothness", Range(0, 1)) = 0.25
        _Metallic ("Metallic", Range(0, 1)) = 0.2
        // Needed by the Lit passes used below.
        _BaseMap ("Base", 2D) = "white" {}
        _Cutoff ("Cutoff", Float) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _RustMap_ST;
                float _RustAmount;
                float _RustScale;
                float _DirtHeight;
                float _Smoothness;
                float _Metallic;
                float4 _BaseMap_ST;
                float _Cutoff;
            CBUFFER_END

            TEXTURE2D(_RustMap);
            SAMPLER(sampler_RustMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 normalOS : TEXCOORD3;
                float fogCoord : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.fogCoord = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            float4 Triplanar(float3 p, float3 n)
            {
                float3 w = pow(abs(n), 4.0);
                w /= max(w.x + w.y + w.z, 1e-4);
                float4 x = SAMPLE_TEXTURE2D(_RustMap, sampler_RustMap, p.zy);
                float4 y = SAMPLE_TEXTURE2D(_RustMap, sampler_RustMap, p.xz);
                float4 z = SAMPLE_TEXTURE2D(_RustMap, sampler_RustMap, p.xy);
                return x * w.x + y * w.y + z * w.z;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 normalWS = normalize(input.normalWS);
                float3 objectScale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
                float3 p = input.positionOS * objectScale * _RustScale;
                float4 rust = Triplanar(p, normalize(input.normalOS));
                float4 detail = Triplanar(p * 4.3 + 0.37, normalize(input.normalOS));

                float height = input.positionOS.y * objectScale.y;
                float low = 1.0 - saturate(height / max(_DirtHeight, 0.01));
                // Patchy rust: mostly along the bottom and in blotches, the paint stays readable.
                float coverage = saturate((rust.a * 0.8 + detail.a * 0.25 + low * 0.45 - (1.1 - _RustAmount)) * 5.0);

                float3 paint = _BaseColor.rgb * lerp(0.78, 1.0, detail.r * 1.6);
                paint = lerp(paint, dot(paint, float3(0.3, 0.59, 0.11)).xxx, 0.3); // sun-faded
                float3 rustColour = lerp(rust.rgb * float3(0.8, 0.72, 0.7), dot(rust.rgb, float3(0.3, 0.59, 0.11)).xxx * 0.8, 0.3);
                float3 albedo = lerp(paint, rustColour, coverage);
                albedo *= lerp(1.0, 0.55, low * 0.8);
                albedo = lerp(albedo, float3(0.32, 0.27, 0.2), low * low * 0.45);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = lerp(_Metallic, 0.0, coverage);
                surface.smoothness = lerp(_Smoothness, 0.08, coverage);
                surface.occlusion = 1.0;
                surface.alpha = 1.0;
                surface.normalTS = float3(0, 0, 1);

                InputData data = (InputData)0;
                data.positionWS = input.positionWS;
                data.positionCS = input.positionCS;
                data.normalWS = normalWS;
                data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                data.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                data.fogCoord = input.fogCoord;
                data.bakedGI = SampleSH(normalWS);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                data.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(data, surface);
                color.rgb = MixFog(color.rgb, input.fogCoord);
                return color;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
