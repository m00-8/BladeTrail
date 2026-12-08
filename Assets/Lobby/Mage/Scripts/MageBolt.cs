using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Lobby.Mage
{
    // The staff's basic attack: a small bolt of arcane light. Flies straight (bending gently toward an
    // assisted target), hits colliders with a sphere cast, bursts on impact or on the ground.
    public sealed class MageBolt : MonoBehaviour
    {
        const float Radius = .07f, TurnDegrees = 110f;

        Vector3 velocity;
        float left;
        int damage;
        Collider homing;
        Color core, glow;
        Light lamp;
        TrailRenderer trail;
        bool spent;

        // The bolt is its own effect kit, so its materials go with it.
        public static MageBolt Spawn(Vector3 from, Vector3 direction, float speed, float range, int damage,
            Collider homing, Color core, Color glow)
        {
            var kit = TrialFx.Create("Staff bolt");
            var bolt = kit.gameObject.AddComponent<MageBolt>();
            bolt.transform.position = from;
            bolt.velocity = direction.normalized * speed;
            bolt.left = range; bolt.damage = damage; bolt.homing = homing;
            bolt.core = core; bolt.glow = glow;
            kit.Shape(PrimitiveType.Sphere, from, Vector3.one * .13f, core, bolt.transform);
            kit.Shape(PrimitiveType.Sphere, from, Vector3.one * .3f, new Color(glow.r, glow.g, glow.b, .4f), bolt.transform);
            bolt.trail = kit.Trail(bolt.transform, .28f, .16f, glow);
            bolt.lamp = bolt.gameObject.AddComponent<Light>();
            bolt.lamp.type = LightType.Point; bolt.lamp.color = glow; bolt.lamp.range = 2.5f; bolt.lamp.intensity = 1.6f;
            bolt.lamp.shadows = LightShadows.None; bolt.lamp.renderMode = LightRenderMode.ForceVertex;
            return bolt;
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
            if (Physics.SphereCast(transform.position, Radius, step / Mathf.Max(length, 1e-6f), out var hit, length,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                // Lab dummies and the team's field slimes (FieldSlime.TakeDamage is their public way in).
                var target = hit.collider.GetComponentInParent<MageTarget>();
                if (target) target.Hit(damage, hit.point, velocity);
                var slime = hit.collider.GetComponentInParent<FieldSlime>();
                bool struck = target || (slime && slime.TakeDamage(damage));
                Burst(hit.point, struck ? 1f : .6f);
                return;
            }
            transform.position += step;
            transform.rotation = Quaternion.LookRotation(velocity);
            left -= length;
            if (transform.position.y < .02f) { Burst(new Vector3(transform.position.x, .02f, transform.position.z), .5f); return; }
            if (left <= 0) Burst(transform.position, .3f);
        }

        void Burst(Vector3 where, float size)
        {
            var fx = TrialFx.Create("Bolt impact");
            fx.Burst(where, core, glow, Mathf.RoundToInt(10 * size) + 4, .35f * size + .1f);
            var flash = fx.Shape(PrimitiveType.Sphere, where, Vector3.one * .15f, new Color(glow.r, glow.g, glow.b, .7f));
            fx.Animate(.25f, p => { if (flash) flash.localScale = Vector3.one * (.15f + .5f * size * p); });
            fx.FadeOut(flash.GetComponent<Renderer>(), .25f);
            Destroy(fx.gameObject, 1f);
            // Stop and hide; the trail fades out before the bolt (and its materials) go.
            spent = true;
            transform.position = where;
            foreach (var r in GetComponentsInChildren<MeshRenderer>()) r.enabled = false;
            if (lamp) lamp.enabled = false;
            if (trail) trail.emitting = false;
            Destroy(gameObject, trail ? trail.time + .05f : 0f);
        }
    }
}
