using UnityEngine;

namespace BladeTrail.Healer
{
    // 올린 판정 고리 (가) (설계 6.1 흰빛 표시, 12/9 기획 "가 해"). 펜던트 그림 아래에 빛살 머티리얼 판을 하나 더 붙여 고리만 그린다
    // (빛살·틈새 빛 0, MPB는 따로라 원래 빛살 판은 안 건드림). 가운데 = 펜던트 원점 위 ultWrapRaise, 판은 고리 + 1cm만 덮는다.
    // 12/9 기획 "고리 올릴거면 고리에도 광채 넣어라": 고리 뒤에 펜던트 광채 머티리얼 판(둥근 노란 빛)을 하나 더 붙인다. 고리는 광채보다 약간 작다(펜던트 때와 같은 사이).
    //   덮인 칸은 광채도 흰빛 + 조금 넓게(펜던트 광채와 같은 _WrapGrow). 후보 A(둥근 광채)·B(고리 줄 따라 띠) 중 기획 "A로 하고 원 가운데는 조금만 비워놔" →
    //   둥근 광채 + 가운데 비움(광채 셰이더 _CenterHole, 펜던트 광채는 0이라 그대로)
    // 조건이 맞는 동안(RingVisible) 보인다 — 덮기 전에도 따라 그릴 고리. 덮인 칸은 하얘진다(_WrapBins = WrapCovered).
    // 궁이 시작되면(Gate) 0.3초에 사라진다. 펜던트 광채 흰빛(SetWrap)은 HealerUlt가 따로 그대로 넘긴다
    // 판 반지름(uv.z)은 셰이더가 눈 공간에서 펼쳐서 월드 m다(배율로 안 나눔). 가운데 높이만 물체 단위(= 올린 높이 / 배율)
    [DefaultExecutionOrder(70)]   // HealerUlt(60)가 이번 프레임 RingVisible·흰빛을 정한 뒤
    public class UltWrapRing : MonoBehaviour
    {
        const float GateFade = 0.3f;
        static readonly int FadeId = Shader.PropertyToID("_Fade"), GrowId = Shader.PropertyToID("_Grow"), GainId = Shader.PropertyToID("_Gain");
        static readonly int WrapFadeId = Shader.PropertyToID("_WrapFade"), LeakCoreId = Shader.PropertyToID("_LeakCore"), LeakBeamId = Shader.PropertyToID("_LeakBeamA");
        static readonly int WrapBinsId = Shader.PropertyToID("_WrapBins"), WrapOnId = Shader.PropertyToID("_WrapOn"), WrapCYId = Shader.PropertyToID("_WrapCY");
        static readonly int RingAlphaId = Shader.PropertyToID("_RingAlpha"), RingRId = Shader.PropertyToID("_RingR"), WrapGrowId = Shader.PropertyToID("_WrapGrow");
        static readonly int CreamId = Shader.PropertyToID("_Cream"), ArmShadowId = Shader.PropertyToID("_ArmShadow"), ArmRoundId = Shader.PropertyToID("_ArmRound");
        static readonly int HoleId = Shader.PropertyToID("_CenterHole"), HoleRId = Shader.PropertyToID("_CenterHoleR");

        [Tooltip("고리 광채 반지름 (cm, 월드). 판 하나라 펜던트 광채(판 셋 겹침)보다 빨리 옅어져서 7.4cm면 5.6cm 고리가 광채 밖에 남았다(07b 촬영) → 9.5cm: 고리가 보이는 광채 테두리 약간 안")]
        public float haloRadiusCm = 9.5f;
        [Tooltip("고리 광채 진하기 (0~1, 사라질 때 같이 줄어듦). 0.7은 가운데가 해처럼 하얗게 떠서(07b) 0.5")]
        [Range(0f, 1f)] public float haloFade = 0.5f;
        [Tooltip("고리 광채 밝기 배수")]
        public float haloGain = 1f;
        [Tooltip("고리 광채 가운데 비움 (0 안 비움 ~ 1 다 빔). 기획 12/9 \"원 가운데는 조금만 비워놔\"")]
        [Range(0f, 1f)] public float haloHole = 1f;
        [Tooltip("가운데 비움 크기 (광채 판 반지름 몫): x까지 비고 y부터 원래 광채. 고리는 0.59 자리(5.6 / 9.5cm). 12/9 크기 비교(0.05→0.25 · 0.15→0.4 · 0.3→0.5) 보고 기획 \"더 크게\" → 0.3→0.5 적용 뒤 \"좀 더 크게\" → 0.4→0.56")]
        public Vector2 haloHoleR = new Vector2(0.4f, 0.56f);

        HealerUlt ult;
        HealerPendantVisual v;
        MeshRenderer ring, halo;
        Mesh mesh, haloMesh;
        MaterialPropertyBlock mpb, haloMpb;
        readonly float[] bins = new float[HealerPendantVisual.WrapBins];
        float alpha, fadeFrom = -1f, builtRaise = -1f, builtScale = -1f, builtHaloR = -1f;

        public MeshRenderer Renderer => ring;
        public bool Shown => ring && ring.enabled && alpha > 0.001f;
        public MeshRenderer HaloRenderer => halo;
        public bool HaloShown => halo && halo.enabled && alpha > 0.001f;

