Shader "Phasma/Archive Night Vision"
{
    Properties
    {
        [MainTexture] _MainTex ("Camera feed", 2D) = "black" {}
    }

    SubShader
    {
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            half4 frag(v2f_img input) : SV_Target
            {
                half3 cameraColor = tex2D(_MainTex, input.uv).rgb;
                half luminance = dot(cameraColor, half3(0.2126, 0.7152, 0.0722));
                half signal = 1.0 - exp2(-3.3 * luminance);
                return half4(signal * half3(0.78, 0.94, 0.88), 1.0);
            }
            ENDCG
        }
    }
}
