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
        // Head: it went through the foe's head (a headshot).
        public bool Guardian, Focused, Head;
        public GuardianTarget Knight;
        public int Power;
    }

    // Arrows in flight and the aim arc. Slimes and the guardian are tested as simple
    // shapes from their own positions, so a hit never depends on the physics step.
    public sealed class TrailArchery : MonoBehaviour
    {
        const int Quiver = 8, ArcPoints = 18, MarkPoints = 28;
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
        readonly Vector3[] arcPath = new Vector3[ArcPoints], markPath = new Vector3[MarkPoints];
        // A ring round the head of the foe the aim is on: pale while the arrow would go into its body,
        // red and drawn tight when it would go through the head. Turned to whoever is looking (Eye).
        LineRenderer mark;
        public Transform Eye;
        Transform skullOwner, skull;
        CampBow bow;
        SlimeField field;
        // Everything an arrow can hit, wherever it lives. Set by the walker.
        public System.Collections.Generic.IReadOnlyList<FieldSlime> Targets;
        TrailEffects fx;
        LineRenderer arc;
        int cursor;
        // Set while the guardian stands in the nave.
        public Transform Guardian;
        public GuardianTarget[] Watchmen;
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
            mark = TrailEffects.Root("Aim • head", transform).gameObject.AddComponent<LineRenderer>();
            mark.useWorldSpace = true; mark.loop = true;
            mark.sharedMaterial = fx.Ice;
            mark.positionCount = MarkPoints;
            mark.shadowCastingMode = ShadowCastingMode.Off;
            mark.receiveShadows = false;
            mark.enabled = false;
        }

        void Mark(bool show, Vector3 at, float size, bool locked)
        {
            if (!mark) return;
            Transform eye = Eye ? Eye : Camera.main ? Camera.main.transform : null;
            if (!show || !eye) { mark.enabled = false; return; }
            Vector3 to = eye.position - at; float far = to.magnitude;
            // Nothing is drawn right before the eyes.
            if (far < 2.5f) { mark.enabled = false; return; }
            to /= far;
            Vector3 right = Vector3.Cross(Vector3.up, to);
            right = right.sqrMagnitude < 1e-4f ? Vector3.right : right.normalized;
            Vector3 up = Vector3.Cross(to, right);
            float r = size * (locked ? .9f : 1.2f);
            for (int i = 0; i < MarkPoints; i++)
            {
                float a = i * Mathf.PI * 2 / MarkPoints;
                markPath[i] = at + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r;
            }
            mark.SetPositions(markPath);
            mark.sharedMaterial = locked ? fx.Red : fx.Ice;
            mark.widthMultiplier = (locked ? .0034f : .0015f) * Mathf.Clamp(far, 4f, 30f);
            mark.enabled = true;
        }

        // The guardian's head: the joint of that name in its body, or where a helmet would be.
        internal bool GuardianHead(out Vector3 at, out float size)
        {
            at = default; size = .3f;
            if (!Guardian) return false;
            if (Guardian != skullOwner)
            {
                skullOwner = Guardian; skull = null;
                foreach (var b in Guardian.GetComponentsInChildren<Transform>()) if (b.name == "Head") { skull = b; break; }
            }
            at = skull ? skull.position + Vector3.up * .1f : Guardian.position + Vector3.up * 2f;
            return true;
        }

        // Shows where an arrow loosed now would fly. Gold means it would strike something, red that it
        // would go through a head.
        public void Preview(bool show, float draw)
        {
            if (!arc) return;
            if (!show) { arc.enabled = false; Mark(false, default, 0, false); return; }
            Vector3 p = bow.Nock, v = bow.Aim * Speed(draw);
            bool struck = false, headed = false, marked = false;
            Vector3 skullAt = default; float skullSize = 0;
            int count = 0;
            arcPath[count++] = p;
            while (count < ArcPoints)
            {
                Vector3 q = p + v * ArcStep;
                v.y -= Gravity * ArcStep;
                if (Strike(p, q, false, out var hit))
                {
                    struck = hit.Slime || hit.Guardian; headed = hit.Head;
                    if (hit.Slime) marked = hit.Slime.HeadAim(out skullAt, out skullSize);
                    else if(hit.Knight && hit.Knight.Skull){skullAt=hit.Knight.Skull.position;skullSize=.29f;marked=true;}
                    else if (hit.Guardian) marked = GuardianHead(out skullAt, out skullSize);
                    arcPath[count++] = hit.Point;
                    break;
                }
                arcPath[count++] = p = q;
            }
            arc.positionCount = count;
            arc.SetPositions(arcPath);
            arc.sharedMaterial = headed ? fx.Red : struck ? fx.Gold : fx.Mint;
            arc.enabled = true;
            Mark(marked, skullAt, skullSize, headed);
        }

        // Rings the head of the foe a skill is aimed at while it is drawn (the walker's SkillSight), as
        // Preview does for a plain arrow but without the arc: pale on the body, red through the head.
        internal void Ring(bool show, ArrowHit met)
        {
            Vector3 at = default; float size = 0; bool marked = false;
            if(show && met.Knight && met.Knight.Skull){at=met.Knight.Skull.position;size=.29f;marked=true;}
            else if (show) marked = met.Slime ? met.Slime.HeadAim(out at, out size) : met.Guardian && GuardianHead(out at, out size);
            Mark(marked, at, size, met.Head);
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
            if (mark) mark.enabled = false;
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
                        s.host = hit.Slime ? hit.Slime.transform : Part(hit.Knight?hit.Knight.transform:Guardian, hit.Point);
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
            Vector3 step = b - a, spot = default; bool spotted = false;
            if (field && field.Running)
            {
                foreach (var slime in Targets ?? field.Pool)
                {
                    if (!slime || !slime.Alive) continue;
                    float radius = slime.AimSize + .12f;
                    Vector3 centre = slime.transform.position + Vector3.up * slime.AimHeight;
                    float t = Along(a, step, centre);
                    bool body = (a + step * t - centre).sqrMagnitude <= radius * radius;
                    // A head is a mark of its own, inside the body's reach or standing above it. An arrow
                    // that is going on through it has struck the head, wherever it first touched the foe,
                    // and stands in the head.
                    if (slime.HeadAim(out Vector3 crown, out float crownSize) && Through(a, step, crown, crownSize, body ? slime.AimSize * 2 + crownSize : 0, out float along))
                    {
                        float first = body ? Enter(a, step, centre, slime.AimSize) : Mathf.Min(1, along);
                        if (first < best) { best = first; hit.Slime = slime; hit.Guardian = false; hit.Head = true; spot = a + step * along; spotted = true; }
                        continue;
                    }
                    if (!body) continue;
                    // Struck where it goes into the body, not at the body's middle.
                    t = Enter(a, step, centre, slime.AimSize);
                    if (t >= best) continue;
                    best = t; hit.Slime = slime; hit.Guardian = false; hit.Head = false; spotted = false;
                }
            }
            for(int i=-1;i<(Watchmen?.Length??0);i++)
            {
                var knight=i>=0?Watchmen[i]:null;
                var bodyRoot=i<0?Guardian:knight && knight.Vulnerable?knight.transform:null;
                if(!bodyRoot || !bodyRoot.gameObject.activeInHierarchy)continue;
                // A standing capsule: knee to helmet.
                Vector3 foot = bodyRoot.position + Vector3.up * .45f, spine = Vector3.up * 1.7f;
                float t = Along(a, step, foot + spine * .5f);
                Vector3 p = a + step * t;
                Vector3 onSpine = foot + spine * Mathf.Clamp01(Vector3.Dot(p - foot, spine) / spine.sqrMagnitude);
                t = Along(a, step, onSpine);
                bool body = (a + step * t - onSpine).sqrMagnitude <= .72f * .72f;
                Vector3 crown;float crownSize=.30f;bool hasHead;
                if(knight && knight.Skull){crown=knight.Skull.position;hasHead=true;}else hasHead=GuardianHead(out crown,out crownSize);
                if (hasHead && Through(a, step, crown, crownSize, body ? 1.5f : 0, out float along))
                {
                    float first = body ? Enter(a, step, onSpine, GuardianBody) : Mathf.Min(1, along);
                    if (first < best) { best = first; hit.Slime = null; hit.Guardian = true; hit.Knight=knight; hit.Head = true; spot = a + step * along; spotted = true; }
                }
                else if (body)
                {
                    t = Enter(a, step, onSpine, GuardianBody);
                    if (t < best) { best = t; hit.Slime = null; hit.Guardian = true; hit.Knight=knight; hit.Head = false; spotted = false; }
                }
            }
            if (b.y <= .02f && a.y > b.y)
            {
                float t = Mathf.Clamp01((a.y - .02f) / (a.y - b.y));
                if (t < best) { best = t; hit.Slime = null; hit.Guardian = false; hit.Head = false; spotted = false; }
            }
            if (scenery && Physics.Linecast(a, b, out var wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !wall.rigidbody)
            {
                float t = step.sqrMagnitude > 1e-8f ? wall.distance / step.magnitude : 0;
                if (t < best) { best = t; hit.Slime = null; hit.Guardian = false; hit.Head = false; spotted = false; }
            }
            if (float.IsInfinity(best)) return false;
            hit.Point = spotted ? spot : a + step * best;
            return true;
        }

        // Whether the line a→a+step, carried on as far as `beyond` metres past its end, goes through a
        // ball. `along` is where it goes in, counted in steps, so it may be more than one.
        static bool Through(Vector3 a, Vector3 step, Vector3 centre, float radius, float beyond, out float along)
        {
            along = 0;
            float length = step.magnitude;
            if (length < 1e-4f) return false;
            Vector3 way = step / length;
            float reach = Vector3.Dot(centre - a, way), off = (a + way * reach - centre).sqrMagnitude;
            if (off > radius * radius) return false;
            float enter = reach - Mathf.Sqrt(radius * radius - off);
            // Wholly behind where it is now, or further on than it is allowed to count.
            if (reach + radius < 0 || enter > length + beyond) return false;
            along = Mathf.Max(0, enter) / length;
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
