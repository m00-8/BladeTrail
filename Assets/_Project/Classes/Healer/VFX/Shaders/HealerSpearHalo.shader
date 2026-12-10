// 힐러 빛의 창 광채 (12/7 38차, HealerSpearVisual의 광채 메시). 축 위 점마다 화면을 보는 동그란 빛 한 장 = 2D 광채 (두 눈 각각 펼친다)
// uv0 = (꼭짓점 x, 꼭짓점 y, 반지름 m, 진하기). 정점 4개가 같은 자리라 여기서 눈 공간으로 펼친다
// 38차 2회 기획 "일렁임이랑 광채도 지금 너무 얇다. 좀 흘러나온다 같은 느낌이 안 듦": 반지름을 크게 하고, 무늬가 창 축에서 바깥으로·창 끝 쪽으로 흘러간다
//   무늬는 장마다 따로가 아니라 창 좌표(축 방향 거리, 축에서 거리)로 읽어서 겹친 장들이 같은 무늬를 그린다. 결은 굵게(몇 cm, 알갱이로 안 보이게)
// 창을 끝 쪽에서 똑바로 보면 빛 수십 장이 한 자리에 겹쳐 덩어리로 밝아지니, 축이 화면에서 짧아지는 만큼 옅게 한다
// 거의 더하기(빛)이고 뒤는 조금만 덮는다(_Cover). 몸통보다 먼저 그린다 (몸통이 70% 덮어서 몸통 위가 희게 뜨지 않음)
// 단계 값(_StageGain·_StageCover·_StageCream)은 스크립트가 MaterialPropertyBlock으로 (3단계 = 팔 3단계처럼 진하고 크림 쪽)
Shader "BladeTrail/Healer/LightSpearHalo"
{
    Properties
    {
        _HaloColor ("안쪽 색 (쨍한 금빛)", Color) = (1, 0.8, 0.18, 1)
        _EdgeColor ("바깥 색 (흘러나가며 주황)", Color) = (1, 0.52, 0.1, 1)
        _CreamColor ("3단계 크림 (팔 3단계 바깥 겹처럼 흰 쪽)", Color) = (1, 0.93, 0.7, 1)
        _Reach ("안쪽 색 → 바깥 색 거리 (축에서 m)", Range(0.01, 0.3)) = 0.07
        _Intensity ("밝기", Range(0, 3)) = 1.25
        _Cover ("배경을 덮는 정도 (밝은 배경에서도 금빛으로 보이게)", Range(0, 1)) = 0.55
        _EndOn ("끝 쪽에서 볼 때 남길 몫 (축이 화면에서 0 길이일 때)", Range(0, 1)) = 0.12
        _Flow ("흘러나오는 무늬 세기 (0 끔)", Range(0, 1)) = 0.75
        _FlowScale ("무늬 크기 (/m, 클수록 잘게)", Range(4, 60)) = 18
        _FlowOut ("바깥으로 흐르는 속도 (m/s)", Range(0, 0.5)) = 0.09
        _FlowAlong ("창 끝 쪽으로 흐르는 속도 (m/s)", Range(0, 1)) = 0.14
        _NearFade ("눈 가까이 옅게 (m: x부터 y까지 옅어짐)", Vector) = (0.1, 0.25, 0, 0)
        [HideInInspector] _Fade ("세기 (스크립트)", Float) = 1
        [HideInInspector] _StageGain ("단계 밝기 배수 (스크립트)", Float) = 1
        [HideInInspector] _StageCover ("단계 덮기 배수 (스크립트)", Float) = 1
        [HideInInspector] _StageCream ("단계 크림 몫 (스크립트)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+18" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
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
            #include "HealerAuraCommon.cginc"

            float4 _HaloColor, _EdgeColor, _CreamColor, _NearFade;
            float _Intensity, _Cover, _EndOn, _Fade, _Reach, _Flow, _FlowScale, _FlowOut, _FlowAlong, _StageGain, _StageCover, _StageCream;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 q : TEXCOORD0;
                float al : TEXCOORD1;
                float3 rel : TEXCOORD2;    // 눈 공간: 창 원점(쥔 자리)에서 이 조각까지 (m)
                float3 ax : TEXCOORD3;     // 눈 공간 창 축 (단위)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 c = UnityObjectToViewPos(v.vertex.xyz);
                float3 org = UnityObjectToViewPos(float3(0.0, 0.0, 0.0));
                float dist = length(c);
                // 축이 이 눈에서 얼마나 옆으로 보이나 (sin): 끝 쪽에서 보면 0
                float3 ax = normalize(mul((float3x3)UNITY_MATRIX_MV, float3(0, 0, 1)));
                float s = length(cross(ax, c / max(dist, 1e-5)));
                c.xy += v.uv.xy * v.uv.z;
                o.pos = mul(UNITY_MATRIX_P, float4(c, 1.0));
                o.q = v.uv.xy;
                o.al = v.uv.w * lerp(_EndOn, 1.0, saturate(s)) * saturate(_Fade) * smoothstep(_NearFade.x, _NearFade.y, dist);
                o.rel = c - org;
                o.ax = ax;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float d2 = dot(i.q, i.q);
                float g = saturate((exp(-4.0 * d2) - 0.0183) / 0.9817);   // 테두리(d=1)에서 0
                // 창 좌표: along = 축 방향 거리, r = 축에서 거리, sw = 화면에서 축의 어느 쪽 (양쪽 무늬가 거울처럼 같지 않게)
                float3 ax = normalize(i.ax);
                float along = dot(i.rel, ax);
                float3 perp = i.rel - along * ax;
                float r = length(perp);
                // 양쪽 무늬: 축 양쪽에서 따로 읽은 두 무늬를 경계 4cm에 걸쳐 겹쳐 섞는다.
                // (딱 자르면 깊이가 다른 판마다 경계 줄이 따로 생기고 — 2회 첫 촬영 3단계 눕힘에서 세로 줄 — 무늬 좌표 하나를 경계에서 훑으면 줄이 여러 개로 늘어난다)
                float3 sd = cross(ax, float3(0.0, 0.0, 1.0));
                float sw = smoothstep(-0.02, 0.02, dot(perp, sd));
                float t = _Time.y;
                float k = _FlowScale;
                // 바깥으로(r − 속도·t), 끝 쪽으로(along − 속도·t) 흐르는 굵은 결. 축 방향으로는 길쭉하게(혀 모양)
                float3 p = float3((along - t * _FlowAlong) * k * 0.45, (r - t * _FlowOut) * k, 0.0);
                float n = lerp(noise3(p + float3(0.0, 0.0, -5.3)), noise3(p + float3(0.0, 0.0, 5.3)), sw) * 0.75
                        + noise3(p * 1.9 + float3(3.1, 1.7, 0.0)) * 0.25;
                float tongue = smoothstep(0.28, 0.78, n) * 2.0;                 // 평균 1쯤
                float w = _Flow * smoothstep(0.008, 0.035, r);                  // 몸통 바로 둘레는 고르게, 바깥으로 갈수록 끊기며 흐름
                float a = g * i.al * lerp(1.0, tongue, w);
                float3 col = lerp(_HaloColor.rgb, _EdgeColor.rgb, saturate(r / _Reach));
                col = lerp(col, _CreamColor.rgb, saturate(_StageCream) * (1.0 - saturate(r / (_Reach * 1.5))));
                return fixed4(col * a * _Intensity * _StageGain, saturate(a * _Cover * _StageCover));
            }
            ENDCG
        }
    }
    Fallback Off
}
