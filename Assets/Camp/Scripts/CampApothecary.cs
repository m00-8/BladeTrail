using UnityEngine;

namespace BladeTrail
{
    // The potion stall. Its wares never run out: single flasks, bundles of three, and two elixirs
    // that are drunk on the spot.
    [DisallowMultipleComponent]
    public sealed class CampApothecary : MonoBehaviour
    {
        public enum Kind { Health, HealthPack, Mana, ManaPack, Might, Swift, Recall }

        [System.Serializable]
        public sealed class Ware
        {
            public string title;
            public Kind kind;
            [Min(0)] public int price = 30;
            [Min(1)] public int amount = 1;
            // Stands at the foot of the flask, +Y up through its neck.
            public Transform node;
            [Min(.05f)] public float height = .36f;
            [System.NonSerialized] public float lift;
        }

        public Ware[] wares = new Ware[0];
        [Min(.5f)] public float sight = 3.2f;
        [Min(.02f)] public float aimWidth = .1f;
        [Min(.02f)] public float touchWidth = .14f;
        Ware focus;

        public Ware Aim(Camera eye)
        {
            if (!eye) return null;
            Vector3 from = eye.transform.position, way = eye.transform.forward;
            Ware best = null; float least = aimWidth;
            foreach (var w in wares)
            {
                if (!w.node) continue;
                Vector3 foot = w.node.position, top = foot + w.node.up * w.height;
                if ((foot - from).sqrMagnitude > sight * sight) continue;
                float d = CampForge.RayToSegment(from, way, foot, top);
                if (d < least) { least = d; best = w; }
            }
            return best;
        }

        public Ware Touch(Vector3 handA, Vector3 handB)
        {
            Ware best = null; float least = touchWidth;
            foreach (var w in wares)
            {
                if (!w.node) continue;
                Vector3 foot = w.node.position, top = foot + w.node.up * w.height;
                float d = Mathf.Min(CampForge.ToSegment(handA, foot, top), CampForge.ToSegment(handB, foot, top));
                if (d < least) { least = d; best = w; }
            }
            return best;
        }

        public void Focus(Ware ware) { focus = ware; }

        void Update()
        {
            foreach (var w in wares)
            {
                if (!w.node) continue;
                w.lift = Mathf.MoveTowards(w.lift, w == focus ? 1 : 0, Time.unscaledDeltaTime * 6f);
                float s = 1 + .16f * Mathf.SmoothStep(0, 1, w.lift);
                w.node.localScale = new Vector3(s, s, s);
            }
        }
    }
}
