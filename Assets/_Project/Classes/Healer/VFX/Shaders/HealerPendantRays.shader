// 12/7 6회 5차 펜던트 빛살 (기획 "팬던트에서 새어나오는 느낌이 들면 좋겠는데. oval에 그 테두리쪽을 이런 이미지의 테두리들을 추가해줘" + 해 빛살 그림)
//  타원 광채(HealerPendantHalo) 테두리 근처에서 생겨나 바깥으로 뻗는 가는 빛살. 화면을 보는 판 한 장(가운데 = 광채 가운데), 정점 4개가 같은 자리 (광채와 같은 꼴)
//  빛살은 각도만의 함수라 시간에 따라 안 움직인다 (3차 "광채는 일렁임을 줄여줘"): 한 바퀴를 칸으로 나눠 칸마다 난수로 방향·길이·굵기·밝기
//   긴 빛살 몇 개 + 짧은 빛살 여럿 두 겹. 빛살마다 제 길이까지 끝으로 갈수록 가늘고 옅게
//  펜던트 위 방향(+Y가 눈 공간에 비친 쪽)에 붙어 돈다: 머리를 기울이거나 펜던트가 돌아도 빛살이 펜던트에 붙어 있게. 세로로 _Aspect배 늘려 타원 광채에 맞춘다
//  한 픽셀보다 가늘어지면 굵히고 그만큼 옅게 (헤드셋에서 가는 선이 기어다니며 깜빡이지 않게)
//  가운데(광채 안쪽)는 0이고 광채 테두리 근처에서 생겨난다 (가운데까지 겹치면 3차처럼 하얗게 날아갈 수 있음). 판 테두리(d=1)에서도 정확히 0
//  판·받침·보석이 보이는 픽셀엔 안 그린다 (광채와 같은 가림막 스텐실 64)
//  광채(Transparent+18) 다음 큐(+19): 같은 큐면 겹친 두 판 순서가 프레임·눈마다 바뀔 수 있고 이 섞기는 순서에 따라 결과가 다르다
// 6차 궁 반 감싸기 (HealerPendantWrap.cginc): 판정 원(펜던트 판 위 반지름 _RingR, 크기 고정)을 가는 고리로 그리고(안 덮인 칸은 옅게),
//  빛손이 덮은 칸은 고리·빛살이 흰빛으로 바뀌고 빛살이 적어도 _WrapFade만큼 진해진다 (기획 "만나서 하얗게"). _WrapOn·_RingAlpha가 0이면 5차 그대로
// 틈새 빛 시안 (12/8 기획 "광채를 2d렌더 + 펜던트 사이 사이로 틈새에서 빛이 나오는것 처럼"): 십자가 가운데(물체 원점) 뒤에서 비치는 금빛.
//  구멍 4개(가운데에서 대각선 0.65~1.27cm)에 비치는 빛(_LeakCore) + 팔 사이 대각선 4갈래 빛줄기(_LeakBeamA). 판·받침·보석 위엔 안 그림(스텐실)이라 구멍·팔 사이로만 보인다.
//  화면 위 2D(펜던트 위 방향에 붙어 돔). 흰빛은 궁 덮임 표시라 금빛으로 두고, 덮인 칸에선 흰빛을 따른다. 둘 다 0이면 계산 안 함. 기획 "둘 다 해봐"로 스크립트 기본이 켬(HealerPendantVisual.leakGain 1)
// uv0 = (꼭짓점 x, 꼭짓점 y, 반지름 m, 진하기). 세기는 HealerPendantVisual.SetRadiance가 _Fade·_Grow·_Gain으로 (광채와 같은 _Grow라 뿌리가 광채 테두리를 따라간다)
// 값은 셰이더 기본값이 기준 (메뉴 7이 머티리얼을 기본값으로 되돌린다)
// 1회(diag92)는 크림색으로 옅게 떠서(밝기 1.3·덮기 0.75·진하기 1.3, 빛살 13+31개) 2회에 더 노랗게(덮기 1·밝기 1)·진하게(2)·많이(16+40)·천천히 옅어지게
Shader "BladeTrail/Healer/PendantRays"
{
    Properties
    {
        _RayColor ("빛살 색 (끝 쪽)", Color) = (1, 0.82, 0.12, 1)
        _RootColor ("빛살 뿌리 색 (광채 테두리 쪽)", Color) = (1, 0.9, 0.3, 1)
        _Intensity ("밝기", Range(0, 3)) = 1.0
        _Cover ("배경을 덮는 정도 (1 = 배경을 노랑으로 갈음, 밝은 배경에서 크림색으로 안 뜨게)", Range(0, 1)) = 1
        _Strength ("빛살 진하기", Range(0, 4)) = 2.0
        _LongRays ("긴 빛살 (수, 길이 최소, 최대, 반폭) 길이·폭은 판 반지름 비율", Vector) = (16, 0.64, 0.86, 0.013)
        _ShortRays ("짧은 빛살 (수, 길이 최소, 최대, 반폭)", Vector) = (40, 0.46, 0.66, 0.009)
        _ShortGain ("짧은 빛살 밝기 몫", Range(0, 1)) = 0.75
        _Root ("뿌리: 판 반지름 비율 x에서 생겨나 y에서 다 진해짐", Vector) = (0.30, 0.46, 0, 0)
        _Aspect ("세로로 늘림 (펜던트 위아래 방향)", Range(1, 2)) = 1.12
        _NearFade ("눈 가까이 옅게 (m: x부터 y까지 옅어짐)", Vector) = (0.04, 0.10, 0, 0)
        _WhiteColor ("궁 감싸기: 덮인 칸 흰빛", Color) = (1, 1, 1, 1)
        _WrapFade ("궁 감싸기: 덮인 칸 빛살 최소 진하기", Range(0, 1)) = 0.85
        _RingColor ("판정 고리 색 (안 덮인 칸)", Color) = (1, 0.96, 0.8, 1)
        _RingR ("판정 원 반지름 (m, 펜던트 판 위, 크기 고정)", Float) = 0.056
        _RingWidth ("고리 반폭 (m)", Float) = 0.0012
        _RingGuide ("안 덮인 칸 고리 진하기", Range(0, 1)) = 0.35
        _LeakColor ("틈새 빛 색 (가운데, 금빛)", Color) = (1, 0.88, 0.4, 1)
        _LeakEdgeColor ("틈새 빛 색 (가장자리)", Color) = (1, 0.78, 0.15, 1)
        _LeakCoreR ("구멍 빛 반지름 (m, 십자가 가운데에서)", Float) = 0.015
        _LeakBeam ("틈새 빛줄기 (뿌리 반폭 m, 퍼짐, 길이 m, 진하기)", Vector) = (0.004, 0.12, 0.10, 1.2)
        [HideInInspector] _LeakCore ("구멍 빛 진하기 (스크립트)", Float) = 0
        [HideInInspector] _LeakBeamA ("틈새 빛줄기 진하기 (스크립트)", Float) = 0
        [HideInInspector] _WrapCY ("판정 원 가운데 y (물체 m, 스크립트)", Float) = -0.0055
        [HideInInspector] _WrapOn ("덮인 칸 있음 (스크립트)", Float) = 0
        [HideInInspector] _RingAlpha ("고리 보이기 (스크립트)", Float) = 0
        [HideInInspector] _Fade ("진하기 (스크립트)", Float) = 1
        [HideInInspector] _Grow ("반지름 배수 (스크립트)", Float) = 1
        [HideInInspector] _Gain ("밝기 배수 (스크립트)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+19" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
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
            #include "HealerPendantWrap.cginc"

            float4 _RayColor, _RootColor, _LongRays, _ShortRays, _Root, _NearFade, _WhiteColor, _RingColor, _LeakColor, _LeakEdgeColor, _LeakBeam;
            float _LeakCoreR, _LeakCore, _LeakBeamA;
            float _WrapFade, _RingR, _RingWidth, _RingGuide, _RingAlpha, _Intensity, _Cover, _Strength, _ShortGain, _Aspect, _Fade, _Grow, _Gain;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 q : TEXCOORD0;     // 판 좌표 (-1~1), 펜던트 위 방향이 +y가 되게 돌린 것
                float al : TEXCOORD1;
                float2 wn : TEXCOORD2;    // (판 진하기, 눈 가까이 옅게) 궁 감싸기에서 따로 쓴다
                float3 vp : TEXCOORD3;    // 눈 공간 이 조각 자리
                float3 po : TEXCOORD4;
                float3 pux : TEXCOORD5;
                float3 puy : TEXCOORD6;
                float2 lq : TEXCOORD7;    // 틈새 빛: 십자가 가운데(물체 원점)에서 이 조각까지 화면 위 거리(m), 펜던트 위 방향이 +y
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 c = UnityObjectToViewPos(v.vertex.xyz);
                float dist = length(c);
                c.xy += v.uv.xy * v.uv.z * _Grow;
                o.pos = mul(UNITY_MATRIX_P, float4(c, 1.0));
                // 펜던트 위(+Y)가 화면에 비친 방향. 위에서 내려다봐서(위 방향이 눈 쪽) 짧아지면 화면 위쪽으로 섞어 흔들리지 않게
                float2 up = mul((float3x3)UNITY_MATRIX_MV, float3(0.0, 1.0, 0.0)).xy;
                float l = length(up);
                float2 ax = l > 1e-4 ? up / l : float2(0.0, 1.0);
                ax = normalize(lerp(float2(0.0, 1.0), ax, saturate(l * 4.0)) + float2(0.0, 1e-4));
                o.q = float2(dot(v.uv.xy, float2(ax.y, -ax.x)), dot(v.uv.xy, ax));
                float2 rel = c.xy - UnityObjectToViewPos(float3(0.0, 0.0, 0.0)).xy;
                o.lq = float2(dot(rel, float2(ax.y, -ax.x)), dot(rel, ax));
                o.al = v.uv.w * saturate(_Fade) * smoothstep(_NearFade.x, _NearFade.y, dist);
                o.wn = float2(v.uv.w, smoothstep(_NearFade.x, _NearFade.y, dist));
                o.vp = c;
                PendantPlane(o.po, o.pux, o.puy);
                return o;
            }

            float Hash(float x) { return frac(sin(x * 78.233) * 43758.5453); }

            // 빛살 한 겹: th = 각도(바퀴, 0~1), r = 가운데에서 거리(판 반지름 비율), L = (수, 길이 최소, 최대, 반폭), px = 한 픽셀 크기
            // 칸 k마다 빛살 하나. 이웃 칸 빛살이 넘어올 수 있어 앞뒤 칸까지 본다. 칸 번호를 n으로 감아 난수를 뽑아서 한 바퀴 이음매(th 0 = 1)가 안 보인다
            float RayLayer(float th, float r, float4 L, float seed, float px)
            {
                float n = max(floor(L.x), 1.0);
                float k0 = floor(th * n);
                float s = 0.0;
                [unroll] for (int j = -1; j <= 1; j++)
                {
                    float k = k0 + j;
                    float kw = k - n * floor(k / n);
                    float h1 = Hash(kw + seed), h2 = Hash(kw * 1.7 + seed + 13.1), h3 = Hash(kw * 2.3 + seed + 29.7);
                    float d = (th - (k + 0.15 + 0.7 * h1) / n) * 6.2831853;   // 빛살 방향과 각도 차 (라디안)
                    float along = r * cos(d), side = r * abs(sin(d));
                    float len = lerp(L.y, L.z, h2);
                    float t = saturate(along / len);
                    float w0 = L.w * (0.6 + 0.8 * h3) * (1.0 - 0.5 * t);   // 끝으로 갈수록 가늘게
                    float w = max(w0, px);                                    // 한 픽셀보다 가늘면 굵히고 그만큼 옅게
                    float prof = exp(-(side * side) / (w * w)) * (w0 / w);
                    s += prof * (1.0 - t) * lerp(0.4, 1.0, h3) * step(0.0, along);   // 1회는 (1-t)^1.5라 테두리 바로 밖에서 다 옅어졌다
                }
                return s;
            }

            // 틈새 빛을 빛살 위에 얹는다 (미리 곱한 색끼리 위에 덮기). lp = 십자가 가운데 기준 화면 위 자리(m, 펜던트 위 = +y), wv = 궁 덮임, k = 판 테두리·눈 가까이 옅게
            //  구멍 빛: 가운데 둥근 빛(_LeakCoreR) — 판이 가려서 구멍 4개와 고리 바깥 가장자리로만 보인다
            //  빛줄기: 팔 사이 대각선(45·135·225·315도) 4갈래, 뿌리 반폭에서 바깥으로 갈수록 넓어지고(퍼짐) 길이까지 옅어짐. 한 픽셀보다 가늘면 굵히고 옅게
            float4 LeakOver(float4 res, float2 lp, float wv, float k)
            {
                float lr = length(lp);
                float pxm = max(length(fwidth(lp)), 1e-6);
                float core = exp(-(lr * lr) / (_LeakCoreR * _LeakCoreR)) * _LeakCore;
                float beam = 0.0, hot = 0.0;
                [unroll] for (int j = 0; j < 4; j++)
                {
                    float2 d = float2(j == 0 || j == 3 ? 0.70710678 : -0.70710678, j < 2 ? 0.70710678 : -0.70710678);
                    float along = dot(lp, d);
                    float side = abs(dot(lp, float2(-d.y, d.x)));
                    float w0 = _LeakBeam.x + _LeakBeam.y * max(along, 0.0);
                    float w = max(w0, pxm);
                    float t = saturate(along / max(_LeakBeam.z * _Grow, 1e-4));
                    float body = smoothstep(0.004, 0.010, along) * (1.0 - t);
                    beam += exp(-(side * side) / (w * w)) * (w0 / w) * body;
                    float wh = w * 0.45;
                    hot += exp(-(side * side) / (wh * wh)) * body;
                }
                float la = saturate(core + beam * _LeakBeamA * _LeakBeam.w) * k;
                float3 lc = lerp(_LeakEdgeColor.rgb, _LeakColor.rgb, saturate(core + hot * _LeakBeamA));
                lc = lerp(lc, _WhiteColor.rgb, wv);   // 덮인 칸은 흰빛 그대로 (궁 표시를 금빛이 가리지 않게)
                float lA = saturate(la * _Cover);
                return float4(lc * la * _Intensity * _Gain + res.rgb * (1.0 - lA), lA + res.a * (1.0 - lA));
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = float2(i.q.x, i.q.y / _Aspect);
                float r = length(p);
                float th = atan2(p.y, p.x) * 0.15915494 + 0.5;
                float px = max(length(fwidth(p)), 1e-5);
                float rays = RayLayer(th, r, _LongRays, 3.7, px) + RayLayer(th, r, _ShortRays, 41.3, px) * _ShortGain;
                float root = smoothstep(_Root.x, _Root.y, r);
                float edge = saturate((1.0 - length(i.q)) * 10.0);
                float a = saturate(rays * root * _Strength) * edge * i.al;
                float3 col = lerp(_RootColor.rgb, _RayColor.rgb, saturate((r - _Root.y) / 0.25));
                float4 res;
                float wv = 0.0;
                if (_WrapOn < 0.5 && _RingAlpha < 0.001)
                    res = float4(col * a * _Intensity * _Gain, saturate(a * _Cover));
                else
                {
                    // 궁 반 감싸기: 펜던트 판 위 자리(판정과 같은 원)에서 덮임·고리
                    float facing;
                    float2 pp = PendantPlaneXY(i.vp, i.po, i.pux, i.puy, facing);
                    wv = _WrapOn > 0.5 ? WrapAt(pp) : 0.0;
                    float al = lerp(i.al, max(i.al, i.wn.x * _WrapFade * i.wn.y), wv);   // 덮인 칸은 손 댐 세기에서도 빛살이 나온다
                    a = saturate(rays * root * _Strength) * edge * al;
                    col = lerp(col, _WhiteColor.rgb, wv);
                    float rr = length(pp);
                    float hw = max(_RingWidth, fwidth(rr) * 0.7);   // 한 픽셀보다 가늘면 굵히고 그만큼 옅게
                    float dl = (rr - _RingR) / hw, dg = (rr - _RingR) / (hw * 5.0);
                    float ring = saturate(exp(-dl * dl) * (_RingWidth / hw) + exp(-dg * dg) * 0.35);
                    float ra = ring * lerp(_RingGuide, 1.0, wv) * _RingAlpha * i.wn.y * smoothstep(0.08, 0.25, facing) * edge;   // 옆면에선 고리가 선으로 눌려 끈다
                    float3 rc = lerp(_RingColor.rgb, _WhiteColor.rgb, wv);
                    res = float4(col * a * _Intensity * _Gain + rc * ra, saturate(a * _Cover + ra));
                }
                if (_LeakCore + _LeakBeamA > 0.001) res = LeakOver(res, i.lq, wv, edge * i.wn.y);
                return res;
            }
            ENDCG
        }
    }
    Fallback Off
}
