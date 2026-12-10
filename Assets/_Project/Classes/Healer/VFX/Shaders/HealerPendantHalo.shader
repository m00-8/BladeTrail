// 12/7 6회 펜던트 광채 (기획 "이제 이거 마저 하자. 광채."). 창 광채(LightSpearHalo)와 같은 방식(3차까지는 색도 같았다):
//  화면을 보는 동그란 빛 판(정점 4개가 같은 자리, 눈 공간에서 펼침). 2~3차는 판 안쪽 점마다 한 장씩 겹쳐 펜던트 윤곽을 따라 번졌고,
//  4차(기획 "단순하게 원형에 빛으로", "좀 더 노랗게")부터 노란 색 + 덮기 0.8 + 흐르는 무늬 끔, 4차는 펜던트 가운데 큰 판 한 장(정원)이었고 5차부터 같은 반지름 판 셋을 세로로 겹친 타원(HealerPendantVisual.HaloOval)
//  판·받침·보석이 보이는 픽셀(가림막 HealerPendantHaloMask가 스텐실 64를 남김)엔 안 그려서 앞면 무늬를 안 덮는다(기울여도). 5차 빛살은 따로(HealerPendantRays, 큐 +19)
//  색: 가운데 쨍한 노랑 → 바깥 노란 호박빛, 세지면 안쪽이 살짝 크림 (3차까지는 금빛 → 주황). 흐르는 무늬(_Flow, 가운데에서 바깥으로 흘러나가는 결)는 4차부터 기본 끔
// 6차 궁 반 감싸기 (HealerPendantWrap.cginc): 빛손이 덮은 칸(펜던트 판 위 각도)은 흰빛으로 바뀌고 조금 진해진다 (기획 "만나서 하얗게"). _WrapOn 0이면 계산 안 함
//  2회(기획 "흰 빛에 광채를 조금 더 크게"): 덮인 칸만 광채가 (1 + _WrapGrow)배 넓다. 판을 그만큼 넓혀 그리고, 안 덮인 칸은 원래 반지름 그대로(넓힌 자리는 0)
// 틈새 빛 시안 (12/8 기획 "광채를 2d렌더 + 펜던트 사이 사이로 틈새에서 빛이 나오는것 처럼"): _ArmShadow > 0이면 십자가 팔 네 방향(펜던트 위 방향에 붙어 돔, 화면 위 2D)으로
//  광채가 옅어져(팔 그림자, 바깥으로 갈수록 넓어짐) 빛이 팔 사이로 새어 나오는 꼴. 빛살 셰이더의 구멍 빛·빛줄기(_LeakCore·_LeakBeamA)와 같이 쓴다. 0이면 계산 안 함. 기획 "둘 다 해봐"로 스크립트 기본이 켬(HealerPendantVisual.armShadow 0.75)
//  바깥 둥글게(12/8 기획 "그 새어나오게 해도 조금은 원으로 감싸줘"): _ArmRound (x → y × _Grow m, 광채 가운데에서) 사이에서 팔 그림자가 풀려 바깥 테두리는 둥근 광채로 남는다. y <= x면 끔. 스크립트 기본 3 → 5.5cm(후보 A)
// 12/9 궁 올린 고리 광채 (기획 "고리에도 광채" → "A로 하고 원 가운데는 조금만 비워놔"): _CenterHole > 0이면 판 가운데가 빈다(UltWrapRing만 켬, 펜던트 광채는 0이라 그대로)
//  크기는 i.q(판 반지름 몫, 덮인 칸 넓힘과 상관없는 값)로 재서 흰빛·노란빛 경계에서도 구멍이 둥글다
// uv0 = (꼭짓점 x, 꼭짓점 y, 반지름 m, 진하기)
// 세기는 스크립트(HealerPendantVisual.SetRadiance)가 MaterialPropertyBlock으로: _Fade(진하기), _Grow(반지름 배수), _Gain(밝기 배수), _Cream(크림 몫)
// 값은 셰이더 기본값이 기준 (메뉴 7이 머티리얼을 기본값으로 되돌린다)
Shader "BladeTrail/Healer/PendantHalo"
{
    Properties
    {
        _HaloColor ("안쪽 색 (쨍한 노랑)", Color) = (1, 0.88, 0.1, 1)
        _EdgeColor ("바깥 색 (노란 호박빛)", Color) = (1, 0.74, 0.05, 1)
        _CreamColor ("셀 때 안쪽 크림", Color) = (1, 0.95, 0.5, 1)
        _Intensity ("밝기", Range(0, 3)) = 1.4
        _Cover ("배경을 덮는 정도 (밝은 배경에서도 노랗게 보이게)", Range(0, 1)) = 0.8
        _Flow ("흘러나오는 무늬 세기 (0 끔)", Range(0, 1)) = 0
        _FlowScale ("무늬 크기 (/m, 바깥 방향. 클수록 잘게)", Range(4, 200)) = 50
        _Rays ("빛살 수 (한 바퀴에 대략 × 6)", Range(0.5, 10)) = 3
        _FlowOut ("바깥으로 흐르는 속도 (m/s)", Range(0, 0.3)) = 0.012
        _NearFade ("눈 가까이 옅게 (m: x부터 y까지 옅어짐)", Vector) = (0.04, 0.10, 0, 0)
        _WhiteColor ("궁 감싸기: 덮인 칸 흰빛", Color) = (1, 1, 1, 1)
        _WrapGain ("궁 감싸기: 덮인 칸 더 진하게 (배)", Range(0, 1)) = 0.3
        _ArmShadowW ("틈새 빛 시안: 팔 그림자 (뿌리 반폭 m, 퍼짐, 시작 m)", Vector) = (0.005, 0.18, 0.012, 0)
        [HideInInspector] _ArmShadow ("틈새 빛 시안: 팔 그림자 진하기 (스크립트)", Float) = 0
        [HideInInspector] _ArmRound ("틈새 빛: 팔 그림자 풀림 (x부터 y까지 m, 광채 가운데에서, 스크립트 HealerPendantVisual.armShadowRound)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CenterHole ("궁 올린 고리 광채: 가운데 비움 진하기 (0 끔, 스크립트 UltWrapRing)", Float) = 0
        [HideInInspector] _CenterHoleR ("궁 올린 고리 광채: 가운데 비움 (x까지 빔 → y부터 원래, 판 반지름 몫, 스크립트)", Vector) = (0.15, 0.4, 0, 0)
        [HideInInspector] _WrapGrow ("궁 감싸기: 덮인 칸 광채 더 넓게 (배, 스크립트 HealerPendantVisual.wrapHaloGrow)", Float) = 0.25
        [HideInInspector] _WrapCY ("판정 원 가운데 y (물체 m, 스크립트)", Float) = -0.0055
        [HideInInspector] _WrapOn ("덮인 칸 있음 (스크립트)", Float) = 0
        [HideInInspector] _Fade ("진하기 (스크립트)", Float) = 1
        [HideInInspector] _Grow ("반지름 배수 (스크립트)", Float) = 1
        [HideInInspector] _Gain ("밝기 배수 (스크립트)", Float) = 1
        [HideInInspector] _Cream ("크림 몫 (스크립트)", Float) = 0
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
            Stencil { Ref 64 ReadMask 64 WriteMask 0 Comp NotEqual }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "HealerAuraCommon.cginc"
            #include "HealerPendantWrap.cginc"

            float4 _HaloColor, _EdgeColor, _CreamColor, _NearFade, _WhiteColor, _ArmShadowW, _ArmRound, _CenterHoleR;
            float _CenterHole, _ArmShadow, _WrapGain, _WrapGrow, _Intensity, _Cover, _Flow, _FlowScale, _Rays, _FlowOut, _Fade, _Grow, _Gain, _Cream;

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
                float3 rel : TEXCOORD2;    // 눈 공간: 펜던트 가운데에서 이 조각까지 (m)
                float3 vp : TEXCOORD3;     // 눈 공간 이 조각 자리 (궁 감싸기: 시선이 펜던트 판과 만나는 점 구하기)
                float3 po : TEXCOORD4;
                float3 pux : TEXCOORD5;
                float3 puy : TEXCOORD6;
                float2 lq : TEXCOORD7;     // 틈새 빛 시안: 십자가 가운데(물체 원점)에서 이 조각까지 화면 위 거리(m), 펜던트 위 방향이 +y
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
                float wg = _WrapOn > 0.5 ? 1.0 + _WrapGrow : 1.0;   // 덮인 칸 넓힐 자리까지 판을 넓힌다 (q도 같은 배수라 q = 1이 원래 테두리)
                c.xy += v.uv.xy * v.uv.z * _Grow * wg;
                o.pos = mul(UNITY_MATRIX_P, float4(c, 1.0));
                o.q = v.uv.xy * wg;
                o.al = v.uv.w * saturate(_Fade) * smoothstep(_NearFade.x, _NearFade.y, dist);
                o.rel = c - org;
                o.vp = c;
                // 펜던트 위(+Y)가 화면에 비친 방향 (빛살 셰이더와 같게: 위에서 내려다봐서 짧아지면 화면 위쪽으로 섞음)
                float2 up = mul((float3x3)UNITY_MATRIX_MV, float3(0.0, 1.0, 0.0)).xy;
                float ul = length(up);
                float2 ax = ul > 1e-4 ? up / ul : float2(0.0, 1.0);
                ax = normalize(lerp(float2(0.0, 1.0), ax, saturate(ul * 4.0)) + float2(0.0, 1e-4));
                float2 rl = c.xy - org.xy;
                o.lq = float2(dot(rl, float2(ax.y, -ax.x)), dot(rl, ax));
                PendantPlane(o.po, o.pux, o.puy);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float w = 0.0;
                if (_WrapOn > 0.5)
                {
                    float facing;
                    w = WrapAt(PendantPlaneXY(i.vp, i.po, i.pux, i.puy, facing));
                }
                float2 q = i.q / (1.0 + _WrapGrow * w);   // 덮인 칸은 테두리가 (1 + _WrapGrow)배 바깥. 안 덮인 칸(w 0)은 q 그대로 → 원래 테두리 밖은 0
                float d2 = dot(q, q);
                float g = saturate((exp(-4.0 * d2) - 0.0183) / 0.9817);   // 테두리(d=1)에서 0
                // 가운데에서 바깥으로 흐르는 굵은 결: 각도 방향은 _Rays, 바깥 방향은 _FlowScale (빛살처럼 바깥 방향으로 길쭉)
                // 4차 (기획 "단순하게 원형에 빛으로"): 기본 _Flow 0 = 무늬 없이 고른 둥근 빛. 0이면 노이즈 계산도 건너뛴다 (머티리얼 값이라 픽셀마다 같은 갈래)
                float n = 0.5;
                if (_Flow > 0.001)
                {
                    float r = length(i.rel);
                    float2 dir = i.rel.xy / max(length(i.rel.xy), 1e-4);
                    float3 p = float3(dir * _Rays, (r - _Time.y * _FlowOut) * _FlowScale);
                    n = noise3(p) * 0.75 + noise3(p * 1.9 + float3(3.1, 1.7, 0.0)) * 0.25;
                }
                // 1차 촬영(빛살 2.2·크기 40/m)은 결 하나가 광채 폭(1cm)보다 커서 흐름이 안 보였다 → 빛살 4.5·90/m로 잘게 했다가
                // 3차 (기획 "광채는 일렁임을 줄여줘"): 세기 0.7 → 0.3, 속도 0.025 → 0.012 m/s, 결은 굵게(빛살 3·50/m) — 거의 고른 빛에 천천히 숨 쉬는 정도
                float tongue = smoothstep(0.3, 0.75, n) * 2.0;                  // 평균 1쯤
                float a = g * i.al * lerp(1.0, tongue, _Flow * (1.0 - g * 0.3));  // 판 가까이(g 큼)는 조금 고르게, 바깥으로 갈수록 끊기며 흐름
                if (_ArmShadow > 0.001)
                {
                    // 팔 그림자: 세로 팔(위·아래)은 |x|, 가로 팔은 |y|가 팔 축에서 떨어진 거리. 바깥으로 갈수록 그림자가 넓어진다(뒤에서 비친 빛이 팔에 가려 퍼짐)
                    float2 lp = abs(i.lq);
                    float wv0 = _ArmShadowW.x + _ArmShadowW.y * lp.y, wh0 = _ArmShadowW.x + _ArmShadowW.y * lp.x;
                    float sv = exp(-(lp.x * lp.x) / (wv0 * wv0)) * smoothstep(_ArmShadowW.z, _ArmShadowW.z * 2.0, lp.y);
                    float sh = exp(-(lp.y * lp.y) / (wh0 * wh0)) * smoothstep(_ArmShadowW.z, _ArmShadowW.z * 2.0, lp.x);
                    float s = saturate(max(sv, sh));
                    // 바깥 둥글게: 광채 가운데(_WrapCY)에서 멀어지면 그림자가 풀린다 → 팔 사이 틈새 빛은 펜던트 가까이, 바깥 테두리는 원 (기획 "조금은 원으로 감싸줘")
                    // 같은 값 smoothstep은 정의가 없어서(GLES) 끔은 비교로 건너뛴다
                    if (_ArmRound.y > _ArmRound.x + 1e-5)
                    {
                        float rr = length(i.lq - float2(0.0, _WrapCY));
                        // 시작은 광채 크기와 상관없이 고정(손 댐 0.45에서도 팔 끝 2.8cm 바로 밖 틈이 남게, 기획 "그렇게 해두고"), 끝만 광채 크기 따라감
                        float r1 = max(_ArmRound.y * _Grow, _ArmRound.x + 0.002);
                        s *= 1.0 - smoothstep(_ArmRound.x, r1, rr);
                    }
                    // 궁 덮인 칸(w)엔 안 넣는다 (12/8: 가로 팔 그림자가 흰 반쪽 가운데를 비워 가슴 시점 흰 픽셀이 22% 줄어서, 기획 "빼자")
                    a *= 1.0 - _ArmShadow * s * (1.0 - w);
                }
                if (_CenterHole > 0.001)
                    a *= 1.0 - _CenterHole * (1.0 - smoothstep(_CenterHoleR.x, max(_CenterHoleR.y, _CenterHoleR.x + 1e-3), length(i.q)));
                float3 col = lerp(_EdgeColor.rgb, _HaloColor.rgb, saturate(g * 1.6));
                col = lerp(col, _CreamColor.rgb, saturate(_Cream) * saturate(g * 1.4));
                if (_WrapOn > 0.5)
                {
                    col = lerp(col, _WhiteColor.rgb, w);
                    a *= 1.0 + _WrapGain * w;
                }
                return fixed4(col * a * _Intensity * _Gain, saturate(a * _Cover));
            }
            ENDCG
        }
    }
    Fallback Off
}
