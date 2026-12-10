// The comfort vignette: a black card in front of the eyes with a round hole in it. While the
// player is carried along or turned, the hole closes in, so less of the moving world is seen.
Shader "BladeTrail/Vignette"
{
    Properties
    {
        _Open ("Opening", Range(0, 2)) = 2
        _Soft ("Softness", Range(0.01, 1)) = 0.28
    }
    SubShader
    {
        Tags { "Queue" = "Overlay+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float _Open;
            float _Soft;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv * 2 - 1;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float shut = smoothstep(_Open, _Open + _Soft, length(i.uv));
                return fixed4(0, 0, 0, shut);
            }
            ENDCG
        }
    }
}
