using UnityEngine;

namespace BladeTrail.Healer
{
    // 손·팔 둘레 빛을 가는 실로 (12/6 "선이 하나하나 보이는 이런 거" → "덧붙이는 게 아니라 기존 이펙트가 저런 형식으로"
    //  → "노란 덩어리가 선처럼 늘어져야, 얇은 실타래처럼" → "더 가늘고 흩어지게, 3D 모델 전체를 흐르는 느낌으로", 시험판).
    // 예전 바깥 겹(4cm 고른 빛 덩어리) 대신 금실 여러 가닥이 팔 모델 전체(소매 → 손끝)를 감아 흘러내린다. 13차부터 바깥 겹은 실 밑에 옅은 광채로 다시 깐다(HealerHandAura.veilOn).
    // 12/6 12차 "360으로 하고 좀 흐리고 굵게": 360가닥, 폭 8mm, 가장자리가 부드럽게 번지고 한 가닥은 옅어서 겹친 곳만 진하다(머티리얼 값은 HealerOrbLookDev.CreateHandStreak)
    // 12/6 14차 "얇은 실 여러 개를 한 이미지로 해서 최적화도": 띠 180개(폭 12mm) 안에 셰이더가 가는 실 4가닥씩 그린다(보이는 실 720). 경로 계산은 띠 수만큼이라 360가닥 때의 절반.
    // 띠마다 랜덤 값(uv1.y)으로 가닥 자리·밝기·구불거림이 다르다. LineRenderer 방식(oneMesh 끔)엔 이 값이 없어 가닥이 다 같은 자리에 그려진다
    // 실 대부분(1 - handShare)은 팔뚝(팔 길이 20~35% 자리)에서 시작해 팔 길이의 55~70%만큼 손 쪽으로 0.15~0.4바퀴 감으며 올라오고(15차),
    // 나머지는 주먹 둘레(팔 길이 70~100% 자리)를 0.4~0.8바퀴 감는다. 손끝에 닿은 실은 바깥으로 살짝 말려 나가며 사라진다.
    // 12/6 15차 "가는 실 렌더링이 다 똑같으니까 이질감": 업계식 주·보조 위계와 랜덤 변주. 띠마다 폭(0.6~1.6배)·밝기(0.3~1을 0.6만큼)·수명(1.3~2.2초)이 다르고,
    // 8%는 주인공 줄기(폭 1.5배, 가는 실 대신 또렷하고 밝은 심 하나). 띠 안 가닥 수·굵기·밝기 변주는 셰이더(_StrandVar)
    // 실은 두어 가닥씩 느슨한 묶음으로 흐른다(묶음 안에선 시작·끝·바퀴가 같고 둘레 각·간격·출발이 조금씩 다름).
    // 모델 위를 지나는 부분도 그린다(셰이더 _StencilComp 기본 Always). NotEqual로 바꾸면 손 윤곽 바깥만 그린다(9차까지)
    // 눈에서 16cm 안쪽은 옅어지고 8cm 안쪽은 안 그린다(셰이더 _NearFade): 소매 끝에서 낸 실이 눈앞을 가로지르는 긴 줄로 보였다.
    // 15~27cm로 했더니 1인칭 팔뚝(눈에서 16~28cm)이 통째로 옅어졌다
    // 실 전부를 한 메시로 합쳐 손마다 한 번에 그린다(oneMesh, 12/6 11차): 실마다 LineRenderer면 실 수만큼 그리기 호출이 늘어서(세기를 실마다 줘서 묶이지도 않음)
    // 실을 늘릴 수 없었다. 메시엔 실 중심선만 넣고(정점 둘씩), 셰이더가 눈마다 눈 쪽을 보게 양옆으로 벌린다(_Billboard). 세기는 정점 색 알파에 넣는다
    // 머리가 지나간 길 중 뒤쪽 일부(tail)를 꼬리로 그린다. 길은 손 모델 기준이라 손을 휘둘러도 선이 팔에 붙어 있다(휘두른 자국은 LightTrail이 맡는다)
    // 팔 축·모양은 짐작하지 않고 손·팔 메시를 재서 정한다: 정점들이 가장 길게 퍼진 방향 = 팔 축(손 중심 쪽이 손끝),
    // 축을 따라 1cm × 둘레 15도마다 가장 먼 정점 거리 = 그 방향 팔 바깥 면(손은 납작해서 방향마다 다르다). 선은 그 바깥 clearance만큼 떠서 흐른다
    // (8mm보다 가까운 부분은 붙은 띠 깊이 껍데기(8mm)에 가려 띠 빛 속에서 끊긴다). HealerHandAura가 만들고 세기(켜짐·단계)를 넘긴다. 셰이더 BladeTrail/Healer/HandStreak
    [System.Serializable]
    public class HealerHandStreaks
    {
        [Tooltip("빛줄기 켜기 (비교용)")] public bool on = true;
        [Tooltip("실을 한 메시로 합쳐 손마다 한 번에 그린다. 끄면 실마다 LineRenderer (10차까지 방식, 비교용)")] public bool oneMesh = true;
        [Tooltip("팔 하나에 띠 개수. 띠 하나에 가는 실 여러 가닥을 셰이더가 그린다(M_HandStreak._Strands). 12/6 360가닥 → 띠 180 × 가는 실 4 (보이는 실 720, 경로 계산은 절반)")] public int count = 180;
        [Tooltip("한 묶음 실 수 (묶음 안 실은 나란히 흐른다)")] public int bundleSize = 2;
        [Tooltip("묶음 안 실끼리 둘레 각 차이 (도, ±)")] public float spreadAngle = 10f;
        [Tooltip("묶음 안 실끼리 떠 있는 거리 차이 (m, ±). 12/6 18차 \"일렁이는 범위를 좁게\" 0.006 → 0.004, 19차 \"촘촘한게 보이게\" 0.002, 20차 \"손 모델이랑 붙어있는 간격을 더 줄여\" 0.001")] public float spreadGap = 0.001f;
        [Tooltip("묶음 안 실끼리 출발 시간 차이 (수명 비율, 0~)")] public float spreadLag = 0.25f;
        [Tooltip("띠 폭 (m, 번지는 빛 포함). 12/6 \"좀 흐리고 굵게\" 4mm → 8mm, \"얇은 실 여러 개를 한 이미지로\" 띠 안 가는 실 4가닥이라 12mm")] public float width = 0.012f;
        [Tooltip("띠마다 폭을 다르게 (0 다 같음 ~ 1 0.6~1.6배). 12/6 \"가는 실이 다 똑같아서 이질감\": 업계에선 주·보조 위계와 파티클마다 랜덤 값으로 변주한다")] [Range(0f, 1f)] public float widthVar = 1f;
        [Tooltip("띠마다 밝기를 다르게 (0 다 같음 ~ 1 0.3~1배). 옅은 띠가 보조, 밝은 띠가 앞에 선다")] [Range(0f, 1f)] public float brightVar = 0.6f;
        [Tooltip("주인공 줄기 비율: 가는 실 여러 가닥 대신 굵고 또렷한 심 하나로 그리는 띠 (셰이더 _HeroCore·_HeroBright)")] [Range(0f, 0.5f)] public float heroShare = 0.08f;
        [Tooltip("주인공 줄기 띠 폭 배율")] public float heroWidth = 1.5f;
        [Tooltip("실 하나가 생겨서 사라지기까지 (초, 최소~최대)")] public Vector2 life = new Vector2(1.3f, 2.2f);
        [Tooltip("팔·손 바깥 면에서 실까지 (m). 예전 바깥 겹 자리를 채운다. 8mm보다 가까운 부분은 붙은 띠(8mm, 손·손목 둘레만) 깊이에 가려 띠 빛 속에서 끊길 수 있다. 12/6 18차 \"일렁이는 범위를 좁게\" 0.9~2.5cm → 0.8~1.6cm, 19차 \"좀 더 좁혀, 촘촘한게 보이게\" 1.0~1.2cm: 아래 끝을 0.8cm + 묶음 간격만큼 올려 8mm 안쪽에 가리는 실이 없게(전 24%), 실 8~14mm 껍질에 모인다. 20차 \"더 촘촘하게, 손 모델이랑 붙어있는 간격을 더 줄여\" 0.3~0.4cm(실 2~5mm, diag34 d2): 주먹에서도 흰 실이 보여 완전히 가려지진 않음, 일부 가림은 확인 못 함. 29차 \"1단계는 b + 실밀도\" 0.3~1.2cm + clearancePow 4 + farDim 0.4 (diag43b Bt, 붙은 띠는 5mm라 그 안쪽 실은 띠 깊이에 가릴 수 있다). 2단계부터는 HealerHandAura.streakDenseClearance로 넓힌다")] public Vector2 clearance = new Vector2(0.003f, 0.012f);
        [Tooltip("28차 실 밀도: 실이 바깥 면에서 떠 있는 거리를 clearance 안에서 고를 때 u^이 값 (u 0~1 고르게). 클수록 손 가까이에 몰리고 바깥은 몇 가닥만. 2 = 예전(u²), 29차 4")] public float clearancePow = 4f;
        [Tooltip("28차: 가장 바깥(clearance.y) 실의 밝기 배수. 손 가까이 1 → 바깥으로 이 값까지 줄어든다. 1 = 예전(다 같음), 29차 0.4. 실이 생길 때 그때 clearance 범위로 정해 두고, 범위가 바뀌어도 이미 떠 있는 실은 안 바뀐다")] [Range(0f, 1f)] public float farDim = 0.4f;
        [Tooltip("주먹 둘레 실 비율 (나머지는 팔뚝에서 손으로 올라온다). 15차 0.3 → 0.2")] [Range(0f, 1f)] public float handShare = 0.2f;
        [Tooltip("손 둘레 실 시작·끝 자리: 팔 길이 비율 (0 팔 끝 ~ 1 손끝). 주먹 길이 안에서만 (손목 보호대에서 시작하면 넓은 데서 좁은 데로 모여 부채꼴로 보인다)")] public Vector2 handStartAt = new Vector2(0.7f, 0.8f);
        public Vector2 handEndAt = new Vector2(0.94f, 1f);
        [Tooltip("손 둘레 실이 감기는 바퀴 수 (많을수록 주먹 윤곽을 가로질러 보인다)")] public Vector2 handTurns = new Vector2(0.4f, 0.8f);
        [Tooltip("팔 쪽 실 시작 자리 (팔 길이 비율, 0 손 모델 끝 ~ 1 손끝). 12/6 15차 \"팔꿈치에서부터 손으로 올라오게\": 0~0.14에서 내니 실이 허공으로 길게 튀어서(원인 못 찾음) 팔뚝 0.2~0.35에서 손까지")] public Vector2 startAt = new Vector2(0.2f, 0.35f);
        [Tooltip("팔 쪽 실이 손끝 쪽으로 흐르는 길이 (팔 길이 비율, 손끝에서 멈춤). 15차 0.35~0.6 → 0.55~0.7 (팔뚝에서 손까지)")] public Vector2 travel = new Vector2(0.55f, 0.7f);
        [Tooltip("팔 쪽 실이 감기는 바퀴 수 (작을수록 팔을 따라 곧게)")] public Vector2 turns = new Vector2(0.15f, 0.4f);
        [Tooltip("감기는 걸 길 끝으로 몰기 (0 길 내내 고르게 ~ 1 팔은 곧게 올라오다 손에 와서 감김)")] [Range(0f, 1f)] public float turnEase = 0f;
        [Tooltip("소매 끝 쪽 실을 팔에 바짝 붙이기. x: 소매 끝에서 바깥 거리 배율 (1이면 안 붙임), y: 이 팔 길이 비율부터 원래 거리. 소매 끝은 1인칭에서 눈 앞 11~15cm라 1~2cm만 떠도 화면에선 허공으로 길게 뻗어 보인다")] public Vector2 nearHug = new Vector2(1f, 0.4f);
        [Tooltip("팔 쪽 실 중 왕복 비율: 소매 끝 쪽 → 손 → 다시 소매 끝 쪽 (12/6 16차 \"팔꿈치 - 손 - 팔꿈치 반복\"). 왕복 실은 수명 두 배·꼬리 반(같은 빠르기·같은 켜진 길이)")] [Range(0f, 1f)] public float roundTripShare = 0f;
        [Tooltip("팔 쪽 실 중 손으로 가다가 팔에서 떨어져 흩어지는 비율 (12/6 16차 \"무작위로 일정 %만큼 흩어지게\")")] [Range(0f, 1f)] public float scatterShare = 0f;
        [Tooltip("흩어지기 시작하는 자리 (길 비율)")] public Vector2 scatterAt = new Vector2(0.35f, 0.8f);
        [Tooltip("흩어질 때 팔에서 떨어져 나가는 거리 (m)")] public Vector2 scatterDist = new Vector2(0.02f, 0.06f);
        [Tooltip("끝에서 바깥으로 말려 나가는 거리 (m). 12/6 18차 0~1.2cm → 0~0.6cm, 19차 0~0.3cm, 20차 0~0.2cm")] public Vector2 curlOut = new Vector2(0f, 0.002f);
        [Tooltip("길 중 꼬리로 보이는 부분 (0~1). 길수록 실 하나가 팔을 따라 길게 보인다. 15차 0.75 → 0.5: 길이 길어져서, 켜진 길이(꼬리/(1+꼬리) × 길)는 팔의 0.2 그대로, 올라가는 게 보이게")] public float tail = 0.5f;
        [Tooltip("팔 쪽(주먹 자리 전) 빈 방향(그 칸에 정점이 없는 둘레 방향)을 같은 방향 이웃 칸 값으로 채우기. 끄면 그 칸 둘레 최댓값(14차까지). 12/6 16차: 쥔 손으로 재면 소매 끝 단면이 축에서 1~7cm로 쏠려 있어, 빈 방향을 7cm로 채우면 실이 허공에 떴다")] public bool fillFromNeighbors = false;
        [Tooltip("주먹 자리(팔 길이 70% 이후)에서 정점 없는 방향을 같은 단면 가장 가까운 정점 있는 방향 값으로 채우기. 끄면 그 단면 둘레 최댓값. 12/6 22차엔 정점을 4개 중 1개만 써서 재던 때라 실 위치 평균 4mm 내려가는 정도였고 위에서 본 사진에서 차이가 안 보여 껐다(diag36 f1). 25차 \"손바닥을 거쳐야 하는데 주먹 쥔다고 손바닥 말고 바로 손목이랑 가까운 손가락으로 가네\": 정점 덤프(dump39)를 보니 손목 쪽 손바닥 칸(24~28cm)은 실제 면이 축에서 5~12mm인데 정점을 솎아서 칸이 비고, 빈 칸이 둘레 최댓값(5~7cm)으로 채워져 실이 손바닥 2~3.5cm 위로 건너갔다. 주먹 자리는 정점을 다 쓰고(handAllVerts) 남은 빈 칸은 이웃 방향으로 채우게 기본 켬(되돌리기 false)")] public bool fistFillNeighbors = true;
        [Tooltip("주먹 자리(팔 길이 70% 이후) 칸은 정점을 솎지 않고 다 써서 잰다. 중심·축·범위와 팔 쪽 칸은 예전처럼 1만2천 개쯤으로 솎은 정점으로(소매 모양은 그대로). 12/6 25차: 손 모델 정점 4만9천 개를 4개 중 1개만 쓰니 손바닥 쪽 칸에 0~3개만 남아 비었다. 되돌리기 false")] public bool handAllVerts = true;
        [Tooltip("주먹 자리 칸을 길이 방향으로 고르게 펴는 폭(칸, 1칸 = 1cm). 둘레는 늘 ±1칸. 팔 쪽은 늘 ±2칸. 12/6 25차: ±2칸이면 손목 쪽 손바닥(면 10~12mm)이 옆 손가락 칸(37~47mm)과 섞여 실이 15~22mm로 떴다 → ±1칸이면 12~17mm(덤프로 계산). 되돌리기 2")] public int handSmoothBins = 1;
        [Tooltip("주먹 자리에서 이웃 칸(길이 ±2cm·둘레 ±15도) 최댓값을 퍼뜨린 뒤 평균하기. 끄면 최댓값 없이 평균만. 12/6 22차 원인 시험: 엄지·검지 사이(손바닥 쪽, 정점 5~18mm)가 이 단계와 빈 칸 둘레 최댓값 채움 때문에 54~72mm(엄지 높이)로 메워져 실이 그 위로 건너간다. 끄면 오목한 데는 남지만 실 위치가 정점보다 안쪽으로 최대 22mm(fistFillNeighbors까지 켜면 29mm) 들어가 손가락을 파고든다(diag36 f2·f3, 238칸 중 125·144칸). 둘레 15도·길이 1cm 칸으로는 파고듦 없이 이 오목한 데를 못 따라간다. 기획에서 \"위에서 볼 때 주먹 쥐면 엄지와 검지를 직각으로 잇는 점 쪽에 실이 떠 있잖아\"라고 자리를 짚어 줘서 위에서 본 같은 자세(diag36)를 보니 켠 판(b0·f1)은 그 꺾인 자리 밖 허공에 실이 뜨고 끈 판(f2·f3)은 안 뜬다. 연속 프레임에서 끈 판 실이 중간에 끊기거나 깜빡이는 건 안 보여 기본 끔(22차, 되돌리기 true). 대신 실이 군데군데 손가락 안으로 들어가 가려지고, 보이는 금빛 숲 2.75 → 2.57%, 하늘 1.99 → 1.92%. (22차 mm·칸 숫자는 정점을 4개 중 1개만 쓰던 때 잰 것. 25차부터 주먹 자리는 정점을 다 쓴다 handAllVerts)")] public bool fistMaxFilter = false;
        [Tooltip("빛을 쥔 뒤 손 모양을 다시 재기까지 (초): 쥔 주먹 모양에 맞추려고")] public float remeasureDelay = 0.15f;
        // 예전 빛 덩어리 색: 머리도 흰빛 말고 같은 금빛 (흰 심은 밝은 하늘 앞에서 하얗게 날아간다)
        public Color headColor = new Color(1f, 0.84f, 0.3f);
        public Color midColor = new Color(1f, 0.78f, 0.2f);
        // 12/6 21차 "우리 색 정할 때 주황빛 좀 섞었잖아? 그 비율에서 흰색을 절반 정도 섞어": 꼬리 주황 (1, 0.48, 0.1)에 흰색 반반 (1, 0.74, 0.55)
        // 12/6 22차 "주황 대신에 금빛이 드가는거지": 꼬리 = 가운데 금빛 (1, 0.78, 0.2)에 흰색 반반 (diag36 g50, 하얗게 날아감 숲 0.023%·하늘 0.051%, 주황+흰색은 0.017%·0.037%)
        public Color tailColor = new Color(1f, 0.89f, 0.6f);
        [Tooltip("흰 실 비율 (0~1, 한 메시에서만). 묶음 번호 차례로 골라 팔 둘레에 고르게 섞는다(띠 둘이 한 묶음이라 묶음 안에서 섞으면 옅은 노랑 한 줄로 보인다). 흰 실은 머리~꼬리 다 whiteColor, 옅어지는 알파는 같다. 12/6 20차 \"주황빛에 절반을 흰색으로\"를 실 절반 흰색으로 잘못 읽어 넣었다가 기획에서 \"실 절반이 아니라 주황에 흰색을 섞어\" → 기본 0(안 씀)")] [Range(0f, 1f)] public float whiteShare = 0f;
        public Color whiteColor = new Color(1f, 0.97f, 0.9f);
        // 12/7 36차 "실도 색 좀 섞어서 비교": 3단계에서만 실 색을 섞는다. colorMix(아우라가 3단계 섞기 full을 넣음)가 0이거나 아래 두 값이 0이면 예전과 똑같다.
        //  만들 때 굳힌 색(baseColor)에 매 프레임 rgb만 섞는다(알파 = 머리→꼬리 옅어짐은 그대로) → 값을 바꿔도 다시 만들 필요 없음
        [Tooltip("3단계에서 mixColors로 바꿀 묶음 비율 (0 = 안 씀). whiteShare처럼 묶음 번호 차례로 골라 팔 둘레에 고르게, 고른 묶음끼리는 mixColors를 돌아가며. 꼬리는 그 색에 흰색 반반(금빛 실과 같은 방식). 36차 후보 A")] [Range(0f, 1f)] public float mixShare = 0.67f;
        // 색은 실 셰이더에서 _Intensity 0.9 × 띠 가운데 밝기(약 1.5) ≈ 1.35배가 된 뒤 1에서 잘린다. diag54 첫 값 크림 (1, 0.96, 0.8)은 흰 실로, 주황 (1, 0.6, 0.2)는 금빛 실처럼 보여
        //  거의 차이가 안 났다 → 잘린 뒤 색으로 고름(diag55): 크림 (0.74, 0.71, 0.55) → 약 (1, 0.96, 0.74), 짙은 주황 (1, 0.4, 0.08) → 약 (1, 0.54, 0.11)
        public Color[] mixColors = { new Color(0.74f, 0.71f, 0.55f), new Color(1f, 0.4f, 0.08f) };
        [Tooltip("3단계에서 모든 실의 머리→가운데→꼬리 색을 gradHead·gradMid·gradTail 쪽으로 이만큼 (0 = 안 씀). 실 한 가닥 안에서 색이 바뀐다. 36차 후보 B")] [Range(0f, 1f)] public float gradAmt = 1f;
        public Color gradHead = new Color(0.74f, 0.71f, 0.55f), gradMid = new Color(1f, 0.78f, 0.2f), gradTail = new Color(1f, 0.4f, 0.08f);
        // 12/7 37차 기획 "ab 섞어볼순 없나? 랜덤으로?" → 묶음마다 A·B를 무작위로 (저장: 3단계 결 끔과 같이). mixShare 0.67·gradAmt 1·이 값 0.5가 저장 값
        //  되돌리기: 이 값 0이면 36차처럼(mixShare는 묶음 번호 차례로, gradAmt는 모든 실), mixShare·gradAmt 0이면 35차 T2 금빛 실 그대로
        [Tooltip("37차: 0보다 크면 묶음이 생길 때마다 이 확률로 A(묶음 전체 한 색: mixShare 확률로 mixColors 중 하나, 아니면 금빛 그대로), 나머지는 B(gradAmt만큼 머리 크림 → 꼬리 주황). 뽑기는 묶음 번호·생긴 횟수 해시라 실 길 랜덤(UnityEngine.Random)과 따로 논다. 0이면 36차 방식")] [Range(0f, 1f)] public float mixRandomA = 0.5f;
        [System.NonSerialized] public float colorMix;   // 0~1: 3단계 섞기 (HealerHandAura가 매 프레임 넣는다)

