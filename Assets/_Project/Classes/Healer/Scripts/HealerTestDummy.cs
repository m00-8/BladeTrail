using UnityEngine;

namespace BladeTrail.Healer
{
    // Test_ 씬용 허수아비. 콜라이더 있는 오브젝트에 붙이면 검기·창이 맞는다(Core 연결 전 시험용).
    // 맞으면 콘솔에 피해가 찍히고 잠깐 빨갛게 빛난다. 체력이 0이 되면 3초 뒤 되살아난다.
    public class HealerTestDummy : MonoBehaviour, IHealerHittable
    {
        public float maxHealth = 100f;
        [Tooltip("보스로 친다 (궁 네 문이 이 적 쪽에 맞춰 선다)")]
        public bool boss;
        public float Health { get; private set; }

        Light flash;
        float flashUntil;

        void Awake()
        {
            Health = maxHealth;
            flash = new GameObject("HitFlash").AddComponent<Light>();
            flash.transform.SetParent(transform, false);
            flash.type = LightType.Point;
            flash.color = new Color(1f, 0.3f, 0.2f);
            flash.range = 2f;
            flash.intensity = 0f;
            flash.shadows = LightShadows.None;
        }

        public void TakeHealerDamage(float amount, Vector3 point)
        {
            if (Health <= 0f) return;
            Health = Mathf.Max(0f, Health - amount);
            flash.transform.position = point;
            flashUntil = Time.time + 0.15f;
            Debug.Log($"[Dummy] {name} 피해 {amount} → 남은 체력 {Health}");
            if (Health <= 0f) Invoke(nameof(Revive), 3f);
        }

        void Revive() { Health = maxHealth; Debug.Log($"[Dummy] {name} 부활"); }

        void Update() => flash.intensity = Time.time < flashUntil ? 3f : 0f;
    }
}
