using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BladeTrail.Healer.Dev
{
    // 명령줄에 -healerOrbLook <폴더> 가 있을 때만 붙는다 (빛 시안 촬영, 12/5).
    // 팀 맵 낮 화면에서 프레임마다 PNG를 남긴다 → ffmpeg로 영상을 만든다.
    // 게임 시간을 초당 fps 프레임으로 고정해서(Time.captureFramerate) 느린 PC에서도 실제 속도로 찍힌다.
    //  aura_trees / aura_sky: 손 테두리 시안(D)을 숲 앞·하늘 앞에서 오른손에 쥐고 켜기 → 1·2·3단계(2초)
    //  → 3단계로 4초 넘게 쥐고 있기(오로라가 천천히 바뀌는 걸 보려고) → 손을 옆으로 한 번 흔들기 → 멈춰서 놓아 꺼짐
    //  3단계 유지 동안 0.2초마다 같은 프레임을 빛 있이·없이 한 번 더 찍어 빛만 떼어 내고,
    //  그 빛에서 여명 주황(초록이 빨강의 0.62배 아래)이 차지하는 밝기 비율을 로그에 남긴다 ([OrbLook] 색 비율)
    [DefaultExecutionOrder(10000)]   // 다른 LateUpdate(빛 움직임)가 끝난 뒤 찍는다
    public class HealerOrbLookCapture : MonoBehaviour
    {
        public HealerDevRig rig;
        public int width = 1280, height = 720, fps = 30;

        string outDir, recording;
        int frame, errors;
        bool prevRunInBackground;
        RenderTexture rt;
        Texture2D tex, texOff;
        bool measure, still, left, roll, bend;   // left: 오른손 대신 왼손으로 (좌우 뒤집은 자리), roll: 손목을 팔 축으로 돌린다, bend: 손목을 위아래로 꺾는다
        // spinFrom >= 0: 그 시각부터 spinLen초 동안 손을 여러 방향으로 돌린다 (12/6 24차 "VR에선 손을 자꾸 움직이니 회전시키면서 보여줘")
        float spinFrom = -1f, spinLen = 6.6f;
        bool dumpStreaks;   // 25차 진단: 이 프레임들에서 오른손 실 쪽 정점을 CSV로 (HealerHandStreaks.dumpDir)
        bool seedClips;     // 25차: 장면마다 Random 씨앗을 같게 (실 출발 자리를 후보끼리 맞추려고)
        bool logStage;      // 29차: 정해진 프레임에 단계·2단계 섞기·바깥 겹 값·실 거리를 기록 (비교 이름표가 맞는지 재려고)
        // 26차: 같은 프레임을 머티리얼 값만 바꿔 한 번 더 찍는다(무늬·실이 같은 순간이라 바로 비교된다). every면 매 프레임 {장면}_{이름}_{프레임}, 아니면 peelFrames에서만 {장면}_{프레임}_{이름}
        struct Tweak { public Material m; public string p; public float v; }
        readonly List<(string name, bool every, Tweak[] tw)> variants = new List<(string, bool, Tweak[])>();
        readonly HashSet<int> peelFrames = new HashSet<int>();
        Camera sideCam;   // 38차: 있으면 매 프레임 이 카메라로도 {장면}_side_{프레임} (던지는 창을 옆에서)
        Camera bodyCam;   // 38차 3회: 있으면 매 프레임 {장면}_body_{프레임} (머리 옆에서 감기·놓기)
        readonly List<float> coolShares = new List<float>();

        IEnumerator Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-healerOrbLook");
            outDir = ai >= 0 && ai + 1 < args.Length && !args[ai + 1].StartsWith("-")
                ? args[ai + 1] : Path.Combine(Application.temporaryCachePath, "orblook");
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += CountErrors;
            QualitySettings.vSyncCount = 0;
            Time.captureFramerate = fps;
            prevRunInBackground = Application.runInBackground;
            Application.runInBackground = true;   // 에디터 창이 뒤로 가도 촬영이 멈추지 않게 (끝나면 되돌린다)
            rt = new RenderTexture(width, height, 24);
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            texOff = new Texture2D(width, height, TextureFormat.RGB24, false);
            // 비교 촬영(-healerOrbLookDiag)은 24차부터 후보 4개 × 9.6초 × 2장면, 27차는 같은 순간 6장씩이라 시간을 더 준다
            StartCoroutine(Watchdog(System.Array.IndexOf(args, "-healerOrbLookDiag") >= 0 || System.Array.IndexOf(args, "-healerSpearLook") >= 0 || System.Array.IndexOf(args, "-healerSpearFloat") >= 0 || System.Array.IndexOf(args, "-healerSpearGrip") >= 0 || System.Array.IndexOf(args, "-healerPendantLook") >= 0 || System.Array.IndexOf(args, "-healerBarrierLook") >= 0 ? 1000f : 480f));

            while (!rig.healer || !rig.healer.Ready) yield return null;
            var loader = FindAnyObjectByType<HealerDevMapLoader>();
            if (loader) while (!loader.Ready) yield return null;
            // 허수아비(흰 캡슐)가 빛 뒤를 가려서 촬영 동안만 숨긴다
            foreach (var d in FindObjectsByType<HealerTestDummy>(FindObjectsSortMode.None)) d.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.5f);
            Debug.Log($"[OrbLook] 시작: 손 테두리 {(rig.AuraR ? "있음" : "없음")}, 바깥 겹 {(rig.AuraR && rig.AuraR.veilMaterial ? "있음" : "없음")} → {outDir}");

            // -healerStreakCount <n>: 이번 촬영만 실 개수를 바꾼다 (12/6 240·360·480 비교, 저장 값은 안 건드림)
            int sci = System.Array.IndexOf(args, "-healerStreakCount");
            if (sci >= 0 && sci + 1 < args.Length && int.TryParse(args[sci + 1], out int streakCountArg) && streakCountArg > 0)
            {
                foreach (var hand in new[] { rig.AuraR, rig.AuraL })
                {
                    if (!hand) continue;
                    hand.streaks.count = streakCountArg;
                    hand.streaks.Rebuild();
                }
                Debug.Log($"[OrbLook] 실 개수 이번 촬영만 {streakCountArg}가닥");
            }

            // -healerOrbLookStill: 손을 가만히 둔 짧은 하늘 장면 하나만 (빛이 손에서 바깥으로 흐르는지 시공간 단면으로 보려고)
            // -healerOrbLookDiag: 같은 움직임으로 후보끼리 비교. 값은 잠깐 바꿨다 되돌린다
            //  12/6 28차 ("둘 다 한거랑 하나씩 한거랑 비교해서 찍어와" — 밀도를 바깥 겹 광채와 실에): 붙은 띠는 26차 B(C는 둘 다 판만)
            //  광채 밀도 v: 바깥 겹·깊이 전용 같은 값 _Intensity 0.1 → 0.25, _Coverage 0.12 → 0.2, _Concentrate 2, 알갱이 _GrainAmt 1·250/m·_GrainSoft 0.12 (같은 순간 다시 찍기)
            //  실 밀도 t: clearance 3~4mm → 3~12mm, clearancePow 2 → 4(손 가까이에 몰림), farDim 1 → 0.4(바깥 실 옅게). 실 길은 시뮬이라 같은 순간 다시 찍기가 안 돼서 장면을 한 번 더 찍는다(_t0 그대로 / _t1 실 밀도, 장면마다 Random 씨앗 같게, 같은 자세지만 무늬 시각·실 한 가닥 한 가닥은 다름)
            //  _t0: 지금(기본 저장) / B_ / Bv_ 광채만 · _t1: Bt_ 실만 / Bvt_ 둘 다 / Cvt_ C 띠 + 둘 다
            //  12/6 27차 ("b, c 둘 다 좋은데 렌더할 때 밀도 차이를 줄 순 없나? 가까울수록 진하고 촘촘하게" → 손에 가까울수록으로 읽음): 26차와 같은 장면·같은 순간 비교
            //  B_ 26차 B / Bd_ B + 손 쪽에 몰기(_Concentrate 1: 밝기 ramp² → ramp³) / Bg_ B + 알갱이(_GrainAmt 1, 500/m: 손 쪽 빽빽 → 바깥 듬성)
            //  / C_ 26차 C / Cg_ C 띠를 조금 올리고(밝기 0.5·덮기 0.35) + 알갱이, 손 가장자리 빛 0.55. 층 끈 판은 안 찍음. 새 값은 깊이 전용(bandD)에도 같이
            //  26차 ("펀치 손 모양이 빛이 주먹 윤곽을 두껍게 따라가서야, 손 자세 자체야?" → "그 윤곽이 너무 티나는게 문제야"): 숲·하늘 한 장면씩 손을 돌리며(24차와 같은 길)
            //  매 프레임 같은 순간을 값만 바꿔 더 찍는다: A_ 붙은 띠 옅게(_Intensity 1.2 → 0.6, _Coverage 0.75 → 0.4) / B_ 붙은 띠 얇고 끝까지 흐리게(_Thickness 8 → 5mm, _RampStart 0.45 → 0.15, 깊이 전용도)
            //  / C_ 붙은 띠 거의 빼고(_Intensity 0.3·_Coverage 0.2) 손 가장자리 빛 반(_RimStrength 1.1 → 0.55)
            //  A·C는 깊이 전용도 같은 밝기·덮기 + _DepthCut을 덮기 비율만큼 (0.06 → 0.032·0.016) 내린다(안 그러면 어두운 곳 깊이가 빠져 뒤 겹이 비친다)
            //  몇 프레임에선 층 하나씩 끈 판도: nob 붙은 띠 끔(깊이 전용까지) / nom 손 표면 빛(가장자리·몸통) 끔 / nov 바깥 겹 끔 / not 실 끔 / none 다 끔 → 윤곽이 어느 층에서 나오는지
            //  12/6 25차 ("손바닥을 거쳐야 하는데 주먹 쥔다고 손바닥 말고 바로 손목이랑 가까운 손가락으로 가네" + "돌려 보니 펀치 손 모양이 너무 강하게 느껴져"): 오른손 실 길(HealerHandStreaks)
            //  p0_* 24차까지(주먹 자리도 정점 솎기·빈 칸 둘레 최댓값·길이 펴기 ±2칸) / p2_* 주먹 자리 정점 다 + 빈 칸 이웃 방향 (±2칸) / p6_* p2 + 주먹 자리 길이 펴기 ±1칸 (= 25차 저장 값)
            //  덤프(-healerStreakDump, dump39)로 계산: 손목 쪽 손바닥 칸(24~28cm) 실 자리 p0 31~43mm / p2 16~28 / p6 12~28 (실제 면 5~12mm), 소매 칸(0~19cm)은 셋 다 같음
            //  붙은 띠는 24차 저장 값(s1). 장면마다 Random 씨앗을 같게 해서 실 출발 자리를 맞춘다. 숲·하늘, 2초 가만히 → 6.6초 돌리기(24차와 같은 길)
            //  12/6 24차 ("밝기만 좀 더 들쭉날쭉한 버전으로 비교" + "VR에선 손을 자꾸 움직이니 회전시키면서 보여줘"): 붙은 띠(8mm) 두께 출렁임은 c3 그대로(±3mm)
            //  c3_* 저장 값 그대로 / f1_* 밝기만: 무늬 어두운 곳 밝기 _AuroraFloor 0.2 → 0.1 (띠 길이는 그대로, aN이 정규화라 reach 안 바뀜)
            //  / l1_* 밝기 + 길이: f1 + 어두운 곳 띠 더 짧게 _CutMin 0.55 → 0.35 (끝이 딱 잘리지 않게 _RampStart 0.45 → 0.25 같이, 옅어지는 폭 0.1 유지)
            //  / s1_* 밝기 + 얼룩 잘게: f1 + 무늬 결 _AuroraScale 26 → 40 (손 표면 빛 M_HandAuraMask도 같이 바꿔야 윤곽에서 무늬가 이어진다)
            //  어두운 곳 밝기는 0.1 아래로 안 내린다: 띠 알파가 0.75 × 0.1 아래로 가면 깊이 전용(_DepthCut 0.06)이 그 자리 깊이를 안 써서 뒤 겹이 비친다
            //  장면마다 쥐고 2초 가만히(같은 자세 비교) → 6.6초 동안 손바닥이 위로 오게 돌리고 위아래·좌우로 기울였다 제자리 → 놓기
            //  12/6 23차 ("손 모델링 테두리가 너무 일정하게 보여. 난수값으로 조금씩 움직이게"): 붙은 띠(M_HandAura, 8mm)와 그 깊이 전용 머티리얼에 같은 값
            //  b0_* 저장 값 그대로(23차 실행 땐 _Waver 0.001·_CutMin 0.8, c3 저장 뒤엔 c3와 같음. 아래 "음수 = 그대로" 칸도 저장 값을 물려받아 다음 실행부턴 w3·w5·w5f도 _CutMin 0.55) / w3_* 출렁임 ±3mm / w5_* ±5mm / w5f_* ±5mm + 결 촘촘(22/m)·빠르게(1.3) / c3_* ±3mm + 무늬 어두운 곳 띠 덜 뻗기(_CutMin 0.55)
            //  결과: 엄지 윤곽 한 줄을 4초 쌓으면 b0 일직선, w3·c3 거의 안 움직임, w5 천천히 출렁, w5f 더 크고 빠르게 → w5 저장(_Waver 0.005) → 기획 "3에 밝기 들쭉날쭉으로" → c3 저장(_Waver 0.003, _CutMin 0.55)
            //  (22차 diag36: b0 / f1 / f2 주먹 최댓값 끔 / f3 / g50 금빛 + 흰색 → f2·g50 저장. 위에서 본 엄지·검지 꺾인 자리 뜬 실이 f2에서 줄고, f2 실 위치는 정점보다 최대 22mm 안쪽(125/238칸)
            //   g50 날아간 픽셀 숲·하늘 0.023·0.051%. 주먹 칸 덤프는 HealerHandStreaks.diagLog)
            //  (21차 diag35: b0 / o50 주황만 흰색 반반 / a50 금빛까지 → o50 저장. 날아간 픽셀 숲·하늘 b0 0.010·0.020% / o50 0.017·0.041% / a50 0.120·0.344%)
            //  (17차 diag31: b0 지금 / hd 머리 / vw 눈 쪽 / ed 테두리 / al 셋 다 → 기획 "전부 넣고". 16차 diag30: 왕복·흩어짐 → "왕복보단 그냥", 둘 다 기본 0)
            // -healerStreakDump (12/6 25차 "손바닥을 거쳐야 하는데 주먹 쥔다고 손바닥 말고 바로 손목이랑 가까운 손가락으로 가네"):
            //  숲 앞 한 장면만 손을 돌리며 찍고, 실이 잰 정점(펼친 손·쥔 손)과 쥔 지 2초 뒤(60)·손바닥 위(171) 정점을 CSV로 남긴다 → 손바닥 쪽 칸을 따로 분석
            if (System.Array.IndexOf(args, "-healerStreakDump") >= 0)
            {
                HealerHandStreaks.dumpDir = outDir;
                dumpStreaks = true;
                still = true;
                spinFrom = 2.4f; spinLen = 6.6f;
                yield return Clip(0, "dump_trees", 14f, new Vector3(0.05f, -0.12f, 0.34f), 9.6f, 9.3f, -1f, false);
                spinFrom = -1f;
                dumpStreaks = false;
                HealerHandStreaks.dumpDir = null;
            }
            else if (System.Array.IndexOf(args, "-healerOrbLookDiag") >= 0)
            {
                still = true;
                var a = rig.AuraR;
                if (a && a.material && a.depthMaterial && a.streakMaterial)
                {
                    var trees = new Vector3(0.05f, -0.12f, 0.34f);
                    var sky = new Vector3(0.05f, 0.1f, 0.34f);
                    // 25차 실 길 비교(p0 / p2 / p6, diag40)는 p6 저장 뒤 뺐다. 그때 코드: a.streaks.handAllVerts·fistFillNeighbors·handSmoothBins를 후보마다 바꾸고 장면마다 Random.InitState(12345)
                    // 24차 붙은 띠 비교(c3 / f1 / l1 / s1, diag38)는 s1 저장 뒤 뺐다. 그때 코드: 붙은 띠·깊이 전용의 _CutMin·_RampStart·_AuroraFloor·_AuroraScale과 손 표면 빛 _AuroraScale을 후보마다 바꿨다 되돌림
                    Tweak T(Material m, string prop, float v) => new Tweak { m = m, p = prop, v = v };
                    var band = a.material; var bandD = a.depthMaterial; var mask = a.maskMaterial;
                    var veil = a.veilMaterial; var veilD = a.veilDepthMaterial; var strk = a.streakMaterial;
                    // 깊이 전용(bandD)은 색 알파 < _DepthCut인 곳에 깊이를 안 쓴다 → 덮기를 줄이면 깊이 전용도 같은 값 + _DepthCut을 같은 비율로 (저장할 땐 AuraDepthCut도 같이)
                    float dc = bandD.GetFloat("_DepthCut"), cov = Mathf.Max(band.GetFloat("_Coverage"), 0.01f);
                    Tweak[] BandAt(float inten, float c) => new[] { T(band, "_Intensity", inten), T(band, "_Coverage", c), T(bandD, "_Intensity", inten), T(bandD, "_Coverage", c), T(bandD, "_DepthCut", c <= 0f ? 1f : dc * c / cov) };
                    Tweak[] Join(params Tweak[][] parts) { var l = new List<Tweak>(); foreach (var q in parts) l.AddRange(q); return l.ToArray(); }
                    // 26차 윤곽 비교(diag41): A BandAt(0.6, 0.4) / B 두께 5mm + _RampStart 0.15 / C BandAt(0.3, 0.2) + _RimStrength 0.55, 층 끈 판 nob·nom·nov·not·none(peelFrames 66·96·121·146·171·196·220·250)
                    Tweak[] Both(string prop, float v) => new[] { T(band, prop, v), T(bandD, prop, v) };
                    Tweak[] Veil(string prop, float v) => veil && veilD ? new[] { T(veil, prop, v), T(veilD, prop, v) } : new Tweak[0];
                    var thinB = Join(Both("_Thickness", 0.005f), Both("_RampStart", 0.15f));
                    var grain = Join(Both("_GrainAmt", 1f), Both("_GrainScale", 500f), Both("_GrainSpeed", 0.8f));
                    // 27차 밀도 비교(diag42): B / Bd Join(thinB, Both("_Concentrate", 1)) / Bg Join(thinB, grain) / C / Cg Join(BandAt(0.5, 0.35), grain, 가장자리 빛 0.55)
                    // 28차 광채·실 밀도 비교(diag43b): B / Bv(+바깥 겹 _Intensity 0.25·_Coverage 0.2·_Concentrate 2·알갱이 1·250·0.12) / 실 3~12mm·몰기 4·바깥 밝기 0.4로 Bt / Bvt / Cvt
                    // 29차 "1단계는 b + 실밀도 2단계는 b + 둘 다 + 좀 더 넓은 범위"로 B·실 밀도는 저장, 바깥 겹 밀도·넓은 범위는 HealerHandAura가 단계 따라 켠다
                    // 29차 단계 비교(diag44): 같은 움직임·같은 씨앗으로 lv1(denseFromStage 99 = 늘 1단계 모습) / lv2(저장 값, 쥐고 1초 뒤부터 2단계 모습)
                    var auras = new[] { rig.AuraR, rig.AuraL };
                    int keepFrom = a.denseFromStage;
                    Debug.Log($"[OrbLook] 29차 단계 비교: 붙은 띠 두께 {band.GetFloat("_Thickness") * 1000f:F0}mm·_RampStart {band.GetFloat("_RampStart"):F2} (깊이 전용 {bandD.GetFloat("_Thickness") * 1000f:F0}mm·{bandD.GetFloat("_RampStart"):F2}), 실 {a.streaks.clearance.x * 1000f:F0}~{a.streaks.clearance.y * 1000f:F0}mm, 2단계부터 {keepFrom}, 바깥 겹 복사본 큐 {(veil ? veil.renderQueue : 0)}/{(veilD ? veilD.renderQueue : 0)} 이름 {(veil ? veil.name : "-")}");
                    // 32차 A 저장(diag49, 아래). 31차 밝은 결 비교(diag48): 저장 값(매끈) + A 은은(크기 150·부드러움 0.12·세기 0.35) / B 중간(260·0.10·0.5) / C 진하게(400·0.08·0.7), 후보는 옛 알갱이 끔(노이즈 한 벌만), 매 프레임 같은 순간
                    // 30차 고친 뒤(diag46): 저장 값(_GrainSolid 0.65) + old(2 = 고치기 전) / c50 / c80 / noG / noV 같은 순간. diag45 결과: noDG 점 픽셀이 저장과 똑같음(누르기 패스 탓 아님), 점 자리 밝기 = 바깥 겹 끈 판 + 조금 → 구멍
                    // 30차 광채 끝 어두운 점 가르기(diag45): 2단계(저장 값)만, 같은 순간을 다시 찍는다 — noV 바깥 겹 끔(세기·덮기 0) / noG 알갱이 끔(두 패스) / noDG 배경 누르기 패스(veilD)만 알갱이 끔.
                    //   알갱이가 진한 광채에 구멍을 낸 거면: 점 자리 = noV 자리 밝기, noDG에도 점이 남음. 누르기 패스 탓이면: 점이 noV보다 어둡고 noDG에서 사라짐.
                    //   바깥 겹 값은 손별 복사본(a.veilMaterial)이라 섞기가 끝난(60번 뒤) 프레임에서만 바꿨다 되돌린다
                    spinFrom = 2.4f; spinLen = 6.6f;
                    seedClips = true; logStage = true;
                    peelFrames.Clear(); foreach (var pf in new[] { 75, 90, 105, 120, 146, 171, 196, 220, 250, 276 }) peelFrames.Add(pf);
                    variants.Clear();
                    // 30차 diag46·47 후보: noV(바깥 겹 끔) / noG(알갱이 끔) / old(_GrainSolid 2) / c50 / c80 (peelFrames에서만)
                    // 31·32차 밝은 결 도우미(지금 안 씀): Tweak[] Spark(sc, soft, amt) => Join(Veil("_GrainAmt", 0f), Veil("_SparkScale", sc), Veil("_SparkSoft", soft), Veil("_SparkAmt", amt), Veil("_SparkSpeed", 0.3f))
                    // 31차 diag48 후보: A Spark(150, 0.12, 0.35) / B Spark(260, 0.10, 0.5) / C Spark(400, 0.08, 0.7), 매 프레임
                    // 32차 A 저장 확인(diag49): 저장 값(main) vs a31 = Spark(150, 0.12, 0.35) 같은 순간 + s30 = Join(Veil("_GrainAmt", 1f), Veil("_SparkAmt", 0f)), 클립 sv_trees·sv_sky
                    // 33차 3단계 모습 후보(diag50): 컴포넌트가 단계 따라 섞어야 해서 값 바꿔 다시 찍기(Tweak)가 아니라 후보마다 따로 찍는다(29차 lv1·lv2처럼).
                    //   cur 지금(3단계 = 2단계 모습) / A 맥동(1.6Hz, diag50은 _Flare로 밝게 0.6 → 거의 안 보여서 diag51은 세기를 0.3 줄였다 돌림) / B 넘침(바깥 겹 세기 1.4·두께 1.5·결 1.4배, 실 거리 1.5배) / C 흰 심(세기 1.8배·몰기 +1.5·금빛 → 크림 0.7·색 상한 1 → 2)
                    //   다른 클립끼리라 무늬 순간이 다르다(같은 프레임 픽셀 비교 안 됨). 단계 3은 72번(2.4초)부터, 섞기 0.3초
                    // 33차 diag50·51 후보(값 순서 im tm sm ca cr cc rm pa): cur 1,1,1,0,0,1,1,0 / A 맥동 pa 0.3(diag51) / B 넘침 1.4,1.5,1.4,0,0,1,1.5,0 / C 흰 심 1.8,1,1,1.5,0.7,2,1,0
                    // 34차 기획 "넘침 + 흰심으로 하고 넘치는거 말고 두껍게"(diag52): 모두 C 흰 심 위에
                    //   BC 넘침+흰심 그대로(세기 1.4×1.8·두께 1.5·결 1.4·실 거리 1.5) / T1 두껍게: 바깥 겹 두께 1.5·덮기 1.6배·진한 안쪽 +0.2(실 거리·결은 그대로)
                    //   / T2 T1 + 손에 붙은 띠까지 두껍게(stageThickness[3] 1.8 = 띠 5 → 9mm, 껍데기 전체 배수라 바깥 겹은 1.5 / 1.8로 맞춰 T1과 같은 4.5cm)
                    // 34차 diag52 후보(im tm sm ca cr cc rm pa cov rs st3): BC 2.52,1.5,1.4,1.5,0.7,2,1.5,0,1,0,1 / T1 1.8,1.5,1,1.5,0.7,2,1,0,1.6,0.2,1 / T2 1.8,1.5/1.8,1,1.5,0.7,2,1,0,1.6,0.2,1.8(stageThickness[3]) → 35차 T2 저장
                    // 35차 "좀 더 정갈한 느낌"(diag53): cur = 저장된 T2 그대로, 그 위에 차례로 쌓는다(앞 클립 값이 남지 않게 늘 더하기만)
                    //   N1 테두리 고르게: _CutMin 0.85 → 1(무늬 어두운 자리도 끝까지 뻗음)·_Waver 0.003 → 0(두께 출렁임 끔)
                    //   N2 N1 + 몸통 고르게: 무늬 명암 _AuroraFloor 0.2 → 0.6·_AuroraPeak 1.5 → 1.1(평균 0.85 그대로 폭만 좁힘), 밝은 결 끔(veilFullSparkMul 0, 32차 결), 군데군데 색 자리 _DawnPatch 2.2 → 0
                    //   N3 N2 + 실 밝기 절반(streakFullDim 0.5)
                    //   N1 n1 = (_CutMin 1, _Waver 0) / N2 n2 = n1 + (_AuroraFloor 0.6, _AuroraPeak 1.1, _DawnPatch 0) + veilFullSparkMul 0 / N3 N2 + streakFullDim 0.5
                    // 36차 "파티클? 좀 자글거릴 수 있는 거 빼고 실도 색 좀 섞어서 비교"(diag54): 모두 저장된 T2 위에
                    //   cur 저장 T2 / NS 3단계 밝은 결 끔(veilFullSparkMul 0, 2단계 결 0.35는 그대로) / NA NS + 묶음 2/3을 크림·주황 실로(streaks.mixShare 0.67)
                    //   / NB NS + 모든 실 머리 크림 → 가운데 금빛 → 꼬리 주황(streaks.gradAmt 1)
                    //   diag54 값: cur (1, 0, 0) / NS (0, 0, 0) / NA (0, 0.67, 0) / NB (0, 0, 1), 실 색은 크림 (1, 0.96, 0.8)·주황 (1, 0.6, 0.2) → 셰이더에서 잘려 흰·금빛처럼 보여 차이가 작았다
                    //   diag55: 실 색만 잘린 뒤 값으로 바꿔(HealerHandStreaks.mixColors·grad 기본값) NA2·NB2만 다시. cur·NS는 diag54 것과 비교
                    //   36차 후보 코드(diag54·55): cands (n, spark, share, grad) NA2 (0, 0.67, 0) / NB2 (0, 0, 1) → 후보마다 au.veilFullSparkMul·streaks.mixShare·gradAmt를 바꿔 Clip(s3_{sc}_{n}), 끝나면 1·0·0으로 되돌림
                    // 37차 기획 "확장할 때 검은 점 생기던 버그 때 추가된 이펙트": 28차 알갱이(30차 검은 점 원인, 32차부터 끔 — 로그 알갱이 늘 0) → 32차에 바꾼 밝은 결(_SparkAmt 0.35, 2·3단계)
                    //   diag56: 저장 T2 그대로 찍고(s3_{sc}_cur) 같은 순간을 바깥 겹·깊이 전용 _SparkAmt 0으로 매 프레임 한 번 더(s3_{sc}_cur_ns): variants.Add(("ns", true, Veil("_SparkAmt", 0f)))
                    // 37차 저장 확인(diag57): 기획 "3단계만 빼고 색 섞은 버전으로 가자", "ab 섞어볼순 없나? 랜덤으로?", 단계 시간 ".2, 2, 4"
                    //   = veilFullSparkMul 0 + 실 A·B 무작위(mixRandomA 0.5·mixShare 0.67·gradAmt 1) + HealerConfig stage 0.2 / 2 / 4초. 저장 값 그대로 한 번씩(s3_{sc}_v37)
                    //   단계 2는 쥐고 2초(72번쯤, 손 돌리기 시작과 같은 때), 단계 3은 4초(132번쯤) — 실제 프레임은 단계 로그로
                    variants.Clear();
                    foreach (var (sc, pitch, pos) in new[] { ("trees", 14f, trees), ("sky", -26f, sky) })
                        yield return Clip(0, $"s3_{sc}_v37", pitch, pos, 9.6f, 9.3f, -1f, false);
                    variants.Clear();
                    logStage = false;
                    // 29차 단계 비교(diag44)는 위 lv1 / lv2 두 번씩 찍었다: foreach (lv, from) in (lv1, 99), (lv2, keepFrom) → denseFromStage를 두 손 다 바꿔 Clip(sc + "_" + lv)
                    seedClips = false;
                    variants.Clear(); peelFrames.Clear();
                    spinFrom = -1f;
                }
                else Debug.LogError("[OrbLook] 비교 촬영: 손 빛 머티리얼이 다 있지 않다");
            }
            else if (System.Array.IndexOf(args, "-healerSpearLook") >= 0)
            {
                // 12/7 38차 빛의 창 시안 (기획 예시 창 → "좀 더 단순화, 색은 우리 색, 머리는 더 짧고 약간 별 모양"):
                // R 예시를 줄인 납작한 날 / S4 날개 4장(뒤에서 ✦) / S5 날개 5장(뒤에서 ★). 자루·셰이더·색은 같고 머리만 다르다
                // 기획 "모델링은 그냥 세로로 잘 보이게 회전만 시켜서 보여줘. 잡은상태 말고": 손·LightSpear 없이 창 모양만 셋을 나란히(왼쪽부터 R·S4·S5)
                // 화면에서 세로로 세워 같이 돌린다. 장면마다 1) 전체 5초 한 바퀴 2) 머리 가까이 5초 한 바퀴 3) 머리를 눈 쪽으로 70도 눕혀 한 바퀴(별 모양은 끝 쪽에서 보여서)
                // 같은 순간을 빛 번짐 끈 판(nh)으로도 매 프레임 찍는다 (모양과 번짐을 따로 보려고)
                // (처음 diag58은 쥐고·겨누고·던지는 장면으로 찍었다: SpearClip. 기획에서 잡은 상태 말고 세워 돌리기를 원해서 바꿈)
                // 38차 2회 기획 "3단계는 몸체 자체가 더 크고 빛도 3단계 신성력처럼", "쨍한 노란빛에 불투 70", "광채가 너무 얇다, 흘러나온다 느낌": 연결된 프리팹(PF_HealerSpear)을
                // 2단계(왼쪽)·3단계(오른쪽) 둘로 세워 같이 돌린다. (1회 diag61은 프리팹 하나 + 같은 순간 a90·fx0, 그 전 diag59는 R·S4·S5 셋)
                var cam = rig.head;
                var pf = rig.healer ? rig.healer.spearVisualPrefab : null;
                if (!pf || !pf.GetComponent<HealerSpearVisual>())
                    Debug.LogError("[OrbLook] 창 돌리기: 창 모양 칸에 HealerSpearVisual 프리팹이 없다 (HealerSpearDev.CreateAndWire 먼저)");
                else
                {
                    var spears = new List<HealerSpearVisual>();
                    foreach (int st in new[] { 2, 3 })
                    {
                        var lv = Instantiate(pf).GetComponent<HealerSpearVisual>();
                        lv.name = $"SpearLook_{pf.name}_s{st}";
                        lv.SetStage(st);
                        spears.Add(lv);
                        Debug.Log($"[OrbLook] 창 돌리기: {lv.name} 머리 {lv.head} 단계 {lv.Stage}, 뒤끝 {lv.BackZ:F3}·끝 {lv.TipZ:F3}m, 굵기·길이 배수 {lv.BodyScale}, 실 {(lv.threadMaterial ? lv.threadMaterial.name : "없음")}, 꼬리 {(lv.trailMaterial ? lv.trailMaterial.name : "없음")}");
                    }
                    Debug.Log($"[OrbLook] 창 돌리기: 카메라 세로 화각 {cam.fieldOfView:F1}도, 화면비 {cam.aspect:F2}");
                    variants.Clear();
                    foreach (var (sc, pitch) in new[] { ("trees", 0f), ("sky", -25f) })
                        yield return TurnClip($"tt_{sc}", pitch, spears);
                    foreach (var lv in spears) Destroy(lv.gameObject);
                }
            }
            else if (System.Array.IndexOf(args, "-healerSpearFloat") >= 0)
            {
                // 12/7 38차 기획 "창은 만들어지고 나면 공중에 조금씩 둥실거리면서 떠 있어야 돼. 우리가 직접 잡고 할 수 있게":
                // 창 긋기 → 그 자리에 떠서 둥실거림(한 걸음 물러서서 본다) → 다가가 그립을 놓았다 다시 쥐어 잡기 → 던지기
                // 38차 2회: 창 모양은 테스트 씬에 연결된 PF_HealerSpear (S4 + 신성력·꼬리). 던질 때는 옆 카메라로도 찍는다(꼬리 보려고). 숲·하늘
                var hc = rig.healer;
                if (!hc.spearVisualPrefab || !hc.spearVisualPrefab.GetComponent<HealerSpearVisual>())
                    Debug.LogError("[OrbLook] 떠 있는 창: 창 모양 칸에 HealerSpearVisual 프리팹이 없다 (HealerSpearDev.CreateAndWire 먼저)");
                // 38차 2회: 숲은 2단계, 하늘은 3단계 창 (빛을 3단계까지 쥐고 긋는다)
                foreach (var (sc, pitch, hold) in new[] { ("trees", 10f, -1f), ("sky", -8f, hc.cfg.stage3 + 0.15f) })
                    yield return SpearClip($"fl_{sc}", pitch, hold);
            }
            else if (System.Array.IndexOf(args, "-healerSpearGrip") >= 0)
            {
                // 38차 3회 기획 "둘 다 찍어봐. 창을 던지는 모션 기준도 바꿔야 해. 창끝이 아래를 보면 원래 생각했던 대로 엄지가 귀 뒤쪽까지 왔다가 앞으로 내던지는 형태":
                // 같은 동작(긋기 → 잡기 → 쥐고 있기 → 귀 뒤로 감아 내던지기)을 엄지 쪽·새끼 쪽 쥐기로 한 번씩. 눈·머리 옆·멀리 옆 세 카메라
                var hc = rig.healer;
                var keep = hc.cfg.spearGrip;
                Debug.Log($"[OrbLook] 쥐기: 저장 값 {keep}, 손 엄지 축 {hc.cfg.handThumbAxis}, 축 자리 {hc.cfg.spearGripOffset}");
                foreach (var (nm, g) in new[] { ("thumb", SpearGrip.Thumb), ("pinky", SpearGrip.Pinky) })
                {
                    hc.cfg.spearGrip = g;
                    yield return GripClip($"gr_{nm}");
                    hc.cfg.spearGrip = keep;   // 설정 에셋은 공용이라 바로 되돌린다
                }
                Debug.Log($"[OrbLook] 쥐기: 되돌림 {hc.cfg.spearGrip}");
            }
            else if (System.Array.IndexOf(args, "-healerPendantLook") >= 0)
            {
                // 12/7 39차 펜던트 시안 (기획 예시: 은 켈틱 십자가 + 파란 보석, "그럼 이제 펜던트 작업해봐"). 아직 게임에 안 붙여서 PF_HealerPendant를 에셋에서 바로 불러온다
                // 2회 ("로우폴리 뒤진다. 무조건 내가 준 사진느낌으로"): 예시대로 은 + 파란 보석 하나만. 사진과 나란히 볼 정지 자세를 장면마다
                //  정면 · 35도 · 옆면(두께) · 뒷면 · 위로 기울임 · 가까이 · 홈 빛+보석 (자세마다 0.4초 멈춤), 숲 장면은 끝에 한 바퀴
                //  배경: 숲 앞 / 하늘 / 사진관(사진처럼 밝은 회색 판을 뒤에 세움)
                // 1인칭: 가슴 펜던트 자리에 붙여 내려다보기, 끈은 목 양옆으로, 앞면 기울기 0 · 30 · 60도
                GameObject pf = null;
#if UNITY_EDITOR
                pf = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Classes/Healer/VFX/Pendant/PF_HealerPendant.prefab");
#endif
                var va = pf ? Instantiate(pf).GetComponentInChildren<HealerPendantVisual>() : null;
                if (!va) Debug.LogError("[OrbLook] 펜던트: PF_HealerPendant가 없다 (HealerPendantDev.CreateAssets 먼저)");
                else
                {
                    foreach (var c in va.transform.root.GetComponentsInChildren<Collider>()) c.enabled = false;
                    var bm = va.BodyRenderer ? va.BodyRenderer.GetComponent<MeshFilter>().sharedMesh : null;
                    Debug.Log($"[OrbLook] 펜던트: 판 {(bm ? $"{bm.vertexCount}정점·{bm.triangles.Length / 3}삼각형, 크기 {bm.bounds.size * 100f}cm" : "없음")}, 마스크 {(va.bodyMaterial && va.bodyMaterial.GetTexture("_MaskTex") ? va.bodyMaterial.GetTexture("_MaskTex").name : "없음")}, 노멀 {(va.bodyMaterial && va.bodyMaterial.GetTexture("_BumpMap") ? va.bodyMaterial.GetTexture("_BumpMap").name : "없음")}, 끈 {(va.CordRenderer ? va.CordRenderer.sharedMaterial?.shader.name : "없음")}");
                    // 12/7 6회 광채 (기획 "광채"): -healerPendantRad를 같이 주면 광채 장면만 (숲·하늘·사진관 배경, 1인칭 걸고 있을 때)
                    if (System.Array.IndexOf(args, "-healerPendantRad") >= 0)
                    {
                        Debug.Log($"[OrbLook] 펜던트 광채: 메시 {(va.haloMesh ? $"{va.haloMesh.vertexCount / 4}장" : "없음")}, 머티리얼 {(va.haloMaterial ? va.haloMaterial.shader.name : "없음")}");
                        yield return PendantRadiance("rad_trees", 0f, va, false);
                        yield return PendantRadiance("rad_sky", -25f, va, false);
                        yield return PendantRadiance("rad_studio", 0f, va, true);
                        yield return PendantWorn("rad_worn", va, true);
                        // 6차 궁 반 감싸기 표시 (-healerPendantWrap): 광채 장면 뒤에 붙여서 위 장면들은 5차와 같은 프레임 그대로 (회귀 비교)
                        if (System.Array.IndexOf(args, "-healerPendantWrap") >= 0)
                        {
                            yield return PendantWrap("wrap_trees", 0f, va, false);
                            yield return PendantWrap("wrap_sky", -25f, va, false);
                            yield return PendantWrap("wrap_studio", 0f, va, true);
                            yield return PendantWorn("wrap_worn", va, true, true);
                        }
                        // 12/8 틈새 빛 시안 (-healerPendantLeak): 위 장면 뒤에 붙여서 위 프레임은 그대로 (회귀 비교)
                        if (System.Array.IndexOf(args, "-healerPendantLeak") >= 0)
                        {
                            yield return PendantLeak("leak_studio", 0f, va, true);
                            yield return PendantLeak("leak_trees", 0f, va, false);
                            yield return PendantWorn("leak_worn", va, true, false, true);
                        }
                    }
                    else
                    {
                        yield return PendantStills("pd_trees", 0f, va, false, true);
                        yield return PendantStills("pd_sky", -25f, va, false, false);
                        yield return PendantStills("pd_studio", 0f, va, true, false);
                        yield return PendantWorn("pd_worn", va);
                    }
                    Destroy(va.transform.root.gameObject);
                }
            }
            else if (System.Array.IndexOf(args, "-healerBarrierLook") >= 0)
            {
                // 12/8 가드 빛 방패 시안 (기획 "B에 십자 문양을 펜던트 4개를 머리가 맞대는 모양으로 만들어. 그리고 모양은 방패처럼 보이기")
                // 2회 장식 (-healerBarrierDecor, 기획 "60으로 하고 십자만 있으니까 좀 심심하네. 빈곳에 채울 무늬 생각해줘. 아니면 안쪽 테두리에 뭘 하던가"): 60cm·14cm 올림으로 장식만 바꿔 비교
                // 3회 ③ 연 방패 (-healerBarrierKite, 기획 "3번 가로로 조금 늘리고 하고싶은데"): 지금 가(A_heater_knot) + 폭/높이 0.65 · 0.73 + 0.65 펼침
                // 4회 광채 + 일렁임 (-healerBarrierAura, 기획 "0.73으로 가고 ... 방패도 조금 광채 + 일렁임 넣어줘"): D_kite73만, 시선 수평 3초(움직임 보기) + 펼침. 전 모습은 diag301
                yield return BarrierLook("bar_trees", System.Array.IndexOf(args, "-healerBarrierDecor") >= 0, System.Array.IndexOf(args, "-healerBarrierKite") >= 0, System.Array.IndexOf(args, "-healerBarrierAura") >= 0);
            }
            else if (System.Array.IndexOf(args, "-healerHandAxis") >= 0)
            {
                // 38차 3회: 손 모델(전사 Hand_R·Hand_L, 컨트롤러 아래 회전 없이 붙음)의 엄지·새끼 방향을 잡는 자리 기준으로 잰다.
                // 전사 리그(TrailXR)도 같은 모델을 컨트롤러(장치 포즈) 아래 회전 없이 붙이니, 이 축 = 그 리그에서 손 기준 엄지 방향
                yield return HandAxis(rig.R, "R");
                yield return HandAxis(rig.L, "L");
            }
            else if (System.Array.IndexOf(args, "-healerOrbLookStill") >= 0)
            {
                still = true;
                yield return Clip(0, "still_sky", -26f, new Vector3(0.05f, 0.1f, 0.34f), 6f, 5.6f, -1f, false);
                // 비교용: 흐름만 끈 같은 장면 (머티리얼 값을 잠깐 바꿨다 되돌린다)
                // 깊이 전용도 같은 값이어야 한다 (깊이 전용이 색 알파로 깊이 쓸 자리를 고르니까)
                var veil = rig.AuraR ? rig.AuraR.veilMaterial : null;
                var veilDepth = rig.AuraR ? rig.AuraR.veilDepthMaterial : null;
                if (veil && veilDepth)
                {
                    float keep = veil.GetFloat("_FlowStrength");
                    veil.SetFloat("_FlowStrength", 0f);
                    veilDepth.SetFloat("_FlowStrength", 0f);
                    yield return Clip(0, "still_sky_noflow", -26f, new Vector3(0.05f, 0.1f, 0.34f), 6f, 5.6f, -1f, false);
                    veil.SetFloat("_FlowStrength", keep);
                    veilDepth.SetFloat("_FlowStrength", keep);
                }
            }
            else
            {
                // 손 테두리 시안(D, 0번): 숲 앞과 하늘 앞에서 각각 쥐고 켜기 → 단계 → 흔들기 → 놓기
                yield return Clip(0, "aura_trees", 14f, new Vector3(0.05f, -0.12f, 0.34f), 8.6f, 7.7f, 6.6f, true);
                yield return Clip(0, "aura_sky", -26f, new Vector3(0.05f, 0.1f, 0.34f), 8.6f, 7.7f, 6.6f, true);
            }

            Debug.Log($"[OrbLook] 끝 (오류 로그 {errors})");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(errors == 0 ? 0 : 1);
#else
            Application.Quit();
#endif
        }

        // sweepStart < 0 이면 흔들기 없음
        IEnumerator Clip(int k, string name, float pitch, Vector3 basePos, float total, float gripOff, float sweepStart, bool measureColors)
        {
            coolShares.Clear();
            float tk12 = 0f, tk3 = 0f; int nk12 = 0, nk3 = 0;   // 37차: 실 계산 시간 평균 (3단계 섞기 0 / 1 프레임)
            if (seedClips) Random.InitState(12345);
            rig.SetOrbLook(k);
            rig.ResetAll();
            rig.SetPitch(pitch);
            yield return new WaitForSeconds(0.3f);
            const float gripOn = 0.4f;
            recording = name;
            frame = 0;
            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                // 손을 살짝 흔든다 (쥐고 있는 느낌). sweepStart부터 0.75초 동안 옆으로 한 번 크게 흔들어 움직일 때 모양을 본다.
                // 최고 속도 약 1 m/s로 검기 기준(1.2 m/s)보다 느리고, 놓기 전 0.3초는 가만히 있어서 검기가 안 나간다
                float sweep = 0f;
                if (sweepStart >= 0f && t > sweepStart && t < sweepStart + 0.75f) sweep = Mathf.Sin((t - sweepStart) / 0.75f * Mathf.PI * 2f) * 0.12f;
                float jig = still ? 0f : 1f;
                var h = left ? rig.L : rig.R;
                var p = basePos + new Vector3(Mathf.Sin(t * 1.3f) * 0.012f * jig + sweep, Mathf.Sin(t * 1.9f) * 0.008f * jig, 0f);
                if (left) p.x = -p.x;
                h.pos = p;
                // 손목 돌리기: 쥔 뒤 팔 길이 방향(앞)을 축으로 ±50도를 4초에 한 번 왕복
                float swing = Mathf.Sin(Mathf.Max(0f, t - 0.6f) * Mathf.PI * 2f / 3.2f);
                h.rot = roll ? Quaternion.AngleAxis(swing * 50f, Vector3.forward)
                      : bend ? Quaternion.AngleAxis(swing * 30f, Vector3.right) : Quaternion.identity;
                // 여러 방향 돌리기(spinFrom >= 0): 팔 축으로 0 → 160도(손등 위 → 손바닥 위) → 0, 그 사이 위아래 ±30도 두 번·좌우 ±35도 한 번.
                // 쥔 자리(손 기준점)를 축으로 돌아서 손 위치는 그대로. 시작·끝은 제자리라 놓기 0.3초 전엔 멈춰 있다 (검기 안 나가게)
                if (spinFrom >= 0f)
                {
                    float sp = Mathf.Clamp01((t - spinFrom) / spinLen);
                    float env = Mathf.Sin(sp * Mathf.PI);
                    float rollA = -80f * (1f - Mathf.Cos(sp * Mathf.PI * 2f));
                    float pitchA = 30f * Mathf.Sin(sp * Mathf.PI * 4f) * env;
                    float yawA = 35f * Mathf.Sin(sp * Mathf.PI * 2f) * env;
                    h.rot = Quaternion.AngleAxis(yawA, Vector3.up) * Quaternion.AngleAxis(pitchA, Vector3.right) * Quaternion.AngleAxis(rollA, Vector3.forward);
                }
                // bend: 손목을 위아래로 30도 (화면 안에서 도는 roll과 달리 무늬가 손가락 위로 미끄러지는지 보려고)
                h.gripToggle = t >= gripOn && t < gripOff;
                // 비교 촬영: 쥐고 2초 뒤(다시 잰 뒤) 눈에서 팔 축 자리까지 거리 (실을 눈 가까이 옅게 하는 _NearFade와 맞춰 보려고)
                if (logStage && rig.AuraR && rig.AuraR.hand && (frame == 30 || frame == 45 || frame == 60 || frame == 72 || frame == 80 || frame == 100 || frame == 120 || frame == 140 || frame == 150 || frame == 200 || frame == 282))
                {
                    var ar = rig.AuraR; var vm = ar.veilMaterial;
                    Debug.Log($"[OrbLook] 단계 {name} {frame}번: 단계 {(ar.hand.IsLit ? ar.hand.Stage : -1)}, 2단계 섞기 {ar.Dense:F2}·3단계 섞기 {ar.Full:F2}·껍데기 두께 배수 {ar.Thick:F2}, 바깥 겹 세기 {(vm ? vm.GetFloat("_Intensity") : 0f):F2}·두께 {(vm ? vm.GetFloat("_Thickness") * 1000f : 0f):F0}mm·알갱이 {(vm ? vm.GetFloat("_GrainAmt") : 0f):F2}·결 {(vm ? vm.GetFloat("_SparkAmt") : 0f):F2}·몰기 {(vm ? vm.GetFloat("_Concentrate") : 0f):F1}·끝 {(vm ? vm.GetFloat("_CutMin") : 0f):F2}·출렁 {(vm ? vm.GetFloat("_Waver") * 1000f : 0f):F0}mm·무늬 {(vm ? vm.GetFloat("_AuroraFloor") : 0f):F1}~{(vm ? vm.GetFloat("_AuroraPeak") : 0f):F1}·덮기 {(vm ? vm.GetFloat("_Coverage") : 0f):F2}·안쪽 {(vm ? vm.GetFloat("_RampStart") : 0f):F2}·색 상한 {(vm ? vm.GetFloat("_ColClamp") : 0f):F1}·금빛 {(vm ? vm.GetColor("_Col1").b : 0f):F2}b, 실 거리 {ar.streaks.clearance.x * 1000f:F0}~{ar.streaks.clearance.y * 1000f:F1}mm");
                }
                if ((frame == 60 || frame == 200) && rig.AuraR && rig.AuraR.streaks.Built)
                    Debug.Log($"[OrbLook] 실 계산 {name}: 오른손 {rig.AuraR.streaks.TickMs:F2}ms (띠 {rig.AuraR.streaks.count}개 × 가는 실 {(rig.AuraR.streakMaterial ? rig.AuraR.streakMaterial.GetFloat("_Strands") : 0f):F0}, {(rig.AuraR.streaks.oneMesh ? "한 메시" : "LineRenderer")}, 에디터 PC 기준. 가는 실 0이면 띠 하나 = 실 하나), 37차 색 {rig.AuraR.streaks.MixCounts()}");
                if (still && frame == 60 && rig.AuraR && rig.AuraR.streaks.Built && rig.head)
                {
                    var cp = rig.head.transform.position;
                    var sb = new System.Text.StringBuilder($"[OrbLook] 눈에서 팔 축까지 {name}:");
                    foreach (var f in new[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f }) sb.Append($" {f:F1}={Vector3.Distance(cp, rig.AuraR.streaks.AxisPointWorld(f)):F2}m");
                    Debug.Log(sb.ToString());
                }
                if (dumpStreaks && (frame == 60 || frame == 171) && rig.AuraR) rig.AuraR.streaks.DumpNow($"{name}_{frame:0000}");
                // 3단계(쥔 지 2초 뒤)부터 흔들기 전까지, 0.2초마다
                // 37차: 단계 3 시각은 HealerConfig.stage3에서 (예전엔 2초 고정)
                if (rig.AuraR && rig.AuraR.hand && rig.AuraR.hand.IsLit && rig.AuraR.streaks.Built)
                {
                    if (rig.AuraR.Full > 0.99f) { tk3 += rig.AuraR.streaks.TickMs; nk3++; }
                    else if (rig.AuraR.Full < 0.01f) { tk12 += rig.AuraR.streaks.TickMs; nk12++; }
                }
                measure = measureColors && t > gripOn + (rig.healer && rig.healer.cfg ? rig.healer.cfg.stage3 : 2f) + 0.1f && t < (sweepStart > 0f ? sweepStart : gripOff) && frame % 6 == 0;
                yield return null;
            }
            measure = false;
            if (nk12 > 0 || nk3 > 0) Debug.Log($"[OrbLook] 실 계산 평균 {name}: 3단계 전 {tk12 / Mathf.Max(nk12, 1):F2}ms ({nk12}프레임) · 3단계 {tk3 / Mathf.Max(nk3, 1):F2}ms ({nk3}프레임), 오른손, 에디터 PC");
            if (coolShares.Count > 0)
            {
                float sum = 0f, mn = 1f, mx = 0f;
                foreach (var c in coolShares) { sum += c; mn = Mathf.Min(mn, c); mx = Mathf.Max(mx, c); }
                Debug.Log($"[OrbLook] 색 비율 {name}: 여명 주황 평균 {sum / coolShares.Count:P0} (최소 {mn:P0}, 최대 {mx:P0}, {coolShares.Count}번) / 나머지는 노란 금빛");
            }
            recording = null;
            rig.ResetAll();
            yield return new WaitForSeconds(0.3f);
        }

        // 38차 창 돌리기 한 장면: 창(들)을 카메라 앞에 나란히 세우고 같이 돌린다
        IEnumerator TurnClip(string name, float pitch, List<HealerSpearVisual> spears)
        {
            rig.ResetAll();
            rig.SetPitch(pitch);
            yield return new WaitForSeconds(0.3f);
            var cam = rig.head.transform;
            float tanH = Mathf.Tan(rig.head.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float maxLen = 0f;
            foreach (var v in spears) maxLen = Mathf.Max(maxLen, v.TipZ - v.BackZ);
            float dFull = (maxLen * 0.5f + 0.06f) / (tanH * 0.88f);   // 가장 긴 창 전체가 화면 높이 88%쯤
            float dHead = 0.5f;
            recording = name;
            frame = 0;
            // 1) 전체 2) 머리 가까이 3) 머리 눕혀 각각 5초, 같은 속도로 한 바퀴
            for (int ph = 0; ph < 3; ph++)
            {
                float d = ph == 0 ? dFull : dHead, gap = ph == 0 ? 0.5f : 0.4f;
                for (float t = 0f; t < 5f; t += Time.deltaTime)
                {
                    float spin = t / 5f * 360f;
                    float tilt = ph == 2 ? Mathf.SmoothStep(0f, 70f, t / 1.2f) : 0f;
                    for (int i = 0; i < spears.Count; i++)
                    {
                        var c = cam.position + cam.forward * d + cam.right * ((i - (spears.Count - 1) * 0.5f) * gap);
                        // 창 축(+Z) = 화면 위쪽, 3)은 끝이 눈 쪽으로 눕는다. 축을 따라 돌린다
                        var axisRot = Quaternion.AngleAxis(-tilt, cam.right) * Quaternion.LookRotation(cam.up, -cam.forward);
                        var rot = axisRot * Quaternion.AngleAxis(spin, Vector3.forward);
                        var sv = spears[i];
                        float pivotZ = ph == 0 ? (sv.BackZ + sv.TipZ) * 0.5f : sv.TipZ - sv.headLength * sv.BodyScale.y * 0.5f;
                        sv.transform.SetPositionAndRotation(c - rot * new Vector3(0f, 0f, pivotZ), rot);
                    }
                    if (t == 0f || Mathf.Abs(t - 2.5f) < Time.deltaTime * 0.5f)
                        Debug.Log($"[OrbLook] 창 돌리기 {name} {frame}번: 단계 {ph + 1}, 거리 {d:F2}m, 눕힘 {tilt:F0}도, 돌림 {spin:F0}도");
                    yield return null;
                }
            }
            recording = null;
            foreach (var v in spears) v.transform.position = cam.position - cam.forward * 5f;   // 다음 장면 준비 동안 안 보이게
            yield return new WaitForSeconds(0.3f);
        }

        // 39차 2회 펜던트 정지 자세 한 장면. 자세마다 0.4초 멈춰 찍고, 로그에 "PDSTILL 장면 자세 첫프레임 끝프레임"을 남긴다 (나란히 비교 시트용)
        // studio: 사진처럼 밝은 회색 판을 펜던트 뒤에 세운다. turn: 끝에 6초 한 바퀴
        IEnumerator PendantStills(string name, float pitch, HealerPendantVisual v, bool studio, bool turn)
        {
            rig.ResetAll();
            rig.SetPitch(pitch);
            yield return new WaitForSeconds(0.3f);
            var cam = rig.head.transform;
            var root = v.transform.root;
            v.transform.localRotation = Quaternion.identity;
            v.SetCord(new Vector3(-0.030f, (HealerPendantVisual.Top + 5.0f) * 0.01f, -0.002f), new Vector3(0.030f, (HealerPendantVisual.Top + 5.0f) * 0.01f, -0.002f));
            GameObject card = null;
            if (studio)
            {
                card = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(card.GetComponent<Collider>());
                var sh = Shader.Find("Unlit/Color");
                var cm = new Material(sh) { color = new Color(0.86f, 0.86f, 0.87f) };
                card.GetComponent<Renderer>().sharedMaterial = cm;
                card.transform.SetPositionAndRotation(cam.position + cam.forward * 0.45f, Quaternion.LookRotation(cam.forward, cam.up));
                card.transform.localScale = Vector3.one * 1.2f;
            }
            // (이름, 돌림, 위로 기울임, 거리 m, 홈 빛, 보석)
            var poses = new (string n, float yaw, float tilt, float d, float glow, float gauge)[]
            {
                ("front", 0f, 0f, 0.13f, 0f, 0f), ("yaw35", 35f, 0f, 0.13f, 0f, 0f), ("edge", 90f, 0f, 0.13f, 0f, 0f), ("yaw135", 135f, 0f, 0.13f, 0f, 0f),
                ("back", 180f, 0f, 0.13f, 0f, 0f), ("tilt40", 0f, 40f, 0.13f, 0f, 0f), ("close", 14f, 8f, 0.075f, 0f, 0f), ("closeedge", 62f, 10f, 0.08f, 0f, 0f),
                ("glow", 0f, 0f, 0.13f, 1f, 1f)
            };
            recording = name;
            frame = 0;
            foreach (var ps in poses)
            {
                int f0 = frame;
                for (float t = 0f; t < 0.4f; t += Time.deltaTime)
                {
                    var c = cam.position + cam.forward * ps.d - cam.up * (ps.d < 0.1f ? 0.012f : 0.006f);
                    var rot = Quaternion.LookRotation(-cam.forward, cam.up) * Quaternion.AngleAxis(ps.yaw, Vector3.up) * Quaternion.AngleAxis(-ps.tilt, Vector3.right);   // 앞면(+Z)이 카메라 쪽
                    root.SetPositionAndRotation(c, rot);
                    v.SetState(ps.glow, ps.gauge);
                    yield return null;
                }
                Debug.Log($"[OrbLook] PDSTILL {name} {ps.n} {f0} {frame - 1}");
            }
            if (turn)
            {
                int f0 = frame;
                for (float t = 0f; t < 6f; t += Time.deltaTime)
                {
                    var c = cam.position + cam.forward * 0.13f - cam.up * 0.006f;
                    root.SetPositionAndRotation(c, Quaternion.LookRotation(-cam.forward, cam.up) * Quaternion.AngleAxis(t / 6f * 360f, Vector3.up));
                    v.SetState(0f, 0f);
                    yield return null;
                }
                Debug.Log($"[OrbLook] PDSTILL {name} turn {f0} {frame - 1}");
            }
            recording = null;
            v.SetState(0f, 0f);
            root.position = cam.position - cam.forward * 5f;
            if (card) Destroy(card);
            yield return new WaitForSeconds(0.3f);
        }

        // 12/7 6회 펜던트 광채 한 장면. 손에 든 거리(0.30m)에서 세기별(끔·걸기 0.15·손 댐 0.45·기도 0.7·가득 1 = 5차 세로 타원 + 빛살)과
        //  빛살 끈 비교(norays·hovernr·praynr: 광채만 = 범위 재기용), 화면 축으로 30도 돌림(roll30: 빛살이 펜던트에 붙어 도는지),
        //  가득 찬 채로 돌림·옆면·기울임(판 위를 안 덮는지 = 스텐실), 가까이(0.13m) 3장. 자세마다 0.4초, 끝에 움직임 둘(1.2초씩):
        //  맥동(기도 충전: Pendant.cs처럼 sin 8t로 ±0.15)과 흡수 번쩍(0.45에서 +0.5 튀었다가 Pendant.cs처럼 1/3초에 걸쳐 빠짐)
        IEnumerator PendantRadiance(string name, float pitch, HealerPendantVisual v, bool studio)
        {
            rig.ResetAll();
            rig.SetPitch(pitch);
            yield return new WaitForSeconds(0.3f);
            var cam = rig.head.transform;
            var root = v.transform.root;
            v.transform.localRotation = Quaternion.identity;
            v.SetCord(new Vector3(-0.030f, (HealerPendantVisual.Top + 5.0f) * 0.01f, -0.002f), new Vector3(0.030f, (HealerPendantVisual.Top + 5.0f) * 0.01f, -0.002f));
            GameObject card = null;
            if (studio)
            {
                card = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(card.GetComponent<Collider>());
                card.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Unlit/Color")) { color = new Color(0.86f, 0.86f, 0.87f) };
                card.transform.SetPositionAndRotation(cam.position + cam.forward * 0.6f, Quaternion.LookRotation(cam.forward, cam.up));
                card.transform.localScale = Vector3.one * 1.6f;
            }
            // (이름, 돌림, 위로 기울임, 화면 축 돌림, 거리 m, 광채, 빛살 배수)
            var poses = new (string n, float yaw, float tilt, float roll, float d, float rad, float rays)[]
            {
                ("off", 0f, 0f, 0f, 0.30f, 0f, 1f), ("idle", 0f, 0f, 0f, 0.30f, 0.15f, 1f), ("hover", 0f, 0f, 0f, 0.30f, 0.45f, 1f),
                ("pray", 0f, 0f, 0f, 0.30f, 0.7f, 1f), ("full", 0f, 0f, 0f, 0.30f, 1f, 1f),
                ("hovernr", 0f, 0f, 0f, 0.30f, 0.45f, 0f), ("praynr", 0f, 0f, 0f, 0.30f, 0.7f, 0f), ("norays", 0f, 0f, 0f, 0.30f, 1f, 0f),
                ("roll30", 0f, 0f, 30f, 0.30f, 1f, 1f),
                ("yaw35", 35f, 0f, 0f, 0.30f, 1f, 1f), ("edge", 85f, 0f, 0f, 0.30f, 1f, 1f), ("tilt40", 0f, 40f, 0f, 0.30f, 1f, 1f),
                ("close", 0f, 0f, 0f, 0.13f, 1f, 1f), ("closeyaw", 50f, 10f, 0f, 0.13f, 1f, 1f), ("closehover", 14f, 8f, 0f, 0.13f, 0.45f, 1f)
            };
            recording = name;
            frame = 0;
            foreach (var ps in poses)
            {
                int f0 = frame;
                v.rayGain = ps.rays;
                for (float t = 0f; t < 0.4f; t += Time.deltaTime)
                {
                    var c = cam.position + cam.forward * ps.d - cam.up * 0.006f;
                    var rot = Quaternion.AngleAxis(ps.roll, cam.forward) * Quaternion.LookRotation(-cam.forward, cam.up) * Quaternion.AngleAxis(ps.yaw, Vector3.up) * Quaternion.AngleAxis(-ps.tilt, Vector3.right);
                    root.SetPositionAndRotation(c, rot);
                    v.SetState(ps.rad >= 0.45f ? 1f : 0f, 0f);
                    v.SetRadiance(ps.rad);
                    yield return null;
                }
                Debug.Log($"[OrbLook] PDSTILL {name} {ps.n} {f0} {frame - 1}");
            }
            v.rayGain = 1f;
            for (int m = 0; m < 2; m++)
            {
                int f0 = frame;
                for (float t = 0f; t < 1.2f; t += Time.deltaTime)
                {
                    root.SetPositionAndRotation(cam.position + cam.forward * 0.30f - cam.up * 0.006f, Quaternion.LookRotation(-cam.forward, cam.up));
                    float flash = Mathf.Clamp01(1f - Mathf.Max(0f, t - 0.3f) * 3f) * (t >= 0.3f ? 1f : 0f);
                    v.SetState(1f, 0f);
                    v.SetRadiance(m == 0 ? 1f + 0.15f * Mathf.Sin(Time.time * 8f) : 0.45f + flash * 0.5f);
                    yield return null;
                }
                Debug.Log($"[OrbLook] PDSTILL {name} {(m == 0 ? "pulse" : "flash")} {f0} {frame - 1}");
            }
            recording = null;
            v.SetState(0f, 0f);
            v.SetRadiance(0f);
            root.position = cam.position - cam.forward * 5f;
            if (card) Destroy(card);
            yield return new WaitForSeconds(0.3f);
        }

        // 12/7 6회 6차 궁 반 감싸기 표시 (기획 "광채랑 빛손의 랜더색이 비슷해서 했는지 안했는지 육안으로 보기 어렵다", 목업 B 고리를 "만나서 하얗게").
        //  0.30m 정면에서 손 댐 0.45·가득 1마다: 고리만 / 위 칸 0~4 덮음 + 오른손 빛손이 칸 4 자리 / 반 다(0~8) + 빛손이 맨 아래 / 손 치운 뒤 반 다(흰 반쪽이 남은 그림)
        //  가득에서 덮임 5칸 손 없이(흰 구간 재기), 반대쪽 반(9~17), 기울임 40 · 화면 축 30도 · 옆 35도(원이 판 따라 기우는지). 자세마다 0.4초. 비교용 표시 없음(none)
        //  빛손은 쉬는 자리에서 오른손 쥐기로 켠다(rig.R.gripToggle, 주손만 혼자 켜짐). 펜던트를 뒤로 돌려(앞뒷면 같음) 칸 0~8(+x)이 화면 오른쪽 = 오른손 쪽
        //  1회(손을 앞으로 뻗은 채 원 위 점 앞 4cm)는 손목 보호대가 눈앞을 다 가려서 → HandOnArc(옆에서 원을 따라 감싼 손)
        IEnumerator PendantWrap(string name, float pitch, HealerPendantVisual v, bool studio)
        {
            rig.ResetAll();
            rig.SetPitch(pitch);
            yield return new WaitForSeconds(0.3f);
            var cam = rig.head.transform;
            var root = v.transform.root;
            v.transform.localRotation = Quaternion.identity;
            v.SetCord(new Vector3(-0.030f, (HealerPendantVisual.Top + 5.0f) * 0.01f, -0.002f), new Vector3(0.030f, (HealerPendantVisual.Top + 5.0f) * 0.01f, -0.002f));
            GameObject card = null;
            if (studio)
            {
                card = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(card.GetComponent<Collider>());
                card.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Unlit/Color")) { color = new Color(0.86f, 0.86f, 0.87f) };
                card.transform.SetPositionAndRotation(cam.position + cam.forward * 0.6f, Quaternion.LookRotation(cam.forward, cam.up));
                card.transform.localScale = Vector3.one * 1.6f;
            }
            var hr = rig.healer ? rig.healer.RightHand : null;
            rig.R.gripToggle = true;
            for (float t = 0f; t < 0.6f && !(hr && hr.IsLit); t += Time.deltaTime) yield return null;
            Debug.Log($"[OrbLook] 감싸기 {name}: 오른손 빛 {(hr && hr.IsLit ? "켜짐" : "안 켜짐")}, 펜던트 배율 {v.transform.lossyScale.x:F3}, 판정 원 {HealerPendantVisual.WrapRingR * 100f:F1}cm");
            // (이름, 광채, 덮인 칸 처음~끝(끝 < 처음이면 없음), 손 각도(위에서 +x 쪽으로, 음수면 손 치움), 돌림, 위로 기울임, 화면 축 돌림)
            var poses = new (string n, float rad, int a, int b, float hand, float yaw, float tilt, float roll)[]
            {
                ("noneh", 0.45f, 0, -1, -1f, 0f, 0f, 0f), ("nonef", 1f, 0, -1, -1f, 0f, 0f, 0f),
                ("ringh", 0.45f, 0, -1, -1f, 0f, 0f, 0f), ("ringf", 1f, 0, -1, -1f, 0f, 0f, 0f),
                ("half1h", 0.45f, 0, 4, 90f, 0f, 0f, 0f), ("half1f", 1f, 0, 4, 90f, 0f, 0f, 0f),
                ("handh", 0.45f, 0, 8, 180f, 0f, 0f, 0f), ("handf", 1f, 0, 8, 180f, 0f, 0f, 0f),
                ("halfh", 0.45f, 0, 8, -1f, 0f, 0f, 0f), ("halff", 1f, 0, 8, -1f, 0f, 0f, 0f),
                ("part5f", 1f, 0, 4, -1f, 0f, 0f, 0f), ("otherf", 1f, 9, 17, -1f, 0f, 0f, 0f),
                ("tilt40", 1f, 0, 8, -1f, 0f, 40f, 0f), ("roll30", 1f, 0, 8, -1f, 0f, 0f, 30f), ("yaw35", 1f, 0, 8, -1f, 35f, 0f, 0f),
                ("yaw85", 1f, 0, 8, -1f, 85f, 0f, 0f), ("tilt80", 1f, 0, 8, -1f, 0f, 80f, 0f),   // 판을 거의 옆에서: 지평선이 빛 안에 들어옴 (1회 가슴 장면에서 반쪽이 뒤집혀 보임)
                // 2회 (기획 "흰 빛에 광채를 조금 더 크게"): 위 자세는 기본 1.25배, _g40은 1.4배 비교
                ("halfh_g40", 0.45f, 0, 8, -1f, 0f, 0f, 0f), ("halff_g40", 1f, 0, 8, -1f, 0f, 0f, 0f), ("handf_g40", 1f, 0, 8, 180f, 0f, 0f, 0f)
            };
            float grow0 = v.wrapHaloGrow;
            var bins = new float[HealerPendantVisual.WrapBins];
            recording = name;
            frame = 0;
            foreach (var ps in poses)
            {
                for (int i = 0; i < bins.Length; i++) bins[i] = i >= ps.a && i <= ps.b ? 1f : 0f;
                int f0 = frame;
                for (float t = 0f; t < 0.4f; t += Time.deltaTime)
                {
                    var c = cam.position + cam.forward * 0.30f - cam.up * 0.006f;
                    var rot = Quaternion.AngleAxis(ps.roll, cam.forward) * Quaternion.LookRotation(-cam.forward, cam.up) * Quaternion.AngleAxis(ps.yaw + 180f, Vector3.up) * Quaternion.AngleAxis(-ps.tilt, Vector3.right);
                    root.SetPositionAndRotation(c, rot);
                    v.SetState(ps.rad >= 0.45f ? 1f : 0f, 0f);
                    v.SetRadiance(ps.rad);
                    v.wrapHaloGrow = ps.n.EndsWith("_g40") ? 0.4f : grow0;
                    v.SetWrap(bins, ps.n.StartsWith("none") ? 0f : 1f);
                    if (ps.hand >= 0f) HandOnArc(v, ps.hand, cam.position);
                    else { rig.R.pos = rig.R.rest; rig.R.rot = Quaternion.identity; }
                    yield return null;
                }
                Debug.Log($"[OrbLook] PDSTILL {name} {ps.n} {f0} {frame - 1} 빛 {(hr && hr.IsLit ? "켜짐" : "꺼짐")}");
            }
            recording = null;
            v.wrapHaloGrow = grow0;
            v.SetWrap(null, 0f);
            v.SetState(0f, 0f);
            v.SetRadiance(0f);
            rig.R.gripToggle = false;
            rig.R.pos = rig.R.rest;
            rig.R.rot = Quaternion.identity;
            root.position = cam.position - cam.forward * 5f;
            if (card) Destroy(card);
            yield return new WaitForSeconds(0.3f);
        }

        // 12/8 틈새 빛 시안 (기획 "광채를 2d렌더 + 펜던트 사이 사이로 틈새에서 빛이 나오는것 처럼"): 후보는 자세 이름 앞머리로
        //  now = 지금 그대로 / hole = 구멍 빛 + 팔 사이 빛줄기(leakGain 1) / back = hole + 팔 그림자(armShadow 0.75, 뒤에서 비침) / groove = 무늬 홈 빛만 세게(SetState 2.8, 걸기 1.2)
        //  12/8 바깥 둥글게 (기획 "그 새어나오게 해도 조금은 원으로 감싸줘"): rndA·B·C = back + 팔 그림자가 광채 가운데에서 x→y cm 사이에 풀림 (A 3→5.5 · B 3.5→6.5 · C 2.5→4.5, 가득 크기 기준)
        //   back은 풀림 끔(셰이더 고친 뒤에도 diag98과 같아야), hole은 그림자 없음(둥글기 상한). groove는 뺌
        //  돌려주는 값 = 홈 빛(SetState glow). leakGain·armShadow·armShadowRound는 부른 쪽이 끝에 되돌린다
        float LeakCandidate(HealerPendantVisual v, string n, float rad)
        {
            bool hole = n.StartsWith("hole"), back = n.StartsWith("back"), groove = n.StartsWith("groove"), rnd = n.StartsWith("rnd");
            v.leakGain = hole || back || rnd ? 1f : 0f;
            v.armShadow = back || rnd ? 0.75f : 0f;
            v.armShadowRound = n.StartsWith("rndA") ? new Vector2(3f, 5.5f) : n.StartsWith("rndB") ? new Vector2(3.5f, 6.5f) : n.StartsWith("rndC") ? new Vector2(2.5f, 4.5f) : Vector2.zero;
            return groove ? (rad >= 0.45f ? 2.8f : 1.2f) : (rad >= 0.45f ? 1f : 0f);
        }

        // 틈새 빛 시안 장면: 0.30m 정면(감싸기 장면과 같은 자리·돌림), 빛손 없음. 후보 6 × 걸기 0.15 · 손 댐 0.45 · 가득 1, 후보마다 가득에서 옆 35도 · 화면 축 30도,
        //  now·back·rndA·B·C 가득 + 반 덮음(흰빛, 손 없이: 틈새 빛이 궁 흰빛 표시를 가리는지). 자세마다 0.4초
        IEnumerator PendantLeak(string name, float pitch, HealerPendantVisual v, bool studio)
        {
            rig.ResetAll();
            rig.SetPitch(pitch);
            yield return new WaitForSeconds(0.3f);
            var cam = rig.head.transform;
            var root = v.transform.root;
            v.transform.localRotation = Quaternion.identity;
            v.SetCord(new Vector3(-0.030f, (HealerPendantVisual.Top + 5.0f) * 0.01f, -0.002f), new Vector3(0.030f, (HealerPendantVisual.Top + 5.0f) * 0.01f, -0.002f));
            GameObject card = null;
            if (studio)
            {
                card = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(card.GetComponent<Collider>());
                card.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Unlit/Color")) { color = new Color(0.86f, 0.86f, 0.87f) };
                card.transform.SetPositionAndRotation(cam.position + cam.forward * 0.6f, Quaternion.LookRotation(cam.forward, cam.up));
                card.transform.localScale = Vector3.one * 1.6f;
            }
            float leak0 = v.leakGain, arm0 = v.armShadow;
            var round0 = v.armShadowRound;
            var cands = new[] { "now", "hole", "back", "rndA", "rndB", "rndC" };
            var poses = new List<(string n, float rad, float yaw, float roll, bool wrap)>();
            foreach (var c in cands) { poses.Add((c + "_i", 0.15f, 0f, 0f, false)); poses.Add((c + "_h", 0.45f, 0f, 0f, false)); poses.Add((c + "_f", 1f, 0f, 0f, false)); }
            foreach (var c in cands) { poses.Add((c + "_yaw35", 1f, 35f, 0f, false)); poses.Add((c + "_roll30", 1f, 0f, 30f, false)); }
            foreach (var c in new[] { "now", "back", "rndA", "rndB", "rndC" }) poses.Add((c + "_wrap", 1f, 0f, 0f, true));
            var half = new float[HealerPendantVisual.WrapBins];
            for (int i = 0; i <= 8; i++) half[i] = 1f;
            Debug.Log($"[OrbLook] 틈새 빛 {name}: 자세 {poses.Count}");
            recording = name;
            frame = 0;
            foreach (var ps in poses)
            {
                int f0 = frame;
                for (float t = 0f; t < 0.4f; t += Time.deltaTime)
                {
                    var c = cam.position + cam.forward * 0.30f - cam.up * 0.006f;
                    var rot = Quaternion.AngleAxis(ps.roll, cam.forward) * Quaternion.LookRotation(-cam.forward, cam.up) * Quaternion.AngleAxis(ps.yaw + 180f, Vector3.up);
                    root.SetPositionAndRotation(c, rot);
                    float glow = LeakCandidate(v, ps.n, ps.rad);
                    v.SetState(glow, 0f);
                    v.SetRadiance(ps.rad);
                    v.SetWrap(ps.wrap ? half : null, ps.wrap ? 1f : 0f);
                    rig.R.pos = rig.R.rest; rig.R.rot = Quaternion.identity;
                    yield return null;
                }
                Debug.Log($"[OrbLook] PDSTILL {name} {ps.n} {f0} {frame - 1} 틈새 {v.leakGain:F1} 그림자 {v.armShadow:F2} 풀림 {v.armShadowRound.x:F1}~{v.armShadowRound.y:F1}cm");
            }
            recording = null;
            v.leakGain = leak0; v.armShadow = arm0; v.armShadowRound = round0;
            v.SetWrap(null, 0f);
            v.SetState(0f, 0f);
            v.SetRadiance(0f);
            root.position = cam.position - cam.forward * 5f;
            if (card) Destroy(card);
            yield return new WaitForSeconds(0.3f);
        }

        // 6차: 빛손(오른손)을 판정 원 위 각도 deg(위에서 +x 쪽으로) 자리에 얹는다. 옆에서 원을 따라 감싼 손: 손가락은 원을 따라 시계 방향(덮어 가는 쪽),
        //  손등은 눈 쪽, 손바닥 가운데(= 컨트롤러 자리, 손 모델이 컨트롤러 뒤 7.5cm에 붙음)를 원 위 점에서 판 앞으로 2cm. 손 크기 그대로라 원 안팎 4cm쯤을 같이 가린다
        //  back: 손가락을 반대로(지나온 쪽) — 가슴에서 내려다볼 때 옆 자리는 팔이 눈 쪽으로 뻗어 소매가 화면을 다 가려서 팔을 배 쪽으로
        void HandOnArc(HealerPendantVisual v, float deg, Vector3 eye, bool back = false)
        {
            float th = deg * Mathf.Deg2Rad;
            Vector3 ctr = v.transform.TransformPoint(0f, HealerPendantVisual.HaloCY * 0.01f, 0f);
            Vector3 dir = Mathf.Sin(th) * v.transform.right + Mathf.Cos(th) * v.transform.up;
            Vector3 tan = Mathf.Cos(th) * v.transform.right - Mathf.Sin(th) * v.transform.up;   // 각도가 커지는 쪽
            Vector3 pt = ctr + dir * HealerPendantVisual.WrapRingR;
            Vector3 n = v.transform.forward;
            if (Vector3.Dot(n, eye - pt) < 0f) n = -n;
            rig.R.rot = Quaternion.Inverse(rig.BodyYaw) * Quaternion.LookRotation(back ? -tan : tan, n);
            rig.R.pos = rig.ToBody(pt + n * 0.02f);
        }

        // 12/8 가드 빛 방패 시안 (-healerBarrierLook): 양손 빛 → 가드 매크로(새끼손날 맞대기)로 실제 PinkyGuard가 막을 펴고 자리를 잡게 둔 채
        //  막만 시안 프리팹(PF_HealerBarrier_A/B/C, 메뉴 8)으로 바꿔 끼운다. 촬영 동안만 guardMaxTime을 늘렸다 되돌린다(설정 에셋은 공용)
        //  변형마다 켜고 0.6초 뒤(펼침·윤기 띠가 끝난 뒤) 1인칭 시선 수평 · 내려다봄 30도를 0.4초씩. 같은 프레임에 앞 카메라 {장면}_side_ (막 앞 1.5m에서 쓰는 사람 쪽)
        //  끝에 A 0.7 펼침 + 윤기 띠 0.8초 (open)
        IEnumerator BarrierLook(string name, bool decor = false, bool kite = false, bool aura = false)
        {
            var hc = rig.healer;
            var guard = hc ? hc.Guard : null;
            if (!guard || !hc.cfg) { Debug.LogError("[OrbLook] 빛 방패: 가드 없음"); yield break; }
            var inst = new Dictionary<string, HealerBarrierVisual>();
#if UNITY_EDITOR
            foreach (var c in aura ? new[] { "D_kite73" } : kite ? new[] { "A_heater_knot", "D_kite65", "D_kite73" }
                             : decor ? new[] { "A_heater", "A_heater_knot", "A_heater_triq", "A_heater_rays", "A_heater_knottriq" } : new[] { "A_heater", "B_round", "C_escut" })
            {
                var pf = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Classes/Healer/VFX/Barrier/PF_HealerBarrier_{c}.prefab");
                if (!pf) { Debug.LogError($"[OrbLook] 빛 방패: PF_HealerBarrier_{c} 없음 (메뉴 8 먼저)"); continue; }
                var go = Instantiate(pf, hc.transform);
                go.SetActive(false);
                inst[c] = go.GetComponent<HealerBarrierVisual>();
            }
#endif
            if (inst.Count == 0) yield break;
            var placeholder = guard.barrier;
            float keepMax = hc.cfg.guardMaxTime;
            hc.cfg.guardMaxTime = 9999f;
            rig.ResetAll();
            rig.SetPitch(0f);
            yield return new WaitForSeconds(0.3f);
            yield return rig.GuardToggle();
            for (float t = 0f; t < 1f && !guard.IsUp; t += Time.deltaTime) yield return null;
            var eye = rig.head.transform.position;
            Vector3 bp = placeholder ? placeholder.position : Vector3.zero;
            Debug.Log($"[OrbLook] 빛 방패: 가드 {(guard.IsUp ? "펼침" : "안 펴짐")}, 손날 거리 {Vector3.Distance(hc.RightHand.PinkyEdgePosition, hc.LeftHand.PinkyEdgePosition) * 100f:F1}cm, 막 가운데 눈에서 {Vector3.Distance(eye, bp):F2}m · 눈높이 아래 {Mathf.Atan2(eye.y - bp.y, Vector3.ProjectOnPlane(bp - eye, Vector3.up).magnitude) * Mathf.Rad2Deg:F0}도, 앞 기울기 {Vector3.Angle(guard.Forward, Vector3.ProjectOnPlane(guard.Forward, Vector3.up)):F0}도");
            Camera fc = null;
            if (guard.IsUp)
            {
                if (placeholder) placeholder.gameObject.SetActive(false);
                // 2회까지는 쥔 채 빛이 2초·4초에 2·3단계로 올라가서 열마다 손 빛이 달랐다 → 3단계(4초)가 될 때까지 기다린 뒤 찍는다
                for (float t = 0f; t < 4.3f; t += Time.deltaTime) yield return null;
                Debug.Log($"[OrbLook] 빛 방패: 손 빛 단계 오른손 {hc.RightHand.Stage} · 왼손 {hc.LeftHand.Stage}");
                fc = new GameObject("BarrierFrontCam").AddComponent<Camera>();
                fc.enabled = false;
                fc.fieldOfView = 50f;
                fc.nearClipPlane = 0.05f;
                sideCam = fc;
                // 4회 셋째 판: plain73 = 같은 프리팹에 광채·일렁임 값만 0(프로퍼티 블록) — 다시 구운 텍스처에서도 선이 그대로인지 같은 실행에서 비교
                var vars = aura ? new (string n, string c, float s, float lift)[]
                {
                    ("plain73", "D_kite73", 1f, 0.14f), ("kite73", "D_kite73", 1f, 0.14f), ("open73", "D_kite73", 1f, 0.14f)
                } : kite ? new (string n, string c, float s, float lift)[]
                {
                    ("knot", "A_heater_knot", 1f, 0.14f), ("kite65", "D_kite65", 1f, 0.14f), ("kite73", "D_kite73", 1f, 0.14f), ("open65", "D_kite65", 1f, 0.14f)
                } : decor ? new (string n, string c, float s, float lift)[]
                {
                    ("plain", "A_heater", 1f, 0.14f), ("knot", "A_heater_knot", 1f, 0.14f), ("triq", "A_heater_triq", 1f, 0.14f), ("rays", "A_heater_rays", 1f, 0.14f), ("knottriq", "A_heater_knottriq", 1f, 0.14f)
                } : new (string n, string c, float s, float lift)[]
                {
                    // 1회(diag102)는 문양 가운데가 손날 자리라 주먹·손 빛이 가운데를 가렸다 → 2회는 14cm 올린 것 넷 + 안 올린 것 하나(비교)
                    ("A10up", "A_heater", 1.0f, 0.14f), ("A07up", "A_heater", 0.7f, 0.14f), ("B07up", "B_round", 0.7f, 0.14f), ("C07up", "C_escut", 0.7f, 0.14f), ("A07", "A_heater", 0.7f, 0f), ("open", "A_heater", 0.7f, 0.14f)
                };
                frame = 0;
                HealerBarrierVisual cur = null;
                foreach (var vr in vars)
                {
                    if (!inst.TryGetValue(vr.c, out var bv)) continue;
                    if (cur) cur.gameObject.SetActive(false);
                    cur = bv;
                    bv.transform.localScale = Vector3.one * vr.s;
                    bv.shieldRenderer.transform.localPosition = new Vector3(0f, vr.lift / vr.s, 0f);
                    guard.barrier = bv.transform;
                    rig.SetPitch(0f);
                    yield return null;   // PinkyGuard가 새 막 자리를 잡게
                    if (aura && bv.shieldRenderer)
                    {
                        // plain이면 광채·일렁임만 0, 아니면 덮어쓴 값을 지운다 (HealerBarrierVisual은 블록을 읽어 _Open·_SheenPhase만 고쳐 쓴다)
                        if (vr.n.StartsWith("plain"))
                        {
                            var mb = new MaterialPropertyBlock();
                            bv.shieldRenderer.GetPropertyBlock(mb);
                            foreach (var pn in new[] { "_AuraGain", "_AuraInGain", "_FlowFill", "_RimWaver" }) mb.SetFloat(pn, 0f);
                            bv.shieldRenderer.SetPropertyBlock(mb);
                        }
                        else bv.shieldRenderer.SetPropertyBlock(null);
                    }
                    bv.gameObject.SetActive(true);
                    bool open = vr.n.StartsWith("open");   // open · open65 (같은 프리팹을 다시 켜면 OnEnable에서 펼침이 처음부터)
                    var pitches = open ? new[] { 0f } : new[] { 0f, 30f };
                    if (!open)
                    {
                        recording = null;
                        for (float t = 0f; t < 0.6f; t += Time.deltaTime) { PlaceFrontCam(fc, guard); yield return null; }
                    }
                    foreach (var p in pitches)
                    {
                        rig.SetPitch(p);
                        recording = name;
                        int f0 = frame;
                        float hold = open ? 0.8f : (aura && p == 0f && vr.n == "kite73" ? 3f : 0.4f);   // 4회: 광채 켠 판 시선 수평은 3초 (일렁임 움직임)
                        for (float t = 0f; t < hold; t += Time.deltaTime) { PlaceFrontCam(fc, guard); yield return null; }
                        Debug.Log($"[OrbLook] PDSTILL {name} {vr.n}_p{p:0} {f0} {frame - 1} 배율 {vr.s:F1} 올림 {vr.lift * 100f:F0}cm 막 눈에서 {Vector3.Distance(rig.head.transform.position, bv.transform.position):F2}m");
                    }
                    recording = null;
                }
                if (cur) cur.gameObject.SetActive(false);
            }
            sideCam = null;
            if (fc) Destroy(fc.gameObject);
            guard.barrier = placeholder;
            hc.cfg.guardMaxTime = keepMax;
            rig.SetPitch(0f);
            if (rig.GuardPose) yield return rig.GuardToggle();
            for (float t = 0f; t < 0.5f && guard.IsUp; t += Time.deltaTime) yield return null;
            foreach (var bv in inst.Values) if (bv) Destroy(bv.gameObject);
            rig.ResetAll();
            Debug.Log($"[OrbLook] 빛 방패: 끝, 가드 {(guard.IsUp ? "아직 펼침" : "접힘")}, guardMaxTime 되돌림 {hc.cfg.guardMaxTime}");
        }

        static void PlaceFrontCam(Camera fc, PinkyGuard guard)
        {
            if (!fc || !guard.barrier) return;
            var c = guard.barrier.position;
            fc.transform.SetPositionAndRotation(c + guard.Forward * 1.5f, Quaternion.LookRotation(-guard.Forward, Vector3.up));
        }

        // 39차: 가슴 펜던트 자리(PendantMount 소켓)에 시안을 붙여 내려다본다. 끈 두 끝은 목 양옆(눈 아래 16cm, 좌우 5.5cm, 조금 뒤)
        // 앞면 기울기(위로 들리는 각) 0 · 30 · 60도 자세마다 0.5초, 끝에 60도에서 홈 빛·보석
        // 6회 광채(rad = true): 30도에서 광채 끔 · 걸기 0.15 · 손 댐 0.45 · 기도 가득 1
        // 6차 감싸기(wrap = true): 30도 가득에서 표시 없음 · 고리만 · 위 칸 0~4 + 빛손이 칸 4 자리 · 반 + 빛손이 맨 아래 · 반(칸 0~8 = 몸 오른쪽) 흰빛.
        //  이때는 실제 펜던트 콜라이더를 잠깐 끈다(빛손 쥔 채 펜던트에 닿으면 바꿔 쥐기·흡수가 돌아서. 그 겹침은 판정 만들 때 정리)
        // 12/8 틈새 빛 시안(leak = true): 30도 가득에서 now·hole·back·rndA·B·C + 손 댐 0.45에서 hole·back·rndA·B·C (LeakCandidate 이름 앞머리)
        IEnumerator PendantWorn(string name, HealerPendantVisual v, bool rad = false, bool wrap = false, bool leak = false)
        {
            float leak0 = v.leakGain, arm0 = v.armShadow;
            var round0 = v.armShadowRound;
            var p = rig.healer ? rig.healer.Pendant : null;
            if (!p) { Debug.LogError("[OrbLook] 펜던트: 힐러 펜던트가 없다"); yield break; }
            var hidden = new List<Renderer>();
            foreach (var r in p.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }
            var vr = v.transform.root;
            vr.SetParent(p.transform, false);
            vr.localPosition = Vector3.zero;
            vr.localRotation = Quaternion.identity;
            rig.ResetAll();
            rig.SetPitch(55f);
            yield return new WaitForSeconds(0.3f);
            recording = name;
            frame = 0;
            var half = new float[HealerPendantVisual.WrapBins];
            for (int i = 0; i <= 8; i++) half[i] = 1f;
            var part = new float[HealerPendantVisual.WrapBins];
            for (int i = 0; i <= 4; i++) part[i] = 1f;
            var offCols = new List<Collider>();
            float grow0 = v.wrapHaloGrow;
            var hr = rig.healer ? rig.healer.RightHand : null;
            if (wrap)
            {
                foreach (var c in p.GetComponentsInChildren<Collider>()) if (c.enabled) { c.enabled = false; offCols.Add(c); }
                rig.R.gripToggle = true;
                for (float t = 0f; t < 0.6f && !(hr && hr.IsLit); t += Time.deltaTime) yield return null;
                Debug.Log($"[OrbLook] 감싸기 {name}: 오른손 빛 {(hr && hr.IsLit ? "켜짐" : "안 켜짐")}, 끈 펜던트 콜라이더 {offCols.Count}");
            }
            var poses = leak
                ? new (string n, float tilt, float glow)[] { ("now_w", 30f, 1f), ("hole_w", 30f, 1f), ("back_w", 30f, 1f), ("rndA_w", 30f, 1f), ("rndB_w", 30f, 1f), ("rndC_w", 30f, 1f),
                    ("hole_wh", 30f, 0.45f), ("back_wh", 30f, 0.45f), ("rndA_wh", 30f, 0.45f), ("rndB_wh", 30f, 0.45f), ("rndC_wh", 30f, 0.45f) }
                : wrap
                ? new (string n, float tilt, float glow)[] { ("wfull", 30f, 1f), ("wring", 30f, 1f), ("whand1", 30f, 1f), ("whand2", 30f, 1f), ("whalf", 30f, 1f), ("whand2_g40", 30f, 1f), ("whalf_g40", 30f, 1f) }
                : rad
                ? new (string n, float tilt, float glow)[] { ("r0", 30f, 0f), ("ridle", 30f, 0.15f), ("rhover", 30f, 0.45f), ("rfull", 30f, 1f) }
                : new (string n, float tilt, float glow)[] { ("tilt0", 0f, 0f), ("tilt30", 30f, 0f), ("tilt60", 60f, 0f), ("tilt60glow", 60f, 1f) };
            foreach (var ps in poses)
            {
                int f0 = frame;
                for (float t = 0f; t < 0.5f; t += Time.deltaTime)
                {
                    v.transform.localRotation = Quaternion.Euler(-ps.tilt, 0f, 0f);
                    var head = rig.head.transform;
                    Vector3 fwd = rig.BodyYaw * Vector3.forward, right = rig.BodyYaw * Vector3.right;
                    Vector3 neck = head.position - Vector3.up * 0.16f - fwd * 0.03f;
                    v.SetCord(v.transform.InverseTransformPoint(neck - right * 0.055f), v.transform.InverseTransformPoint(neck + right * 0.055f));
                    if (wrap)
                    {
                        v.wrapHaloGrow = ps.n.EndsWith("_g40") ? 0.4f : grow0;   // 2회: _g40 = 덮인 칸 광채 1.4배 비교
                        v.SetWrap(ps.n == "whand1" ? part : ps.n.StartsWith("whand2") || ps.n.StartsWith("whalf") ? half : null, ps.n == "wfull" ? 0f : 1f);
                        if (ps.n == "whand1" || ps.n.StartsWith("whand2")) HandOnArc(v, ps.n == "whand1" ? 90f : 180f, head.position, ps.n == "whand1");
                        else { rig.R.pos = rig.R.rest; rig.R.rot = Quaternion.identity; }
                    }
                    if (leak) { v.SetState(LeakCandidate(v, ps.n, ps.glow), 0f); v.SetRadiance(ps.glow); }
                    else if (rad) { v.SetState(ps.glow >= 0.45f ? 1f : 0f, 0f); v.SetRadiance(ps.glow); }
                    else v.SetState(ps.glow, ps.glow);
                    yield return null;
                }
                Debug.Log($"[OrbLook] PDSTILL {name} {ps.n} {f0} {frame - 1} 눈에서 {Vector3.Distance(rig.head.transform.position, vr.position):F2}m");
            }
            recording = null;
            v.wrapHaloGrow = grow0;
            v.leakGain = leak0; v.armShadow = arm0; v.armShadowRound = round0;
            v.SetWrap(null, 0f);
            v.SetRadiance(0f);
            if (wrap) { rig.R.gripToggle = false; rig.R.pos = rig.R.rest; rig.R.rot = Quaternion.identity; }
            foreach (var c in offCols) if (c) c.enabled = true;
            v.transform.localRotation = Quaternion.identity;
            vr.SetParent(null, true);
            foreach (var r in hidden) if (r) r.enabled = true;
        }

        // 38차 떠 있는 창 한 장면. 주손으로 (오른손잡이면 R). 처음 diag58에선 쥔 창을 비스듬히 들어 보이는 장면이었다
        IEnumerator SpearClip(string name, float pitch, float hold = -1f)
        {
            rig.ResetAll();
            rig.SetPitch(pitch);
            var h = rig.healer.DominantHand.isRight ? rig.R : rig.L;
            float sx = rig.healer.DominantHand.isRight ? 1f : -1f;
            var o = rig.origin.transform;
            Vector3 home = o.position;
            Vector3 fwd = rig.BodyYaw * Vector3.forward;
            yield return new WaitForSeconds(0.3f);
            recording = name;
            frame = 0;
            yield return rig.SpearForm(hold);
            var sp = rig.FloatingSpear();
            Debug.Log($"[OrbLook] 창 {name} {frame}번: 떠 있음 {(sp ? "예" : "아니오")}, 쥠 {rig.HoldingSpear(h)}");
            LogSpear(name, "생김");
            // 그립을 놓고 손을 내린 채 한 걸음 물러서서 본다 (창은 0.35m 앞이라 그대로면 화면에 다 안 들어옴)
            h.gripToggle = false;
            StartCoroutine(rig.Move(h, h.rest, 0.4f));
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) { o.position = home - fwd * (0.85f * Mathf.SmoothStep(0f, 1f, t / 0.6f)); yield return null; }
            o.position = home - fwd * 0.85f;
            float bobMax = 0f;
            for (float t = 0f; t < 2.6f; t += Time.deltaTime) { if (sp) bobMax = Mathf.Max(bobMax, sp.BobOffset); yield return null; }
            Debug.Log($"[OrbLook] 창 {name} {frame}번: 떠 있는 동안 둥실 최대 {bobMax * 1000f:F0}mm, 아직 떠 있음 {(sp && sp.Floating ? "예" : "아니오")}");
            LogSpear(name, "떠 있음");
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) { o.position = home - fwd * (0.85f * (1f - Mathf.SmoothStep(0f, 1f, t / 0.6f))); yield return null; }
            o.position = home;
            yield return rig.SpearGrab();
            Debug.Log($"[OrbLook] 창 {name} {frame}번: 다시 쥐어 잡음 {rig.HoldingSpear(h)}");
            yield return rig.Move(h, new Vector3(0.2f * sx, -0.12f, 0.38f), 0.4f);
            yield return new WaitForSeconds(0.3f);
            // 옆 카메라: 몸 오른쪽 3.5m·앞 2.5m, 머리 높이에서 몸 앞 2.5m를 본다 (창이 앞으로 날아가는 게 화면 가로로 지나감)
            var sgo = new GameObject("SideCam");
            sideCam = sgo.AddComponent<Camera>();
            sideCam.CopyFrom(rig.head);
            sideCam.stereoTargetEye = StereoTargetEyeMask.None;
            sideCam.enabled = false;
            var right = rig.BodyYaw * Vector3.right;
            var look = home + fwd * 2.5f + Vector3.up * (rig.head.transform.position.y - home.y - 0.15f);
            sgo.transform.SetPositionAndRotation(look + right * 3.5f, Quaternion.LookRotation(-right, Vector3.up));
            Debug.Log($"[OrbLook] 창 {name} {frame}번: 옆 카메라 시작");
            yield return rig.SpearThrow();
            LogSpear(name, "던진 뒤");
            yield return new WaitForSeconds(0.6f);
            Debug.Log($"[OrbLook] 창 {name} {frame}번: 옆 카메라 끝");
            sideCam = null;
            Destroy(sgo);
            recording = null;
            rig.ResetAll();
            o.position = home;
            yield return new WaitForSeconds(0.6f);
        }

        // 38차 3회: 쥐는 방향 한 장면. 2단계 창 긋기 → 잠깐 떠 있음 → 주먹 세워 잡기 → 쥐고 있기 → 귀 뒤로 감아 내던지기
        IEnumerator GripClip(string name)
        {
            rig.ResetAll();
            rig.SetPitch(5f);
            var h = rig.healer.DominantHand.isRight ? rig.R : rig.L;
            float sx = rig.healer.DominantHand.isRight ? 1f : -1f;
            var cfg = rig.healer.cfg;
            var o = rig.origin.transform;
            Vector3 home = o.position;
            Vector3 fwd = rig.BodyYaw * Vector3.forward, right = rig.BodyYaw * Vector3.right;
            Vector3 eye = rig.head.transform.position;
            // 머리 옆 카메라: 주손 쪽 1.7m, 머리 높이, 머리 앞 0.15m를 본다 (손이 귀 뒤로 가는 것·창 방향)
            var bgo = new GameObject("BodyCam");
            bodyCam = bgo.AddComponent<Camera>();
            bodyCam.CopyFrom(rig.head);
            bodyCam.stereoTargetEye = StereoTargetEyeMask.None;
            bodyCam.enabled = false;
            var bl = eye + fwd * 0.15f + right * (0.12f * sx) - Vector3.up * 0.12f;
            bgo.transform.SetPositionAndRotation(bl + right * (1.7f * sx) + fwd * 0.2f, Quaternion.LookRotation(-right * sx - fwd * 0.12f, Vector3.up));
            yield return new WaitForSeconds(0.3f);
            recording = name;
            frame = 0;
            yield return rig.SpearForm();
            var sp = rig.FloatingSpear();
            Quaternion floatRot = sp ? sp.transform.rotation : Quaternion.identity;
            Debug.Log($"[OrbLook] 쥐기 {name} {frame}번: 쥐기 {cfg.spearGrip}, 떠 있음 {(sp ? "예" : "아니오")}");
            yield return new WaitForSeconds(0.6f);
            yield return rig.SpearGrab();
            yield return new WaitForSeconds(0.25f);
            var held = h.ix.firstInteractableSelected as LightSpear;
            if (held)
            {
                var at = h.ix.attachTransform ? h.ix.attachTransform : h.ix.transform;
                Vector3 tipL = at.InverseTransformDirection(held.transform.forward);
                Vector3 thumbL = cfg.handThumbAxis.normalized; if (h == rig.L) thumbL.x = -thumbL.x;
                Vector3 want = cfg.spearGrip == SpearGrip.Pinky ? -thumbL : thumbL;
                float err = Vector3.Angle(tipL, want);
                Debug.Log($"[OrbLook] 쥐기 {name} {frame}번: 손 기준 창끝 {tipL:F2} (원하는 {want:F2}, 차이 {err:F1}도 {(err < 2f ? "OK" : "FAIL")}), 잡을 때 돈 각 {Quaternion.Angle(floatRot, held.transform.rotation):F0}도, 창끝 높이각 {Mathf.Asin(Mathf.Clamp(held.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg:F0}도");
            }
            else Debug.Log($"[OrbLook] 쥐기 {name} {frame}번: 못 잡음");
            LogSpear(name, "잡음");
            yield return rig.Move(h, new Vector3(0.2f * sx, -0.12f, 0.38f), 0.4f);
            yield return new WaitForSeconds(0.8f);
            LogSpear(name, "쥐고 있음");
            // 멀리 옆 카메라 (던진 창이 화면 가로로 지나감, SpearClip과 같은 자리)
            var sgo = new GameObject("SideCam");
            sideCam = sgo.AddComponent<Camera>();
            sideCam.CopyFrom(rig.head);
            sideCam.stereoTargetEye = StereoTargetEyeMask.None;
            sideCam.enabled = false;
            var look = home + fwd * 2.5f + Vector3.up * (rig.head.transform.position.y - home.y - 0.15f);
            sgo.transform.SetPositionAndRotation(look + right * 3.5f, Quaternion.LookRotation(-right, Vector3.up));
            Debug.Log($"[OrbLook] 쥐기 {name} {frame}번: 던지기 시작");
            yield return rig.SpearThrow();
            var th = rig.LastThrown;
            Debug.Log($"[OrbLook] 쥐기 {name} {frame}번: 놓는 속도 {(th ? th.ReleaseSpeed : -1f):F2}m/s, 창끝과 날아가는 방향 {(th ? th.ReleaseAngle : -1f):F0}도");
            yield return new WaitForSeconds(0.5f);
            recording = null;
            sideCam = null; bodyCam = null;
            Destroy(sgo); Destroy(bgo);
            rig.ResetAll();
            o.position = home;
            yield return new WaitForSeconds(0.6f);
        }

        // 38차 3회: 손 모델 뼈 위치를 잡는 자리(attach) 기준으로 적는다 (편 손·쥔 손)
        IEnumerator HandAxis(HealerDevRig.Hand h, string side)
        {
            if (!h.model) { Debug.Log($"[OrbLook] 손 축 {side}: 손 모델 없음"); yield break; }
            var at = h.ix.attachTransform ? h.ix.attachTransform : h.ix.transform;
            Debug.Log($"[OrbLook] 손 축 {side}: 모델 자리 {at.InverseTransformPoint(h.model.transform.position):F3}, 모델 회전 {(Quaternion.Inverse(at.rotation) * h.model.transform.rotation).eulerAngles:F1}");
            foreach (var pose in new[] { "Open", "Grip" })
            {
                HealerDevWarriorArt.Play(h.model, pose);
                yield return new WaitForSeconds(0.8f);
                var bones = h.model.GetComponentsInChildren<Transform>(true);
                Vector3 P(string n)
                {
                    var b = System.Array.Find(bones, x => x.name == n);
                    return b ? at.InverseTransformPoint(b.position) : new Vector3(float.NaN, float.NaN, float.NaN);
                }
                string sf = "." + side;
                Vector3 w = P("WristMount"), t1 = P("Thumb.01" + sf), t3 = P("Thumb.03" + sf), i1 = P("Index.01" + sf), m1 = P("Middle.01" + sf), m3 = P("Middle.03" + sf), p1 = P("Pinky.01" + sf), p3 = P("Pinky.03" + sf);
                Debug.Log($"[OrbLook] 손 축 {side} {pose}: 손목 {w:F3} 엄지1 {t1:F3} 엄지3 {t3:F3} 검지1 {i1:F3} 중지1 {m1:F3} 중지3 {m3:F3} 새끼1 {p1:F3} 새끼3 {p3:F3}");
                Debug.Log($"[OrbLook] 손 축 {side} {pose}: 새끼1→검지1 {(i1 - p1).normalized:F2}, 새끼3→엄지3 {(t3 - p3).normalized:F2}, 손목→중지1 {(m1 - w).normalized:F2}, 손목→중지3 {(m3 - w).normalized:F2}");
            }
            HealerDevWarriorArt.Play(h.model, "Open");
        }

        void LogSpear(string name, string what)
        {
            var vis = FindAnyObjectByType<HealerSpearVisual>();
            if (!vis || !rig.head) { Debug.Log($"[OrbLook] 창 {name} {what} {frame}번: 창 없음"); return; }
            var t = vis.transform; var cp = rig.head.transform.position;
            Vector3 back = t.TransformPoint(0f, 0f, vis.BackZ), tip = t.TransformPoint(0f, 0f, vis.TipZ);
            var vp = rig.head.WorldToViewportPoint(tip);
            Debug.Log($"[OrbLook] 창 {name} {what} {frame}번: 단계 {vis.Stage} 배수 {vis.BodyScale}, 눈에서 뒤끝 {Vector3.Distance(cp, back):F2}m·끝 {Vector3.Distance(cp, tip):F2}m, 창끝 화면 ({vp.x:F2}, {vp.y:F2}), 축과 시선 각 {Vector3.Angle(t.forward, tip - cp):F0}도");
        }

        void LateUpdate()
        {
            if (recording == null || !rig || !rig.head) return;
            var cam = rig.head;
            var prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            File.WriteAllBytes(Path.Combine(outDir, $"{recording}_{frame:0000}.png"), tex.EncodeToPNG());
            if (measure && rig.AuraR) MeasureColors(cam);
            foreach (var (vn, every, tw) in variants)
            {
                if (!every && !peelFrames.Contains(frame)) continue;
                var keepV = new float[tw.Length];
                for (int i = 0; i < tw.Length; i++) keepV[i] = tw[i].m.GetFloat(tw[i].p);
                for (int i = 0; i < tw.Length; i++) tw[i].m.SetFloat(tw[i].p, tw[i].v);
                Shoot(cam, every ? $"{recording}_{vn}_{frame:0000}.png" : $"{recording}_{frame:0000}_{vn}.png");
                for (int i = tw.Length - 1; i >= 0; i--) tw[i].m.SetFloat(tw[i].p, keepV[i]);
            }
            if (sideCam) Shoot(sideCam, $"{recording}_side_{frame:0000}.png");
            if (bodyCam) Shoot(bodyCam, $"{recording}_body_{frame:0000}.png");
            frame++;
        }

        void Shoot(Camera cam, string file)
        {
            var prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            texOff.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texOff.Apply();
            RenderTexture.active = prevActive;
            File.WriteAllBytes(Path.Combine(outDir, file), texOff.EncodeToPNG());
        }

        // 같은 프레임을 손 빛만 숨겨 한 번 더 찍고, 두 장의 차이(= 빛이 더한 것)를 노란 금빛·여명 주황으로 나눠 밝기 비율을 잰다
        void MeasureColors(Camera cam)
        {
            var on = tex.GetPixels32();
            rig.AuraR.SetHidden(true);
            if (rig.AuraL) rig.AuraL.SetHidden(true);
            var prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            texOff.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texOff.Apply();
            RenderTexture.active = prevActive;
            rig.AuraR.SetHidden(false);
            if (rig.AuraL) rig.AuraL.SetHidden(false);
            var off = texOff.GetPixels32();
            double yellow = 0, orange = 0;
            for (int i = 0; i < on.Length; i++)
            {
                int dr = on[i].r - off[i].r, dg = on[i].g - off[i].g, db = on[i].b - off[i].b;
                int e = Mathf.Max(0, dr) + Mathf.Max(0, dg) + Mathf.Max(0, db);
                if (e < 8) continue;
                if (dr < 8) continue;
                if (dg < dr * 0.62f) orange += e;   // 주황 (1, 0.5, 0.12) 쪽
                else yellow += e;                   // 노랑 (1, 0.84, 0.18) 쪽
            }
            if (yellow + orange > 0) coolShares.Add((float)(orange / (yellow + orange)));
        }

        void CountErrors(string msg, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            if (stack != null && stack.Contains("UnityEditor.Search")) return;
            errors++;
            Debug.Log($"[OrbLook] 오류 로그: {msg}");
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Debug.Log("[OrbLook] 시간 초과");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(2);
#endif
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= CountErrors;
            Time.captureFramerate = 0;
            Application.runInBackground = prevRunInBackground;
            if (rt) { rt.Release(); Destroy(rt); }
            if (tex) Destroy(tex);
            if (texOff) Destroy(texOff);
        }
    }
}