        const int Points = 24;
        const float Bin = 0.01f;
        const int Sectors = 24;
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        static readonly int BillboardId = Shader.PropertyToID("_Billboard");

        // 묶음: 실 몇 가닥이 같은 길(시작·끝·바퀴)을 나란히 흐른다
        class Bundle
        {
            public float t, life, cl, a0, a1, th0, turns, curl;
            public float tl;              // 이 묶음 꼬리 (왕복은 길이 두 배라 반으로)
            public bool round;            // 팔꿈치 → 손 → 팔꿈치 왕복
            public float peelAt, peelDist; // 흩어짐: 길 이 자리부터 팔에서 이만큼 떨어져 나감 (peelDist 0이면 안 흩어짐)
            public float dim = 1f;         // farDim: 생길 때 정한 밝기 배수 (범위가 바뀌어도 한꺼번에 밝아지지 않게)
            public int spawns;             // 37차: 생긴 횟수 (색 뽑기 해시에 씀)
            public bool mixA;              // 37차: true = A(한 색), false = B(머리→꼬리 색)
            public int mixCol = -1;        // 37차: A일 때 mixColors 번호, -1 = 금빛 그대로
        }

        class Line
        {
            public LineRenderer lr;
            public int b;                 // 묶음 번호
            public float dth, dcl, lag;   // 묶음 길에서 둘레 각(라디안)·떠 있는 거리·출발(수명 비율) 차이
            public float bright = 1f;     // 띠마다 밝기 (brightVar, 한 메시에서만)
            public bool white;            // 흰 실 (whiteShare, 한 메시에서만)
            public bool active;
        }

