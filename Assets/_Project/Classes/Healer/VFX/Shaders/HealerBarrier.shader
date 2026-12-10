// 12/8 가드 빛 방패 시안 (기획 "B에 십자 문양을 펜던트 4개를 머리가 맞대는 모양으로 만들어. 그리고 모양은 방패처럼 보이기")
// 텍스처(VFX/Barrier/Src/barrier_bake.py, 선형): R 문양 솟은 줄 / G 문양 몸 / B 방패 부호 거리 0.5 + d/_SdRangeCm(안 +, 4회부터 24cm) / A 장식(빈 곳 무늬·안쪽 테두리, 12/8 2회)
// 텍스처 가운데 = 문양 가운데, 한 변 _SpanCm. 펼침은 uv에서 가운데 거리로 잰다 (1회는 A 채널)
// 그리는 것: 방패 테두리 띠(안쪽 _RimWidth cm) + 바깥 번짐 + 안쪽으로 옅어지는 가장자리 빛 + 옅은 막 + 문양 줄·몸 + 기운 면 빛(굽은 면이 보이게)
//  + 윤기 띠(_SheenPhase, 스크립트가 켤 때마다 0부터) + 펼침(_Open 0→1: 문양 가운데 = 두 손날 닿은 자리에서 바깥으로)
//  + 4회(12/8) 바깥 광채 + 일렁임(_Aura*, _Flow*: 손 빛처럼 쏠리는 빛 무늬, 정점에서 노이즈 계산. 0으로 두면 예전과 같음)
// 쓰는 사람은 뒷면을 본다(막이 머리 반대쪽을 봄) → 양면. 화면을 크게 덮으니 한 겹, 텍스처 한 번만 읽는다
Shader "BladeTrail/Healer/Barrier"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("방패 데이터 (R 문양 줄, G 문양 몸, B 윤곽 거리, A 장식)", 2D) = "black" {}
        _RimColor ("테두리 색 (호박빛)", Color) = (1, 0.78, 0.28, 1)
        _EmblemColor ("문양 색 (금빛)", Color) = (1, 0.86, 0.42, 1)
        _FillColor ("막 색", Color) = (1, 0.86, 0.5, 1)
        _RimWidth ("테두리 띠 폭 (cm, 텍스처 기준)", Float) = 1.6
        _RimGain ("테두리 밝기", Float) = 1.0
        _GlowOut ("바깥 번짐 (cm)", Float) = 1.8
        _InnerFall ("안쪽 가장자리 빛이 옅어지는 거리 (cm)", Float) = 5.0
        _InnerGain ("안쪽 가장자리 빛", Float) = 0.30
        _FillAlpha ("막 진하기", Float) = 0.05
        _EmblemAlpha ("문양 줄 진하기", Float) = 0.9
        _EmblemBody ("문양 몸 진하기", Float) = 0.14
        _DecorColor ("장식 색", Color) = (1, 0.82, 0.36, 1)
        _DecorAlpha ("장식 진하기 (문양보다 낮게: 주인공은 십자)", Float) = 0.5
        _SpanCm ("텍스처 한 변 (cm, 굽기 값. 12/8 3회 연 방패 때문에 100 → 116)", Float) = 116
        _Fresnel ("기운 면 빛 (굽은 면)", Float) = 0.35
        _Sheen ("윤기 띠 밝기", Float) = 0.18
        _Occlude ("뒤를 가리는 정도 (0 순수 더하기 ~ 1)", Range(0, 1)) = 0.45
        _Open ("펼침 0~1 (스크립트)", Range(0, 1)) = 1
        _SheenPhase ("윤기 띠 자리 (스크립트, -0.3~1.3)", Float) = -1
        // 12/8 4회 광채 + 일렁임 (기획 "0.73으로 가고 지금 방패가 너무 작아서 공격을 막기 조금 힘들어 보이니까 손에 일렁임처럼 방패도 조금 광채 + 일렁임 넣어줘")
        //  손 빛(HealerAuraCommon AuroraAt)처럼 방패 면 좌표의 빛 덩어리가 몇 초에 걸쳐 쏠리며 모양을 바꾸고, 밝은 자리는 광채가 멀리, 어두운 자리는 짧게 닿는다.
        //  _AuraGain · _AuraInGain · _FlowFill · _RimWaver 0이면 예전 그림과 같다.
        //  4회 셋째 판 (기획 "선은 기존처럼 굳게 유지하고 일렁임을 더 키워. 지금 방패 테두리가 일렁임에 휩쓸리잖아"): 띠 안쪽 출렁임 끔, 광채는 띠 옆 기존 빛을
        //  넘는 만큼만 얹음(둘 중 밝은 쪽) → 띠와 바로 옆은 광채 넣기 전과 같고 밖으로 밝기가 줄기만 함. 광채 끝 들쭉날쭉(닿는 길이·어두운 자리 비율·출렁임)을 키움
        //  거리 텍스처 범위 ±_SdRangeCm/2(24 → 12cm): _AuraReach × 1.02 + _AuraWaver를 11cm 안으로
        _SdRangeCm ("거리 범위 (cm, 굽기 값 SD_RANGE. HealerBarrierDev가 barrier_tex.json 값을 넣음, 12/8 4회 16 → 24)", Float) = 24
        _AuraReach ("바깥 광채가 닿는 길이 (cm, 밝은 자리 기준, 윤곽에서. 위 설명의 11cm 한계)", Float) = 8.8
        //  4회 넷째 판 (기획 "빛 세기 좀 더 강하게"): 밝은 자리 광채를 띠 옆 번짐(0.55)까지 올리고(_AuraGain × 1.2), 진한 채 가는 길이·어두운 자리 밝기·
        //  뒤 가림을 키움. 띠 옆보다 밝게 하면 선 밖 0.5cm가 같이 출렁이거나 밖에 두 번째 선이 생겨서 0.55가 위 끝
        _AuraGain ("바깥 광채 밝기 (0 = 끔, × 1.2가 띠 옆 기존 번짐 0.55를 넘지 않게)", Float) = 0.46
        _AuraShapeMin ("바깥 광채 무늬 어두운 자리 밝기 (밝은 자리 1.2 대비)", Range(0, 1.2)) = 0.7
        _AuraAlpha ("바깥 광채가 뒤를 가리는 비율 (낮을수록 더하기, 넷째 판 0.25 → 0.5. 밝은 하늘 앞 흰 구름처럼 번지는 건 그대로였음)", Range(0, 1)) = 0.5
        _AuraCutMin ("어두운 자리에서 광채가 닿는 비율 (1 = 고르게, 낮을수록 혀가 들쭉날쭉)", Range(0, 1)) = 0.2
        _AuraRampStart ("광채가 진한 채 가는 비율 (그 뒤로 옅어짐)", Range(0, 0.9)) = 0.5
        _AuraFade ("광채 끝이 옅어지는 최소 길이 (닿는 길이 비율. 넷째 판: 짧은 혀 끝이 칼로 자른 듯 끊기던 것)", Range(0.05, 1)) = 0.3
        _AuraHold ("띠 옆 고정 폭 (cm, 바깥·안쪽. 이 안은 무늬와 상관없이 밝은 자리 값이라 안 출렁임, 다음 같은 폭에 걸쳐 무늬가 들어옴. 넷째 판)", Float) = 0.7
        _AuraColor ("광채 끝 색 (금빛 + 흰색, 손 둘레 빛 _Col0과 같은 값)", Color) = (1, 0.92, 0.59, 1)
        _AuraWaver ("바깥 광채 윤곽 출렁임 (cm)", Float) = 1.5
        _FlowScale ("일렁임 결 (1/cm, 0.08 = 덩어리 약 12cm)", Float) = 0.08
        _FlowSpeed ("일렁임 속도", Float) = 0.5
        _FlowFill ("막 안 일렁임 (안쪽 가장자리 빛·막 밝기를 무늬 따라, 띠 옆은 빼고, 0 = 끔)", Float) = 0.6
        // 4회 둘째 판 (기획 "테두리가 바깥만 일렁이지 않고 안쪽도 일렁이게 하라니까"): 테두리 안쪽에도 같은 무늬로 출렁이는 광채
        //  안쪽 끝은 매듭(윤곽에서 6.4cm)·문양(7.3cm) 앞에서 멈추게: 띠 1.6 + 4 × 1.02 + 0.6 = 6.3cm
        _AuraInReach ("안쪽 광채가 닿는 길이 (cm, 밝은 자리 기준, 띠 안쪽 가장자리에서)", Float) = 4.0
        //  넷째 판: 안쪽도 윤곽 위 가장 가까운 점의 무늬로(바깥과 같은 flow.zw) — 세기를 올리니 띠에서 떨어진 섬이 솟아서
        _AuraInGain ("안쪽 광채 밝기 (0 = 끔, × 1.2가 띠 밝기 약 1.07보다 한참 낮게)", Float) = 0.6
        _AuraInShapeMin ("안쪽 광채 무늬 어두운 자리 밝기 (밝은 자리 1.2 대비, 낮을수록 출렁임이 큼)", Range(0, 1.2)) = 0.3
        _AuraInRampStart ("안쪽 광채가 진한 채 가는 비율", Range(0, 0.9)) = 0.4
        _AuraInWaver ("안쪽 광채 윤곽 출렁임 (cm)", Float) = 0.6
        _RimWaver ("테두리 띠 안쪽 가장자리 출렁임 (cm, 셋째 판에서 0: 선은 굳게)", Float) = 0
        // 4회 막 덮개 (기획 "방패 안쪽도 너무 투명하지 말고 불투명하게 씌워"): 윤곽 안을 선·문양 밑에서 한 겹 가림
        _VeilAlpha ("막 덮개가 뒤를 가리는 비율 (0 = 덮개 전처럼 거의 투명, 1 = 완전히 가림)", Range(0, 1)) = 0.6
        _VeilColor ("막 덮개 색 (선·문양보다 어두운 금빛이라 문양이 덮개 위에서 읽힘, 감마 공간 값)", Color) = (0.55, 0.43, 0.2, 1)
        _VeilFlow ("막 덮개 밝기가 막 안 일렁임을 따르는 정도", Range(0, 1)) = 0.5
    }
    SubShader
    {
        // 손 빛(Transparent+10)·펜던트 광채(+18)보다 먼저: 방패는 손보다 5cm 이상 멀다
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" "IgnoreProjector"="True" }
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

            sampler2D _MainTex;
            float4 _RimColor, _EmblemColor, _FillColor, _DecorColor;
            float _DecorAlpha, _SpanCm;
            float _RimWidth, _RimGain, _GlowOut, _InnerFall, _InnerGain, _FillAlpha, _EmblemAlpha, _EmblemBody, _Fresnel, _Sheen, _Occlude, _Open, _SheenPhase;
            float4 _AuraColor;
            float _AuraReach, _AuraGain, _AuraAlpha, _AuraCutMin, _AuraRampStart, _AuraWaver, _FlowScale, _FlowSpeed, _FlowFill;
            float _AuraInReach, _AuraInGain, _RimWaver;
            float _SdRangeCm, _AuraInWaver;
            float _AuraShapeMin, _AuraFade, _AuraInShapeMin, _AuraInRampStart, _AuraHold;
            float4 _VeilColor;
            float _VeilAlpha, _VeilFlow;

            // 노이즈는 HealerAuraCommon.cginc(손 빛)에서 복사: include하면 손 쪽 값·튜닝이 방패에 같이 묶인다
            float3 bhash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx) * 2.0 - 1.0;
            }
            float bnoise3(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float n000 = dot(bhash33(i), f);
                float n100 = dot(bhash33(i + float3(1, 0, 0)), f - float3(1, 0, 0));
                float n010 = dot(bhash33(i + float3(0, 1, 0)), f - float3(0, 1, 0));
                float n110 = dot(bhash33(i + float3(1, 1, 0)), f - float3(1, 1, 0));
                float n001 = dot(bhash33(i + float3(0, 0, 1)), f - float3(0, 0, 1));
                float n101 = dot(bhash33(i + float3(1, 0, 1)), f - float3(1, 0, 1));
                float n011 = dot(bhash33(i + float3(0, 1, 1)), f - float3(0, 1, 1));
                float n111 = dot(bhash33(i + float3(1, 1, 1)), f - float3(1, 1, 1));
                float n = lerp(lerp(lerp(n000, n100, u.x), lerp(n010, n110, u.x), u.y),
                               lerp(lerp(n001, n101, u.x), lerp(n011, n111, u.x), u.y), u.z);
                return saturate(n * 0.75 + 0.5);
            }
            // 한쪽으로 흐르지 않고 이리저리 쏠리며 모양만 바뀜 (손 빛 slosh와 같은 식)
            float bslosh(float3 q, float t)
            {
                float3 s1 = float3(sin(t * 1.66), sin(t * 1.22 + 1.3), sin(t * 1.42 + 2.1));
                float3 s2 = float3(sin(t * 1.37 * 1.66 + 2.4), sin(t * 1.37 * 1.22 + 0.2), sin(t * 1.37 * 1.42 + 1.1));
                float a = bnoise3(q + s1 * 0.6);
                float b = bnoise3(q * 2.17 + s2 * 0.5 + 3.7);
                return a * 0.62 + b * 0.38;
            }

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 nw : TEXCOORD1;
                float3 vw : TEXCOORD2;
                // x 빛 무늬(대략 0.5 중심), y 광채 윤곽 출렁임 — 제자리 무늬(막 안·안쪽 광채). z·w 같은 값을 윤곽 위 가장 가까운 점에서 잰 것(바깥 광채).
                // 정점(1.5cm 칸)에서 계산: 덩어리가 12cm라 보간으로 충분
                float4 flow : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            void FlowAt(float2 pcm, out float n, out float wb)
            {
                float3 q = float3(pcm * _FlowScale, 0.0);
                float t = _Time.y * _FlowSpeed;
                float w = bslosh(q * 0.55 + 7.3, t * 0.7 + 4.0);
                n = bslosh(q + (w - 0.5) * 2.4, t);
                wb = bslosh(q * 1.6 + 11.0, _Time.y * 0.65);
            }
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.nw = UnityObjectToWorldNormal(v.normal);
                o.vw = _WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz;
                // 방패 면 좌표(cm, 문양 가운데 0)라 무늬가 방패에 붙어 있다 (두 눈·머리 움직임에 안 미끄러짐)
                o.flow = float4(0.5, 0.5, 0.5, 0.5);
                if (_AuraGain > 0.0 || _FlowFill > 0.0 || _AuraInGain > 0.0 || _RimWaver > 0.0)
                {
                    float2 p = (v.uv - 0.5) * _SpanCm;
                    float n0, w0, n1, w1;
                    FlowAt(p, n0, w0);
                    // 4회 셋째 판: 바깥 광채는 윤곽 위 가장 가까운 점의 무늬로 — 광채 혀가 윤곽에서 곧게 뻗고, 밝은 무늬가 어두운 자리 바깥에 와도
                    //  떨어진 덩어리(두 번째 선처럼 보이는 섬)가 안 생긴다. 거리 텍스처 기울기로 윤곽 쪽 방향을 잰다:
                    //  거리가 0.1cm 단위(8비트)라 가까운 차이는 방향이 흔들려 무늬가 튀었다(미리보기) → 양쪽 1cm 차이
                    float e = 1.0 / _SpanCm;
                    float b0 = tex2Dlod(_MainTex, float4(v.uv, 0, 0)).b;
                    float bx = tex2Dlod(_MainTex, float4(v.uv + float2(e, 0), 0, 0)).b - tex2Dlod(_MainTex, float4(v.uv - float2(e, 0), 0, 0)).b;
                    float by = tex2Dlod(_MainTex, float4(v.uv + float2(0, e), 0, 0)).b - tex2Dlod(_MainTex, float4(v.uv - float2(0, e), 0, 0)).b;
                    float dv = (b0 - 0.5) * _SdRangeCm;
                    float2 g = float2(bx, by) * _SdRangeCm / 2.0;   // 안쪽을 향함, 길이 약 1
                    float gl = length(g);
                    float2 pr = p - (gl > 0.2 ? g / gl : float2(0, 0)) * dv;   // 바깥·안쪽 정점 다 윤곽으로 (넷째 판 전엔 바깥만. 거리 끝 ±12cm는 기울기 0 → 제자리, 안쪽 광채는 6.3cm까지라 무관)
                    FlowAt(pr, n1, w1);
                    o.flow = float4(n0, w0, n1, w1);
                }
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float4 t = tex2D(_MainTex, i.uv);
                float d = (t.b - 0.5) * _SdRangeCm;      // cm, 안 + (4회 전까지 16 고정)
                float inside = smoothstep(-0.15, 0.15, d);
                float w = max(fwidth(d), 0.02);

                // 4회 일렁임 무늬: aN 빛 무늬 0~1, wob 출렁임 -1~1 (정점에서 계산한 값)
                float aN = smoothstep(0.34, 0.66, i.flow.x);
                float wob = smoothstep(0.3, 0.7, i.flow.y) * 2.0 - 1.0;

                // 테두리 띠 + 바깥 번짐 + 안쪽 가장자리 빛. 띠 안쪽 가장자리만 ±_RimWaver 출렁임(바깥 윤곽 d = 0은 그대로)
                float rw = _RimWidth + _RimWaver * clamp(wob * 0.5 + (aN * 2.0 - 1.0) * 0.5, -1.0, 1.0);
                float band = smoothstep(-w, w, d) * (1.0 - smoothstep(rw - w, rw + w, d));
                float outer = exp(min(d, 0.0) / max(_GlowOut, 0.01)) * (1.0 - inside);
                float inner = exp(-max(d, 0.0) / max(_InnerFall, 0.01)) * inside;

                // 4회 광채: 무늬 밝은 자리(aN 1)는 광채가 닿는 길이 끝까지, 어두운 자리는 _AuraCutMin만큼만. 테두리·문양에 쓰는 d는 안 흔든다
                //  셋째 판: 광채를 띠 옆 기존 빛에 더하지 않고 넘는 만큼만 얹는다(= 둘 중 밝은 쪽). 띠 바로 옆은 기존 빛이 더 밝아 광채 넣기 전과 같고,
                //  밖으로 갈수록 밝기가 줄기만 해서 두 번째 선이 안 생긴다. 출렁임(wob)은 광채 끝 자리에만
                //  넷째 판: 바깥·안쪽 다 윤곽 위 가장 가까운 점의 무늬(flow.zw)를 쓴다. 혀 끝은 적어도 닿는 길이의 _AuraFade만큼 걸쳐 옅어짐
                float aNo = smoothstep(0.34, 0.66, i.flow.z);
                float wobO = smoothstep(0.3, 0.7, i.flow.w) * 2.0 - 1.0;
                float reachO = lerp(_AuraCutMin, 1.02, aNo);
                //  띠 옆 _AuraHold cm는 무늬와 상관없이 밝은 자리 값(닿는 길이 1.02, 밝기 1.2)으로 고정 → 선 바로 옆이 안 출렁이고, 다음 _AuraHold cm에 걸쳐 무늬대로
                //  (띠에서 멀어질수록 닿는 길이·밝기가 줄기만 해서 밖으로 밝기가 줄기만 함)
                // 바깥: 윤곽(d = 0)에서 밖으로
                float outerA = outer * 0.55;
                float hO = smoothstep(_AuraHold, _AuraHold * 2.0 + 0.001, -d);
                float reachOh = lerp(1.02, reachO, hO);
                float fa = (-d + _AuraWaver * wobO) / max(_AuraReach, 0.01);
                float aramp = saturate((reachOh - fa) / max(reachOh - _AuraRampStart, _AuraFade));
                float aura = max(aramp * aramp * (1.0 - inside) * _AuraGain * lerp(1.2, lerp(_AuraShapeMin, 1.2, aNo), hO) - outerA, 0.0) * _RimGain;
                float3 auraCol = lerp(_RimColor.rgb, _AuraColor.rgb, saturate(fa));
                // 막 안 일렁임: 띠와 그 옆 0.5cm는 1(선 밝기 고정), 2.5cm 안쪽부터 무늬 따라
                float flowK = lerp(1.0, lerp(1.0 - 0.5 * _FlowFill, 1.0 + _FlowFill, aN), smoothstep(rw + 0.5, rw + 2.5, d));
                // 안쪽: 띠 안쪽 가장자리(rw)에서 안으로(띠 위엔 안 얹음). 출렁임은 바깥과 반대 방향(밝은 자리에서 양쪽 광채가 같이 길어짐)
                float innerA = inner * _InnerGain * flowK;
                float hI = smoothstep(_AuraHold, _AuraHold * 2.0 + 0.001, d - rw);
                float reachIh = lerp(1.02, reachO, hI);
                float fi = (d - rw - _AuraInWaver * wobO) / max(_AuraInReach, 0.01);
                float iramp = saturate((reachIh - fi) / max(reachIh - _AuraInRampStart, _AuraFade));
                float auraIn = max(iramp * iramp * smoothstep(rw - w, rw + w, d) * _AuraInGain * lerp(1.2, lerp(_AuraInShapeMin, 1.2, aNo), hI) - innerA, 0.0) * _RimGain;
                float3 auraInCol = lerp(_RimColor.rgb, _AuraColor.rgb, saturate(fi));

                float rimA = (band * 0.85 + outerA + innerA) * _RimGain;

                // 굽은 면: 시선과 기울수록 막이 조금 진해진다 (양면이라 abs)
                float3 n = normalize(i.nw), vd = normalize(i.vw);
                float fres = pow(1.0 - saturate(abs(dot(n, vd))), 3.0) * _Fresnel * inside;

                // 윤기 띠: 왼쪽 위에서 오른쪽 아래로 한 번 훑음
                float sd = dot(i.uv - 0.5, normalize(float2(0.6, -0.8))) / 0.9 + 0.5;
                float sheen = exp(-pow((sd - _SheenPhase) / 0.06, 2.0)) * _Sheen * inside;

                float emb = t.r * _EmblemAlpha + t.g * _EmblemBody;
                float dec = t.a * _DecorAlpha * (1.0 - saturate(t.g * 4.0));
                float fill = _FillAlpha * inside * flowK + fres + sheen;

                // 펼침: 문양 가운데에서 바깥으로 (rc = 가운데 거리/60cm), 앞머리에 밝은 띠
                float rc = length(i.uv - 0.5) * _SpanCm / 60.0;
                float R = _Open * 1.05;
                float open = 1.0 - smoothstep(R - 0.05, R, rc);
                float front = (_Open < 0.999) ? exp(-pow((rc - R) / 0.025, 2.0)) * 0.8 * inside : 0.0;

                float3 col = _RimColor.rgb * rimA + _EmblemColor.rgb * emb + _DecorColor.rgb * dec + _FillColor.rgb * fill + _EmblemColor.rgb * front + auraCol * aura + auraInCol * auraIn;
                float a = saturate(rimA + emb + dec + fill + front + (aura + auraIn) * _AuraAlpha);
                col *= open;
                a *= open;
                a *= _Occlude;
                // 4회 막 덮개 (기획 "방패 안쪽도 너무 투명하지 말고 불투명하게 씌워"): 선·문양·광채(위 col, a) 밑에 깔리는 한 겹.
                //  위 겹이 덮개 위에 얹힘(앞 겹 + (1 - 앞 겹 가림) × 덮개) → 선·문양 그림은 그대로, 그 사이로 보이던 뒤만 _VeilAlpha만큼 가려짐
                //  덮개 밝기는 막 안 일렁임(flowK)을 _VeilFlow만큼 따라감. _VeilAlpha 0이면 덮개 전과 같음
                float veil = _VeilAlpha * inside * open;
                float3 veilCol = _VeilColor.rgb * lerp(1.0, flowK, _VeilFlow) * veil;
                col += (1.0 - a) * veilCol;
                a = 1.0 - (1.0 - a) * (1.0 - veil);
                return float4(col, a);
            }
            ENDCG
        }
    }
    Fallback Off
}
