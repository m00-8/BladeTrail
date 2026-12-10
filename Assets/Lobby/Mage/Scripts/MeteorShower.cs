using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Lobby.Mage
{
    // The meteors MeteorCall drops: count burning rocks, one after another, scattered over the aimed circle.
    // Each streaks down from high behind the target (as seen from the caster): a red-hot rock in a white-hot
    // glow, a flaming head, a long black smoke trail and shed embers, roaring louder as it comes. Then it bursts:
    // a flash, a rolling fireball, a column of dark smoke, rock debris that bounces on the ground, sparks, a dust
    // ring and shockwave, a glowing crater that cools into a scorch mark, flames that die down and embers drifting
    // up. Each rock hurts what is inside its own blast, half as much at the edge.
    // Particles use the legacy particle shaders; their materials are saved in Resources/LobbyMage by
    // MeteorFxAssets so a build includes them (the editor also finds the shaders by name).
    public sealed class MeteorShower : MonoBehaviour
    {
        sealed class Rock
        {
            public Vector3 start, target;
            public float at;                  // seconds after the cast when it starts to fall
            public bool falling, landed;
            public Transform body;
            public GameObject core, glow, lamp, roar;
            public ParticleSystem fire, smoke, embers;
            public TrailRenderer streak;
            public LineRenderer warn;
        }

        readonly List<Rock> rocks = new List<Rock>();
        TrialFx fx;
        float born, fall, blast;
        int damage;
        Color fire, heat;
        Action<float, float> buzz;

        // centre: the aimed spot on the ground; caster: the caster's eyes. area: the aimed circle the rocks land
        // in; blast: each rock's blast radius; fall: seconds from the sky to the ground; damage: per rock.
        public static MeteorShower Spawn(Vector3 centre, Vector3 caster, int count, float interval, float area, float blast,
            float fall, int damage, Color fire, Color heat, Action<float, float> buzz)
        {
            MeteorFx.Warm();
            var fx = TrialFx.Create("Meteor shower");
            var s = fx.gameObject.AddComponent<MeteorShower>();
            s.fx = fx; s.fall = fall; s.blast = blast; s.damage = damage; s.fire = fire; s.heat = heat; s.buzz = buzz;
            s.born = Time.time;

            var feet = new Vector3(caster.x, centre.y, caster.z);
            var away = centre - feet; away.y = 0;
            away = away.sqrMagnitude > .01f ? away.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, away);
            float spread = Mathf.Max(0, area - blast * .6f);
            float turn = UnityEngine.Random.Range(0f, 360f);
            count = Mathf.Max(1, count);
            for (int i = 0; i < count; i++)
            {
                // The first on the aimed spot, the rest around it, each blast kept off the caster.
                var spot = centre;
                if (i > 0)
                {
                    float a = (turn + (i - 1) * 360f / Mathf.Max(1, count - 1) + UnityEngine.Random.Range(-25f, 25f)) * Mathf.Deg2Rad;
                    spot += new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * spread * UnityEngine.Random.Range(.6f, 1f);
                }
                var off = spot - feet; off.y = 0;
                float keep = blast + .8f;
                if (off.magnitude < keep) spot = feet + (off.sqrMagnitude > 1e-4f ? off.normalized : away) * keep;

                var r = new Rock { target = spot, at = i * interval };
                // In from high up and beyond the target, all along roughly the same slant.
                r.start = spot + Vector3.up * 32f + away * 15f + side * UnityEngine.Random.Range(-4f, 4f);
                r.warn = fx.Line("Meteor warning " + (i + 1), .05f, fire, 40, true);
                TrialFx.Circle(r.warn, spot + Vector3.up * .05f, Vector3.up, blast);
                s.rocks.Add(r);
            }
            Destroy(fx.gameObject, (count - 1) * interval + fall + 7f);
            return s;
        }

        void Update()
        {
            float now = Time.time - born;
            foreach (var r in rocks)
            {
                if (r.landed) continue;
                float p = Mathf.Clamp01((now - r.at) / fall);
                if (r.warn)
                {
                    // Faint until its rock is on the way, then brighter and flickering faster as it nears.
                    float flick = .5f + .5f * Mathf.Sin(Time.time * (8f + 30f * p));
                    var c = Color.Lerp(fire, heat, flick * p);
                    r.warn.startColor = r.warn.endColor = new Color(c.r, c.g, c.b, now < r.at ? .3f : .5f + .5f * p);
                }
                if (now < r.at) continue;
                if (!r.falling) Launch(r);
                r.body.position = Vector3.Lerp(r.start, r.target, p * p);   // speeds up as it falls
                if (r.core) r.core.transform.Rotate(new Vector3(70f, 130f, 40f) * Time.deltaTime, Space.Self);
                if (r.roar)
                {
                    var a = r.roar.GetComponent<AudioSource>();
                    a.volume = Mathf.Lerp(.3f, 1f, p);
                    a.pitch = Mathf.Lerp(.75f, 1.2f, p);
                }
                if (p >= 1) Land(r);
            }
        }

        void Launch(Rock r)
        {
            r.falling = true;
            r.body = new GameObject("Meteor rock").transform;
            r.body.SetParent(transform, false);
            r.body.position = r.start;
            r.body.rotation = Quaternion.LookRotation(r.target - r.start);

            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var col = core.GetComponent<Collider>();
            if (col) { col.enabled = false; Destroy(col); }
            core.name = "Rock";
            core.transform.SetParent(r.body, false);
            core.transform.localScale = new Vector3(1.2f, .95f, 1.05f);
            core.transform.localRotation = UnityEngine.Random.rotation;
            var mr = core.GetComponent<MeshRenderer>();
            mr.sharedMaterial = MeteorFx.RockMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            r.core = core;

            r.glow = MeteorFx.Halo(r.body, heat, 4.5f);
            r.fire = MeteorFx.HeadFire(r.body, fire, heat);
            r.smoke = MeteorFx.SmokeTrail(r.body);
            r.embers = MeteorFx.Embers(r.body, fire, heat);
            r.streak = MeteorFx.Streak(r.body, fire, heat);

            r.lamp = new GameObject("Lamp");
            r.lamp.transform.SetParent(r.body, false);
            var lamp = r.lamp.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.color = fire; lamp.range = 14f; lamp.intensity = 3f; lamp.shadows = LightShadows.None;

            r.roar = new GameObject("Roar");
            r.roar.transform.SetParent(r.body, false);
            MeteorFx.Sound(r.roar, MeteorFx.Roar, .3f, 4f, 80f);
        }

        void Land(Rock r)
        {
            r.landed = true;
            r.body.position = r.target;
            if (r.core) Destroy(r.core);
            if (r.glow) Destroy(r.glow);
            if (r.lamp) Destroy(r.lamp);
            if (r.roar) Destroy(r.roar);
            if (r.warn) Destroy(r.warn.gameObject);
            // The trails stop growing and fade where they are.
            foreach (var ps in new[] { r.fire, r.smoke, r.embers })
                if (ps) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (r.streak) r.streak.emitting = false;
            Hurt(r.target);
            Blast(r.target);
            buzz?.Invoke(1f, .2f);
        }

        // The field slimes and the guardian through MageHit (the team's resolver in the hunt), the lab dummies through Hit.
        void Hurt(Vector3 at)
        {
            var done = new HashSet<Component>();
            // Collide: the field slimes' bodies are triggers (FieldSlime); only dummies and slimes are hurt below.
            foreach (var col in Physics.OverlapSphere(at + Vector3.up * .6f, blast, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                var centre = col.bounds.center;
                var flat = centre - at; flat.y = 0;
                float falloff = Mathf.Lerp(1f, .5f, Mathf.Clamp01(flat.magnitude / blast));
                int amount = Mathf.Max(1, Mathf.RoundToInt(damage * falloff));
                var dummy = col.GetComponentInParent<MageTarget>();
                if (dummy && done.Add(dummy)) dummy.Hit(amount, centre, flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.up);
                var foe = MageHit.Foe(col);
                if (foe is Component body && done.Add(body)) MageHit.Deal(foe, amount);
            }
        }

        void Blast(Vector3 at)
        {
            float b = blast;
            var root = new GameObject("Meteor blast").transform;   // level: its up is the ground the debris bounces on
            root.SetParent(transform, false);
            root.SetPositionAndRotation(at, Quaternion.identity);
            MeteorFx.Flash(root, heat, b);
            MeteorFx.Fireball(root, fire, heat, b);
            MeteorFx.SmokeColumn(root, b);
            MeteorFx.DustRing(root, b);
            MeteorFx.Debris(root, b);
            MeteorFx.Sparks(root, fire, heat, b);
            MeteorFx.Crater(root, fire, b);
            MeteorFx.GroundFire(root, fire, heat, b);
            MeteorFx.RisingEmbers(root, fire, heat, b);

            var wave = fx.Line("Shockwave", .3f, Color.Lerp(heat, Color.white, .3f), 56, true);
            fx.Animate(.5f, t => { if (wave) TrialFx.Circle(wave, at + Vector3.up * .1f, Vector3.up, Mathf.Lerp(.4f, b * 2f, Mathf.Sqrt(t))); });
            fx.FadeOut(wave, .5f);

            var light = new GameObject("Blast light").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = Vector3.up * 1.6f;
            light.type = LightType.Point; light.color = fire; light.range = b * 7f; light.shadows = LightShadows.None;
            light.intensity = 9f;
            fx.Animate(1f, t => { if (light) light.intensity = 9f * (1 - t) * (1 - t); });

            MeteorFx.Sound(root.gameObject, MeteorFx.Boom, .8f, 8f, 90f);
        }
    }

    // Particle pieces, materials, textures and sounds of the meteor, made once and shared.
    static class MeteorFx
    {
        static Texture2D dot, puff, band;
        static Material glow, flame, smoke, streak, rock;
        static AudioClip roar, boom;
        static Mesh chunk;

        public static void Warm() { _ = Glow; _ = Flame; _ = SmokeMat; _ = StreakMat; _ = RockMaterial; _ = Roar; _ = Boom; }

        // ---------- the falling rock ----------

        // A soft glow that stays on the rock (one particle in the rock's own space).
        public static GameObject Halo(Transform at, Color c, float size)
        {
            var ps = Begin("Glow", at, Glow);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 60f; main.startSize = size; main.maxParticles = 1;
            main.startColor = new Color(c.r, c.g, c.b, .85f);
            Burst(ps, 1);
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = -40;
            return Go(ps).gameObject;
        }

        public static ParticleSystem HeadFire(Transform at, Color fire, Color heat)
        {
            var ps = Begin("Head fire", at, Flame);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = Range(.25f, .55f); main.startSize = Range(1.1f, 2.1f); main.startSpeed = Range(0, 1.2f);
            main.startRotation = Range(0, Mathf.PI * 2); main.maxParticles = 600;
            var e = ps.emission; e.rateOverTime = 50; e.rateOverDistance = 7;
            Sphere(ps, .45f);
            Fade(ps, (0, C(Hot(heat), .95f)), (.3f, C(fire, .85f)), (.7f, C(fire * .55f, .45f)), (1, C(fire * .3f, 0)));
            Grow(ps, 1f, .3f);
            Spin(ps, 90);
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = -20;
            return Go(ps);
        }

        public static ParticleSystem SmokeTrail(Transform at)
        {
            var ps = Begin("Smoke trail", at, SmokeMat);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = Range(2f, 3.2f); main.startSize = Range(1.3f, 2.3f); main.startSpeed = Range(0, .5f);
            main.startRotation = Range(0, Mathf.PI * 2); main.maxParticles = 500; main.gravityModifier = -.02f;
            var e = ps.emission; e.rateOverTime = 18; e.rateOverDistance = 4.5f;
            Sphere(ps, .5f);
            Fade(ps, (0, new Color(.55f, .25f, .1f, 0)), (.06f, new Color(.2f, .12f, .08f, .9f)), (.4f, new Color(.13f, .12f, .11f, .7f)), (1, new Color(.2f, .19f, .18f, 0)));
            Grow(ps, 1f, 2.8f, 3f);
            Spin(ps, 25);
            Noise(ps, .35f, .5f);
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = 30;
            return Go(ps);
        }

        public static ParticleSystem Embers(Transform at, Color fire, Color heat)
        {
            var ps = Begin("Embers", at, Glow);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = Range(.7f, 1.5f); main.startSize = Range(.06f, .16f); main.startSpeed = Range(1f, 4f);
            main.startColor = new ParticleSystem.MinMaxGradient(Hot(heat), fire); main.gravityModifier = .25f; main.maxParticles = 300;
            var e = ps.emission; e.rateOverDistance = 3f;
            Sphere(ps, .6f);
            Fade(ps, (0, Color.white), (.7f, new Color(1, .8f, .6f, .8f)), (1, new Color(1, .5f, .3f, 0)));
            Noise(ps, .8f, 1.2f);
            return Go(ps);
        }

        public static TrailRenderer Streak(Transform at, Color fire, Color heat)
        {
            var tr = at.gameObject.AddComponent<TrailRenderer>();
            tr.sharedMaterial = StreakMat;
            tr.time = .35f; tr.widthMultiplier = 1.1f; tr.widthCurve = AnimationCurve.Linear(0, 1, 1, 0);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Hot(heat), 0), new GradientColorKey(fire, .5f), new GradientColorKey(fire, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.5f, .5f), new GradientAlphaKey(0, 1) });
            tr.colorGradient = g;
            tr.minVertexDistance = .2f;
            tr.textureMode = LineTextureMode.Stretch;
            tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false;
            return tr;
        }

        // ---------- the blast (at: level, on the ground) ----------

        public static void Flash(Transform at, Color heat, float b)
        {
            var ps = Begin("Flash", at, Glow, Vector3.up);
            var main = ps.main;
            main.startLifetime = Range(.18f, .32f); main.startSize = Range(b * 2.2f, b * 3.6f);
            Burst(ps, 4);
            Fade(ps, (0, Color.white), (.4f, C(heat, .8f)), (1, C(heat, 0)));
            Grow(ps, .5f, 1.3f, 2f);
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = -50;
            Go(ps);
        }

        public static void Fireball(Transform at, Color fire, Color heat, float b)
        {
            var ps = Begin("Fireball", at, Flame, Vector3.up * .5f);
            var main = ps.main;
            main.startLifetime = Range(.8f, 1.4f); main.startSize = Range(b * .7f, b * 1.25f); main.startSpeed = Range(b, b * 3f);
            main.startRotation = Range(0, Mathf.PI * 2); main.gravityModifier = -.12f;
            Burst(ps, 30);
            Cone(ps, 75, b * .25f);
            Fade(ps, (0, new Color(1, 1, .92f, 1)), (.12f, C(Color.Lerp(heat, fire, .3f), 1)), (.4f, C(fire, .85f)),
                (.75f, new Color(.5f, .12f, .04f, .45f)), (1, new Color(.15f, .05f, .03f, 0)));
            Grow(ps, .35f, 1.6f, 2.5f);
            Drag(ps, 1.2f);
            Spin(ps, 45);
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = -20;
            Go(ps);
        }

        public static void SmokeColumn(Transform at, float b)
        {
            var ps = Begin("Smoke column", at, SmokeMat, Vector3.up * .4f);
            var main = ps.main;
            main.duration = 1f;
            main.startLifetime = Range(2.8f, 4.2f); main.startSize = Range(b * .9f, b * 1.5f); main.startSpeed = Range(b * .6f, b * 1.6f);
            main.startRotation = Range(0, Mathf.PI * 2); main.gravityModifier = -.1f;
            var e = ps.emission;
            e.SetBursts(new[] { new ParticleSystem.Burst(.08f, (short)16), new ParticleSystem.Burst(.4f, (short)10) });
            Cone(ps, 35, b * .45f);
            Fade(ps, (0, new Color(.5f, .22f, .08f, 0)), (.05f, new Color(.16f, .1f, .07f, .92f)), (.25f, new Color(.12f, .1f, .09f, .85f)),
                (.7f, new Color(.17f, .16f, .15f, .5f)), (1, new Color(.22f, .21f, .2f, 0)));
            Grow(ps, .5f, 2.3f, 3f);
            Drag(ps, .7f);
            Spin(ps, 20);
            Noise(ps, .4f, .4f);
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = 30;
            Go(ps);
        }

        public static void DustRing(Transform at, float b)
        {
            var ps = Begin("Dust ring", at, SmokeMat, Vector3.up * .3f);
            var main = ps.main;
            main.startLifetime = Range(1f, 1.8f); main.startSize = Range(b * .45f, b * .8f); main.startSpeed = Range(b * 3f, b * 5f);
            main.startRotation = Range(0, Mathf.PI * 2);
            Burst(ps, 28);
            Cone(ps, 88, .6f);
            Fade(ps, (0, new Color(.42f, .35f, .27f, .7f)), (1, new Color(.4f, .35f, .3f, 0)));
            Grow(ps, .6f, 2.2f, 3f);
            Drag(ps, 3f);
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = 20;
            Go(ps);
        }

        // Rock chunks that fly out, tumble and bounce on the ground.
        public static void Debris(Transform at, float b)
        {
            var ps = Begin("Debris", at, RockMaterial, Vector3.up * .3f);
            var main = ps.main;
            main.startLifetime = Range(1.6f, 2.4f); main.startSpeed = Range(b * 3f, b * 6f); main.startSize = Range(.12f, .38f);
            main.startRotation3D = true;
            main.startRotationX = Range(0, Mathf.PI * 2); main.startRotationY = Range(0, Mathf.PI * 2); main.startRotationZ = Range(0, Mathf.PI * 2);
            main.gravityModifier = 1.3f;
            Burst(ps, 16);
            Cone(ps, 50, .5f);
            var spin = ps.rotationOverLifetime;
            spin.enabled = true; spin.separateAxes = true;
            spin.x = Range(-6, 6); spin.y = Range(-6, 6); spin.z = Range(-6, 6);
            var hit = ps.collision;
            hit.enabled = true; hit.type = ParticleSystemCollisionType.Planes; hit.AddPlane(at);
            hit.bounce = .3f; hit.dampen = .45f; hit.lifetimeLoss = 0; hit.radiusScale = .5f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(.8f, 1), new Keyframe(1, 0)));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = Chunk;
            Go(ps);
        }

        public static void Sparks(Transform at, Color fire, Color heat, float b)
        {
            var ps = Begin("Sparks", at, Glow, Vector3.up * .5f);
            var main = ps.main;
            main.startLifetime = Range(.4f, 1.1f); main.startSpeed = Range(b * 4f, b * 8f); main.startSize = Range(.06f, .14f);
            main.startColor = new ParticleSystem.MinMaxGradient(Hot(heat), heat); main.gravityModifier = .9f;
            Burst(ps, 60);
            Cone(ps, 70, .3f);
            Drag(ps, .6f);
            Fade(ps, (0, Color.white), (.5f, new Color(1, .8f, .5f, .9f)), (1, new Color(1, .4f, .2f, 0)));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .06f; r.lengthScale = 1.5f; r.sortingFudge = -30;
            Go(ps);
        }

        // A glowing crater that cools into a dark burn mark.
        public static void Crater(Transform at, Color fire, float b)
        {
            var glowing = Begin("Crater glow", at, Glow, Vector3.up * .08f);
            Flat(glowing);
            var gm = glowing.main;
            gm.startLifetime = 1.8f; gm.startSize = b * 2.6f;
            Burst(glowing, 1);
            Fade(glowing, (0, C(Hot(fire), 1)), (.3f, C(fire, .8f)), (1, C(fire * .5f, 0)));
            glowing.GetComponent<ParticleSystemRenderer>().sortingFudge = 40;
            Go(glowing);

            var burn = Begin("Scorch", at, SmokeMat, Vector3.up * .05f);
            Flat(burn);
            var bm = burn.main;
            bm.startLifetime = 6f; bm.startSize = b * 1.9f;
            Burst(burn, 1);
            Fade(burn, (0, new Color(.05f, .04f, .03f, 0)), (.04f, new Color(.05f, .04f, .03f, .85f)), (.75f, new Color(.06f, .05f, .04f, .8f)), (1, new Color(.06f, .05f, .04f, 0)));
            burn.GetComponent<ParticleSystemRenderer>().sortingFudge = 60;
            Go(burn);
        }

        // Flames that keep licking the crater for a moment and die down.
        public static void GroundFire(Transform at, Color fire, Color heat, float b)
        {
            var ps = Begin("Ground fire", at, Flame, Vector3.up * .2f);
            var main = ps.main;
            main.duration = 2f; main.startDelay = .2f;
            main.startLifetime = Range(.5f, .9f); main.startSize = Range(.5f, 1.2f); main.startSpeed = Range(.1f, .5f);
            main.startRotation = Range(0, Mathf.PI * 2); main.gravityModifier = -.25f;
            var e = ps.emission; e.rateOverTime = new ParticleSystem.MinMaxCurve(26f, AnimationCurve.Linear(0, 1, 1, 0));
            Circle(ps, b * .6f);
            Fade(ps, (0, C(Hot(heat), 0)), (.15f, C(heat, .9f)), (.5f, C(fire, .7f)), (1, new Color(.4f, .08f, .03f, 0)));
            Grow(ps, 1f, .4f);
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = -10;
            Go(ps);
        }

        public static void RisingEmbers(Transform at, Color fire, Color heat, float b)
        {
            var ps = Begin("Rising embers", at, Glow, Vector3.up * .3f);
            var main = ps.main;
            main.duration = 2.5f;
            main.startLifetime = Range(2f, 3.6f); main.startSize = Range(.04f, .1f); main.startSpeed = Range(.4f, 1.6f);
            main.startColor = new ParticleSystem.MinMaxGradient(Hot(heat), fire); main.gravityModifier = -.07f; main.maxParticles = 200;
            var e = ps.emission;
            e.rateOverTime = new ParticleSystem.MinMaxCurve(40f, AnimationCurve.Linear(0, 1, 1, 0));
            e.SetBursts(new[] { new ParticleSystem.Burst(0, (short)40) });
            Circle(ps, b * .9f);
            Noise(ps, .9f, .7f);
            Fade(ps, (0, new Color(1, 1, 1, 0)), (.1f, Color.white), (.7f, new Color(1, .7f, .5f, .8f)), (1, new Color(1, .4f, .3f, 0)));
            Go(ps);
        }

        public static void Sound(GameObject on, AudioClip clip, float volume, float near, float far)
        {
            var a = on.AddComponent<AudioSource>();
            a.clip = clip; a.volume = volume; a.playOnAwake = false; a.loop = false;
            a.spatialBlend = .85f; a.rolloffMode = AudioRolloffMode.Logarithmic; a.minDistance = near; a.maxDistance = far;
            a.dopplerLevel = 0;
            a.Play();
        }

        // ---------- particle helpers ----------

        // A stopped system on an inactive object, ready to be set up; Go starts it.
        static ParticleSystem Begin(string name, Transform parent, Material material, Vector3 local = default)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false; main.playOnAwake = true; main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = Color.white; main.startSpeed = 0;
            var e = ps.emission; e.rateOverTime = 0;
            var shape = ps.shape; shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.maxParticleSize = 3f;   // big smoke may fill the view up close
            return ps;
        }

        static ParticleSystem Go(ParticleSystem ps) { ps.gameObject.SetActive(true); return ps; }

        static void Burst(ParticleSystem ps, int count)
        {
            var e = ps.emission;
            e.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
        }

        static ParticleSystem.MinMaxCurve Range(float a, float b) => new ParticleSystem.MinMaxCurve(a, b);

        static void Sphere(ParticleSystem ps, float radius)
        {
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Sphere; s.radius = radius;
        }

        // A cone opening upward (the shape's +Z turned to +Y).
        static void Cone(ParticleSystem ps, float angle, float radius)
        {
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Cone;
            s.angle = angle; s.radius = radius; s.rotation = new Vector3(-90, 0, 0);
        }

        // A ring lying on the ground, emitting outward along it.
        static void Circle(ParticleSystem ps, float radius)
        {
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Circle;
            s.radius = radius; s.rotation = new Vector3(90, 0, 0);
        }

        // Particles lying flat on the ground instead of facing the camera.
        static void Flat(ParticleSystem ps)
        {
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startRotation3D = true;
            main.startRotationX = Mathf.PI / 2; main.startRotationY = 0; main.startRotationZ = Range(0, Mathf.PI * 2);
            ps.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.World;
        }

        static void Fade(ParticleSystem ps, params (float t, Color c)[] keys)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[keys.Length];
            var ak = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                ck[i] = new GradientColorKey(keys[i].c, keys[i].t);
                ak[i] = new GradientAlphaKey(keys[i].c.a, keys[i].t);
            }
            g.SetKeys(ck, ak);
            var col = ps.colorOverLifetime; col.enabled = true; col.color = new ParticleSystem.MinMaxGradient(g);
        }

        // Size over the particle's life, from `from` to `to` times its start size; rise steepens the start.
        static void Grow(ParticleSystem ps, float from, float to, float rise = 0)
        {
            float m = Mathf.Max(from, to);
            var curve = new AnimationCurve(new Keyframe(0, from / m, rise, rise), new Keyframe(1, to / m, 0, 0));
            var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(m, curve);
        }

        static void Drag(ParticleSystem ps, float drag)
        {
            var l = ps.limitVelocityOverLifetime;
            l.enabled = true; l.limit = 1000f; l.dampen = 0; l.drag = drag;
        }

        static void Spin(ParticleSystem ps, float degrees)
        {
            var r = ps.rotationOverLifetime;
            r.enabled = true; r.z = Range(-degrees * Mathf.Deg2Rad, degrees * Mathf.Deg2Rad);
        }

        static void Noise(ParticleSystem ps, float strength, float frequency)
        {
            var n = ps.noise;
            n.enabled = true; n.strength = strength; n.frequency = frequency; n.scrollSpeed = .4f;
        }

        static Color C(Color c, float a) => new Color(c.r, c.g, c.b, a);
        static Color Hot(Color c) => Color.Lerp(c, Color.white, .45f);

        // ---------- materials and textures ----------

        static Material Glow => glow ? glow : glow = Particle("LobbyMage/MeteorAdditive", "Legacy Shaders/Particles/Additive", Dot);
        static Material Flame => flame ? flame : flame = Particle("LobbyMage/MeteorAdditive", "Legacy Shaders/Particles/Additive", Puff);
        static Material SmokeMat => smoke ? smoke : smoke = Particle("LobbyMage/MeteorSmoke", "Legacy Shaders/Particles/Alpha Blended", Puff);
        static Material StreakMat => streak ? streak : streak = Particle("LobbyMage/MeteorAdditive", "Legacy Shaders/Particles/Additive", Band);

        // A dark rock with a red glow (Standard, emissive), for the falling rock and its debris.
        public static Material RockMaterial
        {
            get
            {
                if (rock) return rock;
                var saved = Resources.Load<Material>("LobbyMage/MeteorRock");
                if (saved) return rock = saved;
                var shader = Shader.Find("Standard");
                rock = new Material(shader ? shader : Shader.Find("Sprites/Default")) { color = new Color(.16f, .1f, .08f) };
                if (rock.HasProperty("_Glossiness")) rock.SetFloat("_Glossiness", .15f);
                rock.EnableKeyword("_EMISSION");
                if (rock.HasProperty("_EmissionColor")) rock.SetColor("_EmissionColor", new Color(.9f, .28f, .06f));
                return rock;
            }
        }

        static Material Particle(string asset, string shaderName, Texture2D texture)
        {
            var saved = Resources.Load<Material>(asset);
            Material m;
            if (saved) m = new Material(saved);
            else
            {
                var shader = Shader.Find(shaderName);
                m = new Material(shader ? shader : Shader.Find("Sprites/Default"));
            }
            m.mainTexture = texture;
            return m;
        }

        static Texture2D Dot => dot ? dot : dot = Tex("Meteor dot", 64, 64, (u, v) =>
        {
            float a = Mathf.Pow(Mathf.Clamp01(1 - Radius(u, v)), 2.2f);
            return new Color(1, 1, 1, a);
        });

        // A soft, lumpy puff: fire with the additive material, smoke with the blended one.
        static Texture2D Puff => puff ? puff : puff = Tex("Meteor puff", 128, 128, (u, v) =>
        {
            float n = .5f * Mathf.PerlinNoise(u * 4 + 3.1f, v * 4 + 1.7f) + .3f * Mathf.PerlinNoise(u * 9 + 7.3f, v * 9 + 2.2f)
                    + .2f * Mathf.PerlinNoise(u * 17 + 5.5f, v * 17 + 9.1f);
            float edge = 1 - Step(.2f, 1f, Radius(u, v) + (n - .5f) * .35f);
            float a = Mathf.Clamp01(edge * (.35f + n));
            float shade = .72f + .28f * n;
            return new Color(shade, shade, shade, a);
        });

        // Soft across the width, even along the length (for the trail).
        static Texture2D Band => band ? band : band = Tex("Meteor band", 8, 32, (u, v) =>
        {
            float s = Mathf.Sin(v * Mathf.PI);
            return new Color(1, 1, 1, s * s);
        });

        static float Radius(float u, float v) { float x = u - .5f, y = v - .5f; return Mathf.Sqrt(x * x + y * y) * 2; }
        static float Step(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        static Texture2D Tex(string name, int w, int h, Func<float, float, Color> f)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = f((x + .5f) / w, (y + .5f) / h);
            t.SetPixels(px);
            t.Apply(true, true);
            return t;
        }

        static Mesh Chunk
        {
            get
            {
                if (chunk) return chunk;
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk = g.GetComponent<MeshFilter>().sharedMesh;
                UnityEngine.Object.Destroy(g);
                return chunk;
            }
        }

        // ---------- sounds (made here, so no audio file is needed) ----------

        public static AudioClip Roar => roar ? roar : roar = MakeRoar();
        public static AudioClip Boom => boom ? boom : boom = MakeBoom();

        // A rushing rumble that swells in and flutters, for the rock in flight.
        static AudioClip MakeRoar()
        {
            const int rate = 44100; const float seconds = 3f;
            var data = new float[(int)(rate * seconds)];
            var rng = new System.Random(7);
            float low = 0, mid = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / rate, w = (float)(rng.NextDouble() * 2 - 1);
                low = low * .985f + w * .15f;
                mid = mid * .8f + w * .2f;
                float env = Mathf.Clamp01(t / .5f) * Mathf.Clamp01((seconds - t) / .4f);
                float flutter = .8f + .2f * Mathf.Sin(t * Mathf.PI * 2 * 7f);
                data[i] = (low * 1.4f + mid * .45f) * env * flutter;
            }
            return Clip("Meteor roar", data, rate);
        }

        // A crack, a falling low thump and a long rumble, for each impact.
        static AudioClip MakeBoom()
        {
            const int rate = 44100; const float seconds = 3f;
            var data = new float[(int)(rate * seconds)];
            var rng = new System.Random(11);
            float rumble = 0, debris = 0, phase = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / rate, w = (float)(rng.NextDouble() * 2 - 1);
                float crack = w * Mathf.Exp(-t / .03f);
                phase += 2 * Mathf.PI * (30f + 55f * Mathf.Exp(-t / .25f)) / rate;
                float thump = Mathf.Sin(phase) * Mathf.Exp(-t / .5f);
                rumble = rumble * .996f + w * .09f;
                debris = debris * .85f + w * .15f;
                data[i] = crack * .7f + thump + rumble * 1.3f * Mathf.Exp(-t / 1.1f) + debris * .5f * Mathf.Exp(-t / .3f);
            }
            return Clip("Meteor boom", data, rate);
        }

        static AudioClip Clip(string name, float[] data, int rate)
        {
            float peak = 1e-4f;
            foreach (var s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
            for (int i = 0; i < data.Length; i++) data[i] *= .9f / peak;
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