        Line[] lines;
        Bundle[] bundles;
        Transform root, frame;
        MaterialPropertyBlock mpb;
        Vector3[] pts;
        // 한 메시 (oneMesh): 실 i의 k번째 점 = 정점 2(i·Points + k), +1 (양옆)
        Mesh mesh;
        MeshRenderer meshRenderer;
        Vector3[] mVerts, mNormals;
        Color32[] mColors;
        Color[] baseColor;   // 점 번호별 색 (머리 → 꼬리 그라데이션, 알파 포함)
        Color[] whiteBase;   // 흰 실: whiteColor + 같은 알파
        float dir = 1f;
        bool shown;
        float litTime = -1f;
        bool remeasured;
        // 다시 만들 때 쓰려고 기억
        Renderer buildBody;
        Transform buildAttach;
        Material buildMat;
        int buildLayer;
        bool buildLeft;
        // 잰 팔 (frame 회전 기준, 크기 1): 중심 c, 축 ax(손끝 쪽 +), 축에 수직인 e2·e3, 축 위 범위, 1cm × 15도마다 바깥 면 거리
        Vector3 c, ax, e2, e3;
        float aMin, aMax;
        float[] prof;   // [bin * Sectors + sector]
        int bins;
        public static bool diagLog;   // 촬영 도구 비교 촬영(-healerOrbLookDiag)에서만 켠다: 잴 때마다 소매 끝 쪽 칸 진단을 로그로
        string endDiag;    // 진단(15차 "팔꿈치에서 출발하면 허공으로 튐"): 소매 끝 쪽 칸마다 정점 없는 방향 수·정점 있는 방향 바깥 면·채운 값
        string fistDiag;   // 진단(22차 "검지와 엄지 사이 빔"): 주먹 자리 칸마다 원래 값(정점 최댓값, 빈 칸 --)·채운 값·최종 값 (mm)
        // 진단(12/6 25차 "손바닥을 거쳐야 하는데 주먹 쥔다고 손바닥 말고 바로 손목이랑 가까운 손가락으로 가네"): 이 폴더가 있으면 잴 때마다(와 DumpNow) 굽은 정점·노멀(frame 기준, 솎지 않음)과
        // 축·중심·잴 때 월드 아래 방향을 CSV로 남긴다. 촬영 도구 비교 촬영에서만 설정, 평소엔 null
        public static string dumpDir;
        static int dumpSeq;
        readonly System.Diagnostics.Stopwatch measureWatch = new System.Diagnostics.Stopwatch();
        float measureMs;   // 마지막으로 잴 때 걸린 시간 (굽기 포함, 에디터 PC). 쥘 때 한 번 (25차부터 주먹 자리 정점을 다 써서 로그로 확인)
        float handEmpty;   // 잴 때 주먹 자리(팔 길이 70% 이후) 칸 중 정점이 없어 둘레 최댓값으로 채운 비율 (손 모양이 축에서 벗어났는지 보려고)

