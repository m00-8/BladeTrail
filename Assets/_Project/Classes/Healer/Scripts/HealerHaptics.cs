using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 진동 패턴 모음. 손의 Interactor와 같은 오브젝트(또는 부모)에 있는 HapticImpulsePlayer로 보낸다.
    public static class HealerHaptics
    {
        static readonly Dictionary<Transform, HapticImpulsePlayer> cache = new();

        static HapticImpulsePlayer Find(Transform t)
        {
            if (!t) return null;
            if (cache.TryGetValue(t, out var p) && p) return p;
            p = t.GetComponentInParent<HapticImpulsePlayer>();
            if (!p) p = t.GetComponentInChildren<HapticImpulsePlayer>();
            cache[t] = p;
            return p;
        }

        public static void Pulse(Transform hand, float amplitude, float seconds)
        {
            if (amplitude <= 0f || seconds <= 0f) return;
            var p = Find(hand);
            if (p) p.SendHapticImpulse(Mathf.Clamp01(amplitude), seconds);
        }

        public static void Pulse(HandLight light, float amplitude, float seconds)
        {
            if (light) Pulse(light.HandTransform, amplitude, seconds);
        }

        public static void Pulse(IXRInteractor interactor, float amplitude, float seconds)
        {
            if (interactor is Component c) Pulse(c.transform, amplitude, seconds);
        }

        // 이 물건을 쥔 손(소켓 제외) 모두에게
        public static void PulseHolders(XRGrabInteractable grab, float amplitude, float seconds)
        {
            if (!grab) return;
            foreach (var i in grab.interactorsSelecting)
                if (!(i is XRSocketInteractor)) Pulse(i, amplitude, seconds);
        }

        // 등록된 양손 모두에게
        public static void Both(float amplitude, float seconds)
        {
            foreach (var h in HandLight.All) Pulse(h, amplitude, seconds);
        }

        public static void StageUp(HandLight light, HealerConfig cfg, int stage)
        {
            Pulse(light, HealerConfig.At(cfg.stageHapticAmp, stage), HealerConfig.At(cfg.stageHapticTime, stage));
        }
    }
}
