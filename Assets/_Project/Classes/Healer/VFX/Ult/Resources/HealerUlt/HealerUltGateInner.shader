// 궁 문 안쪽에 이어지는 문 (실제 깊이에 선 문틀 메시). 빛은 계산하지 않고, 미리 그린 그림을 기준 눈(_Eye, 문 로컬)에서 본 방향으로 입힌다.
// 기준 눈에서는 그림과 똑같고, 옆으로 움직이면 문마다 깊이가 달라 제대로 어긋난다. 구멍 표시(_Ref) 자리에만 그린다
Shader "BladeTrail/Healer/UltGateInner"
{
    Properties
    {
        _MainTex ("Gates (yaw +-45, pitch -20..70)", 2D) = "black" {}
        _Eye ("Reference eye in gate space", Vector) = (0, 1.6, 10, 0)
        _Ref ("Stencil Ref", Float) = 8
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+11" }
        Pass
        {
            Stencil { Ref [_Ref] ReadMask 56 Comp Equal }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Eye;
            float4x4 _GateFromWorld;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                // 카메라 끝(메인 맵 280m)보다 먼 문도 안 잘리게 깊이를 누른다. 값 = 0.01 ÷ 거리라 앞뒤 순서는 그대로, 1km 안이면 민 깊이(1e-5)보다 앞
                #if defined(UNITY_REVERSED_Z)
                o.pos.z = max(o.pos.z, 0.01);
                #else
                o.pos.z = min(o.pos.z, o.pos.w - 0.01);
                #endif
                o.dir = mul(_GateFromWorld, mul(unity_ObjectToWorld, v.vertex)).xyz - _Eye.xyz;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float yaw = atan(d.x / min(d.z, -1e-4)), pitch = asin(clamp(d.y, -1, 1));
                return tex2D(_MainTex, float2(yaw / UNITY_HALF_PI + 0.5, (degrees(pitch) + 20.0) / 90.0));
            }
            ENDCG
        }
    }
}
