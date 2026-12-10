using UnityEngine;

namespace BladeTrail.Healer
{
    // 12/8 가드 빛 방패 시안 (기획 "B에 십자 문양을 펜던트 4개를 머리가 맞대는 모양으로 만들어. 그리고 모양은 방패처럼 보이기").
    // 프리팹 원점 = 문양 가운데(펜던트 4개 머리가 만나는 자리) = PinkyGuard가 놓는 두 손날 사이. +Z = 막 앞(머리 반대쪽).
    // 켜질 때(PinkyGuard가 SetActive(true)) 가운데에서 바깥으로 openTime초에 펼쳐지고, 윤기 띠가 한 번 훑는다.
    // 아직 시안: PF_Healer의 barrierPrefab에 연결하지 않았다 (메뉴 8이 PF_HealerBarrier_* 를 만든다)
    public class HealerBarrierVisual : MonoBehaviour
    {
        public Renderer shieldRenderer;
        [Tooltip("펼치는 시간(초). 패링은 막을 편 순간부터 재니 0.1초를 넘기지 않기")]
        public float openTime = 0.1f;
        [Tooltip("윤기 띠가 방패를 한 번 훑는 데 걸리는 시간(초)")]
        public float sheenTime = 0.5f;
        [Tooltip("윤기 띠가 다시 훑을 때까지 (초). 0이면 켤 때 한 번만")]
        public float sheenRepeat = 2.5f;

        float shownAt;
        MaterialPropertyBlock mpb;
        static readonly int OpenId = Shader.PropertyToID("_Open");
        static readonly int SheenId = Shader.PropertyToID("_SheenPhase");

        void OnEnable() => Restart();

        // 촬영처럼 켜진 채 다시 펼치고 싶을 때
        public void Restart()
        {
            shownAt = Time.time;
            Apply();
        }

        void LateUpdate() => Apply();

        void Apply()
        {
            if (!shieldRenderer) return;
            mpb ??= new MaterialPropertyBlock();
            float t = Time.time - shownAt;
            float open = openTime > 0f ? Mathf.Clamp01(t / openTime) : 1f;
            float st = sheenRepeat > 0f ? Mathf.Repeat(t, sheenTime + sheenRepeat) : t;
            float sheen = st <= sheenTime ? Mathf.Lerp(-0.3f, 1.3f, st / Mathf.Max(sheenTime, 0.01f)) : -1f;
            shieldRenderer.GetPropertyBlock(mpb);
            mpb.SetFloat(OpenId, 1f - (1f - open) * (1f - open));   // 빨리 펴지고 끝에서 느려짐
            mpb.SetFloat(SheenId, sheen);
            shieldRenderer.SetPropertyBlock(mpb);
        }
    }
}
