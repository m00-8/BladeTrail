// 궁 문 구멍 닫기: 안쪽 문과 사슬을 다 그린 뒤 판의 진짜 깊이를 다시 적고 구멍 표시를 지운다. 표시가 남은 자리에만 적는다(옅어지며 빠진 점으로는 뒤 세상이 보이게).
// 안 하면 문 뒤 세상의 나뭇잎·반투명 효과(2450~)가 구멍 안에 그려진다. 사슬처럼 판보다 앞에 있는 건 그대로 둔다(ZTest LEqual)
Shader "BladeTrail/Healer/UltGateSeal"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+30" }
        Cull Back
        Pass
        {
            Stencil { Ref 0 ReadMask 56 WriteMask 56 Comp NotEqual Pass Zero ZFail Zero }
            ColorMask 0
            ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
}
