using UnityEngine;

namespace BladeTrail
{
    // Animation Event 메시지는 Animation 컴포넌트가 있는 오브젝트에서 수신한다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animation))]
    public sealed class TrailMotion : MonoBehaviour
    {
        [SerializeField] private AnimationClip[] clips;
        [SerializeField] private string[] actions;
        private Animation player;
        private string playing;
        public void Bind(string[] keys, AnimationClip[] assigned) { actions = keys; clips = assigned; }

        internal void StartMotion(string key, float duration)
        {
            if (!player)
            {
                player = GetComponent<Animation>();
                player.playAutomatically = false;
                player.cullingType = AnimationCullingType.AlwaysAnimate;
                player.Stop();
                // The asset file name may replace a clip's display name on reimport.
                // Use the explicit play keys assigned while building the prefab.
                for (int i = 0; i < clips.Length; ++i)
                {
                    if (clips[i] && player.GetClip(actions[i]) != clips[i]) player.AddClip(clips[i], actions[i]);
                }
            }
            var state = player[key];
            if (state == null) return;
            bool held = key == "Open" || key == "Grip";
            if (key == playing && (held || key == "Idle") && player.IsPlaying(key)) return;
            playing = key;
            state.wrapMode = held ? WrapMode.ClampForever : (key == "Idle" ? WrapMode.Loop : WrapMode.Once);
            state.time = 0f;
            state.speed = duration > 0f ? state.length / duration : (held ? state.length / .16f : 1f);
            player.Play(key, PlayMode.StopAll);
            player.Sample();
        }

        [UnityEngine.Scripting.Preserve]
        public void TrailImpact(string key)
        {
            if (isActiveAndEnabled && playing == key) TrailArt.EmitImpact(key);
        }
    }
}
