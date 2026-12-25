Shader "Sweep/Stoom"
{
    // Zachte stoom- en rookpluimen (deeltjes): ruis in een rond vlekje, belicht door zon en omgeving.
    Properties
    {
        _Noise ("Ruis", 2D) = "gray" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float n = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, input.uv * 0.45 + input.color.a * 0.3).r;
                float n2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, input.uv * 1.1 - 0.2).g;
                float blob = saturate(1.0 - length(p));
                float alpha = smoothstep(0.0, 0.75, blob * (0.55 + n * 0.9) + (n2 - 0.5) * 0.35 * blob);

                float depth = input.positionCS.w;
                float scene = LinearEyeDepth(LoadSceneDepth(uint2(input.positionCS.xy)), _ZBufferParams);
                alpha *= saturate((scene - depth) * 0.35);

                Light light = GetMainLight();
                float shade = 0.72 + 0.28 * saturate(p.y * 0.5 + 0.5 + (n - 0.5) * 0.6);
                float3 lit = SampleSH(float3(0, 1, 0)) * 1.15 + light.color * saturate(light.direction.y * 0.6 + 0.3) * 0.6;
                float3 color = input.color.rgb * lit * shade;
                color = MixFog(color, ComputeFogFactorZ0ToFar(max(depth - _ProjectionParams.y, 0.0)));
                return half4(color, alpha * input.color.a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
