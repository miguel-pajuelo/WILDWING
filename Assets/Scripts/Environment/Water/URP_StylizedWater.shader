Shader "Wildwing/URP_StylizedWater"
{
    Properties
    {
        [Header(Water Colors)]
        _ShallowColor ("Shallow Color", Color) = (0.16, 0.58, 0.68, 0.65)
        _DeepColor ("Deep Color", Color) = (0.04, 0.20, 0.38, 0.90)
        _DepthDistance ("Depth Fade Distance", Float) = 8.0

        [Header(Shore Foam)]
        _FoamColor ("Foam Color", Color) = (0.95, 0.98, 1.0, 0.75)
        _FoamDistance ("Foam Shore Distance", Float) = 2.5

        [Header(Waves)]
        _WaveScale ("Wave Scale", Float) = 0.015
        _WaveSpeed ("Wave Speed (XY: Wave1, ZW: Wave2)", Vector) = (0.4, 0.25, -0.25, 0.35)
        _WaveStrength ("Wave Ripple Strength", Range(0.0, 1.0)) = 0.35

        [Header(Surface Properties)]
        _Smoothness ("Smoothness", Range(0.0, 1.0)) = 0.90
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.02
        _Translucency ("Sun Translucency", Range(0.0, 1.0)) = 0.4
    }

    SubShader
    {
        Tags 
        { 
            "RenderType" = "Transparent" 
            "Queue" = "Transparent" 
            "RenderPipeline" = "UniversalPipeline" 
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
                float4 tangentOS    : TANGENT;
                float2 uv           : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float3 positionWS   : TEXCOORD0;
                float3 normalWS     : TEXCOORD1;
                float4 screenPos    : TEXCOORD2;
                float3 viewDirWS    : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float4 _FoamColor;
                float4 _WaveSpeed;
                float _DepthDistance;
                float _FoamDistance;
                float _WaveScale;
                float _WaveStrength;
                float _Smoothness;
                float _Metallic;
                float _Translucency;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 0.0001);
                
                // Depth calculations
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float surfaceEyeDepth = input.screenPos.w;
                float depthDiff = max(0.0, sceneEyeDepth - surfaceEyeDepth);

                // Anti-moiré distance fade for wave normals
                float distToCam = length(input.positionWS - _WorldSpaceCameraPos);
                float distFade = 1.0 - saturate((distToCam - 200.0) / 800.0);

                // Gentle large-scale wave ripples (smooth frequencies, no high-pitch noise)
                float2 wuv1 = input.positionWS.xz * _WaveScale + _Time.y * _WaveSpeed.xy * 0.1;
                float2 wuv2 = input.positionWS.xz * (_WaveScale * 0.75) + _Time.y * _WaveSpeed.zw * 0.1;

                float wave1 = sin(wuv1.x * 3.1415 + wuv1.y * 2.0);
                float wave2 = cos(wuv2.x * 2.5 - wuv2.y * 3.1415);
                float waveCombined = (wave1 + wave2) * 0.5;

                half3 waveNormal = half3(
                    cos(wuv1.x * 3.1415) * 0.3 + sin(wuv2.x * 2.5) * 0.2,
                    1.0,
                    sin(wuv1.y * 2.0) * 0.3 - cos(wuv2.y * 3.1415) * 0.2
                );
                waveNormal = normalize(waveNormal);

                half3 worldNormal = normalize(lerp(input.normalWS, waveNormal, _WaveStrength * distFade));

                // Water color depth gradient
                float depthFactor = saturate(depthDiff / max(_DepthDistance, 0.1));
                half4 waterCol = lerp(_ShallowColor, _DeepColor, depthFactor);

                // Soft shore foam calculation
                float foamFactor = saturate(1.0 - (depthDiff / max(_FoamDistance, 0.01)));
                foamFactor = smoothstep(0.2, 0.95, foamFactor);

                waterCol.rgb = lerp(waterCol.rgb, _FoamColor.rgb, foamFactor * _FoamColor.a);
                waterCol.a = max(waterCol.a, foamFactor * 0.9);

                // URP Lighting
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 lightDir = normalize(mainLight.direction);
                half NdotL = saturate(dot(worldNormal, lightDir));

                // Specular reflection (Sun glint on waves)
                half3 halfDir = normalize(lightDir + input.viewDirWS);
                half NdotH = saturate(dot(worldNormal, halfDir));
                half spec = pow(NdotH, max(128.0 * _Smoothness, 1.0)) * _Smoothness * distFade;

                // Fresnel
                half NdotV = saturate(dot(worldNormal, input.viewDirWS));
                half fresnel = pow(1.0 - NdotV, 3.5);

                half3 finalColor = waterCol.rgb * (mainLight.color * (NdotL * 0.6 + 0.4));
                finalColor += mainLight.color * spec * (1.2 + _Translucency);
                finalColor += mainLight.color * fresnel * 0.35;

                return half4(finalColor, waterCol.a);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
