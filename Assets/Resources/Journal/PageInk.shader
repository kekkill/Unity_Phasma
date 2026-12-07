Shader "Phasma/Journal/Page Ink"
{
    Properties
    {
        [MainTexture] _MainTex ("Font atlas", 2D) = "white" {}
        _PrintedArt ("Use source color", Float) = 0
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
            float _PrintedArt;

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
                half4 source = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.glyphUV);
                return half4(input.color.rgb * lerp(half3(1,1,1), source.rgb, _PrintedArt), input.color.a * source.a);
            }
            ENDHLSL
        }
    }
}
