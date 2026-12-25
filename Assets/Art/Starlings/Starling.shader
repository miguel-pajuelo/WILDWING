// Estornino: oscuro, con un brillo morado y verde, y con las alas batiendo en el shader (no hay animación en la CPU).
Shader "Wildwing/Starling"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.1, 0.09, 0.12, 1)
        _SheenColor ("Brillo", Color) = (0.25, 0.32, 0.4, 1)
        _FlapSpeed ("Aletazos por segundo", Float) = 7
        _FlapHeight ("Recorrido de la punta del ala (m)", Float) = 0.42
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _SheenColor;
            float _FlapSpeed;
            float _FlapHeight;
        CBUFFER_END

        #if defined(UNITY_INSTANCING_ENABLED)
            #define INSTANCE(input) input.instanceID
        #else
            #define INSTANCE(input) 0
        #endif

        // Cada pájaro va a su ritmo y de vez en cuando planea. weight: 0 = cuerpo, 1 = punta del ala.
        float4 Flap(float4 position, float weight, float bird)
        {
            float phase = frac(bird * 0.618) * 6.283;
            float rhythm = _FlapSpeed * (0.85 + 0.3 * frac(bird * 0.377));
            float effort = saturate(0.65 + 0.9 * sin(_Time.y * 0.9 + phase * 3.0));
            float lift = sin(_Time.y * rhythm * 6.283 + phase) * effort + 0.15;
            position.y += lift * _FlapHeight * weight * weight;
            position.x *= 1.0 - 0.18 * abs(lift) * weight;
            return position;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 flap : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 position = Flap(input.positionOS, input.flap.x, INSTANCE(input));

                Varyings output;
                output.positionWS = TransformObjectToWorld(position.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input, bool isFront : SV_IsFrontFace) : SV_Target
            {
                half3 normal = normalize(input.normalWS) * (isFront ? 1.0 : -1.0);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light sun = GetMainLight();

                half3 light = sun.color * saturate(dot(normal, sun.direction)) + SampleSH(normal);
                half sheen = pow(saturate(dot(normal, normalize(sun.direction + view))), 12.0);
                half3 color = _BaseColor.rgb * light + _SheenColor.rgb * sun.color * sheen * 0.35;
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }

        // Profundidad, para que el agua y la oclusión ambiental los tengan en cuenta igual que al resto.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 flap : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(Flap(input.positionOS, input.flap.x, INSTANCE(input)).xyz);
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
