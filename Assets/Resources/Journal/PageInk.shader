Shader "Phasma/Journal/Page Ink"
{
    Properties
    {
        [MainTexture] _MainTex ("Font atlas", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 glyphUV : TEXCOORD0;
                float2 viewportUV : TEXCOORD1;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 glyphUV : TEXCOORD0;
                float2 viewportUV : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.glyphUV = input.glyphUV;
                output.viewportUV = input.viewportUV;
                output.color = input.color;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    // The journal Canvas also supplies its print colors in sRGB.
                    output.color.rgb = SRGBToLinear(output.color.rgb);
                #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 inner = min(input.viewportUV, 1.0 - input.viewportUV);
                clip(min(inner.x, inner.y));
                half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.glyphUV).a;
                return half4(input.color.rgb, input.color.a * alpha);
            }
            ENDHLSL
        }
    }
}
