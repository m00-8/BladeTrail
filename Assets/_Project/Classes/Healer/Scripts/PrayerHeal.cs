using UnityEngine;

namespace BladeTrail.Healer
{
    // 두 손 기도: 성호로 충전된 펜던트(5초 안)를 두 손으로 쥐고 1초 버티면 회복.
    // 한 손이라도 떼면 1초가 처음부터. 회복 뒤 재사용 대기 동안 성호 판정이 꺼진다.
    public class PrayerHeal : MonoBehaviour
    {
        public HealerController healer;
        float holdTime;
        float nextBuzz;

        void Update()
        {
            var pendant = healer ? healer.Pendant : null;
            var cfg = healer ? healer.cfg : null;
            if (!pendant || !cfg) return;
            if (healer.Ult && healer.Ult.Busy) { holdTime = 0f; pendant.SetPrayerProgress(0f); return; }   // 12/9 궁 동안 기도 끔 (12/10 묶는 동안은 됨)
            if (!pendant.PrayerCharged) { holdTime = 0f; pendant.SetPrayerProgress(0f); return; }

            if (pendant.HandCount >= 2)
            {
                holdTime += Time.deltaTime;
                float k = Mathf.Clamp01(holdTime / cfg.prayerHold);
                pendant.SetPrayerProgress(k);
                if (Time.time >= nextBuzz)
                {
                    HealerHaptics.Both(Mathf.Lerp(0.1f, 0.6f, k), 0.06f);
                    nextBuzz = Time.time + 0.05f;
                }
                if (holdTime >= cfg.prayerHold) Heal(pendant, cfg);
            }
            else
            {
                holdTime = 0f;
                pendant.SetPrayerProgress(0f);
            }
        }

        void Heal(Pendant pendant, HealerConfig cfg)
        {
            holdTime = 0f;
            pendant.ClearPrayerCharge();
            pendant.SetPrayerProgress(0f);
            HealerCombat.HealPlayer(cfg.healAmount);
            healer.StartHealCooldown(cfg.healCooldown);
            HealerHaptics.Both(0.8f, 0.2f);
            HealerAudio.Play("SFX_Heal", pendant.transform.position);
            healer.PlayHealBeam();
        }
    }
}
