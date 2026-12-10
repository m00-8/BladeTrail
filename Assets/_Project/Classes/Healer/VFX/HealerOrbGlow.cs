using UnityEngine;

namespace BladeTrail.Healer
{
    // 빛손 불꽃 시안의 움직임 담당 (셰이더 BladeTrail/Healer/LightOrb와 짝, 12/5 2차 시안).
    // LightOrb 밑에 붙으면 그 단계를 따라가고, 혼자 놓이면 previewStage로 보인다 (비교 화면용).
    //  - 켜질 때 작은 불씨에서 화르륵 치솟았다가 가라앉는다 (_Flare)
    //  - 단계가 오르면 크기가 튕기듯 따라 커지고, 한 번 더 화르륵 치솟는다
    //  - 손을 움직이면 불꽃이 반대쪽으로 끌리고(_Lean), 위아래로 움직이면 늘었다 줄어든다(_Stretch).
    //    멈추면 스프링으로 한두 번 출렁이며 제자리로 온다
    //  - Point Light는 불처럼 일렁이고, 화르륵 때 밝아진다
    //  - 빛을 거두면(놓기·흡수) 보이는 크기를 붙잡아 둔 채 주저앉으며 꺼진다
    [DisallowMultipleComponent]
    public class HealerOrbGlow : MonoBehaviour
    {
        public string displayName = "";
        [Tooltip("LightOrb 없이 놓였을 때 보일 단계 (0~3)")] public float previewStage = 2f;
        [Tooltip("셰이더를 쓴 사각형 (자식). 비우면 자식 Renderer")] public Transform quad;
        [Tooltip("화르륵: 치솟는 데 걸리는 시간, 가라앉는 시간")] public float flareRise = 0.1f, flareFall = 0.5f;
        [Tooltip("단계가 오를 때 화르륵 세기 (켤 때 = 1)")] public float stageFlare = 0.8f;
        [Tooltip("화르륵 때 불꽃 전체가 커지는 비율 (세기 1일 때)")] public float flareGrow = 0.6f;
        [Tooltip("꺼지는 시간. LightOrb가 흩어짐 0.25초 뒤 지우므로 그보다 짧게")] public float dissolveTime = 0.2f;
        [Tooltip("크기 스프링: stiffness 클수록 빨리 따라가고, damping 클수록 덜 튕긴다")]
        public float stiffness = 320f, damping = 15f;
        [Tooltip("손 속도(m/s) → 끌림. 1 m/s에 이만큼")] public float leanGain = 0.9f;
        [Tooltip("끌림 스프링: 멈췄을 때 출렁임")] public float leanStiffness = 70f, leanDamping = 9f;
        [Tooltip("Point Light 일렁임 세기")] public float lightFlicker = 0.25f;
        [Tooltip("화르륵 때 Point Light 세기 배수")] public float lightFlash = 1.2f;

        static readonly int StageId = Shader.PropertyToID("_Stage");
        static readonly int FlareId = Shader.PropertyToID("_Flare");
        static readonly int LeanId = Shader.PropertyToID("_Lean");
        static readonly int StretchId = Shader.PropertyToID("_Stretch");
        static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        static readonly int SeedId = Shader.PropertyToID("_Seed");

        LightOrb orb;
        Renderer rend;
        Light glow;
        MaterialPropertyBlock mpb;
        Vector3 quadBase, lastPos;
        Vector2 lean, leanVel;
        float shown, vel, seed, stageShown, lightBase, frozen;
        int lastStage = int.MinValue;
        float flareStart = -10f, flarePeak, consumeStart = -1f;
        bool hasLastPos;

        void Awake()
        {
            if (!quad)
            {
                var r = GetComponentInChildren<Renderer>();
                if (r) quad = r.transform;
            }
            rend = quad ? quad.GetComponent<Renderer>() : null;
            quadBase = quad ? quad.localScale : Vector3.one;
            glow = GetComponentInChildren<Light>();
            lightBase = glow ? glow.intensity : 0f;
            mpb = new MaterialPropertyBlock();
            seed = Random.value * 10f;
        }

