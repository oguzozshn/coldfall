Shader "Coldfall/SeasonTrimLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Trim Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Base Tint", Color) = (0.55, 0.54, 0.50, 1.0)
        [HDR] _EmissionColor("Warm Accent Emission", Color) = (0, 0, 0, 1)
        _Smoothness("Smoothness", Range(0.0, 0.85)) = 0.16
        _SnowReceive("Snow Receive", Range(0.0, 1.0)) = 1.0
        [Normal] _BumpMap("Normal Map (triplanar only)", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0.0, 2.0)) = 1.0
        [Toggle] _Triplanar("Object-Space Metric Triplanar", Float) = 0
        _TileMetres("Triplanar Tile Size (m)", Float) = 2.0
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
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BumpMap_ST;
                half4 _BaseColor;
                half4 _EmissionColor;
                half _Smoothness;
                half _SnowReceive;
                half _BumpScale;
                half _Triplanar;
                float _TileMetres;
            CBUFFER_END

            // Global season and weather properties driven by WeatherAtmospherePresenter (docs/07, 7.4 & 7.6).
            float _SnowAmount;
            float _Wetness;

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
                float3 positionOSScaled : TEXCOORD5;
                float3 normalOS : TEXCOORD6;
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

                // Metric object-space coordinates so scaled boxes and imported meshes share one
                // texel density (docs/07, 7.7) and textures stay locked to moving objects.
                float3 objScale = float3(
                    length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x)),
                    length(float3(UNITY_MATRIX_M[0].y, UNITY_MATRIX_M[1].y, UNITY_MATRIX_M[2].y)),
                    length(float3(UNITY_MATRIX_M[0].z, UNITY_MATRIX_M[1].z, UNITY_MATRIX_M[2].z)));
                output.positionOSScaled = input.positionOS.xyz * objScale;
                output.normalOS = input.normalOS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half3 normalWS = normalize(input.normalWS);
                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                half4 texSample;
                if (_Triplanar > 0.5h)
                {
                    float3 p = input.positionOSScaled / max(_TileMetres, 0.01);
                    float3 nO = normalize(input.normalOS);
                    float3 w = pow(abs(nO), 4.0);
                    w /= max(w.x + w.y + w.z, 1e-4);

                    float2 uvX = p.zy;
                    float2 uvY = p.xz;
                    float2 uvZ = p.xy;
                    texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX) * w.x
                              + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY) * w.y
                              + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ) * w.z;

                    // Whiteout-blended triplanar normal mapping in object space.
                    half3 tnX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                    half3 tnY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                    half3 tnZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);
                    tnX = half3(tnX.xy + nO.zy, abs(tnX.z) * nO.x);
                    tnY = half3(tnY.xy + nO.xz, abs(tnY.z) * nO.y);
                    tnZ = half3(tnZ.xy + nO.xy, abs(tnZ.z) * nO.z);
                    float3 nOS = normalize(tnX.zyx * w.x + tnY.xzy * w.y + tnZ.xyz * w.z);
                    normalWS = normalize(TransformObjectToWorldNormal(nOS));
                }
                else
                {
                    texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                }

                half3 albedo = texSample.rgb * _BaseColor.rgb;

                // Wetness darkens porous materials slightly and raises specular smoothness.
                half wet = saturate(_Wetness);
                albedo *= lerp(1.0h, 0.80h, wet);
                half smoothness = saturate(_Smoothness + wet * 0.42h);

                // World-up snow accumulation masked by vertex colour R * _SnowReceive (docs/07, 7.4).
                half snowMask = saturate(normalWS.y * 1.35h - 0.25h) * _SnowReceive * input.vertexColor.r;
                half snowBlend = saturate(snowMask * saturate(_SnowAmount) * 1.35h);

                // Docs/07, 7.3: snow highlight #D7DEE4 in direct light, blue #3E4A5A in shadow.
                half3 snowHighlight = half3(0.843h, 0.871h, 0.894h);
                half3 snowShadow = half3(0.243h, 0.290h, 0.353h);
                albedo = lerp(albedo, snowHighlight, snowBlend);
                smoothness = lerp(smoothness, 0.22h, snowBlend);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = saturate(dot(normalWS, mainLight.direction));
                half atten = mainLight.distanceAttenuation * mainLight.shadowAttenuation;

                half3 ambient = SampleSH(normalWS);
                // Preserve the blue winter shadow rule when snow covers the surface.
                ambient = lerp(ambient, max(ambient, snowShadow), snowBlend * 0.65h);

                half3 lit = albedo * (ambient + mainLight.color * (ndotl * atten));

                // Specular highlight so wet wood, puddles and steel read clearly.
                half3 halfDir = normalize(mainLight.direction + viewDirWS);
                half specPower = exp2(4.0h + smoothness * 7.0h);
                half spec = pow(saturate(dot(normalWS, halfDir)), specPower) * smoothness * 0.35h;
                lit += mainLight.color * (spec * atten);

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

                lit += _EmissionColor.rgb;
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
