// 힐러 빛손 빛줄기 (12/6 "선이 하나하나 보이는", 손·팔 둘레 빛을 이 가는 실 다발로, 시험판). HealerHandStreaks가 LineRenderer로 그린다.
// 선 하나 = 가늘고 밝은 심 + 양옆으로 옅게 번지는 빛. 머리(선 시작) 쪽이 밝고 꼬리로 갈수록 옅어진다(색·알파는 LineRenderer 색 그라데이션)
// 미리 곱한 알파: 빛은 더하고 알파만큼 뒤를 덮어서, 밝은 하늘 앞에서도 흰색으로 날아가지 않고 금빛으로 보인다
// uv.x는 선 길이 방향(0 머리 → 1 꼬리), uv.y는 선 폭 방향(0~1, 가운데 0.5)
// 두 가지로 그린다: LineRenderer(실마다, 폭이 이미 벌어져 옴) / 한 메시(_Billboard 1, 12/6 11차): 정점은 실 중심선, normal = 실 방향,
// uv1.x = 반폭. 여기서 이 눈 쪽을 보게 실 방향 × 눈 방향으로 양옆(uv.y 0 / 1)으로 벌린다 → 두 눈 각각 맞게 보인다
// 띠 안 가는 실(_Strands, 12/6 "얇은 실 여러 개를 한 이미지로 해서 최적화"): 띠 하나에 가는 실 여러 가닥을 그린다. 실 경로 계산(CPU)은 띠 수만큼만 들어서
// 띠 수를 줄이고 가닥을 늘리면 보이는 실은 많아지고 계산은 준다. 가닥 자리·밝기·구불거림은 띠마다 다르다(uv1.y = 띠마다 랜덤 값, 한 메시에서만. LineRenderer는 0이라 다 같음).
// 가닥은 화면에서 1.5픽셀보다 가늘어지지 않게 한다(가는 선이 자글자글 깜빡이지 않게). 밑에 부드러운 띠(_StrandBody)를 옅게 깔 수 있다
// 12/6 15차 "가는 실 렌더링이 다 똑같으니까 이질감": 주·보조 위계(라이엇 VFX 스타일 가이드)와 파티클마다 랜덤 값처럼 변주를 준다.
// 띠마다 가닥 수·가닥마다 굵기·밝기(_StrandVar), 일부 띠는 가는 실 대신 굵고 또렷한 심 하나(주인공 줄기, uv1.y ≥ 2, _Hero*). 띠 폭·밝기 변주는 스크립트(widthVar·brightVar)
// 12/6 17차 "렌더링할 때 직사각형으로 하잖아? 그게 너무 티나": 띠(네모)의 가장자리가 보이지 않게 하는 시험 값 셋(기본은 다 꺼짐, 0 / x ≥ 1).
// _HeadTaper 머리 쪽을 가늘고 옅게(꼬리만 가늘어지고 머리는 폭·알파 100%로 잘려 있었다) / _ViewFade 실 방향이 눈 쪽을 똑바로 향한 조각을 옅게
// (한 메시에서만. 폭은 그대로인데 길이만 짧아져 납작한 네모로 보이니까) / _EdgeSoft 띠 테두리 안쪽까지 옅게(가는 실이 띠 테두리에서 직선으로 잘리지 않게)
Shader "BladeTrail/Healer/HandStreak"
{
    Properties
    {
        _Intensity ("밝기", Range(0, 4)) = 1.4
        _Coverage ("배경을 덮는 정도", Range(0, 1)) = 0.6
        _CoreWidth ("심 굵기 (선 폭 대비)", Range(0.02, 0.5)) = 0.12
        _HaloWidth ("번지는 빛 굵기 (선 폭 대비)", Range(0.05, 1)) = 0.45
        _HaloAmt ("번지는 빛 세기", Range(0, 1)) = 0.35
        _CoreWhite ("심이 흰빛 쪽으로 가는 정도", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("스텐실 비교 (Always: 모델 위로 지나가는 부분도 그림, NotEqual: 손 윤곽 바깥만)", Float) = 8
        _NearFade ("눈 가까이 옅게 (m: 이 거리부터 ~ 이 거리까지 옅어짐)", Vector) = (0.08, 0.16, 0, 0)
        _Strands ("띠 하나에 그릴 가는 실 수 (0이면 한 줄짜리 부드러운 띠, 최대 6)", Range(0, 6)) = 0
        _StrandWidth ("가는 실 반폭 (띠 폭 대비, 화면 1.5픽셀보다 가늘어지진 않음)", Range(0.02, 0.4)) = 0.07
        _StrandWeave ("가는 실이 띠 안에서 구불구불 엇갈리는 정도 (띠 폭 대비)", Range(0, 0.4)) = 0.1
        _StrandBody ("가는 실 밑 부드러운 띠 세기 (0이면 가는 실만)", Range(0, 1)) = 0.4
        _StrandVar ("가닥마다 굵기·밝기·띠 안 가닥 수를 다르게 (0 다 같음)", Range(0, 1)) = 0
        _HeroCore ("주인공 줄기 심 반폭 (띠 폭 대비, uv1.y에 2를 더한 띠)", Range(0.03, 0.5)) = 0.15
        _HeroBright ("주인공 줄기 심 밝기", Range(0, 3)) = 1.3
        _HeroBody ("주인공 줄기 밑 부드러운 빛", Range(0, 1)) = 0.3
        _HeadTaper ("머리 쪽을 가늘고 옅게 (선 길이 대비 이 길이만큼, 0 끔)", Range(0, 0.5)) = 0
        _ViewFade ("눈 쪽을 똑바로 향한 조각 옅게 (실 방향과 시선의 |cos|가 x부터 y까지 옅어짐, x ≥ 1 끔, 한 메시만)", Vector) = (1, 1, 0, 0)
        _EdgeSoft ("띠 테두리 여유 (띠 폭 대비, 테두리에서 이만큼 안쪽까지 옅게, 0 끔)", Range(0, 0.3)) = 0
        [HideInInspector] _Billboard ("한 메시: 셰이더가 실 폭을 벌림 (스크립트가 켬)", Float) = 0
        [HideInInspector] _Fade ("세기 (스크립트: 켜짐·선마다 생겨나고 사라짐)", Float) = 1
    }
    SubShader
    {
        // 손 빛(3900~3904) 다음에 그린다
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual   // 팔 뒤로 도는 부분은 팔에 가려진다
            Cull Off
            // _StencilComp NotEqual이면 손이 보이는 픽셀(가림막이 스텐실 표시)엔 안 그린다(손 윤곽 바깥만, 9차까지).
            // 12/6 10차부터 Always: 실이 모델 위로 지나가는 부분도 보여서 팔 전체를 감아 흐르는 게 보인다
            Stencil { Ref 128 ReadMask 128 WriteMask 0 Comp [_StencilComp] }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float _Intensity, _Coverage, _CoreWidth, _HaloWidth, _HaloAmt, _CoreWhite, _Fade, _Billboard;
            float _Strands, _StrandWidth, _StrandWeave, _StrandBody, _StrandVar, _HeroCore, _HeroBright, _HeroBody;
            float _HeadTaper, _EdgeSoft;
            float4 _NearFade, _ViewFade;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;     // 한 메시: 실 방향
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;     // 한 메시: x = 반폭 (m), y = 띠마다 랜덤 값 (0~1, 가는 실 자리용. 주인공 줄기는 2~3)
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                float camDist : TEXCOORD1;   // 이 눈에서 거리 (팔 소매 쪽 실이 눈앞을 가로지르는 긴 줄로 보이지 않게)
                float seed : TEXCOORD2;      // 띠마다 랜덤 값
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 wp = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                o.color = v.color;
                if (_Billboard > 0.5)
                {
                    float3 wt = mul((float3x3)unity_ObjectToWorld, v.normal);
                    float3 toCam = _WorldSpaceCameraPos - wp;
                    float3 side = cross(wt, toCam);
                    float len = length(side);
                    side = len > 1e-8 ? side / len : float3(0, 0, 0);
                    // 17차: 머리 쪽 폭을 15%까지 좁힌다 (꼬리는 원래 곡선으로 가늘어짐)
                    float taper = _HeadTaper > 0.0 ? lerp(0.15, 1.0, smoothstep(0.0, _HeadTaper, v.uv.x)) : 1.0;
                    wp += side * ((v.uv.y * 2.0 - 1.0) * v.uv1.x * taper);
                    // 17차: 실 방향이 눈 쪽을 똑바로 향하면 옅게 (정점마다, 픽셀 비용 없음)
                    if (_ViewFade.x < 1.0)
                    {
                        float lt = length(wt) * length(toCam);
                        float cv = lt > 1e-10 ? abs(dot(wt, toCam)) / lt : 0.0;
                        o.color.a *= 1.0 - smoothstep(_ViewFade.x, max(_ViewFade.y, _ViewFade.x + 1e-3), cv);
                    }
                }
                o.pos = UnityWorldToClipPos(wp);
                o.uv = v.uv;
                o.camDist = distance(wp, _WorldSpaceCameraPos);
                o.seed = v.uv1.y;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float x = abs(i.uv.y - 0.5) * 2.0;   // 가운데 0 → 가장자리 1
                float core = exp(-(x * x) / max(_CoreWidth * _CoreWidth, 1e-4));
                float halo = exp(-(x * x) / max(_HaloWidth * _HaloWidth, 1e-4)) * (1.0 - x);
                float a = i.color.a * saturate(_Fade) * smoothstep(_NearFade.x, _NearFade.y, i.camDist);
                float3 c = lerp(i.color.rgb, float3(1.0, 0.97, 0.85), core * _CoreWhite);
                float body = core + halo * _HaloAmt;                    // 부드러운 띠 (빛)
                float bodyA = core * 0.85 + halo * _HaloAmt * 0.6;     // 부드러운 띠 (덮기)
                float pix = fwidth(i.uv.y) * 1.5;                       // 화면 1.5픽셀 (분기 밖에서 잰다)
                float sd = frac(i.seed);
                if (_Strands > 0.5 && i.seed > 1.5)
                {
                    // 주인공 줄기 (12/6 "가는 실이 다 똑같아서 이질감"): 가는 실 대신 또렷하고 밝은 심 하나. 대비가 크고 윤곽이 선명한 주(primary) 요소
                    float l = saturate(1.0 - abs(i.uv.y - 0.5) / max(_HeroCore, pix));
                    float ln = l * l * _HeroBright;
                    body = body * _HeroBody + ln;
                    bodyA = bodyA * _HeroBody + saturate(ln) * 0.85;
                }
                else if (_Strands > 0.5)
                {
                    // 띠 안 가는 실: 가닥 k의 자리 = 고른 간격 + 띠마다 다른 어긋남 + 길이 방향으로 구불거림(삼각파를 부드럽게, sin 대신)
                    // _StrandVar: 띠마다 가닥 수(2~_Strands)·가닥마다 굵기(0.45~1.9배)·밝기(0.2~1, 옅은 쪽이 많게)를 다르게 → 옅고 가는 보조 실과 진한 실이 섞인다
                    float y = i.uv.y;
                    float n = _Strands;
                    float nE = max(1.0, n - floor(frac(sd * 57.31 + 0.11) * (n - 1.0) * _StrandVar));   // 4가닥이면 2~4
                    float sum = 0.0;
                    [unroll] for (int k = 0; k < 6; k++)
                    {
                        float on = step(k + 0.5, nE);
                        float h1 = frac(sd * (13.13 + k * 7.77));
                        float h2 = frac(sd * (91.7 + k * 3.3) + 0.37);
                        float h3 = frac(sd * (41.9 + k * 5.1) + 0.73);
                        float hw = max(_StrandWidth * lerp(1.0, lerp(0.45, 1.9, h3), _StrandVar), pix);   // 화면 1.5픽셀보다 가늘지 않게
                        float t = frac(i.uv.x * (1.3 + h2 * 1.7) + h1);
                        float tri = abs(t * 2.0 - 1.0);
                        float wv = tri * tri * (3.0 - 2.0 * tri) * 2.0 - 1.0;
                        float cpos = clamp((k + 0.5) / nE + (h1 - 0.5) * 0.6 / nE + _StrandWeave * wv, 0.1, 0.9);
                        float l = saturate(1.0 - abs(y - cpos) / hw);
                        sum += on * l * l * lerp(lerp(0.55, 1.0, h2), 0.2 + 0.8 * h2 * h2, _StrandVar);
                    }
                    body = body * _StrandBody + sum;
                    bodyA = bodyA * _StrandBody + sum * 0.85;
                }
                // 17차: 머리 쪽 옅게 / 띠 테두리 안쪽까지 옅게 (화면 1.5픽셀보다 좁게는 안 함 → 화면에서 좁은 띠는 꽉 찬 네모 대신 부드러운 선)
                if (_HeadTaper > 0.0) a *= smoothstep(0.0, _HeadTaper, i.uv.x);
                if (_EdgeSoft > 0.0)
                {
                    float e = saturate((1.0 - x) * 0.5 / max(_EdgeSoft, pix));
                    e = e * e * (3.0 - 2.0 * e);
                    body *= e;
                    bodyA *= e;
                }
                float3 col = c * body * a * _Intensity;
                float alpha = saturate(bodyA * a * _Coverage);
                return fixed4(col, alpha);
            }
            ENDCG
        }
    }
}
