Shader "PHASMA/Archive Dust Motes"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+1" "RenderType" = "Transparent" }
        Pass
        {
            Name "Airborne dust"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float2 corner : TEXCOORD0;
                float2 seed : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                half intensity : TEXCOORD1;
            };

            float Hash(float seed)
            {
                return frac(sin(seed * 174.27) * 43758.55);
            }

            Varyings Vert(Attributes input)
            {
                float seed = input.seed.x;
                float3 cameraPosition = GetCameraPositionWS();
                float3 toBeam = TransformObjectToWorld(0) - cameraPosition;
                Varyings output;
                output.corner = input.corner * 2 - 1;
                output.intensity = 0;
                output.positionCS = float4(0, 0, 0, 1);
                if (dot(toBeam, toBeam) > 100)
                    return output;

                float phase = frac(seed + _Time.y * lerp(0.095, 0.18, Hash(seed + 1.0)));
                float height = lerp(0.19, 0.86, phase);
                float angle = 6.283185 * Hash(seed + 2.0) + _Time.y * lerp(-0.19, 0.21, Hash(seed + 3.0));
                float radius = lerp(0.19, 0.78, Hash(seed + 4.0));
                float2 edge = lerp(float2(0.10, 0.025), float2(0.48, 0.48), height);
                float2 offset = radius * edge * float2(cos(angle), sin(angle));
                float3 center = TransformObjectToWorld(float3(offset, height - 0.5));

                float size = lerp(0.0045, 0.012, Hash(seed + 5.0));
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                output.positionCS = TransformWorldToHClip(center + size * (right * output.corner.x + up * output.corner.y));
                float distanceToMote = length(center - cameraPosition);
                float ageFade = smoothstep(0, 0.15, phase) * (1 - smoothstep(0.77, 1, phase));
                output.intensity = ageFade * smoothstep(0.26, 0.85, distanceToMote)
                    * (1 - smoothstep(6, 10, distanceToMote)) * lerp(0.10, 0.29, Hash(seed + 6.0));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half shape = 1 - saturate(dot(input.corner, input.corner));
                return half4(half3(1, 0.86, 0.64) * (input.intensity * shape * shape), 0);
            }
            ENDHLSL
        }
    }
}
