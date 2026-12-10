// 힐러 빛의 창 몸통 (12/7 38차, HealerSpearVisual이 만든 메시). 기획 예시: 빛으로 된 반투명 금빛 창, 색은 우리 색(빛 구슬 심지 크림·불꽃 금빛·가장자리 주황)
// 정면으로 보이는 면은 옅은 크림으로 반투명, 비스듬한 면(윤곽·날개 가장자리)은 진한 금빛으로 또렷 → 속이 빛나는 유리 같은 창
// 미리 곱한 알파: 빛은 더하고 알파만큼 뒤를 덮어서 밝은 하늘 앞에서도 흰색으로 날아가지 않는다
// 두 번 그린다: 깊이만 먼저(가장 앞 면만 남김) → 색. 안 그러면 반투명이라 뒤쪽 면·날개가 겹쳐 비쳐 얼룩진다
// 시간에 따라 바뀌는 무늬 없음 (자글거림 없게). 사라질 때는 _Fade (스크립트가 MaterialPropertyBlock으로)
// 38차 2회 기획 "그냥 창이 불투명도가 너무 낮다. 쨍한 노란빛에 불투 70 정도": 가운데 크림 → 쨍한 노랑, 덮기 0.7, 가장자리 덮기 _RimAlpha(전엔 1 고정)
//   (크림 × 밝기 1.1이 하늘 앞에서 흰색으로 떠서 노란 창으로 안 읽혔다. 0.75 ↔ 0.9 비교에서 차이가 거의 없었던 이유)
Shader "BladeTrail/Healer/LightSpear"
{
    Properties
    {
        _CoreColor ("가운데 색 (정면으로 보이는 면, 38차 2회 쨍한 노랑)", Color) = (1, 0.86, 0.16, 1)
        _RimColor ("가장자리 색 (비스듬한 면)", Color) = (1, 0.6, 0.06, 1)
        _BackColor ("뒤끝 쪽으로 물드는 색", Color) = (1, 0.45, 0.05, 1)
        _BackTint ("뒤끝 물듦 세기", Range(0, 1)) = 0.35
        _BackZ ("물듦 범위 (창 좌표 z: x에서 가장 진하고 y까지 옅어짐)", Vector) = (-0.42, 0.3, 0, 0)
        _CoreAlpha ("가운데 덮는 정도 (38차 0.45 → 0.75, 2회 기획 불투 70 → 0.7)", Range(0, 1)) = 0.7
        _RimAlpha ("가장자리 덮는 정도", Range(0, 1)) = 0.9
        _RimPower ("가장자리 폭 (클수록 얇음)", Range(0.5, 6)) = 2
        _Intensity ("밝기", Range(0, 3)) = 1
        _NearFade ("눈 가까이 옅게 (m: x부터 y까지 옅어짐)", Vector) = (0.08, 0.2, 0, 0)
        [HideInInspector] _Fade ("세기 (스크립트)", Float) = 1
    }
    SubShader
    {
        // 손 빛(3900~3905) 앞에 그린다: 손 빛의 깊이 전용 껍데기가 쥔 창을 가리지 않게
        Tags { "Queue"="Transparent+19" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "DepthOnly"
            ZWrite On
            ColorMask 0
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Name "Color"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float4 _CoreColor, _RimColor, _BackColor, _BackZ, _NearFade;
            float _BackTint, _CoreAlpha, _RimAlpha, _RimPower, _Intensity, _Fade;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wN : TEXCOORD0;
                float3 toCam : TEXCOORD1;   // 이 눈 쪽 (정점에서 구함: 두 눈 각각)
                float oz : TEXCOORD2;       // 창 좌표 z (뒤끝 물듦)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                o.pos = UnityWorldToClipPos(wp);
                o.wN = UnityObjectToWorldNormal(v.normal);
                o.toCam = _WorldSpaceCameraPos - wp;
                o.oz = v.vertex.z;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 N = normalize(i.wN);
                float dist = length(i.toCam);
                float3 V = i.toCam / max(dist, 1e-5);
                float f = pow(saturate(1.0 - abs(dot(N, V))), _RimPower);   // 앞뒷면 같게 (Cull Off)
                float3 c = lerp(_CoreColor.rgb, _RimColor.rgb, f);
                c = lerp(c, _BackColor.rgb, _BackTint * (1.0 - smoothstep(_BackZ.x, _BackZ.y, i.oz)));
                float a = lerp(_CoreAlpha, _RimAlpha, f) * saturate(_Fade) * smoothstep(_NearFade.x, _NearFade.y, dist);
                return fixed4(c * a * _Intensity, a);
            }
            ENDCG
        }
    }
    Fallback Off
}
