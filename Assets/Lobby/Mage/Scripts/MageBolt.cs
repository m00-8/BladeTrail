using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Lobby.Mage
{
    // The staff's basic attack: a bolt of arcane light. A white-hot core in a pulsing glow, two sparks spiralling
    // round it and leaving thin trails, a wide trail behind. Flies straight (bending gently toward an assisted
    // target), hits colliders with a sphere cast and explodes: a flash, a ring of runes thrown out along the
    // surface, sparks and a burst of light, bigger when it strikes a foe.
    public sealed class MageBolt : MonoBehaviour
    {
        const float Radius = .07f, TurnDegrees = 110f;
        const float Behind = .7f;   // the first sweep starts this far behind the tip (m)
        static readonly RaycastHit[] hits = new RaycastHit[16];
        static readonly Collider[] inside = new Collider[8];
        bool fresh = true;

        // Every impact (point, whether it struck a foe), for the sound.
        public static event Action<Vector3, bool> Impact;

        Vector3 velocity;
        float left, age;
        int damage;
        Collider homing;
        Color core, glow;
        Light lamp;
        TrailRenderer trail;
        Transform halo, outer;
        readonly Transform[] sparks = new Transform[2];
        TrialFx kit;
        bool spent;

        // The bolt is its own effect kit, so its materials go with it.
        public static MageBolt Spawn(Vector3 from, Vector3 direction, float speed, float range, int damage,
            Collider homing, Color core, Color glow)
        {
            var kit = TrialFx.Create("Staff bolt");
            var bolt = kit.gameObject.AddComponent<MageBolt>();
            bolt.kit = kit;
            var t = bolt.transform;
            t.position = from;
            bolt.velocity = direction.normalized * speed;
            t.rotation = Quaternion.LookRotation(bolt.velocity);
            bolt.left = range; bolt.damage = damage; bolt.homing = homing;
            bolt.core = core; bolt.glow = glow;

            kit.Shape(PrimitiveType.Sphere, from, Vector3.one * .085f, Color.Lerp(core, Color.white, .6f), t);
            bolt.halo = Glow(kit, t, "Halo", glow, .85f, .5f);
            bolt.outer = Glow(kit, t, "Outer glow", glow, .35f, 1f);
            for (int i = 0; i < 2; i++)
            {
                bolt.sparks[i] = Glow(kit, t, "Spark", core, 1f, .13f);
                kit.Trail(bolt.sparks[i], .2f, .035f, Color.Lerp(core, glow, .4f));
            }
            bolt.trail = kit.Trail(t, .32f, .2f, glow);
            bolt.lamp = bolt.gameObject.AddComponent<Light>();
            bolt.lamp.type = LightType.Point; bolt.lamp.color = glow; bolt.lamp.range = 3f; bolt.lamp.intensity = 2f;
            bolt.lamp.shadows = LightShadows.None; bolt.lamp.renderMode = LightRenderMode.ForceVertex;
            bolt.Dress(0);
            return bolt;
        }

        // A soft additive glow quad (turned to the camera each frame).
        static Transform Glow(TrialFx kit, Transform parent, string name, Color c, float alpha, float size)
        {
            var m = kit.Own(BlinkFx.Additive(BlinkFx.DotTexture));
            Tint(m, c, alpha);
            var q = BlinkFx.Quad(name, parent, m).transform;
            q.localScale = Vector3.one * size;
            return q;
        }

        static void Tint(Material m, Color c, float alpha)
        {
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(c.r * .5f, c.g * .5f, c.b * .5f, alpha * .5f));
            else m.color = new Color(c.r, c.g, c.b, alpha);
        }

        static Camera cam;

        static void Face(Transform q)
        {
            if (!cam || !cam.isActiveAndEnabled) cam = Camera.main;
            if (cam && q) q.rotation = Quaternion.LookRotation(q.position - cam.transform.position);
        }

        // The glow breathes fast, the two sparks spiral round the line of flight.
        void Dress(float dt)
        {
            age += dt;
            float pulse = 1 + .18f * Mathf.Sin(age * 38f) + .08f * Mathf.Sin(age * 91f);
            halo.localScale = Vector3.one * .5f * pulse;
            outer.localScale = Vector3.one * (1f + .1f * Mathf.Sin(age * 23f));
            for (int i = 0; i < sparks.Length; i++)
            {
                float a = age * 13f + i * Mathf.PI;
                sparks[i].localPosition = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * .1f;
                Face(sparks[i]);
            }
            Face(halo); Face(outer);
            if (lamp) lamp.intensity = 2f * pulse;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || spent) return;
            if (homing && homing.enabled && homing.gameObject.activeInHierarchy)
            {
                var want = homing.bounds.center - transform.position;
                velocity = Vector3.RotateTowards(velocity, want, TurnDegrees * Mathf.Deg2Rad * dt, 0);
            }
            var step = velocity * dt;
            float length = step.magnitude;
            var dir = step / Mathf.Max(length, 1e-6f);

            // Point-blank: the tip is already inside a foe.
            int count = Physics.OverlapSphereNonAlloc(transform.position, Radius, inside, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
                if (Foe(inside[i], out var t0, out var s0)) { Strike(t0, s0, transform.position, -dir); return; }

            // The field slimes' bodies are triggers (FieldSlime), so triggers are swept too, but only a foe stops the
            // bolt there. On its first frame the sweep starts a little behind the tip, for a foe right in front of
            // the player that the tip has already passed.
            float behind = fresh ? Behind : 0;
            fresh = false;
            int n = Physics.SphereCastNonAlloc(transform.position - dir * behind, Radius, dir, hits, length + behind,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            int best = -1; float bestD = float.MaxValue;
            MageTarget target = null; ICombatTarget slime = null;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.distance <= 0 && h.point == Vector3.zero) continue;   // overlapping at the start: handled above
                bool foe = Foe(h.collider, out var t1, out var s1);
                if (!foe && (h.collider.isTrigger || h.distance < behind)) continue;   // zones, and walls behind the tip
                if (h.distance < bestD) { bestD = h.distance; best = i; target = t1; slime = s1; }
            }
            if (best >= 0)
            {
                var hit = hits[best];
                if (target || slime != null) Strike(target, slime, hit.point, hit.normal);
                else Explode(hit.point, hit.normal, false);
                return;
            }
            transform.position += step;
            transform.rotation = Quaternion.LookRotation(velocity);
            left -= length;
            Dress(dt);
            if (transform.position.y < .02f) { Explode(new Vector3(transform.position.x, .02f, transform.position.z), Vector3.up, false); return; }
            if (left <= 0) Fizzle();
        }

        // Lab dummies, the team's live field slimes and the guardian (MageHit sends their damage the team's way).
        static bool Foe(Collider c, out MageTarget target, out ICombatTarget slime)
        {
            target = c.GetComponentInParent<MageTarget>();
            slime = target ? null : MageHit.Foe(c);
            return target || slime != null;
        }

        void Strike(MageTarget target, ICombatTarget slime, Vector3 point, Vector3 normal)
        {
            if (target) target.Hit(damage, point, velocity);
            bool struck = target || MageHit.Deal(slime, damage);
            Explode(point, normal, struck);
        }

        void Explode(Vector3 where, Vector3 normal, bool struck)
        {
            float size = struck ? 1f : .6f;
            var fx = TrialFx.Create(struck ? "Bolt explosion" : "Bolt impact");
            var at = where + normal * .05f;

            // A white flash and a wider coloured bloom, both swelling and fading in a blink.
            var flash = Glow(fx, fx.transform, "Flash", Color.Lerp(core, Color.white, .5f), 1f, .3f);
            var bloom = Glow(fx, fx.transform, "Bloom", glow, .9f, .5f);
            flash.position = bloom.position = at;
            var flashMat = flash.GetComponent<Renderer>().sharedMaterial;
            var bloomMat = bloom.GetComponent<Renderer>().sharedMaterial;
            fx.Animate(.22f, p =>
            {
                if (!flash) return;
                flash.localScale = Vector3.one * Mathf.Lerp(.3f, 1.7f * size, Mathf.Sqrt(p));
                Tint(flashMat, Color.Lerp(core, Color.white, .5f), 1 - p);
                Face(flash);
            }, flash.gameObject);
            fx.Animate(.4f, p =>
            {
                if (!bloom) return;
                bloom.localScale = Vector3.one * Mathf.Lerp(.5f, 2.6f * size, Mathf.Sqrt(p));
                Tint(bloomMat, glow, .9f * (1 - p) * (1 - p));
                Face(bloom);
            }, bloom.gameObject);

            // A ring of runes thrown out along the surface it hit.
            var ringMat = fx.Own(BlinkFx.Additive(BlinkFx.CircleTexture));
            var ring = BlinkFx.Quad("Shock ring", fx.transform, ringMat).transform;
            ring.position = at;
            ring.rotation = Quaternion.LookRotation(-normal);
            float spin = UnityEngine.Random.Range(0, 360f);
            fx.Animate(.38f, p =>
            {
                if (!ring) return;
                float e = 1 - (1 - p) * (1 - p);
                ring.localScale = Vector3.one * Mathf.Lerp(.15f, 2.2f * size, e);
                ring.rotation = Quaternion.LookRotation(-normal) * Quaternion.Euler(0, 0, spin + 120f * p);
                Tint(ringMat, glow, .95f * (1 - p));
            }, ring.gameObject);

            fx.Burst(at, core, glow, struck ? 26 : 12, struck ? .85f : .45f);

            // A burst of light on what was hit.
            var light = new GameObject("Blast light").AddComponent<Light>();
            light.transform.SetParent(fx.transform, false);
            light.transform.position = at;
            light.type = LightType.Point; light.color = glow; light.range = 4.5f * size;
            light.shadows = LightShadows.None; light.renderMode = LightRenderMode.ForceVertex;
            fx.Animate(.35f, p => { if (light) light.intensity = 6f * size * (1 - p) * (1 - p); });

            Destroy(fx.gameObject, 1.2f);
            Impact?.Invoke(at, struck);
            Spend(where);
        }

        // Out of range: the bolt simply fades out where it is.
        void Fizzle()
        {
            var fx = TrialFx.Create("Bolt fizzle");
            fx.Burst(transform.position, core, glow, 6, .25f);
            Destroy(fx.gameObject, 1f);
            Spend(transform.position);
        }

        // Stop and hide; the trails fade out before the bolt (and its materials) go.
        void Spend(Vector3 where)
        {
            spent = true;
            transform.position = where;
            foreach (var r in GetComponentsInChildren<MeshRenderer>()) r.enabled = false;
            if (lamp) lamp.enabled = false;
            foreach (var tr in GetComponentsInChildren<TrailRenderer>()) tr.emitting = false;
            Destroy(gameObject, trail ? trail.time + .05f : 0f);
        }
    }
}
