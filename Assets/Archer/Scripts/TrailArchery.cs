using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    public struct ArrowHit
    {
        public Vector3 Point;
        // The way the arrow was flying, and the arrow itself (it stays where it struck for a while).
        public Vector3 Way;
        public Transform Shaft;
        public FieldSlime Slime;
        public bool Guardian, Focused;
        public int Power;
    }

    // Arrows in flight and the aim arc. Slimes and the guardian are tested as simple
    // shapes from their own positions, so a hit never depends on the physics step.
    public sealed class TrailArchery : MonoBehaviour
    {
        const int Quiver = 8, ArcPoints = 18;
        const float Gravity = 5.9f, ArcStep = .045f, Lifetime = 3.5f, Lodged = 1.6f;
        // An arrow that goes home rides in the foe this long, its head this far in. Its length is the
        // bow's arrow (CampBow) at the size it is drawn.
        const float InFoe = 2.2f, Bite = .2f, ArrowLength = .752f;
        // The guardian's body is about this thick round its spine, for where an arrow goes in.
        const float GuardianBody = .46f;
        struct Shaft
        {
            public Transform body, host;
            public FieldSlime slime;
            public Vector3 velocity, hostPoint;
            public Quaternion hostTurn;
            public float age, hideAt;
            public int power;
            public bool flying, focused;
        }
        readonly Shaft[] shafts = new Shaft[Quiver];
        readonly Vector3[] arcPath = new Vector3[ArcPoints];
        CampBow bow;
        SlimeField field;
        // Everything an arrow can hit, wherever it lives. Set by the walker.
        public System.Collections.Generic.IReadOnlyList<FieldSlime> Targets;
        TrailEffects fx;
        LineRenderer arc;
        int cursor;
        // Set while the guardian stands in the nave.
        public Transform Guardian;
        // Dresses the arrows in flight and where they strike (wake, focused blaze, splinters, earth).
        public TrailSkills Skills;
        Transform boneOwner; Transform[] bones;
        public event Action<ArrowHit> Landed;

        public static float Speed(float draw) => Mathf.Lerp(15f, 38f, Mathf.Clamp01(draw));

        internal void Build(CampBow source, SlimeField meadow, TrailEffects effects)
        {
            bow = source; field = meadow; fx = effects;
            for (int i = 0; i < Quiver; i++)
            {
                var copy = Instantiate(bow.arrow.gameObject, transform);
                copy.name = "Arrow " + (i + 1);
                copy.SetActive(false);
                shafts[i].body = copy.transform;
            }
            arc = TrailEffects.Root("Aim • arc", transform).gameObject.AddComponent<LineRenderer>();
            arc.useWorldSpace = true;
            arc.sharedMaterial = fx.Mint;
            arc.widthCurve = new AnimationCurve(new Keyframe(0, .004f), new Keyframe(.25f, .011f), new Keyframe(1, .004f));
            arc.positionCount = ArcPoints;
            arc.numCapVertices = 2;
            arc.shadowCastingMode = ShadowCastingMode.Off;
            arc.receiveShadows = false;
            arc.enabled = false;
        }

        // Shows where an arrow loosed now would fly. Gold means it would strike something.
        public void Preview(bool show, float draw)
        {
            if (!arc) return;
            if (!show) { arc.enabled = false; return; }
            Vector3 p = bow.Nock, v = bow.Aim * Speed(draw);
            bool struck = false;
            int count = 0;
            arcPath[count++] = p;
            while (count < ArcPoints)
            {
                Vector3 q = p + v * ArcStep;
                v.y -= Gravity * ArcStep;
                if (Strike(p, q, false, out var hit))
                {
                    struck = hit.Slime || hit.Guardian;
                    arcPath[count++] = hit.Point;
                    break;
                }
                arcPath[count++] = p = q;
            }
            arc.positionCount = count;
            arc.SetPositions(arcPath);
            arc.sharedMaterial = struck ? fx.Gold : fx.Mint;
            arc.enabled = true;
        }

        public void Loose(float draw, int power, bool focused)
        {
            int slot = cursor;
            cursor = (cursor + 1) % Quiver;
            ref var s = ref shafts[slot];
            s.velocity = bow.Aim * Speed(draw);
            s.age = 0; s.power = power; s.focused = focused; s.flying = true;
            s.host = null; s.slime = null;
            s.body.SetPositionAndRotation(bow.Nock, Quaternion.LookRotation(s.velocity));
            s.body.gameObject.SetActive(true);
            if (Skills) Skills.ArrowAway(s.body, bow.Nock, focused);
        }

        public void Clear()
        {
            for (int i = 0; i < Quiver; i++)
            {
                shafts[i].flying = false; shafts[i].host = null; shafts[i].slime = null;
                if (shafts[i].body) shafts[i].body.gameObject.SetActive(false);
            }
            if (arc) arc.enabled = false;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            for (int i = 0; i < Quiver; i++)
            {
                ref var s = ref shafts[i];
                if (!s.body || !s.body.gameObject.activeSelf) continue;
                if (!s.flying)
                {
                    if (s.host)
                    {
                        // It rides with the foe, and falls out with it when the foe is gone.
                        if (!s.host.gameObject.activeInHierarchy || (s.slime && !s.slime.Alive)) s.hideAt = 0;
                        else s.body.SetPositionAndRotation(s.host.TransformPoint(s.hostPoint), s.host.rotation * s.hostTurn);
                    }
                    if (Time.time >= s.hideAt) { s.host = null; s.slime = null; s.body.gameObject.SetActive(false); }
                    continue;
                }
                Vector3 from = s.body.position, to = from + s.velocity * dt;
                s.velocity.y -= Gravity * dt;
                s.age += dt;
                if (Strike(from, to, s.age > .06f, out var hit))
                {
                    s.flying = false;
                    Vector3 way = s.velocity.normalized;
                    hit.Power = s.power; hit.Focused = s.focused; hit.Way = way; hit.Shaft = s.body;
                    if (hit.Slime || hit.Guardian)
                    {
                        // Its head goes in a little way and it rides with the foe: with a slime's body,
                        // or with the part of the guardian it went into.
                        float length = ArrowLength * s.body.lossyScale.z;
                        s.body.SetPositionAndRotation(hit.Point + way * (Bite - length), Quaternion.LookRotation(way));
                        s.host = hit.Slime ? hit.Slime.transform : Part(Guardian, hit.Point);
                        s.slime = hit.Slime;
                        s.hostPoint = s.host.InverseTransformPoint(s.body.position);
                        s.hostTurn = Quaternion.Inverse(s.host.rotation) * s.body.rotation;
                        s.hideAt = Time.time + InFoe;
                    }
                    else
                    {
                        // Leave the shaft standing in the ground for a moment.
                        s.body.position = hit.Point - way * .66f;
                        s.hideAt = Time.time + Lodged;
                    }
                    Landed?.Invoke(hit);
                    continue;
                }
                if (s.age > Lifetime) { s.flying = false; s.body.gameObject.SetActive(false); continue; }
                s.body.SetPositionAndRotation(to, Quaternion.LookRotation(s.velocity));
            }
        }

        // First thing met between a and b: a slime, the guardian, the scenery or the ground.
        internal bool Strike(Vector3 a, Vector3 b, bool scenery, out ArrowHit hit)
        {
            hit = default;
            float best = float.PositiveInfinity;
            Vector3 step = b - a;
            if (field && field.Running)
            {
                foreach (var slime in Targets ?? field.Pool)
                {
                    if (!slime || !slime.Alive) continue;
                    float radius = slime.AimSize + .12f;
                    Vector3 centre = slime.transform.position + Vector3.up * slime.AimHeight;
                    float t = Along(a, step, centre);
                    if ((a + step * t - centre).sqrMagnitude > radius * radius) continue;
                    // Struck where it goes into the body, not at the body's middle.
                    t = Enter(a, step, centre, slime.AimSize);
                    if (t >= best) continue;
                    best = t; hit.Slime = slime; hit.Guardian = false;
                }
            }
            if (Guardian && Guardian.gameObject.activeInHierarchy)
            {
                // A standing capsule: knee to helmet.
                Vector3 foot = Guardian.position + Vector3.up * .45f, spine = Vector3.up * 1.7f;
                float t = Along(a, step, foot + spine * .5f);
                Vector3 p = a + step * t;
                Vector3 onSpine = foot + spine * Mathf.Clamp01(Vector3.Dot(p - foot, spine) / spine.sqrMagnitude);
                t = Along(a, step, onSpine);
                if ((a + step * t - onSpine).sqrMagnitude <= .72f * .72f)
                {
                    t = Enter(a, step, onSpine, GuardianBody);
                    if (t < best) { best = t; hit.Slime = null; hit.Guardian = true; }
                }
            }
            if (b.y <= .02f && a.y > b.y)
            {
                float t = Mathf.Clamp01((a.y - .02f) / (a.y - b.y));
                if (t < best) { best = t; hit.Slime = null; hit.Guardian = false; }
            }
            if (scenery && Physics.Linecast(a, b, out var wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !wall.rigidbody)
            {
                float t = step.sqrMagnitude > 1e-8f ? wall.distance / step.magnitude : 0;
                if (t < best) { best = t; hit.Slime = null; hit.Guardian = false; }
            }
            if (float.IsInfinity(best)) return false;
            hit.Point = a + step * best;
            return true;
        }

        // How far along a→a+step the line first goes into a ball; where it passes nearest if it only grazes it.
        static float Enter(Vector3 a, Vector3 step, Vector3 centre, float radius)
        {
            float length = step.sqrMagnitude;
            if (length < 1e-8f) return 0;
            float t = Vector3.Dot(centre - a, step) / length, off = (a + step * t - centre).sqrMagnitude;
            if (off >= radius * radius) return Mathf.Clamp01(t);
            return Mathf.Clamp01(t - Mathf.Sqrt((radius * radius - off) / length));
        }

        // The part of the guardian nearest where an arrow went in, so the arrow moves with that part.
        Transform Part(Transform owner, Vector3 point)
        {
            if (!owner) return transform;
            if (owner != boneOwner) { boneOwner = owner; bones = owner.GetComponentsInChildren<Transform>(); }
            Transform best = owner; float near = float.PositiveInfinity;
            foreach (var b in bones)
            {
                if (!b) continue;
                float d = (b.position - point).sqrMagnitude;
                if (d < near) { near = d; best = b; }
            }
            return best;
        }

        static float Along(Vector3 a, Vector3 step, Vector3 point)
        {
            float length = step.sqrMagnitude;
            return length < 1e-8f ? 0 : Mathf.Clamp01(Vector3.Dot(point - a, step) / length);
        }
    }
}
