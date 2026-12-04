Shader "Phasma/Archive Light Mask"
{
    Properties
    {
        [MainTexture] _BaseMap ("Mask", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        _UseBeam ("Use flashlight volume", Float) = 0
        [HideInInspector] _BeamOrigin ("Beam origin", Vector) = (0,0,0,0)
        [HideInInspector] _BeamDirection ("Beam direction and spread", Vector) = (0,0,1,0.5)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _BeamOrigin;
                float4 _BeamDirection;
                half _UseBeam;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.uv = input.uv;
                output.color = lerp(half4(1,1,1,1), input.color, _UseBeam);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tint = _BaseColor * input.color;
                tint.a *= SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                float3 offset = input.positionWS - _BeamOrigin.xyz;
                float depth = dot(offset, _BeamDirection.xyz);
                float spread = max(depth * _BeamDirection.w, 0.001);
                float radial = length(offset - _BeamDirection.xyz * depth) / spread;
                half inBeam = (1.0 - smoothstep(0.7, 1.0, radial)) * smoothstep(0.25, 0.8, depth)
                    * (1.0 - smoothstep(2.6, 5.0, depth));
                tint.a *= lerp(1, inBeam, _UseBeam);
                return tint;
            }
            ENDHLSL
        }
    }
}