        public static UltWrapRing Attach(HealerUlt ult, HealerPendantVisual v)
        {
            if (!v || !v.RaysRenderer) return null;
            var go = new GameObject("UltWrapRing");
            go.layer = v.RaysRenderer.gameObject.layer;
            go.transform.SetParent(v.transform, false);
            var r = go.AddComponent<UltWrapRing>();
            r.ult = ult;
            r.v = v;
            go.AddComponent<MeshFilter>();
            r.ring = Bare(go.AddComponent<MeshRenderer>(), v.RaysRenderer.sharedMaterial);
            r.mpb = new MaterialPropertyBlock();
            if (v.HaloRenderer)
            {
                var hgo = new GameObject("UltWrapRingHalo");
                hgo.layer = go.layer;
                hgo.transform.SetParent(go.transform, false);
                hgo.AddComponent<MeshFilter>();
                r.halo = Bare(hgo.AddComponent<MeshRenderer>(), v.HaloRenderer.sharedMaterial);
                r.haloMpb = new MaterialPropertyBlock();
            }
            ult.PhaseChanged += r.OnPhase;
            return r;
        }

        static MeshRenderer Bare(MeshRenderer r, Material m)
        {
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.enabled = false;
            return r;
        }

        void OnPhase(UltPhase p)
        {
            if (p == UltPhase.Gate && alpha > 0.001f) fadeFrom = Time.time;
        }

        // 펜던트 배율·올린 높이·광채 모양이 바뀌면 판을 다시 만든다 (보통 한 번)
        void Rebuild(HealerConfig cfg)
        {
            float sy = Mathf.Max(v.transform.lossyScale.y, 1e-4f);
            float cyObj = cfg.ultWrapRaise / sy;
            bool same = mesh && Mathf.Approximately(builtRaise, cfg.ultWrapRaise) && Mathf.Approximately(builtScale, sy);
            if (!same)
            {
                if (mesh) Destroy(mesh);
                mesh = HealerPendantVisual.BuildDiscMesh(new[] { new Vector4(0f, cyObj * 100f, (HealerPendantVisual.WrapRingR + 0.01f) * 100f, 1f) }, "UltWrapRing");
                GetComponent<MeshFilter>().sharedMesh = mesh;
                builtRaise = cfg.ultWrapRaise;
                builtScale = sy;
                mpb.Clear();
                mpb.SetFloat(FadeId, 0f);
                mpb.SetFloat(WrapFadeId, 0f);
                mpb.SetFloat(LeakCoreId, 0f);
                mpb.SetFloat(LeakBeamId, 0f);
                mpb.SetFloat(GrowId, 1f);
                mpb.SetFloat(GainId, 1f);
                mpb.SetFloat(WrapOnId, 1f);
                mpb.SetFloat(WrapCYId, cyObj);
                mpb.SetFloat(RingRId, HealerPendantVisual.WrapRingR);
            }
            if (!halo) return;
            if (same && haloMesh && Mathf.Approximately(builtHaloR, haloRadiusCm)) return;
            if (haloMesh) Destroy(haloMesh);
            haloMesh = HealerPendantVisual.BuildDiscMesh(new[] { new Vector4(0f, cyObj * 100f, haloRadiusCm, 1f) }, "UltWrapRingHalo");
            halo.GetComponent<MeshFilter>().sharedMesh = haloMesh;
            builtHaloR = haloRadiusCm;
            haloMpb.Clear();
            haloMpb.SetFloat(GrowId, 1f);
            haloMpb.SetFloat(CreamId, 0f);
            haloMpb.SetFloat(ArmShadowId, 0f);              // 팔 그림자는 펜던트 원점에서 재서 고리엔 안 맞는다
            haloMpb.SetVector(ArmRoundId, Vector4.zero);
            haloMpb.SetFloat(WrapCYId, cyObj);
        }

        void LateUpdate()
        {
            var cfg = ult && ult.healer ? ult.healer.cfg : null;
            if (!cfg || !v) { Show(false); return; }
            if (ult.RingVisible)
            {
                alpha = 1f;
                fadeFrom = -1f;
            }
            else if (fadeFrom >= 0f)
            {
                alpha = 1f - Mathf.Clamp01((Time.time - fadeFrom) / GateFade);
                if (alpha <= 0f) fadeFrom = -1f;
            }
            else alpha = 0f;

            bool on = alpha > 0.001f;
            Show(on);
            if (!on) return;
            Rebuild(cfg);
            var cov = ult.WrapCovered;
            bool any = false;
            for (int i = 0; i < bins.Length; i++)
            {
                bins[i] = cov != null && i < cov.Count ? Mathf.Clamp01(cov[i]) : 0f;
                any |= bins[i] > 0.001f;
            }
            mpb.SetFloatArray(WrapBinsId, bins);
            mpb.SetFloat(RingAlphaId, alpha);
            ring.SetPropertyBlock(mpb);
            if (!halo) return;
            haloMpb.SetFloatArray(WrapBinsId, bins);
            haloMpb.SetFloat(WrapOnId, any ? 1f : 0f);
            haloMpb.SetFloat(WrapGrowId, Mathf.Clamp(v.wrapHaloGrow, 0f, HealerPendantVisual.WrapHaloGrowMax));
            haloMpb.SetFloat(FadeId, haloFade * alpha);
            haloMpb.SetFloat(GainId, haloGain);
            haloMpb.SetFloat(HoleId, haloHole);
            haloMpb.SetVector(HoleRId, new Vector4(haloHoleR.x, haloHoleR.y, 0f, 0f));
            halo.SetPropertyBlock(haloMpb);
        }

        void Show(bool on)
        {
            if (ring && ring.enabled != on) ring.enabled = on;
            if (halo && halo.enabled != on) halo.enabled = on;
        }

        void OnDestroy()
        {
            if (ult) ult.PhaseChanged -= OnPhase;
            if (mesh) Destroy(mesh);
            if (haloMesh) Destroy(haloMesh);
        }
    }
}
