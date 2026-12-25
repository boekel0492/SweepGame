// Verweerd industrieel materiaal voor grote gebouwen (Blackwater): beton, baksteen, staal en verf.
// Lagen bovenop de basistextuur, in objectruimte zodat ze over losse onderdelen doorlopen: grote kleurverschillen,
// vuil, verticale druipsporen en een laag eronder (roest of kaal beton) die door de verf heen komt.
// Binnen een gebouw (_InsideMin/_InsideMax, ingevuld per plek door de code) valt minder hemellicht.
Shader "Sweep/Industrie"
{
    Properties
    {
        _BaseMap ("Basis", 2D) = "white" {}
        [Normal] _BumpMap ("Normaal", 2D) = "bump" {}
        _UnderMap ("Laag eronder", 2D) = "white" {}
        _Noise ("Ruis (grof, fijn, streep, vlek)", 2D) = "gray" {}
        _Tint ("Tint (lineair)", Vector) = (1, 1, 1, 1)
        _UnderTint ("Tint laag eronder (lineair)", Vector) = (1, 1, 1, 1)
        _Paint ("Is verf", Range(0, 1)) = 0
        _Lum ("Gemiddelde helderheid basis", Float) = 0.25
        _BumpScale ("Normaal sterkte", Float) = 1
        _Smoothness ("Gladheid", Range(0, 1)) = 0.3
        _Metallic ("Metaal", Range(0, 1)) = 0
        _Amount ("Roest of afbladdering", Range(0, 0.4)) = 0.05
        _Streak ("Druipsporen", Range(0, 1)) = 0.4
        _Macro ("Kleurverschil", Range(0, 1)) = 0.3
        _Dirt ("Vuil", Range(0, 1)) = 0.5
        _Wet ("Plassen", Range(0, 1)) = 0
        _InsideMin ("Binnen min", Vector) = (0, 0, 0, 0)
        _InsideMax ("Binnen max", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _Tint;
            float4 _UnderTint;
            float4 _InsideMin;
            float4 _InsideMax;
            float _Paint;
            float _Lum;
            float _BumpScale;
            float _Smoothness;
            float _Metallic;
            float _Amount;
            float _Streak;
            float _Macro;
            float _Dirt;
            float _Wet;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_UnderMap); SAMPLER(sampler_UnderMap);
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 _SweepSkyTint; // globaal, van DayNightCycle

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                float3 normalOS : TEXCOORD4;
                float3 uvFog : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = normal.normalWS;
                output.tangentWS = float4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.uvFog = float3(input.uv, ComputeFogFactor(position.positionCS.z));
                return output;
            }

            // Hoeveel hemellicht hier nog komt: 1 buiten, omlaag naar het midden van het gebouw en in de kelder.
            float SkyShare(float3 p)
            {
                if (_InsideMax.w < 0.5)
                {
                    return 1.0;
                }

                if (_InsideMax.w > 1.5)
                {
                    return 0.45; // los onderdeel (deurblad): kan binnen en buiten staan
                }

                float2 toEdge = min(p.xz - _InsideMin.xz, _InsideMax.xz - p.xz);
                float depth = min(min(toEdge.x, toEdge.y), _InsideMax.y - p.y);
                float inside = smoothstep(0.03, 6.0, depth) * step(0.0, p.y + 0.4);
                float cellar = smoothstep(-0.3, -2.2, p.y);
                return lerp(lerp(1.0, 0.3, inside), 0.1, cellar);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                // Met SSAO aan is de diepte van dit beeld al bekend. Ligt er iets voor deze pixel (een muur, een vloer),
                // dan wordt hij toch overschreven: sla al het rekenwerk over.
                #if defined(_SCREEN_SPACE_OCCLUSION)
                float nearest = LinearEyeDepth(LoadSceneDepth(uint2(input.positionCS.xy)), _ZBufferParams);
                UNITY_BRANCH
                if (nearest < input.positionCS.w * 0.99 - 0.05)
                {
                    return half4(0.0, 0.0, 0.0, 1.0);
                }
                #endif

                float2 uv = input.uvFog.xy;
                float3 p = input.positionOS;
                float3 n = normalize(input.normalOS);
                float upright = 1.0 - smoothstep(0.35, 0.7, abs(n.y));
                // Vlak waar de ruis op ligt: muren op (langs, hoogte), vloeren op (x, z).
                float2 along = abs(n.y) > 0.6 ? p.xz : float2(abs(n.x) > abs(n.z) ? p.z : p.x, p.y);

                float4 wide = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, along * 0.043 + p.zx * 0.011);
                float4 mid = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, along * 0.21 + 0.37);
                float4 fine = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, along * 0.9 + 0.11);

                float3 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                float grey = dot(base, float3(0.3, 0.59, 0.11)) / _Lum;
                float3 albedo = _Tint.rgb * lerp(base, (grey * 0.55 + 0.45).xxx, _Paint);

                float tone = lerp(1.0 - _Macro, 1.0 + _Macro * 0.6, wide.r);
                albedo *= float3(tone, tone, pow(abs(tone), 1.25));
                albedo *= lerp(1.0, float3(0.42, 0.38, 0.31), smoothstep(0.5, 0.85, mid.a) * _Dirt * 0.8);

                float smoothness = _Smoothness * lerp(0.75, 1.15, fine.g);
                float run = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, float2(along.x * 0.17, along.y * 0.012)).b;
                float drip = smoothstep(0.55, 0.86, run) * smoothstep(0.3, 0.65, wide.a) * upright * _Streak;
                float3 dripColour = lerp(float3(0.045, 0.04, 0.032), float3(0.07, 0.036, 0.02), _Paint);
                albedo = lerp(albedo, dripColour, drip * 0.8);

                float pattern = mid.r * 0.45 + fine.g * 0.3 + wide.a * 0.25 + drip * 0.06;
                float edge = 0.80 - _Amount * 1.6;
                float bare = _Amount > 0.001 ? smoothstep(edge, edge + 0.025, pattern) : 0.0;
                float3 under = SAMPLE_TEXTURE2D(_UnderMap, sampler_UnderMap, uv).rgb * _UnderTint.rgb;
                albedo = lerp(albedo, albedo * 0.55, _Amount > 0.001 ? smoothstep(edge - 0.06, edge, pattern) * 0.6 : 0.0);
                albedo = lerp(albedo, under, bare);
                smoothness = lerp(smoothness, 0.1, bare);
                float metallic = _Metallic * (1.0 - bare);

                // Plassen met een rafelige rand en een natte zoom eromheen, zodat het geen uitgeknipte vlekken zijn.
                float lying = _Wet > 0.001 ? smoothstep(0.7, 0.95, n.y) : 0.0;
                float level = wide.r + (_Wet - 0.3) * 0.2 + (mid.g - 0.5) * 0.07 + (fine.g - 0.5) * 0.05;
                float damp = smoothstep(0.54, 0.655, level) * lying;
                float puddle = smoothstep(0.645, 0.7, level) * lying;
                albedo *= lerp(1.0, 0.5, damp);
                albedo = lerp(albedo, albedo * 0.6 + float3(0.006, 0.006, 0.005), puddle);
                smoothness = lerp(lerp(smoothness, 0.4, damp * 0.6), 0.9, puddle);

                float3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale * (1.0 - puddle) * (1.0 - bare * 0.5));
                float3 normalWS = normalize(input.normalWS);
                float3 tangentWS = normalize(input.tangentWS.xyz);
                float3 bitangentWS = cross(normalWS, tangentWS) * input.tangentWS.w;
                normalWS = normalize(normalTS.x * tangentWS + normalTS.y * bitangentWS + normalTS.z * normalWS);

                float sky = SkyShare(p);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = saturate(albedo);
                surface.metallic = metallic;
                surface.smoothness = saturate(smoothness);
                surface.occlusion = sky * lerp(lerp(1.0, 0.6, damp), 0.2, puddle); // troebel water: niet de volle lucht erin
                surface.alpha = 1.0;
                surface.normalTS = normalTS;

                InputData data = (InputData)0;
                data.positionWS = input.positionWS;
                data.positionCS = input.positionCS;
                data.normalWS = normalWS;
                data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                data.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                data.fogCoord = input.uvFog.z;
                data.bakedGI = SampleSH(normalWS);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                data.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(data, surface);

                // De spiegeling van de lucht is overdag gebakken. Net als bij het water kleurt de dag/nacht-cyclus hem bij;
                // zonder dit lichten plassen en blank staal 's nachts op.
                UNITY_BRANCH
                if (_SweepSkyTint.a > 0.5 && dot(_SweepSkyTint.rgb, float3(1, 1, 1)) < 2.97)
                {
                    BRDFData brdf;
                    InitializeBRDFData(surface, brdf);
                    float facing = saturate(dot(normalWS, data.viewDirectionWS));
                    float rim = Pow4(1.0 - facing);
                    float shade = min(surface.occlusion, GetScreenSpaceAmbientOcclusion(data.normalizedScreenSpaceUV).indirectAmbientOcclusion);
                    float3 mirror = GlossyEnvironmentReflection(reflect(-data.viewDirectionWS, normalWS), data.positionWS, brdf.perceptualRoughness, 1.0h, data.normalizedScreenSpaceUV);
                    color.rgb = max(0.0, color.rgb - mirror * EnvironmentBRDFSpecular(brdf, rim) * shade * (1.0 - saturate(_SweepSkyTint.rgb)));
                }

                color.rgb = MixFog(color.rgb, input.uvFog.z);
                return half4(color.rgb, 1.0);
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
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 ShadowVert(ShadowAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 direction = normalize(_LightPosition - positionWS);
                #else
                    float3 direction = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, direction)));
            }

            half4 ShadowFrag() : SV_Target
            {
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
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 DepthVert(DepthAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS.xyz);
            }

            half4 DepthFrag(float4 position : SV_POSITION) : SV_Target
            {
                return position.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex NormalVert
            #pragma fragment NormalFrag
            #pragma multi_compile_instancing

            struct NormalAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct NormalVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            NormalVaryings NormalVert(NormalAttributes input)
            {
                NormalVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 NormalFrag(NormalVaryings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