        public bool Built => lines != null;
        // 실 계산·메시 쓰기에 든 시간 (ms, 최근 프레임들 평균). 촬영 도구가 로그에 남긴다 (Quest 부담 가늠)
        public float TickMs { get; private set; }
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        // 팔 축 위 자리(팔 길이 비율 0 소매 끝 ~ 1 손끝)의 월드 위치 (촬영 도구가 눈에서 거리를 재려고)
        public Vector3 AxisPointWorld(float frac) => frame ? frame.position + frame.rotation * (c + ax * Mathf.Lerp(aMin, aMax, frac)) : Vector3.zero;
        public float ArmLength => aMax - aMin;

        // body: 팔·손 모양을 잴 렌더러(현재 자세로 굽는다). attach: 손 중심(축 방향을 정한다)
        public void Build(Renderer body, Transform attach, Material mat, int layer, bool leftHand)
        {
            if (lines != null || !mat || !body || count <= 0) return;
            buildBody = body; buildAttach = attach; buildMat = mat; buildLayer = layer; buildLeft = leftHand;
            frame = body.transform;
            if (!Measure(body, attach ? attach.position : frame.position)) return;
            LogMeasure("처음 잼 (펼친 손)");
            litTime = -1f;
            remeasured = false;
            mpb = new MaterialPropertyBlock();
            pts = new Vector3[Points];
            dir = leftHand ? -1f : 1f;   // 두 팔이 거울처럼 같은 쪽으로 감긴다
            // 손 모델 껍데기와 같은 부모 밑에 같은 자리로 둔다(헤드셋이 그리기 직전에 손 위치를 다시 넣어도 같이 움직이게).
            // 부모 크기가 1이 아니면 선 굵기·길이가 같이 커져서 그땐 씬 맨 위에 두고 매 프레임 따라간다
            root = new GameObject("빛줄기 (" + body.name + ")").transform;
            root.gameObject.layer = layer;
            var parent = frame.parent;
            if (parent && (parent.lossyScale - Vector3.one).sqrMagnitude < 1e-6f) root.SetParent(parent, false);

            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(headColor, 0f), new GradientColorKey(midColor, 0.25f), new GradientColorKey(tailColor, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.25f), new GradientAlphaKey(0f, 1f) });
            var widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.15f, 0.9f), new Keyframe(1f, 0.3f));

            int per = Mathf.Max(1, bundleSize);
            bundles = new Bundle[(count + per - 1) / per];
            for (int j = 0; j < bundles.Length; j++) bundles[j] = new Bundle();
            lines = new Line[count];
            if (oneMesh) BuildMesh(mat, grad, widthCurve, per);
            else for (int i = 0; i < count; i++)
            {
                var go = new GameObject($"빛줄기 {i}");
                go.layer = layer;
                go.transform.SetParent(root, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = mat;
                lr.useWorldSpace = false;
                lr.positionCount = Points;
                lr.alignment = LineAlignment.View;
                lr.textureMode = LineTextureMode.Stretch;
                lr.numCapVertices = 0;
                lr.numCornerVertices = 0;
                lr.widthMultiplier = width;
                lr.widthCurve = widthCurve;
                lr.colorGradient = grad;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                lr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                lr.enabled = false;
                lines[i] = new Line { lr = lr, b = i / per };
            }
            for (int j = 0; j < bundles.Length; j++)
            {
                Respawn(j);
                bundles[j].t = bundles[j].life * Random.value;   // 처음부터 엇갈려 흐르게
            }
            shown = false;
        }

        void BuildMesh(Material mat, Gradient grad, AnimationCurve widthCurve, int per)
        {
            int n = count * Points * 2;
            mVerts = new Vector3[n];
            mNormals = new Vector3[n];
            mColors = new Color32[n];
            var uv0 = new Vector2[n];
            var uv1 = new Vector2[n];   // x: 반폭 (m), y: 띠마다 랜덤 값 (셰이더가 띠 안 가는 실 자리·밝기를 띠마다 다르게). 주인공 줄기는 y에 2를 더한다
            var seeds = new float[count];
            var wMul = new float[count];
            var bright = new float[count];
            for (int i = 0; i < count; i++)
            {
                seeds[i] = Random.value;
                bool hero = Random.value < heroShare;
                wMul[i] = hero ? heroWidth : Mathf.Lerp(1f, Random.Range(0.6f, 1.6f), widthVar);
                bright[i] = hero ? 1f : Mathf.Lerp(1f, Random.Range(0.3f, 1f), brightVar);
                if (hero) seeds[i] += 2f;
            }
            baseColor = new Color[Points];
            for (int k = 0; k < Points; k++)
            {
                float u = k / (float)(Points - 1);
                baseColor[k] = grad.Evaluate(u);
                float half = width * widthCurve.Evaluate(u) * 0.5f;
                for (int i = 0; i < count; i++)
                {
                    int v = 2 * (i * Points + k);
                    uv0[v] = new Vector2(u, 0f); uv0[v + 1] = new Vector2(u, 1f);   // LineRenderer Stretch와 같은 uv
                    uv1[v] = uv1[v + 1] = new Vector2(half * wMul[i], seeds[i]);
                    mVerts[v] = mVerts[v + 1] = c;
                    mNormals[v] = mNormals[v + 1] = ax;
                }
            }
            whiteBase = new Color[Points];
            for (int k = 0; k < Points; k++) whiteBase[k] = new Color(whiteColor.r, whiteColor.g, whiteColor.b, baseColor[k].a);
            var tris = new int[count * (Points - 1) * 6];
            int t = 0;
            for (int i = 0; i < count; i++)
                for (int k = 0; k < Points - 1; k++)
                {
                    int v = 2 * (i * Points + k);
                    tris[t++] = v; tris[t++] = v + 2; tris[t++] = v + 1;
                    tris[t++] = v + 1; tris[t++] = v + 2; tris[t++] = v + 3;
                }
            mesh = new Mesh { name = "빛줄기 " + count };
            mesh.indexFormat = n > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.MarkDynamic();
            mesh.SetVertices(mVerts);
            mesh.SetNormals(mNormals);
            mesh.SetColors(mColors);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetTriangles(tris, 0);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            meshRenderer = root.gameObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = mat;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            mpb.SetFloat(BillboardId, 1f);
            mpb.SetFloat(FadeId, 1f);
            meshRenderer.SetPropertyBlock(mpb);
            meshRenderer.enabled = false;
            for (int i = 0; i < count; i++)
            {
                int b = i / per;
                // 묶음 b가 흰색인지: 비율만큼 고르게 (0.5면 홀수 묶음). 묶음은 번호 순서대로 둘레에 놓인다
                bool white = Mathf.FloorToInt((b + 1) * whiteShare + 1e-4f) > Mathf.FloorToInt(b * whiteShare + 1e-4f);
                lines[i] = new Line { b = b, bright = bright[i], white = white };
            }
        }

        // 값(개수·길 모양)을 바꾼 뒤 처음부터 다시 (촬영 비교용)
        public void Rebuild()
        {
            if (!buildBody) return;
            Dispose();
            Build(buildBody, buildAttach, buildMat, buildLayer, buildLeft);
        }

        // 지금 자세로 구운 정점(frame 회전 기준, 크기 포함)과 노멀
        bool BakeVerts(Renderer body, bool wantNormals, out Vector3[] v, out Vector3[] nrm)
        {
            v = nrm = null;
            if (body is SkinnedMeshRenderer skin)
            {
                var m = new Mesh();
                skin.BakeMesh(m, true);   // 크기 포함, 회전·위치만 빼고 (frame 회전 기준)
                v = m.vertices;
                if (wantNormals) nrm = m.normals;
                Object.Destroy(m);
            }
            else
            {
                var mf = body.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) return false;
                v = mf.sharedMesh.vertices;
                if (wantNormals) nrm = mf.sharedMesh.normals;
                var s = frame.lossyScale;
                for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], s);
            }
            return v != null && v.Length >= 16;
        }

        // 진단: 지금 자세 정점을 바로 남긴다 (촬영 도구가 손을 돌린 뒤 등에 부른다)
        public void DumpNow(string tag)
        {
            if (string.IsNullOrEmpty(dumpDir) || !buildBody || !frame || prof == null) return;
            if (BakeVerts(buildBody, true, out var v, out var nrm)) WriteDump(tag, v, nrm);
        }

        void WriteDump(string tag, Vector3[] v, Vector3[] nrm)
        {
            var inv = Quaternion.Inverse(frame.rotation);
            var down = inv * Vector3.down;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(System.FormattableString.Invariant($"#c,{c.x:F6},{c.y:F6},{c.z:F6}"));
            sb.AppendLine(System.FormattableString.Invariant($"#ax,{ax.x:F6},{ax.y:F6},{ax.z:F6}"));
            sb.AppendLine(System.FormattableString.Invariant($"#e2,{e2.x:F6},{e2.y:F6},{e2.z:F6}"));
            sb.AppendLine(System.FormattableString.Invariant($"#e3,{e3.x:F6},{e3.y:F6},{e3.z:F6}"));
            sb.AppendLine(System.FormattableString.Invariant($"#down,{down.x:F6},{down.y:F6},{down.z:F6}"));
            sb.AppendLine(System.FormattableString.Invariant($"#range,{aMin:F6},{aMax:F6},{Mathf.RoundToInt((aMax - aMin) * 0.7f / Bin)},{Bin:F4},{Sectors}"));
            var pr = new System.Text.StringBuilder("#prof");
            foreach (var x in prof) pr.Append(System.FormattableString.Invariant($",{x:F5}"));
            sb.AppendLine(pr.ToString());
            bool hasN = nrm != null && nrm.Length == v.Length;
            for (int i = 0; i < v.Length; i++)
            {
                var n = hasN ? nrm[i] : Vector3.zero;
                sb.AppendLine(System.FormattableString.Invariant($"{v[i].x:F5},{v[i].y:F5},{v[i].z:F5},{n.x:F4},{n.y:F4},{n.z:F4}"));
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(dumpDir, $"streakdump_{dumpSeq++:00}_{tag}.csv"), sb.ToString());
        }

        bool Measure(Renderer body, Vector3 attachWorld)
        {
            measureWatch.Restart();
            if (!BakeVerts(body, !string.IsNullOrEmpty(dumpDir), out var v, out var vNrm)) return false;
            int step = Mathf.Max(1, v.Length / 12000);

            c = Vector3.zero;
            int n = 0;
            for (int i = 0; i < v.Length; i += step) { c += v[i]; n++; }
            c /= n;
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            for (int i = 0; i < v.Length; i += step)
            {
                var d = v[i] - c;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            ax = new Vector3(0.6f, 0.5f, 0.62f);
            for (int it = 0; it < 40; it++)   // 가장 길게 퍼진 방향 (공분산의 첫째 축)
                ax = new Vector3(xx * ax.x + xy * ax.y + xz * ax.z, xy * ax.x + yy * ax.y + yz * ax.z, xz * ax.x + yz * ax.y + zz * ax.z).normalized;
            var attachLocal = Quaternion.Inverse(frame.rotation) * (attachWorld - frame.position);
            if (Vector3.Dot(attachLocal - c, ax) < 0f) ax = -ax;   // 손 중심 쪽이 +
            e2 = Vector3.Cross(ax, Mathf.Abs(ax.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            e3 = Vector3.Cross(ax, e2);

            aMin = float.MaxValue; aMax = float.MinValue;
            for (int i = 0; i < v.Length; i += step)
            {
                float a = Vector3.Dot(v[i] - c, ax);
                aMin = Mathf.Min(aMin, a); aMax = Mathf.Max(aMax, a);
            }
            bins = Mathf.Clamp(Mathf.CeilToInt((aMax - aMin) / Bin) + 1, 2, 400);
            int handBin = Mathf.RoundToInt((aMax - aMin) * 0.7f / Bin);
            var raw = new float[bins * Sectors];
            var raw1 = new float[bins];
            for (int i = 0; i < v.Length; i++)
            {
                var d = v[i] - c;
                float a = Vector3.Dot(d, ax);
                int b = Mathf.Clamp(Mathf.RoundToInt((a - aMin) / Bin), 0, bins - 1);
                // 팔 쪽은 솎은 정점만(예전 그대로), 주먹 자리는 handAllVerts면 다 (25차)
                if (i % step != 0 && !(handAllVerts && b >= handBin)) continue;
                var rv = d - ax * a;
                float r = rv.magnitude;
                float th = Mathf.Atan2(Vector3.Dot(rv, e3), Vector3.Dot(rv, e2));
                int k = ((int)Mathf.Floor((th / (Mathf.PI * 2f) + 1f) * Sectors)) % Sectors;
                raw[b * Sectors + k] = Mathf.Max(raw[b * Sectors + k], r);
                raw1[b] = Mathf.Max(raw1[b], r);
            }
            if (diagLog)
            {
                var sb = new System.Text.StringBuilder();
                for (int b = 0; b < Mathf.Min(bins, 10); b++)
                {
                    int em = 0; float lo = float.MaxValue, hi = 0f;
                    for (int k = 0; k < Sectors; k++)
                    {
                        float r = raw[b * Sectors + k];
                        if (r <= 0f) em++; else { lo = Mathf.Min(lo, r); hi = Mathf.Max(hi, r); }
                    }
                    int kLo = -1; float rLo = float.MaxValue;
                    var emk = new System.Text.StringBuilder();
                    for (int k = 0; k < Sectors; k++)
                    {
                        float r = raw[b * Sectors + k];
                        if (r <= 0f) emk.Append(emk.Length > 0 ? "," : "").Append(k);
                        else if (r < rLo) { rLo = r; kLo = k; }
                    }
                    sb.Append($" {b}cm 빈{em}/{Sectors}[{emk}] {(em < Sectors ? $"{lo * 100f:F1}(방향{kLo})~{hi * 100f:F1}" : "-")}cm 채움{raw1[b] * 100f:F1}");
                }
                endDiag = sb.ToString();
            }
            // 빈 칸(그 방향에 정점이 없음)은 0으로 두면 선이 팔 속으로 파고들어 토막 난다 → 그 칸의 둘레 전체 최댓값으로
            int handCells = 0, emptyCells = 0;
            var orig = (float[])raw.Clone();
            for (int b = 0; b < bins; b++)
                for (int k = 0; k < Sectors; k++)
                {
                    if (b >= handBin) { handCells++; if (raw[b * Sectors + k] <= 0f) emptyCells++; }
                    if (raw[b * Sectors + k] > 0f) continue;
                    raw[b * Sectors + k] = raw1[b];
                    if (b >= handBin && fistFillNeighbors)
                    {
                        for (int d = 1; d <= Sectors / 2; d++)
                        {
                            float lo = float.MaxValue;
                            foreach (int kk in new[] { (k + d) % Sectors, (k - d + Sectors) % Sectors })
                                if (orig[b * Sectors + kk] > 0f) lo = Mathf.Min(lo, orig[b * Sectors + kk]);
                            if (lo < float.MaxValue) { raw[b * Sectors + k] = lo; break; }
                        }
                        continue;
                    }
                    if (!fillFromNeighbors || b >= handBin) continue;   // 주먹 자리는 그대로 둘레 최댓값 (주먹 감는 모양 유지)
                    // 팔 쪽: 같은 방향 이웃 칸(손 쪽 먼저, 6cm까지) → 같은 칸 이웃 방향 → 둘레 최댓값
                    bool found = false;
                    for (int d = 1; d <= 6 && !found; d++)
                        foreach (int bb in new[] { b + d, b - d })
                            if (bb >= 0 && bb < handBin && orig[bb * Sectors + k] > 0f) { raw[b * Sectors + k] = orig[bb * Sectors + k]; found = true; break; }
                    for (int d = 1; d <= Sectors / 2 && !found; d++)
                        foreach (int kk in new[] { (k + d) % Sectors, (k - d + Sectors) % Sectors })
                            if (orig[b * Sectors + kk] > 0f) { raw[b * Sectors + k] = orig[b * Sectors + kk]; found = true; break; }
                }
            handEmpty = handCells > 0 ? emptyCells / (float)handCells : 0f;
            // 소매 주름마다 들쭉날쭉하지 않게: 이웃(길이 2칸·둘레 1칸) 최댓값 → 같은 범위 평균
            var mx = new float[bins * Sectors];
            for (int b = 0; b < bins; b++)
                for (int k = 0; k < Sectors; k++)
                {
                    float m = 0f;
                    if (b >= handBin && !fistMaxFilter) m = raw[b * Sectors + k];
                    else
                        for (int db = -2; db <= 2; db++)
                            for (int dk = -1; dk <= 1; dk++)
                                m = Mathf.Max(m, raw[Mathf.Clamp(b + db, 0, bins - 1) * Sectors + (k + dk + Sectors) % Sectors]);
                    mx[b * Sectors + k] = m;
                }
            prof = new float[bins * Sectors];
            for (int b = 0; b < bins; b++)
            {
                int w = b >= handBin ? Mathf.Clamp(handSmoothBins, 0, 2) : 2;   // 25차: 주먹 자리는 길이 방향 ±handSmoothBins칸
                for (int k = 0; k < Sectors; k++)
                {
                    float sum = 0f;
                    for (int db = -w; db <= w; db++)
                        for (int dk = -1; dk <= 1; dk++)
                            sum += mx[Mathf.Clamp(b + db, 0, bins - 1) * Sectors + (k + dk + Sectors) % Sectors];
                    prof[b * Sectors + k] = sum / ((2 * w + 1) * 3f);
                }
            }
            if (diagLog)
            {
                var sb = new System.Text.StringBuilder();
                for (int b = handBin; b < bins; b++)
                {
                    sb.Append($"\n  {b}cm 원래:");
                    for (int k = 0; k < Sectors; k++) sb.Append(orig[b * Sectors + k] > 0f ? $" {orig[b * Sectors + k] * 1000f:F0}" : " --");
                    sb.Append(" | 채움:");
                    for (int k = 0; k < Sectors; k++) sb.Append($" {raw[b * Sectors + k] * 1000f:F0}");
                    sb.Append(" | 최종:");
                    for (int k = 0; k < Sectors; k++) sb.Append($" {prof[b * Sectors + k] * 1000f:F0}");
                }
                fistDiag = sb.ToString();
            }
            measureMs = (float)measureWatch.Elapsed.TotalMilliseconds;
            if (!string.IsNullOrEmpty(dumpDir)) WriteDump(remeasured ? "remeasure" : "build", v, vNrm);
            return true;
        }

        void LogMeasure(string when)
        {
            float pMin = float.MaxValue, pMax = 0f, hMin = float.MaxValue, hMax = 0f;
            int handBin = Mathf.RoundToInt((aMax - aMin) * 0.7f / Bin);
            for (int b = 0; b < bins; b++)
                for (int k = 0; k < Sectors; k++)
                {
                    float r = prof[b * Sectors + k];
                    pMin = Mathf.Min(pMin, r); pMax = Mathf.Max(pMax, r);
                    if (b >= handBin) { hMin = Mathf.Min(hMin, r); hMax = Mathf.Max(hMax, r); }
                }
            Debug.Log($"[Healer] 빛줄기 {(buildBody ? buildBody.name : "?")} {when}: 팔 길이 {aMax - aMin:F2}m, 바깥 면 거리 {pMin:F3}~{pMax:F3}m (주먹 자리 {hMin:F3}~{hMax:F3}m, 빈 칸 {handEmpty * 100f:F0}%), 축(손 모델 기준) {ax}, 잰 시간 {measureMs:F1}ms (주먹 자리 정점 {(handAllVerts ? "다" : "솎아서")}, 빈 칸 {(fistFillNeighbors ? "이웃 방향" : "둘레 최댓값")}, 길이 펴기 ±{handSmoothBins}칸)");
            if (diagLog) Debug.Log($"[Healer] 빛줄기 소매 끝 쪽 칸(축 1cm마다, 빈 방향 수 · 정점 있는 방향 바깥 면 · 빈 방향에 채운 값):{endDiag}");
            if (diagLog) Debug.Log($"[Healer] 빛줄기 {when} 주먹 자리 칸 (mm, 둘레 15도 24칸, 채움 {(fistFillNeighbors ? "이웃 방향" : "둘레 최댓값")}, 최댓값 퍼뜨리기 {fistMaxFilter}):{fistDiag}");
        }

        float RadiusAt(float a, float th)
        {
            float fb = Mathf.Clamp((a - aMin) / Bin, 0f, bins - 1.001f);
            int b = (int)fb;
            float tb = fb - b;
            float fk = Mathf.Repeat(th / (Mathf.PI * 2f), 1f) * Sectors - 0.5f;   // 칸 가운데 기준
            int k0 = ((int)Mathf.Floor(fk) + Sectors) % Sectors, k1 = (k0 + 1) % Sectors;
            float tk = fk - Mathf.Floor(fk);
            float r0 = Mathf.Lerp(prof[b * Sectors + k0], prof[b * Sectors + k1], tk);
            float r1 = Mathf.Lerp(prof[(b + 1) * Sectors + k0], prof[(b + 1) * Sectors + k1], tk);
            return Mathf.Lerp(r0, r1, tb);
        }

        void Respawn(int j)
        {
            var B = bundles[j];
            B.t = 0f;
            B.life = Random.Range(life.x, life.y);
            // 안쪽(윤곽 가까이)에 더 많이: 예전 바깥 겹처럼 손 가까이가 진하고 바깥으로 옅게
            float u = Random.value;
            B.cl = Mathf.Lerp(clearance.x, clearance.y, clearancePow == 2f ? u * u : Mathf.Pow(u, clearancePow));
            B.dim = farDim < 1f ? Mathf.Lerp(1f, farDim, Mathf.InverseLerp(clearance.x, clearance.y, B.cl)) : 1f;
            bool onHand = Random.value < handShare;
            var tu = onHand ? handTurns : turns;
            float s0 = onHand ? Random.Range(handStartAt.x, handStartAt.y) : Random.Range(startAt.x, startAt.y);
            float s1 = onHand ? Random.Range(handEndAt.x, handEndAt.y) : Mathf.Min(1f, s0 + Random.Range(travel.x, travel.y));
            B.a0 = Mathf.Lerp(aMin, aMax, s0);
            B.a1 = Mathf.Lerp(aMin, aMax, s1);
            // 둘레에 고르게 흩어 놓고 조금씩 흔든다
            B.th0 = (j + Random.Range(-0.45f, 0.45f)) * Mathf.PI * 2f / Mathf.Max(1, bundles.Length);
            B.turns = Random.Range(tu.x, tu.y);
            B.curl = Random.Range(curlOut.x, curlOut.y);
            B.round = !onHand && Random.value < roundTripShare;
            B.peelDist = !onHand && !B.round && Random.value < scatterShare ? Random.Range(scatterDist.x, scatterDist.y) : 0f;
            B.peelAt = Random.Range(scatterAt.x, scatterAt.y);
            B.tl = B.round ? tail * 0.5f : tail;
            if (B.round) { B.life *= 2f; B.curl = 0f; }
            // 37차 A·B 무작위: 해시로 뽑아 실 길 랜덤 순서는 그대로
            B.spawns++;
            int nc = mixColors != null ? mixColors.Length : 0;
            B.mixA = Hash01(j, B.spawns, 1) < mixRandomA;
            B.mixCol = nc > 0 && Hash01(j, B.spawns, 2) < mixShare ? Mathf.Min((int)(Hash01(j, B.spawns, 3) * nc), nc - 1) : -1;
            // 묶음 안 실마다 조금씩 다르게 (나란히, 머리가 살짝 엇갈려)
            foreach (var l in lines)
            {
                if (l == null || l.b != j) continue;
                l.dth = Random.Range(-1f, 1f) * spreadAngle * Mathf.Deg2Rad;
                l.dcl = Random.Range(-1f, 1f) * spreadGap;
                l.lag = Random.Range(0f, Mathf.Max(0f, spreadLag));
            }
        }

        Vector3 PathAt(Bundle B, Line l, float p)
        {
            float e = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, p));
            e *= e;
            float q = B.round ? 1f - Mathf.Abs(2f * p - 1f) : p;   // 왕복: 0 → 1(손) → 0
            float a = Mathf.Lerp(B.a0, B.a1, q);
            float th = B.th0 + l.dth + dir * B.turns * Mathf.PI * 2f * Mathf.Lerp(p, p * p, turnEase);
            float hug = nearHug.x >= 1f ? 1f : Mathf.Lerp(nearHug.x, 1f, Mathf.SmoothStep(0f, 1f, (a - aMin) / Mathf.Max(1e-4f, (aMax - aMin) * nearHug.y)));
            float peel = B.peelDist > 0f ? B.peelDist * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(B.peelAt, Mathf.Min(1f, B.peelAt + 0.3f), p)) : 0f;
            float r = RadiusAt(a, th) + Mathf.Max(B.cl + l.dcl, clearance.x * 0.5f) * hug + B.curl * e + peel;
            return c + ax * (a + B.curl * 0.6f * e) + (e2 * Mathf.Cos(th) + e3 * Mathf.Sin(th)) * r;
        }

        // amount: 0~1 세기 (켜짐·단계). visible: 숨김이 아니면 true
        public void Tick(float dt, float amount, bool visible)
        {
            if (lines == null) return;
            bool show = on && visible && amount > 0.001f && frame;
            if (amount <= 0.001f) { litTime = -1f; remeasured = false; }
            else if (litTime < 0f) litTime = 0f;
            else litTime += dt;
            // 빛을 쥔 직후 한 번: 쥔 손 모양으로 다시 잰다(펼친 손으로 잰 채면 실이 주먹 너머 허공으로 뻗는다)
            if (!remeasured && litTime >= remeasureDelay && buildBody)
            {
                remeasured = true;
                if (Measure(buildBody, buildAttach ? buildAttach.position : frame.position))
                {
                    LogMeasure("다시 잼 (쥔 손)");
                    for (int j = 0; j < bundles.Length; j++) { Respawn(j); bundles[j].t = bundles[j].life * Random.value; }
                }
            }
            if (!show)
            {
                SetShown(false);
                return;
            }
            watch.Restart();
            if (root.parent == frame.parent && root.parent) root.SetLocalPositionAndRotation(frame.localPosition, frame.localRotation);
            else root.SetPositionAndRotation(frame.position, frame.rotation);
            float span = 1f + Mathf.Max(0f, spreadLag);   // 묶음 수명: 가장 늦게 출발한 실까지 끝나야
            for (int j = 0; j < bundles.Length; j++)
            {
                bundles[j].t += dt;
                if (bundles[j].t >= bundles[j].life * span) Respawn(j);
            }
            for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                var B = bundles[l.b];
                float s = B.t / B.life - l.lag;
                float headP = s * (1f + B.tl);
                float pB = Mathf.Min(headP, 1f), pA = Mathf.Max(headP - B.tl, 0f);
                l.active = s > 0f && s < 1f && pB - pA >= 0.005f;
                if (!l.active)
                {
                    if (mesh) Collapse(i);
                    else l.lr.enabled = false;
                    continue;
                }
                for (int k = 0; k < Points; k++)
                    pts[k] = PathAt(B, l, Mathf.Lerp(pB, pA, k / (float)(Points - 1)));   // 0번이 머리
                float fade = Mathf.SmoothStep(0f, 1f, s / 0.12f) * (1f - Mathf.SmoothStep(0f, 1f, (s - 0.85f) / 0.15f));
                fade *= B.dim;   // 28차: 바깥 실일수록 옅게 (29차부터 생길 때 정한 값)
                if (mesh)
                {
                    WriteLine(i, fade * amount * l.bright);
                    continue;
                }
                l.lr.SetPositions(pts);
                mpb.SetFloat(FadeId, fade * amount);
                l.lr.SetPropertyBlock(mpb);
                l.lr.enabled = true;
            }
            if (mesh)
            {
                mesh.SetVertices(mVerts);
                mesh.SetNormals(mNormals);
                mesh.SetColors(mColors);
                meshRenderer.enabled = true;
            }
            shown = true;
            TickMs = Mathf.Lerp(TickMs, (float)watch.Elapsed.TotalMilliseconds, 0.1f);
        }

        // 촬영 도구가 같은 프레임을 빛 있이·없이 찍을 때 바로 숨기려고
        public void SetShown(bool s)
        {
            if (lines == null || s == shown) return;
            if (meshRenderer) meshRenderer.enabled = s;
            else foreach (var l in lines) if (l.lr) l.lr.enabled = s && l.active;
            shown = s;
        }

        // 한 메시: 실 i의 점들(pts)을 정점에 쓴다. 두 정점은 같은 자리이고 셰이더가 양옆으로 벌린다. 방향 = 이웃 점 차이
        void WriteLine(int i, float alpha)
        {
            int v0 = 2 * i * Points;
            // 36차 3단계 실 색: mw = 이 묶음을 mixColors 색으로, gw = 머리→꼬리 색 바꾸기. 둘 다 0이면 아래 섞기를 건너뛴다
            float gw = 0f, mw = 0f;
            Color mc = default;
            if (colorMix > 0f && mixRandomA > 0f)
            {
                // 37차: 묶음마다 뽑아 둔 A(한 색) / B(머리→꼬리 색)
                var B = bundles[lines[i].b];
                if (!B.mixA) gw = colorMix * gradAmt;
                else if (B.mixCol >= 0 && mixColors != null && B.mixCol < mixColors.Length) { mw = colorMix; mc = mixColors[B.mixCol]; }
            }
            else if (colorMix > 0f)
            {
                gw = colorMix * gradAmt;
                if (mixShare > 0f && mixColors != null && mixColors.Length > 0)
                {
                    int b = lines[i].b, n1 = Mathf.FloorToInt((b + 1) * mixShare + 1e-4f);
                    if (n1 > Mathf.FloorToInt(b * mixShare + 1e-4f)) { mw = colorMix; mc = mixColors[(n1 - 1) % mixColors.Length]; }
                }
            }
            for (int k = 0; k < Points; k++)
            {
                var tan = pts[Mathf.Min(k + 1, Points - 1)] - pts[Mathf.Max(k - 1, 0)];
                var col = lines[i].white ? whiteBase[k] : baseColor[k];
                if (gw > 0f || mw > 0f)
                {
                    float u = k / (float)(Points - 1), a0 = col.a, tu = Mathf.Clamp01((u - 0.25f) / 0.75f);   // 금빛 그라데이션과 같은 자리(가운데 = 0.25)
                    if (gw > 0f) col = Color.Lerp(col, u < 0.25f ? Color.Lerp(gradHead, gradMid, u / 0.25f) : Color.Lerp(gradMid, gradTail, tu), gw);
                    if (mw > 0f) col = Color.Lerp(col, Color.Lerp(mc, Color.Lerp(mc, Color.white, 0.5f), tu), mw);
                    col.a = a0;
                }
                col.a *= alpha;
                int v = v0 + 2 * k;
                mVerts[v] = mVerts[v + 1] = pts[k];
                mNormals[v] = mNormals[v + 1] = tan;
                mColors[v] = mColors[v + 1] = col;
            }
        }

        // 37차: 0~1 해시 (UnityEngine.Random을 안 건드려서 색 설정이 실 길에 영향을 안 준다)
        static float Hash01(int a, int b, int salt)
        {
            unchecked
            {
                uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u ^ (uint)salt * 0xC2B2AE3Du;
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
                return (h & 0xFFFFFFu) / 16777216f;
            }
        }

        // 37차 촬영 로그: 지금 묶음 색 종류 수 (A 한 색 mixColors 번호별 · A 금빛 · B)
        public string MixCounts()
        {
            if (bundles == null) return "-";
            int nc = mixColors != null ? mixColors.Length : 0;
            var c = new int[nc]; int gold = 0, grad = 0;
            foreach (var B in bundles)
            {
                if (B == null) continue;
                if (!B.mixA) grad++;
                else if (B.mixCol >= 0 && B.mixCol < nc) c[B.mixCol]++;
                else gold++;
            }
            return $"A 색 [{string.Join(", ", c)}]·A 금빛 {gold}·B {grad} (묶음 {bundles.Length})";
        }

        // 한 메시: 안 보이는 실은 정점을 한 점에 모아 픽셀이 안 생기게
        void Collapse(int i)
        {
            int v0 = 2 * i * Points;
            var p = mVerts[v0];
            for (int v = v0; v < v0 + 2 * Points; v++) { mVerts[v] = p; mColors[v] = default; }
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            if (mesh) Object.Destroy(mesh);
            root = null;
            mesh = null;
            meshRenderer = null;
            lines = null;
            bundles = null;
        }
    }
}
