using UnityEngine;

namespace BladeTrail
{
    // The smith's stall in the red tent: the weapons on the rack and the glow of the hearth.
    [DisallowMultipleComponent]
    public sealed class CampForge : MonoBehaviour
    {
        [System.Serializable]
        public sealed class Ware
        {
            public string title;
            public WarriorRun.Role role;
            [Min(1)] public int tier = 1;
            [Min(0)] public int price = 80;
            [Min(100)] public int edge = 125;
            // What the smith needs besides gold: golem cores, charm crystals and slime jelly.
            [Min(0)] public int cores, gems, jelly;
            // Sits at the middle of the hanging weapon, +Y along its length.
            public Transform node;
            [Min(.1f)] public float length = 1.1f;
            // A bundle of arrows instead of a weapon: how many it holds. It never sells out.
            [Min(0)] public int arrows;
            [System.NonSerialized] public bool sold;
            [System.NonSerialized] public float lift;
        }

        public Ware[] wares = new Ware[0];
        public Light glow;
        [Min(.5f)] public float sight = 3.2f;
        [Min(.02f)] public float aimWidth = .13f;
        [Min(.02f)] public float touchWidth = .15f;
        Ware focus;
        float baseGlow;

        void Awake() { if (glow) baseGlow = glow.intensity; }

        // The ware the view centre rests on, for keyboard and mouse.
        public Ware Aim(Camera eye)
        {
            if (!eye) return null;
            Vector3 from = eye.transform.position, way = eye.transform.forward;
            Ware best = null; float least = aimWidth;
            foreach (var w in wares)
            {
                if (w.sold || !w.node) continue;
                Vector3 mid = w.node.position, half = w.node.up * (w.length * .5f);
                if ((mid - from).sqrMagnitude > sight * sight) continue;
                float d = RayToSegment(from, way, mid - half, mid + half);
                if (d < least) { least = d; best = w; }
            }
            return best;
        }

        // The ware a hand rests on, for tracked controllers.
        public Ware Touch(Vector3 handA, Vector3 handB)
        {
            Ware best = null; float least = touchWidth;
            foreach (var w in wares)
            {
                if (w.sold || !w.node) continue;
                Vector3 mid = w.node.position, half = w.node.up * (w.length * .5f);
                float d = Mathf.Min(ToSegment(handA, mid - half, mid + half), ToSegment(handB, mid - half, mid + half));
                if (d < least) { least = d; best = w; }
            }
            return best;
        }

        public void Focus(Ware ware) { focus = ware; }

        // What of a ware's look is put on: the wood and metal of the limbs or of the rest, the fittings
        // that lie on either, and the string.
        [System.Flags] public enum Fit { Limbs = 1, Riser = 2, LimbFittings = 4, RiserFittings = 8, Cord = 16, All = 31 }
        // A fitting is a child of this name under the part it lies on.
        public const string Fitting = "Trim";

        // A ware's look put onto a weapon. Every part with the same mesh takes the ware's materials; the
        // fittings the ware wears on a part are hung on the weapon's part of the same name in place of
        // any it had; and a bow's string takes the colour of the ware's.
        // The last bow is not the camp bow with things added: its grip and its limbs are of another shape.
        // So a bow's own parts are matched by their names as well, and take the ware's shape with its
        // materials; whatever was fitted to the old shape goes with it. A sword has no part of those names.
        public static void Dress(Transform look, Transform weapon, Fit what = Fit.All)
        {
            if (!look || !weapon) return;
            var parts = weapon.GetComponentsInChildren<MeshFilter>(true);
            foreach (var shown in look.GetComponentsInChildren<MeshFilter>(true))
            {
                var skin = shown.GetComponent<MeshRenderer>();
                if (!skin || !shown.sharedMesh || shown.name == Fitting) continue;
                bool limb = shown.name.EndsWith("Limb"), ofBow = limb || shown.name == "Riser";
                bool wood = (what & (limb ? Fit.Limbs : Fit.Riser)) != 0, fittings = (what & (limb ? Fit.LimbFittings : Fit.RiserFittings)) != 0;
                foreach (var part in parts)
                {
                    if (!part || part.name == Fitting) continue;
                    bool same = part.sharedMesh == shown.sharedMesh;
                    if (!same && !(ofBow && part.name == shown.name)) continue;
                    var r = part.GetComponent<MeshRenderer>();
                    if (wood)
                    {
                        if (!same) { part.sharedMesh = shown.sharedMesh; Strip(part.transform); same = true; }
                        if (r) r.sharedMaterials = skin.sharedMaterials;
                    }
                    // Fittings lie on the shape they were made for.
                    if (!fittings || !same || part.name != shown.name) continue;
                    Strip(part.transform);
                    foreach (Transform fitting in shown.transform)
                    {
                        if (fitting.name != Fitting) continue;
                        var hung = Instantiate(fitting.gameObject, part.transform, false);
                        hung.name = Fitting; hung.layer = part.gameObject.layer;
                    }
                }
            }
            if ((what & Fit.Cord) == 0) return;
            foreach (var shown in look.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (shown.name != "Cord" || !shown.sharedMaterial) continue;
                foreach (var line in weapon.GetComponentsInChildren<LineRenderer>(true)) line.sharedMaterial = shown.sharedMaterial;
                break;
            }
        }

        // Whatever is fitted to a part is taken off it.
        static void Strip(Transform part)
        {
            for (int i = part.childCount - 1; i >= 0; i--)
            {
                var old = part.GetChild(i);
                if (old.name != Fitting) continue;
                // Gone from the part at once, whenever the object itself is cleared away.
                old.gameObject.SetActive(false); old.SetParent(null, false);
                if (Application.isPlaying) Destroy(old.gameObject); else DestroyImmediate(old.gameObject);
            }
        }

        // Paid for, and being made: nobody else can have it, but it hangs where it is until it is done.
        public void Promise(Ware ware)
        {
            if (ware == null) return;
            ware.sold = true;
            if (focus == ware) focus = null;
        }

        // The bought look goes onto the weapon in hand, and the ware leaves the rack.
        public void Sell(Ware ware, GameObject weapon)
        {
            if (ware == null) return;
            ware.sold = true;
            if (focus == ware) focus = null;
            if (!ware.node || !ware.node.gameObject.activeSelf) return;
            if (weapon) Dress(ware.node, weapon.transform);
            ware.node.gameObject.SetActive(false);
        }

        void Update()
        {
            if (glow)
            {
                float t = Time.time;
                glow.intensity = baseGlow * (.86f + .14f * Mathf.PerlinNoise(t * 3.1f, 7.3f) + .06f * Mathf.Sin(t * 17f));
            }
            foreach (var w in wares)
            {
                if (w.sold || !w.node) continue;
                w.lift = Mathf.MoveTowards(w.lift, w == focus ? 1 : 0, Time.unscaledDeltaTime * 6f);
                float s = 1 + .1f * Mathf.SmoothStep(0, 1, w.lift);
                w.node.localScale = new Vector3(s, s, s);
            }
        }

        internal static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0;
            return Vector3.Distance(p, a + ab * t);
        }

        // Sampled: the segment is a metre long and the answer only has to be good to a centimetre.
        internal static float RayToSegment(Vector3 from, Vector3 way, Vector3 a, Vector3 b)
        {
            float least = float.MaxValue;
            for (int i = 0; i <= 12; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / 12f);
                float along = Vector3.Dot(p - from, way);
                if (along <= 0) continue;
                least = Mathf.Min(least, Vector3.Distance(p, from + way * along));
            }
            return least;
        }
    }
}
