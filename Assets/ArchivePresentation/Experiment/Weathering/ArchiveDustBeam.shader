Shader "PHASMA/Archive Dust Beam"
{
    Properties
    {
        _BeamColor ("Light tint", Color) = (0.77, 0.63, 0.45, 1)
        _Density ("Dust density", Range(0, 0.2)) = 0.04
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Name "Dust scatter"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            Cull Front
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                half _Density;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                // Collapse distant volumes before rasterizing their depth samples.
                float3 toBeam = TransformObjectToWorld(0) - GetCameraPositionWS();
                if (dot(toBeam, toBeam) > 144)
                    output.positionCS = float4(0, 0, 0, 1);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 cameraPosition = GetCameraPositionWS();
                float3 rayWS = normalize(input.positionWS - cameraPosition);
                float3 origin = TransformWorldToObject(cameraPosition);
                float3 ray = TransformWorldToObjectDir(rayWS, false);
                float3 inverseRay = lerp(-1.0, 1.0, step(0, ray)) / max(abs(ray), 0.00001);
                float3 edgeA = (-0.5 - origin) * inverseRay;
                float3 edgeB = (0.5 - origin) * inverseRay;
                float3 nearPlane = min(edgeA, edgeB);
                float3 farPlane = max(edgeA, edgeB);
                float enter = max(0, max(nearPlane.x, max(nearPlane.y, nearPlane.z)));
                float exit = min(farPlane.x, min(farPlane.y, farPlane.z));

                // Bound the integration by opaque scene geometry, including the floor and walls.
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float sceneDepth = SampleSceneDepth(screenUV);
                #if !UNITY_REVERSED_Z
                    sceneDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1, sceneDepth);
                #endif
                float3 scenePosition = ComputeWorldSpacePosition(screenUV, sceneDepth, UNITY_MATRIX_I_VP);
                exit = min(exit, dot(scenePosition - cameraPosition, rayWS));
                float stepLength = max(0, exit - enter) / 8;
                if (stepLength <= 0) return 0;

                float scattering = 0;
                [unroll]
                for (int i = 0; i < 8; i++)
                {
                    float3 p = origin + ray * (enter + (i + 0.5) * stepLength);
                    float height = saturate(p.z + 0.5);
                    float width = lerp(0.10, 0.48, height);
                    float depth = lerp(0.025, 0.48, height);
                    float radius = length(p.xy / float2(width, depth));
                    float edge = 1 - smoothstep(0.18, 1, radius);
                    float falloff = smoothstep(0, 0.06, height) * (1 - smoothstep(0.50, 1, height));
                    float dust = 0.87 + 0.13 * sin(p.x * 14 + p.y * 12 + height * 11 - _Time.y * 0.62);
                    scattering += edge * falloff * dust;
                }
                float distanceFade = 1 - smoothstep(7, 12, length(TransformObjectToWorld(0) - cameraPosition));
                return half4(_BeamColor.rgb * (scattering * stepLength * _Density * distanceFade), 0);
            }
            ENDHLSL
        }
    }
}
