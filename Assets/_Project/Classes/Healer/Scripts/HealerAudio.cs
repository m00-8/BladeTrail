using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 이름으로 클립을 찾아 그 자리에서 3D로 튼다.
    // 클립은 Healer/Audio/Resources/HealerAudio/ 에 이름 그대로(예: SFX_LightOn.wav) 넣는다.
    // 클립이 아직 없으면 조용히 넘어간다(경고는 이름당 한 번).
    public static class HealerAudio
    {
        const string Folder = "HealerAudio/";
        static readonly Dictionary<string, AudioClip> cache = new();
        static readonly HashSet<string> missing = new();

        public static AudioClip Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (cache.TryGetValue(name, out var c)) return c;
            c = Resources.Load<AudioClip>(Folder + name);
            if (!c && missing.Add(name)) Debug.LogWarning($"[HealerAudio] 클립 없음: {Folder}{name}");
            cache[name] = c;
            return c;
        }

        // PlayClipAtPoint는 Spatial Blend 1인 임시 AudioSource를 만든다
        public static void Play(string name, Vector3 position, float volume = 1f)
        {
            var c = Get(name);
            if (!c) return;
            AudioSource.PlayClipAtPoint(c, position, volume);
            Played?.Invoke(name, volume);
        }

        // 소리가 날 때마다 (이름, 크기). 시연 영상 촬영이 소리를 영상에 맞춰 넣는 데 쓴다
        public static event System.Action<string, float> Played;
    }
}
