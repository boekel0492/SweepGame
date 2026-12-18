// Placement preview for building pieces: a see-through hologram in the given colour (green = can build,
// red = can't), brighter at grazing angles, with faint horizontal scan lines in world space.
Shader "Sweep/BuildGhost"
{
    Properties
    {
        _Color ("Colour", Color) = (0.35, 0.85, 0.45, 0.35)
        _Rim ("Rim strength", Range(0, 2)) = 1.1
        _Lines ("Scan lines per metre", Float) = 7
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Rim;
                float _Lines;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
                float rim = pow(1.0 - saturate(abs(dot(normal, view))), 2.0) * _Rim;
                float lines = smoothstep(0.85, 1.0, frac(input.positionWS.y * _Lines + _Time.y * 0.4)) * 0.35;
                float light = 0.55 + 0.45 * saturate(dot(normal, normalize(float3(0.3, 0.9, 0.2))));
                float alpha = saturate(_Color.a * (0.75 + rim + lines));
                return half4(_Color.rgb * (light + rim * 0.8 + lines), alpha);
            }
            ENDHLSL
        }
    }
}
