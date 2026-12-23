Shader "Coldfall/ZombieFungalLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Cloth / Skin Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Tint", Color) = (0.44, 0.42, 0.39, 1.0)
        _SporeMap("Fungal Spore Crust Map", 2D) = "gray" {}
        _SporeColor("Fungal Spore Colour (#9FB08A)", Color) = (0.624, 0.690, 0.541, 1.0)
        _FungalGrowth("Fungal Growth (0 Fresh - 1 Sporing)", Range(0.0, 1.0)) = 0.45
        _FrostStiffness("Frost Stiffness Rime", Range(0.0, 1.0)) = 0.0
        _BloodStain("Blood Stain (#7A2B22)", Range(0.0, 1.0)) = 0.15
        _Smoothness("Smoothness", Range(0.0, 0.7)) = 0.14
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_SporeMap);
            SAMPLER(sampler_SporeMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _SporeMap_ST;
                half4 _BaseColor;
                half4 _SporeColor;
                half _FungalGrowth;
                half _FrostStiffness;
                half _BloodStain;
                half _Smoothness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 vertexColor : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.vertexColor = input.color;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half3 normalWS = normalize(input.normalWS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                half3 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                half sporeNoise = SAMPLE_TEXTURE2D(_SporeMap, sampler_SporeMap, input.uv * 2.5f).r;

                // Patchy fungal colonies: cloth stays readable underneath moderate growth while
                // head/shoulders and Bloated bodies crust over with #9FB08A spores.
                half headBias = lerp(0.55h, 1.30h, input.vertexColor.g);
                half colony = smoothstep(1.05h - _FungalGrowth * headBias, 1.25h - _FungalGrowth * headBias, sporeNoise * 1.45h);
                half growthMask = saturate(colony * _FungalGrowth * 1.15h);
                half3 albedo = lerp(baseTex, _SporeColor.rgb * lerp(0.72h, 1.05h, sporeNoise), growthMask);

                // Subtle dried blood (#7A2B22) around cuffs and chest (encoded in vertex colour B).
                half3 driedBlood = half3(0.478h, 0.169h, 0.133h);
                half bloodMask = saturate(_BloodStain * input.vertexColor.b * sporeNoise * 1.5h);
                albedo = lerp(albedo, driedBlood, bloodMask);

                // Stiffened rime (#5E6E78 grey ice) below -15 degC or in a blizzard (docs/04, 4.2).
                half rim = 1.0h - saturate(dot(normalWS, viewDirWS));
                half frostMask = saturate(_FrostStiffness * (0.35h + rim * 0.55h + saturate(normalWS.y) * 0.25h));
                half3 greyIce = half3(0.369h, 0.431h, 0.471h);
                albedo = lerp(albedo, greyIce, frostMask * 0.65h);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = saturate(dot(normalWS, mainLight.direction));
                half atten = mainLight.distanceAttenuation * mainLight.shadowAttenuation;

                half3 ambient = SampleSH(normalWS);
                half3 lit = albedo * (ambient + mainLight.color * (ndotl * atten));

                #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                LIGHT_LOOP_BEGIN(lightCount)
                    Light addLight = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
                    half addNdotL = saturate(dot(normalWS, addLight.direction));
                    half addAtten = addLight.distanceAttenuation * addLight.shadowAttenuation;
                    lit += albedo * addLight.color * (addNdotL * addAtten);
                LIGHT_LOOP_END
                #endif

                lit = MixFog(lit, input.fogFactor);
                return half4(lit, 1.0h);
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
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
}
