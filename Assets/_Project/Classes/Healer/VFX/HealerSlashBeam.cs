using UnityEngine;

namespace BladeTrail.Healer
{
    // 12/8 즉발 검기 빔 모양 (기획 "우리 검기있잖아? 그거 평타인데 즉발로 해야겠어. 빔 느낌").
    // LightSlash가 놓는 순간 판정을 끝낸 뒤 Play(시작점, 끝점, 폭, 시간, 끝에서 부딪힘, 손)를 부른다.
    // 빛줄기 = LineRenderer 한 줄, 머티리얼은 손 빛줄기 셰이더(BladeTrail/Healer/HandStreak: 흰 심 + 금빛 번짐, 눈 가까이 옅게).
    // 켜지는 순간 가장 굵고(punchWidth배) → punchTime 동안 원래 폭으로 → 남은 시간 동안 가늘어지며(endWidth배) 옅어진다.
    // 끝점(맞은 자리·벽)에 점광 번쩍. 사거리 끝까지 빗나간 빔은 끝으로 갈수록 옅고, 빛은 손 쪽에서 번쩍인다. 다 끝나면 스스로 지운다
    // 첫 촬영: 정면으로 쏘면 빔이 시선과 겹쳐 주먹 뒤에 숨고 점광은 낮 화면에서 안 보임 → 맞은 자리에 카메라를 보는 빛 덩어리(glow, SlashGlow 셰이더)를 같이 켠다
    // 기획 "렌더가 2d라 좀 저 시작부분 느낌이 별론데" (30cm 띠가 주먹 안에서 바로 시작해 끝이 칼로 자른 곧은 선으로 보임) → 손 쪽을 가늘게 시작해 퍼지게
    // 기획 "그냥 손에 있는 빛을 날리는건데 그냥 이게 연결되면 좋겠음" (5차 촬영: 놓은 뒤에도 손은 휘두르던 쪽으로 더 가는데 빔 시작은 놓은 자리에 남아
    //  손목·허공에서 나오고, 손 쪽 0.4m가 투명해서 손 빛과 빔 사이가 비었다):
    //  - 빔 시작점·주먹 빛 덩어리가 사라질 때까지 손(anchor = 빛을 쥐던 손바닥 자리)을 따라간다. 끝점·맞은 판정은 놓은 순간 그대로
    //  - 손 쪽은 처음부터 불투명, 폭은 손 빛 크기(startSize m)에서 시작해 startTaper(m) 동안 빔 폭으로 퍼진다. 주먹 빛 덩어리도 빔과 같이 옅어진다
    [RequireComponent(typeof(LineRenderer))]
    public class HealerSlashBeam : MonoBehaviour
    {
        public LineRenderer line;
        public Light flash;
        [Tooltip("맞은 자리 빛 덩어리 (카메라를 보는 사각형). 빗나가 사거리 끝까지 간 빔엔 안 켠다")]
        public Renderer glow;
        [Tooltip("빛 덩어리 지름(m), 폭 0.18m 기준 (폭의 제곱근에 비례)")]
        public float glowSize = 0.55f;
        [Tooltip("빛 덩어리가 켜진 동안 이 배수에서 끝 배수로 커진다")]
        public Vector2 glowGrow = new Vector2(0.7f, 1.3f);
        [Tooltip("주먹 쪽 빛 덩어리 (손 빛과 빔을 잇는다). 끝점 빛 덩어리와 같은 머티리얼, 눈 쪽 당김만 짧게")]
        public Renderer muzzle;
        [Tooltip("주먹 빛 덩어리 지름(m): 손 빛 크기쯤, 단계와 상관없이 같다")]
        public float muzzleSize = 0.18f;
        [Tooltip("주먹 빛 덩어리 눈 쪽 당김(m): 주먹에 가려지지 않을 만큼만")]
        public float muzzlePull = 0.08f;
        [Tooltip("손 쪽 빔 폭(m): 손 빛 크기쯤, 단계와 상관없이 같다. 빔이 사라지며 이보다 가늘어지면 빔 폭을 따른다")]
        public float startSize = 0.12f;
        [Tooltip("손 쪽에서 이 길이(m) 동안 startSize에서 빔 폭으로 퍼진다 (빔 길이의 35%를 넘지 않음)")]
        public float startTaper = 0.5f;
        public Color color = new Color(1f, 0.82f, 0.4f, 1f);
        [Tooltip("켜진 직후 이 시간(초) 동안 punchWidth배에서 원래 폭으로 줄어든다 (처음 한순간 굵게 번쩍)")]
        public float punchTime = 0.04f;
        public float punchWidth = 1.6f;
        [Tooltip("사라질 때 폭이 이 배수까지 가늘어진다")]
        public float endWidth = 0.15f;
        public float flashIntensity = 3f;
        [Tooltip("끝점 빛 범위(m), 폭 0.18m 기준 (폭에 비례)")]
        public float flashRange = 2f;

        float life = 0.2f, t, width, glowBase, curWidth;
        bool playing, hitEnd, beforeRenderHooked;
        int playFrame;
        Vector3 from, to;
        Transform anchor;
        MaterialPropertyBlock mpb;
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        static readonly int PullId = Shader.PropertyToID("_Pull");

