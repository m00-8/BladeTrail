// 궁 사슬 고리 (Task 9): 금빛 + 빛 맥박(_Pulse). UltChains가 Graphics.RenderMeshInstanced로 그린다
// 고리 크기는 x·y·z 같은 배율이라 assumeuniformscaling (한 번에 최대 1023개)
// 끊긴 뒤(12/9 "흐릿해지다가 사라져야해"): UltChains.Break가 섞기를 SrcAlpha/OneMinusSrcAlpha, ZWrite 끔, 큐 3000으로 바꾸고 _Fade를 1 → 0
// 묶는 사슬(UltBindChains)의 문 안쪽 고리는 _HoleRef·_HoleComp로 그 문의 구멍 표시 자리에만 그린다 (기본값은 늘 그림)
Shader "BladeTrail/Healer/UltChain"
{
    Properties
    {
        _Color ("Gold", Color) = (1, 0.78, 0.36, 1)
        _Emission ("Light", Color) = (1, 0.8, 0.4, 1)
        _Glow ("Glow", Range(0, 2)) = 0.3
        _Pulse ("Pulse", Range(0, 1)) = 0
        _Fade ("Fade", Range(0, 1)) = 1
        [HideInInspector] _SrcBlend ("Src Blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst Blend", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
        [HideInInspector] _HoleRef ("Gate Hole Ref", Float) = 0
        [HideInInspector] _HoleComp ("Gate Hole Compare", Float) = 8
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Stencil { Ref [_HoleRef] ReadMask 56 Comp [_HoleComp] }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"

            fixed4 _Color, _Emission;
            half _Glow, _Pulse, _Fade;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 n : TEXCOORD0;
                float3 wp : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.n);
                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float ndl = saturate(dot(n, l));
                float spec = pow(saturate(dot(n, normalize(l + v))), 32);
                float fres = pow(1 - saturate(dot(n, v)), 3);
                float3 amb = ShadeSH9(float4(n, 1));
                float3 c = _Color.rgb * (amb + _LightColor0.rgb * ndl * 0.8) + _LightColor0.rgb * spec * 0.9 + _Color.rgb * fres * 0.6;
                c += _Emission.rgb * (_Glow + _Pulse * 0.9);
                fixed4 col = fixed4(c, _Fade);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
    Fallback Off
}