        void Start()
        {
            orb = GetComponentInParent<LightOrb>();
            shown = Mathf.Max(transform.lossyScale.x, 1e-4f) * 0.35f;   // 작은 불씨에서 피어난다
            stageShown = orb ? orb.Stage : previewStage;
            Flare(1f);
        }

        void Flare(float strength)
        {
            // 이미 치솟는 중이면 남은 만큼 더해서 끊기지 않게
            flarePeak = Mathf.Min(1.4f, FlareNow(Time.time) + strength);
            flareStart = Time.time;
        }

        float FlareNow(float now)
        {
            float t = now - flareStart;
            if (t < 0f) return 0f;
            if (t < flareRise) return flarePeak * Mathf.SmoothStep(0f, 1f, t / flareRise);
            float k = (t - flareRise) / Mathf.Max(flareFall, 1e-3f);
            return flarePeak * Mathf.Exp(-k * 3f) * (1f - Mathf.Clamp01(k - 1f));
        }

        void LateUpdate()
        {
            if (!rend) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float now = Time.time;
            float actual = Mathf.Max(transform.lossyScale.x, 1e-4f);
            float stage = orb ? orb.Stage : previewStage;

            int si = Mathf.RoundToInt(stage);
            if (lastStage != int.MinValue && si > lastStage) Flare(stageFlare);
            lastStage = si;

            if (orb && orb.Consumed && consumeStart < 0f) { consumeStart = now; frozen = shown; }

            if (consumeStart >= 0f)
            {
                // LightOrb가 크기를 줄여도 보이는 크기는 붙잡아 두고, 셰이더가 주저앉히며 끈다
                quad.localScale = quadBase * (frozen / actual);
            }
            else
            {
                vel += (actual - shown) * stiffness * dt;
                vel *= Mathf.Exp(-damping * dt);
                shown += vel * dt;
                quad.localScale = quadBase * Mathf.Max(shown / actual, 0.01f) * (1f + FlareNow(now) * flareGrow);
            }
            stageShown = Mathf.MoveTowards(stageShown, stage, dt * 4f);

            // 손 속도 → 화면 기준 끌림. 불꽃은 움직이는 반대쪽으로 눕고, 내려가면 위로 늘어진다
            Vector3 pos = transform.position;
            Vector2 target = Vector2.zero;
            var cam = Camera.main;
            if (hasLastPos && cam && consumeStart < 0f)
            {
                Vector3 v = cam.transform.InverseTransformDirection((pos - lastPos) / dt);
                target = new Vector2(Mathf.Clamp(-v.x * leanGain, -1.2f, 1.2f), Mathf.Clamp(-v.y * leanGain * 0.6f, -0.35f, 0.7f));
            }
            lastPos = pos;
            hasLastPos = true;
            leanVel += (target - lean) * leanStiffness * dt;
            leanVel *= Mathf.Exp(-leanDamping * dt);
            lean += leanVel * dt;

            float flare = FlareNow(now);
            if (glow && consumeStart < 0f)
            {
                float n = Mathf.PerlinNoise(now * 7f, seed) * 0.65f + Mathf.PerlinNoise(now * 17f, seed + 3f) * 0.35f;
                glow.intensity = lightBase * (1f + (n - 0.5f) * 2f * lightFlicker) * (1f + flare * lightFlash);
            }

            rend.GetPropertyBlock(mpb);
            mpb.SetFloat(StageId, stageShown);
            mpb.SetFloat(FlareId, flare);
            mpb.SetFloat(LeanId, lean.x);
            mpb.SetFloat(StretchId, lean.y);
            mpb.SetFloat(DissolveId, consumeStart < 0f ? 0f : Mathf.Clamp01((now - consumeStart) / dissolveTime));
            mpb.SetFloat(SeedId, seed);
            rend.SetPropertyBlock(mpb);
        }
    }
}