        // anchor: 빔 시작점이 따라갈 손 자리 (비우면 from에 고정)
        public void Play(Vector3 from, Vector3 to, float width, float life, bool hitEnd, Transform anchor = null)
        {
            if (!line) line = GetComponent<LineRenderer>();
            this.width = width;
            this.life = Mathf.Max(0.02f, life);
            this.hitEnd = hitEnd;
            this.anchor = anchor;
            this.from = anchor ? anchor.position : from;
            this.to = to;
            t = 0f;
            playFrame = Time.frameCount;
            playing = true;
            line.useWorldSpace = true;
            var g = new Gradient();
            // 손 쪽은 처음부터 불투명. 빗나간 빔은 끝으로 갈수록 옅다 (점 둘일 때 기획에서 처음 본 모양)
            g.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(hitEnd ? 1f : 0f, 1f) });
            line.colorGradient = g;
            if (flash) flash.range = flashRange * Mathf.Max(0.5f, width / 0.18f);
            if (glow)
            {
                glow.gameObject.SetActive(hitEnd);
                glow.transform.position = to;
                glowBase = glowSize * Mathf.Sqrt(Mathf.Max(0.25f, width / 0.18f));
            }
            if (muzzle) muzzle.gameObject.SetActive(true);
            mpb ??= new MaterialPropertyBlock();
            // 헤드셋은 그리기 직전에 손 자리를 한 번 더 갱신한다 → 그때 시작점도 다시 맞춘다 (LateUpdate 값만 쓰면 빠르게 휘두를 때 손보다 한 박자 늦다)
            if (anchor && !beforeRenderHooked) { Application.onBeforeRender += OnBeforeRender; beforeRenderHooked = true; }
            Apply();
        }

        // 손이 이번 프레임 움직인 뒤 (손 빛 HealerHandAura도 LateUpdate에서 같은 손 자리를 쓴다)
        void LateUpdate()
        {
            if (!playing) return;
            if (Time.frameCount != playFrame) t += Time.deltaTime;   // 놓은 프레임은 t = 0 (가장 굵은 순간)을 그대로 그린다
            if (t >= life)
            {
                playing = false;
                Destroy(gameObject);
                return;
            }
            Apply();
        }

        // XRI 조준선(XRInteractorLineVisual, 손을 따라가는 월드 좌표 LineRenderer)과 같은 순서: 손 자리 갱신·XRI 관리자(100) 뒤
        [BeforeRenderOrder(UnityEngine.XR.Interaction.Toolkit.XRInteractionUpdateOrder.k_BeforeRenderLineVisual)]
        void OnBeforeRender()
        {
            if (playing && anchor) Layout();
        }

        void OnDestroy()
        {
            if (beforeRenderHooked) Application.onBeforeRender -= OnBeforeRender;
        }

        void Apply()
        {
            float w, fade;
            if (t < punchTime)
            {
                w = Mathf.Lerp(punchWidth, 1f, t / Mathf.Max(1e-4f, punchTime));
                fade = 1f;
            }
            else
            {
                float k = Mathf.Clamp01((t - punchTime) / Mathf.Max(1e-4f, life - punchTime));
                w = Mathf.Lerp(1f, endWidth, k);
                fade = 1f - k * k * (3f - 2f * k);
            }
            curWidth = width * w;
            line.widthMultiplier = curWidth;
            line.GetPropertyBlock(mpb);
            mpb.SetFloat(FadeId, fade);
            line.SetPropertyBlock(mpb);
            if (flash) flash.intensity = flashIntensity * fade * fade;
            if (glow && glow.gameObject.activeSelf)
            {
                float g = Mathf.Lerp(glowGrow.x, glowGrow.y, Mathf.Clamp01(t / life));
                glow.transform.localScale = Vector3.one * (glowBase * g);
                glow.GetPropertyBlock(mpb);
                mpb.SetFloat(FadeId, fade);
                glow.SetPropertyBlock(mpb);
            }
            if (muzzle && muzzle.gameObject.activeSelf)
            {
                // 놓는 순간 조금 크게 → 빔과 같이 줄며 옅어진다 (빔보다 먼저 사라지면 손과 빔 사이가 빈다)
                muzzle.transform.localScale = Vector3.one * (muzzleSize * Mathf.Lerp(1.1f, 0.8f, Mathf.Clamp01(t / life)));
                muzzle.GetPropertyBlock(mpb);
                mpb.SetFloat(FadeId, fade);
                mpb.SetFloat(PullId, muzzlePull);
                muzzle.SetPropertyBlock(mpb);
            }
            Layout();
        }

        // 시작점을 손 자리로 옮기고 선의 점·폭 곡선을 다시 깐다 (빔 길이와 지금 폭이 바뀌니 매번)
        void Layout()
        {
            if (anchor) from = anchor.position;
            float len = Vector3.Distance(from, to);
            float t0 = len > 1e-3f ? Mathf.Clamp(startTaper / len, 0.02f, 0.35f) : 0.35f;
            // 선은 점마다만 폭·색을 계산하고 점 사이는 일직선으로 잇는다 → 점이 양 끝 둘뿐이면 손 쪽 퍼짐이 빔 전체에 걸린다(4차 촬영: 바늘처럼 가늘어짐).
            // 같은 간격으로 점을 넣어 퍼짐 구간 안에 최소 두 칸 (같은 간격이라 폭·색 위치를 거리로 재든 점 순서로 재든 같다)
            int seg = Mathf.Clamp(Mathf.CeilToInt(2f / t0), 2, 100);
            line.positionCount = seg + 1;
            for (int i = 0; i <= seg; i++) line.SetPosition(i, Vector3.LerpUnclamped(from, to, i / (float)seg));
            float s0 = curWidth > 1e-4f ? Mathf.Clamp(startSize / curWidth, 0.05f, 1f) : 1f;   // 손 쪽 폭은 단계·시간과 상관없이 startSize(m)
            line.widthCurve = new AnimationCurve(new Keyframe(0f, s0), new Keyframe(t0, 1f), new Keyframe(1f, 1f));
            if (flash) flash.transform.position = hitEnd ? to : from;
            if (muzzle && muzzle.gameObject.activeSelf) muzzle.transform.position = from;
        }
    }
}
