using System;
using UnityEngine;

namespace BladeTrail
{
    /// <summary>모델 좌표는 +Z 전방, +Y 위쪽이다. 인물의 원점은 발밑, 장갑의 원점은 손목이다.</summary>
    public static class TrailArt
    {
        public const string ResourcePath = "TrailCharacters/";
        public static event Action<string> Impact;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCallbacks() { Impact = null; }

        internal static void EmitImpact(string action) { Impact?.Invoke(action); }

        // 두 번째 분노 타격만 index 1을 사용한다.
        public static float ImpactAt(string action, int index = 0)
        {
            switch (action)
            {
                case "Overhead": return .58f;
                case "Sweep": return .54f;
                case "Rush": return .70f;
                case "Double": return index == 0 ? .33f : .61f;
                default: return -1f;
            }
        }

        public static GameObject Create(string key, Transform parent)
        {
            var prefab = Resources.Load<GameObject>(ResourcePath + key);
            if (!prefab)
            {
                Debug.LogWarning("Blade Trail 모델을 찾지 못했습니다. Tools > Blade Trail > Rebuild Characters 를 실행하세요. " + key);
                return null;
            }
            var instance = UnityEngine.Object.Instantiate(prefab, parent, false);
            instance.name = key;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            Play(instance, key.StartsWith("Hand_", StringComparison.Ordinal) ? "Open" : "Idle");
            return instance;
        }

        // duration은 Unity의 게임 시간 기준이다. 0이면 원본 클립 길이를 사용한다.
        public static void Play(GameObject instance, string action, float duration = 0f)
        {
            if (!instance) return;
            var track = instance.GetComponentInChildren<TrailMotion>(true);
            if (track) track.StartMotion(action, duration);
        }
    }
}
