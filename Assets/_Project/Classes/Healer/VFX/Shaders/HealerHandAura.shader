// 힐러 빛손: 손·팔 모델 윤곽 바깥의 빛 (시안, 12/5 7차). 같은 셰이더를 값만 달리해 두 겹으로 쓴다:
//  - 붙은 띠(M_HandAura): 8mm만 고르게 부풀려 손가락마다 따로 감싸는 선명한 테두리
//  - 바깥 겹(M_HandAuraVeil): 4cm쯤 부풀린 넓은 빛. 두께가 ±1.6cm 크게 출렁이고, 끝이 빛 무늬 밝기에 따라 들쭉날쭉하다
// 손 메시를 한 겹 더 그린다(HealerHandAura가 같은 뼈대로 복제). 부풀린 껍데기를 그리되
//  - 손이 보이는 픽셀은 가림막(HandAuraMask)이 스텐실로 막아 둬서, 손 윤곽 바깥에만 그려진다
//    (손 위 빛은 가림막이 맡는다: 가장자리 빛 + 표면 전체의 옅은 빛 → 손 위와 바깥이 한 줄로 이어진다)
//  - 단계가 오르면 밝기와 두께가 함께 조금 커진다(두께는 단계 세기 0.75→1에 비례). 화르륵은 밝기만
//  - 바깥 겹은 몸에서 흘러나오는 흐름(_FlowStrength)이 있다: 빛 줄기가 손 표면에서 생겨 바깥으로 밀려 나가며 끝에서 흩어진다.
//    방향은 화면에서 손 윤곽 → 바깥이라 세상 위아래와 무관(위로 날아가지 않음)
//  - 빛 무늬(코드 이름 Aurora*): 손 기준 좌표의 몇 cm짜리 빛 덩어리가 몇 초에 걸쳐 휘며 이리저리 쏠린다(한쪽으로 흐르지 않음). 밝기 폭이 크다.
//    색은 노란 금빛이 대부분이고 바깥 끝·군데군데만 여명 주황(_DawnEdge, _DawnPatch). 무늬는 손에 붙어서 손을 돌리면 같이 돈다
//  - 붙은 띠는 맨 앞 껍데기 한 겹만 그린다: 같은 셰이더의 깊이 전용 머티리얼(M_HandAuraDepth)이 먼저 깊이를 써 둔다.
//    깊이 전용은 색이 거의 안 보이는 자리(알파 < _DepthCut)는 건너뛴다 → 보이는 겹 중 맨 앞 것만 (깊이 패스도 픽셀 계산을 다 한다)
//  - 바깥 겹(12/5 "자글자글"): 4cm 껍데기는 손가락·손목·팔 껍데기가 여러 장 겹친다. 맨 앞 한 장만 남기면(깊이) 앞 장이 옅어지는 자리마다
//    뒤 장이 툭 나타나 딱딱한 경계 조각이 생겼다 → 깊이 없이 겹을 옅게 쌓는다(Stack, 미리 곱한 알파, 장마다 _Coverage·_Intensity 0.25쯤).
//    겹이 많은 손 가까이가 진하고 바깥은 옅다. _ColClamp 1로 겹이 쌓여도 흰색 대신 금빛에 머문다.
//    장마다 다른 자리 무늬를 읽으면 쌓이면서 평균 나서 밋밋해진다 → _ViewPattern 1: 무늬를 시선이 손 중심 평면과 만나는 자리에서 읽어서
//    같은 픽셀의 겹들이 같은 무늬를 본다(대신 무늬가 보는 방향에 따라 달라지고, 붙은 띠·표면 빛 무늬와는 안 이어진다)
//    결(_Strand): 같은 평면에서 손 중심 → 팔꿈치 쪽 심으로부터 바깥으로 길게 뻗는 결이 시간 따라 밖으로 흐른다. _StrandLean으로 결을 팔꿈치 쪽으로 눕힌다
//    섞는 방식(_PassMode: 0 미리 곱한 알파 / 1 Min 배경 누르기 / 2 Max 빛)은 HealerHandAura.SetVeilBlend가 정한다(예전 깊이 방식·Lighten으로 되돌릴 수 있음)
//    결은 4cm 껍데기 안이라 햇살처럼 짧게 뻗어 보여서 지금은 끔(_Strand 0). 흐르는 선은 빛줄기(HealerHandStreaks)가 맡는다
//  - 각진 소매 위에선 껍데기 장이 매끈한 노멀로는 아직 안 옅어진 자리에서 끝나서 비늘 같은 딱딱한 조각이 생긴다(12/6).
//    바깥 겹을 꺼도 남고 붙은 띠를 줄이면 사라져서 → 붙은 띠만 _MaskInner/Outer 0.16 / 0.3(손·손목 둘레)
//  - _MaskCenter, _MaskInner/Outer: 손 중심에서 멀수록 사라지게(두께도 같이 줄어든다). 바깥 겹·표면 빛은 팔 끝까지 덮는 값(2 / 2.5)
// 노멀이 갈라진 메시를 부풀리면 껍데기가 쪼개지므로, 위치별로 평균 낸 매끈한 노멀을 탄젠트 칸에 구워 쓴다(_UseSmoothNormal).
// 머티리얼마다 패스 하나. 빌트인 파이프라인에서 확인. URP는 미확인.
Shader "BladeTrail/Healer/HandAura"
{
    Properties
    {
        _Col0 ("여명 주황 (바깥 끝·군데군데)", Color) = (1, 0.5, 0.12, 1)
        _Col1 ("노란 금빛 (손 쪽, 대부분)", Color) = (1, 0.84, 0.18, 1)
        _Intensity ("밝기", Range(0, 4)) = 1.3
        _Coverage ("배경을 덮는 정도 (낮을수록 투명)", Range(0, 1)) = 0.4
        _Thickness ("테두리 두께 (m)", Range(0, 0.08)) = 0.005
        _Waver ("윤곽 출렁임 (m)", Range(0, 0.03)) = 0.0015
        _WaverScale ("윤곽 출렁임 결 (1/m)", Range(1, 60)) = 14
        _WaverSpeed ("윤곽 출렁임 속도", Range(0, 5)) = 0.65
        _AuroraScale ("오로라 무늬 결 (1/m)", Range(2, 60)) = 26
        _AuroraSpeed ("오로라 속도", Range(0, 3)) = 0.5
        _AuroraFloor ("오로라 어두운 곳 밝기", Range(0, 1)) = 0.2
        _AuroraPeak ("오로라 밝은 곳 밝기", Range(0, 3)) = 1.5
        _HueScale ("색 바뀌는 결 (1/m)", Range(1, 60)) = 32
        _RidgeAmt ("가는 빛줄기 밝기 (0 = 덩어리만)", Range(0, 1)) = 0.5
        _ViewPattern ("1 = 무늬를 화면 쪽 평면(손 중심을 지나 눈을 보는 면)에 맺힌 자리로 읽는다: 겹이 여러 장이어도 같은 픽셀은 같은 무늬", Range(0, 1)) = 0
        _Strand ("흐르는 결 (0 = 덩어리 무늬만, 1 = 결만): 손·팔 심 → 바깥으로 뻗는 빛줄기가 밖으로 흐른다. _ViewPattern 1일 때만", Range(0, 1)) = 0
        _StrandScale ("결 가로 촘촘함 (1/m)", Range(5, 150)) = 45
        _StrandLen ("결 길이 방향 변화 (1/m, 작을수록 길게 뻗음)", Range(1, 60)) = 12
        _StrandSpeed ("결이 밖으로 흐르는 속도", Range(0, 3)) = 0.35
        _StrandRoot ("결 뿌리 반지름 (m, 손끝 쪽에서 결이 갈라지는 정도)", Range(0, 0.1)) = 0.03
        _StrandLean ("결이 팔꿈치 쪽으로 눕는 정도 (0 = 곧게 바깥으로)", Range(0, 2)) = 0
        [HideInInspector] _AuraCore1 ("팔 심 끝 (팔꿈치 쪽, 스크립트)", Vector) = (0, 0, 0, 0)
        _ColClamp ("색에 넣는 무늬 밝기 상한 (겹을 쌓을 때 1이면 하얗게 안 뜨고 금빛으로 모인다)", Range(0.2, 4)) = 4
        _DawnEdge ("바깥 끝이 주황으로 가는 정도", Range(0, 2)) = 0.9
        _DawnPatch ("군데군데 주황 자리 세기", Range(0, 6)) = 2
        _CutMin ("어두운 곳에서 띠가 들어오는 정도 (1 = 안 들어옴)", Range(0, 1)) = 0.8
        _RampStart ("띠 안쪽 밝기 유지 구간 (윤곽 각도)", Range(0, 0.9)) = 0.45
        _Concentrate ("손 쪽에 몰기 (0 = 그대로, 1이면 밝기가 손에서 멀어질수록 한 번 더 빨리 줄어든다)", Range(0, 4)) = 0
        _GrainAmt ("알갱이 밀도 (0 = 끔): 손 가까이는 빽빽하고 바깥으로 갈수록 듬성듬성", Range(0, 1)) = 0
        _GrainScale ("알갱이 크기 결 (1/m, 클수록 잘다)", Range(50, 2000)) = 500
        _GrainSpeed ("알갱이가 바뀌는 속도", Range(0, 5)) = 0.8
        _GrainSoft ("알갱이 가장자리 부드러움 (작을수록 또렷)", Range(0.01, 0.4)) = 0.05
        _SparkAmt ("밝은 결 세기 (0 = 끔): 광채가 옅어지는 자리에 부드러운 밝은 덩이를 더해 손 쪽 촘촘 → 바깥 듬성으로 번지게", Range(0, 2)) = 0
        _SparkScale ("밝은 결 크기 (1/m, 클수록 잘다)", Range(30, 1500)) = 200
        _SparkSoft ("밝은 결 가장자리 부드러움", Range(0.01, 0.4)) = 0.12
        _SparkSpeed ("밝은 결이 바뀌는 속도", Range(0, 3)) = 0.3
        _GrainSolid ("알갱이 구멍 막기: 손 쪽 밝기 비율(ramp)이 이 값보다 크면 구멍 없이 꽉 (0.25 폭으로 풀림, 2 = 끔)", Range(0, 2)) = 2
        _NearFade ("눈 가까이서 흐려짐 (x 다 사라지는 거리, y 다 보이는 거리, m)", Vector) = (0.06, 0.12, 0, 0)
        _FlowStrength ("몸에서 흘러나오는 흐름 (0 = 제자리 출렁임만, 1 = 무늬가 바깥으로 흐름)", Range(0, 1)) = 0
        _FlowSpeed ("흐름 속도", Range(0, 3)) = 0.7
        _FlowStretch ("흐름 방향 무늬 결 (클수록 겹 안에 덩어리가 여러 개)", Range(0.2, 6)) = 2
        _MaskInner ("빛 범위 안쪽 (m, 손 중심에서)", Range(0, 3)) = 2
        _MaskOuter ("빛 범위 바깥 (m)", Range(0, 3)) = 2.5
        [HideInInspector] _ColorMask ("색 쓰기 (깊이 전용 머티리얼은 0)", Float) = 15
        [HideInInspector] _ZWrite ("깊이 쓰기 (깊이 전용 머티리얼은 1)", Float) = 0
        [HideInInspector] _StencilComp ("스텐실 비교 (색 6 NotEqual, 깊이 8 Always)", Float) = 6
        [HideInInspector] _DepthCut ("깊이 전용: 색이 이 알파보다 옅은 곳은 깊이를 안 쓴다 (색 머티리얼은 0)", Float) = 0
        _TintFloor ("배경 누르기(_PassMode 1): 다 덮은 자리의 금빛 밝기 (1 = 안 누름)", Range(0, 1)) = 0.85
        _TintGain ("배경 누르기 세기 배수 (옅은 꼬리도 밝은 배경 위에서 보이게)", Range(0, 8)) = 1
        _GlowGain ("빛(_PassMode 2) 밝기 배수", Range(0, 4)) = 1
        [HideInInspector] _VeilBlend ("바깥 겹 섞는 방식 기록 (0 깊이, 1 밝은 쪽만, 2 옅게 쌓기 — HealerHandAura.SetVeilBlend)", Float) = 0
        [HideInInspector] _PassMode ("0 미리 곱한 알파 / 1 배경을 금빛 쪽으로 누르기(Min) / 2 빛(Max)", Float) = 0
        [HideInInspector] _BlendOp ("섞기 연산 (Add 0, Min 3, Max 4)", Float) = 0
        [HideInInspector] _SrcBlend ("", Float) = 1
        [HideInInspector] _DstBlend ("", Float) = 10
        [HideInInspector] _SignedFacing ("1 = 접혀 뒤집힌 껍데기 면은 안 그린다, 0 = 예전(앞뒤 구분 없이)", Float) = 1
        [HideInInspector] _Amount ("세기 (스크립트)", Float) = 1
        [HideInInspector] _Flare ("화르륵 (스크립트)", Float) = 0
        [HideInInspector] _ThickMul ("두께 배수 (스크립트)", Float) = 1
        [HideInInspector] _MaskCenter ("손 중심 (스크립트)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _UseSmoothNormal ("매끈한 노멀 (스크립트)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            BlendOp [_BlendOp]           // _PassMode 0: Add + One OneMinusSrcAlpha (미리 곱한 알파: 빛은 더하고, 알파만큼만 뒤를 덮는다)
            Blend [_SrcBlend] [_DstBlend] //  1·2: Min·Max (섞는 비율은 안 쓴다)
            ColorMask [_ColorMask]
            ZWrite [_ZWrite]
            ZTest LEqual                 // 붙은 띠 색: 깊이 전용이 써 둔 맨 앞 겹과 같은 깊이만 통과
            Cull Back
            // 색 머티리얼은 가림막이 표시한 손 픽셀을 건너뛴다
            Stencil { Ref 128 ReadMask 128 WriteMask 0 Comp [_StencilComp] }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "HealerAuraCommon.cginc"

            float _Intensity, _Coverage, _Thickness, _Waver, _WaverScale, _WaverSpeed, _CutMin, _RampStart, _ThickMul;
            float _FlowStrength, _FlowSpeed, _FlowStretch, _DepthCut, _SignedFacing, _PassMode, _TintFloor, _TintGain, _GlowGain, _ColClamp, _ViewPattern;
            float _Strand, _StrandScale, _StrandLen, _StrandSpeed, _StrandRoot, _StrandLean;
            float _Concentrate, _GrainAmt, _GrainScale, _GrainSpeed, _GrainSoft, _GrainSolid, _SparkAmt, _SparkScale, _SparkSoft, _SparkSpeed;
            float4 _AuraCore1;
            float4 _NearFade;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wPos : TEXCOORD0;
                float3 wN : TEXCOORD1;
                float3 hp : TEXCOORD2;    // 부풀리기 전 손 표면의 손 기준 위치 (m): 가림막 쪽 무늬와 같은 자리
                float mask : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 nObj = _UseSmoothNormal > 0.5 ? v.tangent.xyz : v.normal;
                float3 wPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 wN = normalize(UnityObjectToWorldNormal(nObj));
                float3 hp = mul(_WorldToHand, float4(wPos, 1.0)).xyz;
                float t = _Time.y * _AuroraSpeed;
                float mask = AuraMask(wPos);

                // 껍데기 두께: 기본 두께 + 출렁임 (위치·시간 노이즈, 같은 자리 정점은 같이 움직인다. 붙은 띠는 23차부터 ±3mm, 바깥 겹 ±3mm)
                // 껍데기 두께 출렁임: -1..1로 넓혀서 _Waver가 실제 출렁이는 폭(m)이 되게. 한쪽으로 흐르지 않게 slosh
                float wob = smoothstep(0.3, 0.7, slosh(hp * _WaverScale, _Time.y * _WaverSpeed)) * 2.0 - 1.0;
                float thick = _Thickness * _ThickMul + _Waver * wob;
                wPos += wN * max(thick, 0.0) * saturate(_Amount) * mask;

                o.pos = UnityWorldToClipPos(wPos);
                o.wPos = wPos;
                o.wN = wN;
                o.hp = hp;
                o.mask = mask;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 V = normalize(UnityWorldSpaceViewDir(i.wPos));
                float3 N = normalize(i.wN);
                // 부풀린 껍데기는 오목한 자리(소매 주름 등)에서 접혀 뒤집힌 면이 생긴다: 앞을 향해 그려지지만 노멀은 뒤를 본다.
                // abs로 재면 그 면이 진하게 그려져 직선 모서리 조각이 번쩍였다(12/5). _SignedFacing 1이면 뒤를 보는 면은 윤곽처럼(0) 취급
                float nv = dot(N, V);
                float d = saturate(_SignedFacing > 0.5 ? nv : abs(nv));
                float f = 1.0 - d;   // 껍데기 윤곽(바깥 끝)으로 갈수록 1

                // 몸에서 흘러나오는 흐름: u는 화면에서 손 윤곽 → 껍데기 끝으로 고르게 커지는 바깥쪽 거리(sin).
                // 오로라 무늬를 u와 시간으로 밀어서 읽는다 → 밝은 덩어리·빛줄기(와 그 끝)가 손 쪽에서 생겨 바깥으로 밀려 나가며 흩어진다.
                // 따로 줄기 노이즈를 얹으면 오로라 밝기 변화(0.2~2배)에 묻혀 안 보여서 무늬 자체를 흘린다 (12/5 확인)
                float u = sqrt(saturate(1.0 - d * d));
                float s = (u * _FlowStretch - _Time.y * _FlowSpeed) * _FlowStrength;
                float t = _Time.y * _AuroraSpeed;
                float g;
                // _ViewPattern: 이 픽셀로 오는 시선이 손 중심을 지나 눈을 보는 평면과 만나는 자리(손 기준)로 무늬를 읽는다.
                // 겹을 옅게 쌓으면(Stack) 겹마다 다른 자리 무늬가 평균 나서 밋밋해지는데, 이러면 같은 픽셀의 겹들이 같은 무늬를 본다
                float3 hpP = i.hp;
                float strandV = 0.5, strandG = 0.5, strandOn = 0.0;
                if (_ViewPattern > 0.5)
                {
                    float3 cam = _WorldSpaceCameraPos;
                    float3 pn = normalize(cam - _MaskCenter.xyz);
                    float3 ray = i.wPos - cam;
                    float3 H = cam + ray * (dot(_MaskCenter.xyz - cam, pn) / min(dot(ray, pn), -1e-4));
                    hpP = mul(_WorldToHand, float4(H, 1.0)).xyz;
                    // 흐르는 결 (12/5 "결이 흐르는 느낌"): 같은 평면에서 손 중심 → 팔꿈치 쪽 심(선분)으로부터 바깥 방향(er)과 거리(dd)를 잰다.
                    // 결 하나는 심 위 자리 + 방향(뿌리)으로 정해지고 바깥으로 길게 뻗으며, 시간이 가면 무늬가 밖으로 밀려 나간다
                    if (_Strand > 0.001)
                    {
                        float3 A = _MaskCenter.xyz;
                        float3 rB = _AuraCore1.xyz - cam;
                        float3 B = cam + rB * (dot(A - cam, pn) / min(dot(rB, pn), -1e-4));
                        float3 ab = B - A;
                        float3 cc = A + ab * saturate(dot(H - A, ab) / max(dot(ab, ab), 1e-6));
                        float3 rv = H - cc;
                        float dd = length(rv);
                        float3 er = rv / max(dd, 1e-5);
                        // 눕히기: 바깥 픽셀일수록 손끝 쪽 뿌리의 결을 그린다 → 결 하나가 바깥으로 가며 팔꿈치 쪽으로 비스듬히 눕는다(곧은 햇살 대신)
                        float3 abN = ab / max(length(ab), 1e-5);
                        float3 rootH = mul(_WorldToHand, float4(cc + er * _StrandRoot - abN * (dd * _StrandLean), 1.0)).xyz;
                        float3 erH = mul((float3x3)_WorldToHand, er);
                        float w = dd * _StrandLen - _Time.y * _StrandSpeed;
                        float3 q = rootH * _StrandScale + erH * w;
                        float n1 = noise3(q);
                        float n2 = noise3(q * float3(2.1, 2.1, 2.1) + erH * (w * 0.6) + 7.7);
                        strandV = smoothstep(0.3, 0.8, n1 * 0.65 + n2 * 0.35);
                        strandG = noise3(rootH * (_StrandScale * 0.45) + erH * (w * 0.5) + 19.1);
                        strandOn = _Strand;
                    }
                }
                float a = AuroraAt(hpP + float3(0.8, 0.5, -0.6) * (s / _AuroraScale), t, g);
                a = lerp(a, lerp(_AuroraFloor, _AuroraPeak, strandV), strandOn);
                g = lerp(g, strandG, strandOn);
                float aN = saturate((a - _AuroraFloor) / max(_AuroraPeak - _AuroraFloor, 0.01));

                // 손에 붙은 쪽이 밝고 바깥 끝으로 옅어진다. 밝은 곳은 껍데기 끝까지, 어두운 곳은 조금 덜 뻗는다
                float reach = lerp(_CutMin, 1.02, aN);
                float ramp = saturate((reach - f) / max(reach - _RampStart, 0.05));
                float k = ramp * ramp * i.mask * saturate(_Amount);
                // 12/6 27차 ("b, c 둘 다 좋은데 밀도 차이를 줄 순 없나? 가까울수록 진하고 촘촘하게"): 기본값(0, 0)이면 k를 그대로 둔다(곱하는 값이 정확히 1)
                //  ramp는 손 쪽 1 → 띠 끝 0. 윤곽 각도로 재서 손가락처럼 가는 자리는 보이는 띠가 ramp 높은 쪽에서 시작한다(넓은 손등 가장자리보다 진함)
                k *= pow(max(ramp, 1e-5), _Concentrate);
                if (_GrainAmt > 0.001)
                {
                    // 알갱이: 손 기준 자리 노이즈를 손에서 멀수록 높은 문턱으로 자른다 → 손 쪽은 거의 다 남고 바깥은 몇 알만
                    // 자리는 hpP(_ViewPattern 0이면 i.hp 그대로): 바깥 겹(옅게 쌓기)은 겹마다 같은 알갱이를 봐야 평균 나서 안 사라진다(28차)
                    float gn = noise3(hpP * _GrainScale + float3(0.0, 0.0, _Time.y * _GrainSpeed));
                    float thr = lerp(0.15, 0.78, saturate(1.0 - ramp));
                    // 30차: 진한 안쪽은 구멍을 안 낸다. 문턱이 낮은 손 쪽에서 드물게 낮은 노이즈 자리가 통째로 빠져 노란 광채 속 어두운 점(배경이 비침)이 됐다(diag45).
                    //  _GrainSolid 2(기본)면 smoothstep이 늘 0이라 예전과 같고, 값을 줄이면 그 ramp보다 손 쪽은 꽉 찬다(바깥 알갱이는 그대로)
                    float solid = smoothstep(_GrainSolid - 0.25, _GrainSolid, ramp);
                    k *= lerp(1.0, max(smoothstep(thr - _GrainSoft, thr + _GrainSoft, gn), solid), _GrainAmt);
                }
                if (_SparkAmt > 0.001)
                {
                    // 31차 밝은 결 ("알갱이가 알갱이로 느껴지면 안 돼"): 떨어진 점이 아니라 광채에 붙은 부드러운 덩이. 세기는 ramp²로 광채와 같이 줄고,
                    //  손 쪽(ramp 0.6~0.9)은 매끈하게 두고 껍데기 끝(ramp 0.05~0.3)에선 0이 돼 껍데기 윤곽이 안 드러난다. 문턱이 바깥으로 갈수록 높아 손 쪽 촘촘 → 바깥 듬성.
                    //  두 옥타브라 동글동글한 알보다 구름 결에 가깝다. 자리는 hpP(겹마다 같은 결)
                    float3 sq = hpP * _SparkScale + float3(0.0, 0.0, _Time.y * _SparkSpeed) + 31.7;
                    float sn = noise3(sq) * 0.62 + noise3(sq * 2.13 + 5.3) * 0.38;
                    float thrS = lerp(0.40, 0.62, saturate(1.0 - ramp));
                    float zone = smoothstep(0.05, 0.3, ramp) * (1.0 - smoothstep(0.6, 0.9, ramp));
                    k += _SparkAmt * ramp * ramp * zone * smoothstep(thrS - _SparkSoft, thrS + _SparkSoft, sn) * i.mask * saturate(_Amount);
                }
                // 눈 바로 앞(머리 위로 든 팔 소매 등)에선 흐리게: 가까우면 같은 두께도 화면을 크게 덮어서
                k *= saturate((distance(_WorldSpaceCameraPos, i.wPos) - _NearFade.x) / max(_NearFade.y - _NearFade.x, 0.001));

                float3 c = AuraColor(g, f);
                float3 col = c * k * min(a, _ColClamp) * _Intensity * (1.0 + _Flare * 0.8);
                float alpha = saturate(k * _Coverage * saturate(a));
                // _PassMode 2(Lighten의 빛, Max) / 1(배경을 금빛 쪽으로 누르기, Min) / 0(미리 곱한 알파: 붙은 띠, Stack 바깥 겹, 깊이 전용)
                if (_PassMode > 1.5) return fixed4(col * _GlowGain, 1.0);
                if (_PassMode > 0.5) return fixed4(lerp(float3(1.0, 1.0, 1.0), c * _TintFloor, saturate(alpha * _TintGain)), 1.0);
                // 깊이 전용 머티리얼: 거의 안 보이는 자리(껍데기 끝, 눈 가까이 흐려진 팔 등)는 깊이를 안 쓴다.
                // 안 그러면 보이지도 않는 앞쪽 껍데기가 뒤쪽 빛을 가려서 빛이 군데군데 끊겨 보였다 (12/5 "일렁임이 뜨문뜨문")
                clip(alpha - _DepthCut);
                return fixed4(col, alpha);
            }
            ENDCG
        }
    }
}
