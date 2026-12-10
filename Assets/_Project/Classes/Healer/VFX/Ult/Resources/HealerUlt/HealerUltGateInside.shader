// 궁 문 안쪽 하늘 (12/10 기획 "계속 이어지는 문으로 해줘"): 문 구멍 뒤 불투명 판. 그림을 "보는 방향"으로 비춰 아주 먼 풍경처럼 보인다.
// 그림 = 문 정면 기준 좌우 ±45°, 위아래 -20°~70° (equirect 정사각형).
// 그리는 순서: 이 판(2010, 구멍 자리에 _Ref 표시 + 깊이를 아주 멀게) → 안쪽 문(HealerUltGateInner 2011, _Ref 자리에만) → 문틀·문짝(2012) → 묶는 사슬(2020)
//   → HealerUltGateSeal(2030, 판의 진짜 깊이로 되돌림: 문 뒤에 있는 나뭇잎·반투명 효과가 구멍으로 비치지 않게)
Shader "BladeTrail/Healer/UltGateInside"
{
    Properties
    {
        _MainTex ("Sky (yaw +-45, pitch -20..70)", 2D) = "black" {}
        _Ref ("Stencil Ref", Float) = 8
        _Fade ("Fade (dither)", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
        Cull Back
        Pass
        {
            Stencil { Ref [_Ref] ReadMask 56 WriteMask 56 Comp Always Pass Replace }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Fade;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 w = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;
                o.dir = mul((float3x3)unity_WorldToObject, w);   // 판 배율은 1 (메시가 실제 크기)
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                // 옅어질 때 점 무늬로 뺀다. 빠진 점엔 구멍 표시도 안 남아서 안쪽 문·닫는 판도 같이 빠진다
                clip(_Fade - frac(52.9829189 * frac(dot(floor(i.pos.xy), float2(0.06711056, 0.00583715)))) - 1e-4 * (_Fade < 1));
                float3 d = normalize(i.dir);
                // 문은 +Z가 플레이어 쪽, 플레이어는 -Z를 본다. atan2는 정면(x 0)에서 밉맵 경계 점선이 생겨서 안 씀
                float yaw = atan(d.x / min(d.z, -1e-4)), pitch = asin(clamp(d.y, -1, 1));
                return tex2D(_MainTex, float2(yaw / UNITY_HALF_PI + 0.5, (degrees(pitch) + 20.0) / 90.0));
            }
            ENDCG
        }
        // 구멍 자리의 깊이를 아주 멀게 민다 (맨 끝보다 조금 앞이라 스카이박스가 안 덮음)
        Pass
        {
            Stencil { Ref [_Ref] ReadMask 56 Comp Equal }
            ColorMask 0
            ZTest Always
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
                #if defined(UNITY_REVERSED_Z)
                o.pos.z = o.pos.w * 1e-5;
                #else
                o.pos.z = o.pos.w * (1 - 1e-5);
                #endif
                return o;
            }
            fixed4 frag (v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
}
