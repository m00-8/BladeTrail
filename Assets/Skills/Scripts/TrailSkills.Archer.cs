using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // The archer's skills are real arrows, the same shaft the bow looses: flown, struck home and left
    // standing in the ground, with earth thrown up where they land. The piercing shot (1) stays plain
    // wood and wind. The storm (2), the rain (3) and the ultimate (4) are few shafts made to count: each
    // burns white-hot at the head and draws a streak of light, and lands in a star of light, sparks and
    // earth (TrailSkills.Blaze.cs), more of it from 2 to 4. The ultimate lives in TrailSkills.Ultimate.cs.
    public sealed partial class TrailSkills
    {
        public const float PierceSpeed = 40f;
        const float Shaft = .752f, Gravity = 5.9f, Sink = .45f, Heavy = 1.35f;
        // The storm: one shaft of fire that flies on alone, slower, for a good part of the way, then bursts
        // into a fan of seven that goes on at full speed.
        const int StormArrows = 7;
        const float StormFan = 36f, StormSpeed = 46f, StormLeadSpeed = 30f;
        // The rain: one shaft of fire shot where it is aimed, on an arch, that bursts a moment before it
        // comes down into three beats of three shafts, the first down this long after the burst and the
        // rest one after another this far apart (all of them within RainLong), each in its own blaze. It
        // leaves at RainShot and drops at RainGravity, so aimed at about 45 degrees it comes down as far
        // out as the rain reaches (some 17 m) and aimed straight ahead it comes down about 7.5 m out. It
        // bursts RainEarly before it would come down (less on a short flight: within its last third), but
        // never sooner than RainSoonest off the string.
        // The shafts of the rain fall harder.
        const int RainWaves = 3, RainEach = 3;
        const float RainStep = .07f, RainLong = .55f, RainDrop = .5f, RainFall = 12f;
        const float RainShot = 18.3f, RainGravity = 22f, RainEarly = .35f, RainSoonest = .18f;
        static readonly Color Earth = new Color(.84f, .76f, .63f, 1);
        // The body of a big blast: earth thrown up in bulk, pale dust standing in the light, a shade warmer
        // and thicker than a puff. Never brown or dark: dark earth read as dirty smoke, and dark clods,
        // splinters, scars and shadows as specks of dirt; what is thrown out of a burning blow glows.
        static readonly Color Dirt = new Color(.96f, .91f, .83f, 1), Soil = new Color(.92f, .86f, .76f, 1);
        static readonly Color Hide = new Color(.88f, .84f, .78f, 1);
        // The dust a plain shaft or the piercing shot throws up: nearly white in the light, so even its
        // shaded side reads grey, never brown.
        static readonly Color Chalk = new Color(.95f, .93f, .89f, 1);
        static readonly Color Air = new Color(.95f, .96f, .97f, .45f);
        // The instant of a blow: pale, not coloured, and gone in a tenth of a second.
        static readonly Color Flash = new Color(1f, .97f, .9f, 1);
        // Sparks off a head driven in hard, and the light of the heaviest blows.
        static readonly Color Hot = new Color(1f, .82f, .5f, 1), Ember = new Color(1f, .5f, .18f, 1), Fire = new Color(1f, .7f, .4f, 1);
        static readonly int VertexId = Shader.PropertyToID("_Vertex");

        // Free, nocked and waiting its turn, in the air, standing in the ground, working down into it,
        // carried along the lane of the piercing shot, or stuck in a foe.
        const int Free = -1, Nocked = 0, Flying = 1, Standing = 2, Sinking = 3, Carried = 4, Lodged = 5;
        sealed class Flight
        {
            public Transform body; public MeshRenderer bodyR; public TrailRenderer wake;
            public Vector3 velocity, sunk;
            public float gravity, start, until, age, life, ground, length, kick;
            public int state = Free;
            public bool storm;
            // Lands with a blast: a flash, a column of earth and clods flung out, not only a puff.
            public bool blast;
            // What it is stuck in, and where and how it sits there.
            public Transform host; public Vector3 hostPoint; public Quaternion hostTurn;
            // A blow of the rain it carries down onto one foe, or none.
            public FieldSlime target; public bool targetGuardian; public int strike;
            // What that blow gains for going through the head (TrailSkills.Head.cs), or nothing.
            public int skull;
            // Where it was loosed from. Burning (TrailSkills.Blaze.cs): the size of the blaze at its head
            // (0 for a plain shaft), its colour, and when it stopped and began to cool (below 0 in flight).
            public Vector3 from;
            public float heat, cooled = -1, seed; public Color tint;
            // How far it had caught on the string before it was loosed (TrailSkills.Windup.cs), 0 to 1:
            // it leaves burning that much, and kindles on from there.
            public float warm;
            // The skill it has taken on (0 a plain arrow): how much of it had changed as it left and how
            // bright it runs (TrailSkills.Windup.cs).
            public int look; public float changed, glow;
            public Transform flame, halo; public MeshRenderer flameR, haloR; public TrailRenderer streak; public Light lamp;
            // How it lands: a blazing blow of this size (0 for none), the storm's blast round it this wide,
            // and for the rain the ground left burning round it.
            public float blaze, area; public bool rain;
            // How far it has still to go before it sheds its next ring of light (TrailSkills.Blaze.cs).
            public float shed;
        }
        readonly List<Flight> flights = new List<Flight>(96);
        GameObject arrowModel; Material dust, cloud, wakeLine;
        readonly HashSet<FieldSlime> stormHit = new HashSet<FieldSlime>(); bool stormHitGuardian; int stormPower;
        Vector3 stormFrom;
        // The storm's lead shaft until it bursts into the fan, and what the fan is sent at.
        Flight stormLead; float stormSplit = -1, stormFeet; Vector3 stormAim; bool stormLow;
        Flight pierce; Vector3 pierceLast; float pierceDust, pierceGround, pierceRing; int pierceBeat;
        float rainGround;
        // The rain's shaft on its way up until it bursts, when, and what it bursts over.
        Flight rainLead; float rainBurst = -1; Vector3 rainTarget, rainFeet, rainAhead, rainFrom; int rainPower;
        TrailRenderer[] threads;

        void PrepareArrows(GameObject model, Shader fallback)
        {
            arrowModel = model;
            PrepareImbue(model);
            var shader = Resources.Load<Shader>("TrailFX/SkillDust");
            if (!shader) shader = fallback;
            dust = new Material(shader) { name = "Skill • dust" };
            cloud = new Material(shader) { name = "Skill • cloud" };
            cloud.SetFloat("_Cull", (float)CullMode.Back);
            wakeLine = new Material(shader) { name = "Skill • wake" };
            wakeLine.SetFloat(VertexId, 1); wakeLine.SetFloat(Soft, 1.4f);
        }

        // ---------------------------------------------------------------- the shafts

        // Only skills that never rest (the developer's run) put this many up at once. Past it the shaft
        // that has stood longest is pulled up for the next.
        const int MostArrows = 320;

        Flight Spare()
        {
            foreach (var f in flights) if (f.state == Free && f.body) return f;
            if (flights.Count >= MostArrows)
            {
                Flight oldest = null;
                foreach (var f in flights)
                    if (f.body && (f.state == Standing || f.state == Sinking) && (oldest == null || f.until < oldest.until)) oldest = f;
                if (oldest != null) { Rest(oldest); return oldest; }
            }
            var body = Copy(Heavy, Heavy, 1);
            body.name = "Skill • arrow " + (flights.Count + 1);
            // A renderer of its own: the arrow already has one.
            var wake = Wake(body, "Wake");
            body.gameObject.SetActive(false);
            var made = new Flight { body = body, bodyR = body.GetComponentInChildren<MeshRenderer>(), wake = wake, length = Shaft * body.lossyScale.z };
            flights.Add(made);
            return made;
        }

        // A copy of the bow's arrow, thickened and lengthened by the given amounts, hidden.
        Transform Copy(float thick, float tall, float lengthen)
        {
            Transform body;
            if (arrowModel)
            {
                body = Instantiate(arrowModel, transform).transform;
                foreach (var c in body.GetComponentsInChildren<Collider>(true)) Destroy(c);
                // In its own skins, whatever the bow's arrow is wearing as it is copied.
                var skin = body.GetComponent<MeshRenderer>();
                if (skin && plainSkins != null) { skin.sharedMaterials = plainSkins; skin.SetPropertyBlock(null); }
                // The bow may be scaled; the copy keeps the size the arrow has on the string.
                Vector3 model = arrowModel.transform.lossyScale, here = transform.lossyScale;
                body.localScale = new Vector3(model.x / here.x * thick, model.y / here.y * tall, model.z / here.z * lengthen);
            }
            else
            {
                // No bow to copy: a plain stick of the same length.
                body = new GameObject().transform; body.SetParent(transform, false);
                var stick = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(stick.GetComponent<Collider>());
                stick.transform.SetParent(body, false);
                stick.transform.localPosition = new Vector3(0, 0, Shaft * .5f); stick.transform.localScale = new Vector3(.012f, .012f, Shaft);
                body.localScale = new Vector3(thick, tall, lengthen);
            }
            body.gameObject.SetActive(false);
            return body;
        }

        // A thin line of disturbed air left behind whatever carries it.
        TrailRenderer Wake(Transform parent, string name)
        {
            var tail = new GameObject(name).transform; tail.SetParent(parent, false);
            var wake = tail.gameObject.AddComponent<TrailRenderer>();
            wake.sharedMaterial = wakeLine; wake.shadowCastingMode = ShadowCastingMode.Off; wake.receiveShadows = false;
            wake.minVertexDistance = .08f; wake.numCapVertices = 0; wake.autodestruct = false; wake.emitting = false;
            wake.widthCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0));
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(.75f, 0), new GradientAlphaKey(0, 1) });
            wake.colorGradient = fade;
            return wake;
        }

        // Puts a shaft on its way, nock first at `nock`, now or after `delay`.
        Flight Loose(Vector3 nock, Vector3 velocity, float gravity, float ground, float delay, float life, bool storm, float wakeTime = .2f, float wakeWidth = .02f)
        {
            var f = Spare();
            if (f.heat > 0) Douse(f);
            f.velocity = velocity; f.gravity = gravity; f.ground = ground; f.life = life; f.storm = storm; f.age = 0; f.kick = .75f; f.blast = false;
            f.host = null; f.target = null; f.targetGuardian = false; f.strike = 0; f.skull = 0;
            f.from = nock; f.blaze = 0; f.area = 0; f.rain = false; f.warm = 0; f.shed = 1.2f;
            Wear(f, 0);
            f.start = Time.time + delay; f.state = Nocked;
            f.body.SetPositionAndRotation(nock, Quaternion.LookRotation(velocity));
            f.wake.time = wakeTime; f.wake.widthMultiplier = wakeWidth; f.wake.emitting = false;
            f.body.gameObject.SetActive(false);
            if (delay <= 0) Away(f);
            return f;
        }

        static void Away(Flight f)
        {
            f.state = Flying;
            f.body.gameObject.SetActive(true);
            f.wake.Clear(); f.wake.emitting = true;
        }

        void Rest(Flight f)
        {
            f.state = Free;
            if (f.heat > 0 || f.lamp) Douse(f);
            if (!f.body) return;
            f.wake.emitting = false;
            f.body.gameObject.SetActive(false);
        }

        void ClearArrows()
        {
            foreach (var f in flights) Rest(f);
            if (threads != null) foreach (var t in threads) if (t) { t.emitting = false; t.Clear(); }
            pierce = null; stormLead = null; stormSplit = -1; rainLead = null; rainBurst = -1;
            ClearGiant();
            ClearEscorts();
        }

        void Arrows(float now, float dt)
        {
            // The storm's lead bursts into its fan, and the rain's into the rain.
            if (stormSplit >= 0 && now >= stormSplit && stormLead != null) Split(stormLead.body.position);
            if (rainBurst >= 0 && now >= rainBurst && rainLead != null) RainBurst(rainLead.body.position + rainLead.body.forward * rainLead.length);
            dt = Mathf.Min(dt, .05f);
            for (int i = 0; i < flights.Count; i++)
            {
                var f = flights[i];
                if (!f.body) continue;
                switch (f.state)
                {
                    case Nocked: if (now >= f.start) { Away(f); Travel(f, dt); } break;
                    case Flying: Travel(f, dt); break;
                    case Standing: if (now >= f.until) { f.state = Sinking; f.until = now + Sink; } break;
                    case Lodged: Follow(f, now); break;
                    case Sinking:
                        // Worked down into the earth rather than blinking out.
                        float sunk = 1 - (f.until - now) / Sink;
                        if (sunk >= 1) Rest(f);
                        else f.body.position = f.sunk + f.body.forward * (f.length * .78f * sunk * sunk);
                        break;
                }
                if (f.heat > 0 && f.state != Nocked) Blaze(f, now);
            }
            Winding(now);
            Giant(now, dt);
            Escorts(now);
        }

        void Travel(Flight f, float dt)
        {
            f.age += dt;
            Vector3 tip = f.body.position + f.velocity.normalized * f.length;
            f.velocity.y -= f.gravity * dt;
            Vector3 next = tip + f.velocity * dt;
            if (Meet(tip, next, f.ground, f.age > .05f, out var slime, out bool guardian, out Vector3 point, out Vector3 normal))
            {
                // The rain's shaft bursts on whatever it runs into on its way up.
                if (f == rainLead) { RainBurst(point); return; }
                if (slime || guardian) { Home(f, slime, guardian, point); Lodge(f, slime ? slime.transform : Guardian(), point); }
                else Plant(f, point, normal);
                return;
            }
            if (f.age > f.life) { Deliver(f); Rest(f); return; }
            Vector3 way = f.velocity.normalized;
            f.body.SetPositionAndRotation(next - way * f.length, Quaternion.LookRotation(way));
        }

        // The first thing between a and b: a foe, the guardian, the scenery or the ground. Foes are
        // taken as standing columns seen from above, so a shaft coming down meets what is under it.
        bool Meet(Vector3 a, Vector3 b, float ground, bool scenery, out FieldSlime slime, out bool guardian, out Vector3 point, out Vector3 normal)
        {
            slime = null; guardian = false; point = b; normal = Vector3.up;
            float best = float.PositiveInfinity;
            Vector3 step = b - a;
            if (actors != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    var s = actors[i];
                    if (!s || !s.Alive) continue;
                    Vector3 c = s.transform.position;
                    float t = Into(a, step, c, s.AimSize + .25f, c.y + s.Crown + .15f);
                    if (t >= best) continue;
                    best = t; slime = s;
                }
            var g = Guardian != null ? Guardian() : null;
            if (g && g.gameObject.activeInHierarchy)
            {
                Vector3 c = g.position;
                float t = Into(a, step, c, .9f, c.y + 2.8f);
                if (t < best) { best = t; slime = null; guardian = true; }
            }
            if (b.y <= ground + .02f && a.y > b.y)
            {
                float t = Mathf.Clamp01((a.y - ground - .02f) / (a.y - b.y));
                if (t < best) { best = t; slime = null; guardian = false; normal = Vector3.up; }
            }
            if (scenery && Physics.Linecast(a, b, out var wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !wall.rigidbody)
            {
                float t = step.sqrMagnitude > 1e-8f ? wall.distance / step.magnitude : 0;
                if (t < best) { best = t; slime = null; guardian = false; normal = wall.normal; }
            }
            if (float.IsInfinity(best)) return false;
            point = a + step * best;
            return true;
        }

        // Where along the step from a it goes into a standing column round `centre` up to `top`: through
        // its side or down through its top. Infinity if it does not.
        static float Into(Vector3 a, Vector3 step, Vector3 centre, float radius, float top)
        {
            float lo = 0, hi = 1;
            float ox = a.x - centre.x, oz = a.z - centre.z, flat = step.x * step.x + step.z * step.z;
            if (flat > 1e-8f)
            {
                float half = ox * step.x + oz * step.z, rest = ox * ox + oz * oz - radius * radius, room = half * half - flat * rest;
                if (room < 0) return float.PositiveInfinity;
                float root = Mathf.Sqrt(room);
                lo = Mathf.Max(lo, (-half - root) / flat); hi = Mathf.Min(hi, (-half + root) / flat);
            }
            else if (ox * ox + oz * oz > radius * radius) return float.PositiveInfinity;
            float rise = a.y + step.y;
            if (a.y > top) { if (rise >= top) return float.PositiveInfinity; lo = Mathf.Max(lo, (a.y - top) / (a.y - rise)); }
            else if (rise > top) hi = Mathf.Min(hi, (top - a.y) / (rise - a.y));
            return lo <= hi ? lo : float.PositiveInfinity;
        }

        // It stands where it went in, a quarter of it buried, and kicks up the earth. A shaft that came
        // in flat digs its head down as it bites, so it stands up from the ground instead of lying on it.
        void Plant(Flight f, Vector3 point, Vector3 normal)
        {
            if (f == stormLead) Split(f.body.position);
            Vector3 way = f.velocity.normalized, flat = new Vector3(way.x, 0, way.z);
            if (normal.y > .7f && way.y > -.7f && flat.sqrMagnitude > 1e-4f) way = (flat.normalized + Vector3.down).normalized;
            f.body.SetPositionAndRotation(point - way * f.length * .75f, Quaternion.LookRotation(way));
            f.sunk = f.body.position; f.state = Standing; f.until = Time.time + (f.storm ? 1.6f : 2.6f);
            f.wake.emitting = false;
            Cool(f);
            Deliver(f);
            // The piercing shot (1) keeps the landing it had; a burning shaft goes off in a blaze, and one of
            // the rain's leaves the ground round it cracked and glowing.
            if (f.blaze > 0)
            {
                Blast(point, normal.y > .7f ? f.ground : point.y, f.blaze, flat, f.from, f.tint, true, f.rain);
                if (f.area > 0) StormBlast(point, f.area);
                if (f.rain && normal.y > .7f) Cracks(new Vector3(point.x, f.ground, point.z), 5, 1.9f, 1.5f, f.from);
                return;
            }
            if (f.blast) { Burst(point, f.kick); Plume(point, f.kick, 3); }
            Kick(point, f.kick);
            // A shaft that came in at a slant throws the earth on ahead of it.
            float slant = flat.magnitude;
            if (normal.y > .7f && slant > .3f) Spray(point, flat / slant, f.kick * slant);
        }

        // A storm arrow wounds whatever it meets first, once per storm. A rain arrow sent down at a foe
        // brings it that wave's blow; the rest of the rain only shows where it fell.
        void Home(Flight f, FieldSlime slime, bool guardian, Vector3 point)
        {
            if (f == stormLead) Split(f.body.position);
            Cool(f);
            bool dealt = false;
            if (f.strike > 0) dealt = Deliver(f);
            else if (f.storm)
            {
                if (slime && HitSlime != null && stormHit.Add(slime)) dealt = Smite(slime, stormPower, slime == stormSkull ? Bonus(stormPower) : 0, 1);
                else if (guardian && HitGuardian != null && !stormHitGuardian) { stormHitGuardian = true; dealt = SmiteGuardian(stormPower, stormSkullBoss ? Bonus(stormPower) : 0, false, 1) > 0; }
            }
            Thud(point, dealt || f.blast || f.blaze > 0, f.velocity.normalized);
            if (f.blaze > 0)
            {
                Blast(point, f.ground, f.blaze, f.velocity, f.from, f.tint, false, f.rain);
                if (f.area > 0) StormBlast(point, f.area);
            }
            // A rain shaft's own blow carries the hit; a thwock on top of it only made it sound small.
            if (dealt && !(f.rain && f.blaze > 0)) Hear("Smite", point, .85f, 20f);
        }

        // ---------------------------------------------------------------- dust and air

        Piece Haze(Mesh mesh, Vector3 at, Quaternion facing, Vector3 from, Vector3 to, Color colour, float life, float delay = 0, float puff = 1)
        {
            var p = Emit(mesh, at, facing, from, to, colour, life, delay);
            p.r.sharedMaterial = puff > 0 ? cloud : dust; p.puff = puff; p.dull = true;
            // Puffs are fuller in the middle than strips are.
            if (puff > 0) p.soft = .7f;
            if (delay <= 0) Tone(p, 0);
            return p;
        }

        static Color Alpha(Color c, float a) { c.a = a; return c; }

        // Where an arrow goes home: a pale burst gone almost at once, a cloud knocked off the hide, a
        // flat ring of dust thrown out round it and lumps of the cloud flung out. Nothing that shines,
        // and nothing dark.
        void Thud(Vector3 at, bool hard, Vector3 way = default)
        {
            Haze(orb, at, Quaternion.identity, Vector3.one * .15f, Vector3.one * (hard ? 1.45f : .7f), Alpha(Flash, hard ? .9f : .55f), .13f).fade = 2f;
            var p = Haze(orb, at, Quaternion.identity, Vector3.one * .2f, Vector3.one * (hard ? 2.2f : .9f), Alpha(Hide, hard ? .9f : .5f), hard ? .8f : .45f);
            p.velocity = Vector3.up * .6f; p.fade = .9f;
            if (hard)
            {
                Haze(orb, at, Quaternion.identity, new Vector3(.3f, .08f, .3f), new Vector3(2.8f, .28f, 2.8f), Alpha(Hide, .6f), .42f).fade = 1.1f;
                // Lumps of the cloud are flung out of it, so the blow bursts rather than swells.
                for (int i = 0; i < 7; i++)
                {
                    float a = i * .8976f + Random.Range(-.35f, .35f);
                    var out_ = new Vector3(Mathf.Cos(a), Random.Range(.3f, .9f), Mathf.Sin(a)).normalized;
                    var q = Haze(orb, at + out_ * .2f, Quaternion.identity, Vector3.one * .15f, Vector3.one * Random.Range(.6f, .9f), Alpha(Hide, .75f), .6f);
                    q.velocity = out_ * Random.Range(2.6f, 3.8f); q.fade = 1.1f;
                }
            }
        }

        // Where an arrow goes into the ground: a pale cloud of dust and a low skirt of it spreading out.
        // No clods: earth-coloured lumps there only read as specks of dirt.
        void Kick(Vector3 at, float size)
        {
            var p = Haze(orb, at + Vector3.up * size * .2f, Quaternion.identity, new Vector3(size * .4f, size * .25f, size * .4f), new Vector3(size * 2.2f, size * 1.1f, size * 2.2f), Alpha(Chalk, .75f), 1f);
            p.velocity = Vector3.up * .5f; p.fade = 1f;
            Haze(orb, at + Vector3.up * .05f, Quaternion.identity, new Vector3(size * .6f, size * .08f, size * .6f), new Vector3(size * 3.2f, size * .24f, size * 3.2f), Alpha(Chalk, .6f), .6f).fade = 1.1f;
        }

        // The blow of a shaft going into the ground: a pale flash at the head and lumps of earth flung
        // out low round it.
        void Burst(Vector3 at, float size)
        {
            Haze(orb, at + Vector3.up * .1f, Quaternion.identity, Vector3.one * .1f, Vector3.one * 1.5f * size, Alpha(Flash, .95f), .12f).fade = 2f;
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.0472f + Random.Range(-.4f, .4f);
                var way = new Vector3(Mathf.Cos(a), Random.Range(.25f, .6f), Mathf.Sin(a)).normalized;
                var q = Haze(orb, at + way * .15f, Quaternion.identity, Vector3.one * .12f, Vector3.one * Random.Range(.5f, .75f) * size, Alpha(Earth, .85f), .55f);
                q.velocity = way * Random.Range(2.4f, 3.6f) * size; q.fade = 1.1f;
            }
        }

        // A column of earth thrown straight up where a shaft drives in, and clods of it flung out in
        // arcs that come back down.
        void Plume(Vector3 at, float size, int clods)
        {
            var p = Haze(orb, at + Vector3.up * .25f * size, Quaternion.identity, new Vector3(.25f, .35f, .25f) * size, new Vector3(1f, 3f, 1f) * size, Alpha(Earth, .9f), .8f);
            p.velocity = Vector3.up * 2f * size; p.fade = 1.1f;
            Clods(at, clods, 3.4f, 5f, size);
        }

        // Clods of earth flung up and out that fall back under their own weight.
        void Clods(Vector3 at, int count, float slow, float fast, float size)
        {
            for (int i = 0; i < count; i++)
            {
                var way = (Random.insideUnitSphere * .75f + Vector3.up).normalized;
                var c = Haze(orb, at + way * .1f, Quaternion.identity, Vector3.one * .15f * size, Vector3.one * .24f * size, Alpha(Earth, .9f), Random.Range(.7f, .9f));
                c.velocity = way * Random.Range(slow, fast) * Mathf.Sqrt(size); c.gravity = 9.8f; c.fade = .5f; c.soft = .3f;
            }
        }

        // The heaviest blow of a single shaft: a crater's worth of earth. The burning skills throw rocks
        // and embers out of it glowing hot; the piercing shot keeps its clods.
        void Crater(Vector3 at, float size, bool rocks = false)
        {
            Burst(at, size);
            Plume(at, size, rocks ? 0 : 6);
            if (rocks) Rocks(at, 7, 4f, 7.5f, .13f * size);
            Haze(orb, at + Vector3.up * .06f, Quaternion.identity, new Vector3(.5f, .1f, .5f) * size, new Vector3(4.2f, .35f, 4.2f) * size, Alpha(Earth, .8f), .55f).fade = 1.2f;
            if (rocks) Embers(at, 14, 6f, .8f);
        }

        // Earth thrown on ahead, low and long.
        void Spray(Vector3 at, Vector3 way, float size)
        {
            var p = Haze(orb, at + way * size * .4f + Vector3.up * .08f, Quaternion.LookRotation(way), new Vector3(.3f, .12f, .5f) * size, new Vector3(1.1f, .6f, 2.9f) * size, Alpha(Chalk, .65f), .8f);
            p.velocity = way * 3.4f + Vector3.up * .35f; p.fade = 1.1f;
        }

        // A wave of dust thrown out along the ground all round a heavy blow: lumps of it on a circle,
        // running outwards and swelling as they go. Given an archer close by, the side towards them is
        // left out, so the wave never rolls over their eyes.
        void DustRing(Vector3 ground, int count, float speed, float size, float life, Vector3 spare)
        {
            Vector3 toward = spare == Vector3.zero ? Vector3.zero : spare - ground;
            toward.y = 0;
            bool near = toward != Vector3.zero && toward.sqrMagnitude < speed * life * speed * life;
            if (toward != Vector3.zero) toward.Normalize();
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.Range(-.3f, .3f)) * Mathf.PI * 2 / count;
                Vector3 out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                if (near && Vector3.Dot(out_, toward) > .45f) continue;
                var p = Haze(orb, ground + out_ * .8f * size + Vector3.up * .25f * size, Quaternion.LookRotation(out_), new Vector3(.6f, .4f, .5f) * size, new Vector3(2.4f, 1.4f, 1.7f) * size, Alpha(i % 3 == 0 ? Soil : Dirt, .9f), life * Random.Range(.85f, 1.1f));
                p.velocity = out_ * speed * Random.Range(.85f, 1.1f) + Vector3.up * .4f; p.fade = .8f;
            }
        }

        // Sparks struck off where a head drives in hard: short hot streaks that fly out, given a way
        // mostly along it, and fall.
        void Sparks(Vector3 at, int count, float speed, Vector3 lean = default)
        {
            Vector3 bias = lean.sqrMagnitude < 1e-4f ? Vector3.up : (lean.normalized + Vector3.up * .9f).normalized;
            for (int i = 0; i < count; i++)
            {
                var way = (Random.insideUnitSphere * .85f + bias).normalized;
                var p = Emit(needle, at + way * .05f, Quaternion.LookRotation(way), new Vector3(.05f, .05f, .45f), new Vector3(.015f, .015f, .12f), i % 3 == 0 ? Hot : Ember, Random.Range(.3f, .6f));
                p.velocity = way * speed * Random.Range(.5f, 1f); p.gravity = 12f; p.align = true; p.fade = .6f;
            }
        }

        // Bits of a burning blow thrown up glowing hot, tumbling and falling back, gone before they could
        // cool dark; given a way, sprayed on along it.
        void Embers(Vector3 at, int count, float speed, float life, Vector3 lean = default)
        {
            Vector3 bias = lean == Vector3.zero ? Vector3.up : (lean.normalized * 1.4f + Vector3.up * .3f);
            for (int i = 0; i < count; i++)
            {
                var way = (Random.insideUnitSphere * .8f + bias).normalized;
                float size = Random.Range(.035f, .065f);
                var c = Emit(shard, at, Random.rotation, Vector3.one * size, Vector3.one * size * .45f, Color.Lerp(Ember, Hot, Random.value), life * Random.Range(.7f, 1f));
                c.velocity = way * speed * Random.Range(.6f, 1f); c.gravity = 9.8f; c.spin = new Vector3(500, 300, 0); c.fade = .7f;
            }
        }

        // The air the string throws out in front of the bow, and with a heavy shot the shock of it: a
        // flat ring of air that runs ahead and spreads.
        void Breath(Vector3 nock, Vector3 way, float size, bool shock, float delay = 0)
        {
            var p = Haze(orb, nock + way * .4f, Quaternion.identity, Vector3.one * .08f, Vector3.one * size, Air, .34f, delay);
            p.velocity = way * 3f; p.fade = 1.5f;
            if (!shock) return;
            var air = Haze(ring, nock + way * .7f, Quaternion.LookRotation(way) * Quaternion.Euler(90, 0, 0), Vector3.one * .2f, Vector3.one * size * 1.6f, Alpha(Air, .55f), .28f, delay, 0);
            air.velocity = way * 7f; air.fade = 1.2f;
        }

        // The air a shaft tears off the string, drawn out along the way it goes.
        void Jet(Vector3 nock, Vector3 way, float delay, float size)
        {
            var p = Haze(orb, nock + way * .5f, Quaternion.LookRotation(way), new Vector3(.06f, .06f, .25f) * size, new Vector3(.3f, .3f, 1.9f) * size, Alpha(Air, .6f), .26f, delay);
            p.velocity = way * 10f; p.fade = 1.4f;
        }

        // A hard loose blows the dust off the ground in front of the archer.
        void Blow(Vector3 feet, Vector3 way, float size, float delay = 0)
        {
            Vector3 flat = new Vector3(way.x, 0, way.z);
            if (flat.sqrMagnitude < 1e-4f) return;
            flat.Normalize();
            var p = Haze(orb, feet + flat * .9f + Vector3.up * .08f, Quaternion.LookRotation(flat), new Vector3(.6f, .1f, .4f) * size, new Vector3(2.4f, .5f, 2.4f) * size, Alpha(Earth, .6f), .7f, delay);
            p.velocity = flat * 3.5f + Vector3.up * .3f; p.fade = 1.1f;
        }

        // A falling shaft's fire lights the spot it will strike, wider as it comes down (a dark shadow
        // there only looked like a stain).
        void Foreglow(Vector3 ground, float fall, float delay)
        {
            var p = Emit(disc, ground + Vector3.up * Skim, Quaternion.identity, Vector3.one * .1f, Vector3.one * .75f, Alpha(Fire, .4f), fall, delay);
            p.soft = .9f; p.fade = 0;
            // And a hairline closes in on the spot as it comes.
            var mark = Emit(Hair, ground + Vector3.up * (Skim + .02f), Quaternion.identity, Vector3.one * 1.6f, Vector3.one * .42f, Alpha(Gold, .6f), fall, delay);
            mark.soft = .8f; mark.fade = 0;
        }

        // A shaft in a foe sits a little way in and goes where the foe goes.
        void Lodge(Flight f, Transform host, Vector3 point)
        {
            if (!host) { Rest(f); return; }
            Vector3 way = f.velocity.normalized;
            f.body.SetPositionAndRotation(point + way * .3f - way * f.length, Quaternion.LookRotation(way));
            f.host = host; f.hostPoint = host.InverseTransformPoint(f.body.position); f.hostTurn = Quaternion.Inverse(host.rotation) * f.body.rotation;
            f.state = Lodged; f.until = Time.time + 1.4f; f.wake.emitting = false;
        }

        // It falls out when the foe is gone.
        void Follow(Flight f, float now)
        {
            if (!f.host || !f.host.gameObject.activeInHierarchy || now >= f.until) { Rest(f); return; }
            f.body.SetPositionAndRotation(f.host.TransformPoint(f.hostPoint), f.host.rotation * f.hostTurn);
        }

        // Gives the rain's blow a shaft carries to the foe it was sent at. True if it wounded.
        bool Deliver(Flight f)
        {
            if (f.strike <= 0) return false;
            int power = f.strike; f.strike = 0;
            bool dealt = false;
            if (f.target) { if (f.target.Alive && HitSlime != null) dealt = Smite(f.target, power, f.skull, 2); }
            else if (f.targetGuardian && HitGuardian != null) dealt = SmiteGuardian(power, f.skull, false, 2) > 0;
            f.target = null; f.targetGuardian = false; f.skull = 0;
            return dealt;
        }

        // ---------------------------------------------------------------- 1: the piercing shot

        // One heavy shaft loosed hard along the aim, with the wind wound round it and rings of air torn
        // off it as it goes. Flying low, the air it pushes throws the dust under it aside; it goes
        // through everything in its lane, and stands where it runs into the ground or a wall, or dips
        // and plants itself past the end of the lane. The lane and its hits are the wave's.
        public void Pierce(Vector3 feet, Vector3 dir, Vector3 nock, int power)
        {
            dir = dir.sqrMagnitude < .001f ? Vector3.forward : dir.normalized;
            waving = true; waveArcher = true; waveSpeed = PierceSpeed;
            waveGreat = false; waveRange = WaveRange; waveWidth = WaveWidth; waveSize = 1;
            wavePos = nock; waveDir = dir; waveGone = 0; waveTrail = 0;
            wavePower = power; waveHit.Clear(); waveHitGuardian = false;
            // Through whose head it was aimed, and where it left the string (TrailSkills.Head.cs).
            TakeAim(out pierceSkull, out pierceSkullBoss); pierceNock = nock;
            waveBlade.gameObject.SetActive(false); waveCross.gameObject.SetActive(false);
            pierceGround = feet.y; pierceLast = nock; pierceDust = .5f; pierceRing = 2.2f; pierceBeat = 0;
            if (pierce != null && pierce.state == Carried) Rest(pierce);
            pierce = Loose(nock, dir, 0, feet.y, 0, 9, false, .26f, .07f);
            pierce.state = Carried; pierce.kick = 1.3f;
            if (threads == null)
            {
                threads = new TrailRenderer[3];
                for (int k = 0; k < threads.Length; k++) threads[k] = Wake(transform, "Skill • wind " + (k + 1));
            }
            foreach (var t in threads) { t.time = .38f; t.widthMultiplier = .045f; }
            Wind(nock, dir);
            foreach (var t in threads) { t.Clear(); t.emitting = true; }
            Breath(nock, dir, 1.7f, true);
            Jet(nock, dir, 0, 1.4f);
            Blow(feet, dir, 1.2f);
            // The air broken a few strides out, cut fine: hairlines struck across its way one after another,
            // each wider than the last, and thin lines of wind thrown on ahead round the shaft. All of it
            // out past the bow, none of it across the archer's eyes.
            for (int k = 0; k < 3; k++)
                HairBoom(nock + dir * (3.4f + k * 2.4f), dir, .9f + k * .55f, Alpha(Flash, .6f - k * .12f), .22f + k * .04f, .02f + k * .035f);
            WindLines(nock + dir * 3f, dir, 6, .4f, 3.4f, .22f, Alpha(Flash, .6f));
            // Each skill is let go with a sound of its own, bigger from 1 to 4 (Tools/ArcherSfx.js).
            Hear("PierceLoose", nock, .8f, 18f);
        }

        // Two threads of air wound round the shaft, a turn every two and a half metres.
        void Wind(Vector3 nock, Vector3 way)
        {
            Vector3 side = Vector3.Cross(Vector3.up, way);
            side = side.sqrMagnitude < 1e-4f ? Vector3.right : side.normalized;
            Vector3 lift = Vector3.Cross(way, side), middle = nock + way * Shaft * .6f;
            for (int k = 0; k < threads.Length; k++)
            {
                float a = waveGone * 2.5f + k * Mathf.PI * 2 / threads.Length;
                threads[k].transform.position = middle + (side * Mathf.Cos(a) + lift * Mathf.Sin(a)) * .15f;
            }
        }

        void Carry(float step)
        {
            Vector3 at = wavePos; pierceLast = at;
            if (pierce != null && pierce.state == Carried) pierce.body.SetPositionAndRotation(at, Quaternion.LookRotation(waveDir));
            if (threads != null) Wind(at, waveDir);
            // Every stretch of the lane gets its dust, however far the shaft went this frame.
            pierceDust -= step;
            for (int k = 0; pierceDust <= 0 && k < 8; k++)
            {
                LaneDust(at + waveDir * pierceDust);
                pierceDust += .8f;
            }
            if (pierceDust <= 0) pierceDust = .8f;
            // It goes through the air hard enough to leave a ring of it behind every few strides.
            pierceRing -= step;
            if (pierceRing <= 0)
            {
                pierceRing += 1.9f;
                // Arcs of torn air turning round it, one way and then the other, a hairline of light struck
                // inside them and thin lines of air trailing back off it. Smaller close to the bow.
                float open = Mathf.Lerp(.55f, 1f, Mathf.InverseLerp(2f, 9f, waveGone));
                Vector3 broke = at + waveDir * Shaft * .5f;
                Swirl(broke, waveDir, .22f, 1.55f * open, Alpha(Air, .62f), .34f, pierceBeat % 2 == 0 ? 260f : -260f);
                HairBoom(broke, waveDir, 1.05f * open, Alpha(Flash, .5f), .26f, 0, .18f);
                WindLines(broke, -waveDir, 3, .2f, 1.8f * open, .18f, Alpha(Flash, .5f));
                pierceBeat++;
            }
        }

        // The dust under the shaft is thrown forward and out to both sides; only a shaft flying low
        // raises it, and less the higher it goes.
        void LaneDust(Vector3 at)
        {
            float strength = Mathf.Clamp01((3.5f - (at.y - pierceGround)) / 2f);
            if (strength < .05f) return;
            Vector3 flat = new Vector3(waveDir.x, 0, waveDir.z);
            flat = flat.sqrMagnitude < 1e-4f ? Vector3.zero : flat.normalized;
            Vector3 low = new Vector3(at.x, pierceGround + .12f, at.z), side = flat == Vector3.zero ? Vector3.right : Vector3.Cross(Vector3.up, flat);
            float size = Mathf.Lerp(.6f, 1f, strength);
            var p = Haze(orb, low, Quaternion.identity, new Vector3(.4f, .12f, .4f), new Vector3(1.7f, .7f, 1.7f) * size, Alpha(Chalk, .5f * strength), 1f);
            p.velocity = flat * 2.5f + Vector3.up * .5f; p.fade = 1f;
            for (int s = -1; s <= 1; s += 2)
            {
                var q = Haze(orb, low + side * s * .5f, Quaternion.identity, new Vector3(.3f, .1f, .3f), new Vector3(1f, .35f, 1f) * size, Alpha(Chalk, .4f * strength), .7f);
                q.velocity = side * s * 3.2f + Vector3.up * .3f; q.fade = 1f;
            }
            // The air it parts scores the ground under it in a fine wake: two thin lines of pale dust
            // opening out behind it.
            if (flat != Vector3.zero) Vee(low - Vector3.up * .01f, flat, 1.7f * size, 2.6f * size, Alpha(Chalk, .9f * strength), .45f, false);
        }

        // The piercing shot's lane follows the shaft up and down: a foe is in it if it stands within
        // the lane's width and the shaft passes no higher over it than the air it drags reaches.
        bool Pierced(Vector3 from, Vector3 foot, float top, float step, float halfWidth)
        {
            Vector3 flat = new Vector3(waveDir.x, 0, waveDir.z), d = foot - from; d.y = 0;
            float rate = flat.sqrMagnitude, along = rate > 1e-6f ? Vector3.Dot(d, flat) / rate : 0;
            if (along < -halfWidth * .5f || along > step + halfWidth * .5f) return false;
            if ((d - flat * along).sqrMagnitude > halfWidth * halfWidth) return false;
            float height = from.y + waveDir.y * Mathf.Clamp(along, 0, step);
            return height >= foot.y - .6f && height <= top + 1.2f;
        }

        // Whether the head of the piercing shot runs into the ground or a wall as its nock goes from
        // `before` to `after`, how far along that it does and where.
        bool Stopped(Vector3 before, Vector3 after, out float cut, out Vector3 point, out Vector3 normal)
        {
            float head = pierce != null ? pierce.length : Shaft;
            Vector3 a = before + waveDir * head, b = after + waveDir * head;
            cut = 1; normal = Vector3.up; point = b;
            bool hit = false;
            float ground = pierceGround + .02f;
            if (b.y <= ground && a.y > b.y) { cut = Mathf.Clamp01((a.y - ground) / (a.y - b.y)); hit = true; }
            // Clear of the archer's own body before the scenery counts.
            if (waveGone > 1f && Physics.Linecast(a, b, out var wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !wall.rigidbody)
            {
                float t = (b - a).sqrMagnitude > 1e-8f ? wall.distance / (b - a).magnitude : 0;
                if (!hit || t < cut) { cut = t; normal = wall.normal; hit = true; }
            }
            point = a + (b - a) * cut;
            return hit;
        }

        // The piercing shot ran into the ground or a wall before the end of its lane: it stands there,
        // driven in hard (PierceStrike).
        void Smash(Vector3 point, Vector3 normal)
        {
            if (threads != null) foreach (var t in threads) t.emitting = false;
            var f = pierce; pierce = null;
            if (f == null || f.state != Carried) return;
            f.velocity = waveDir * waveSpeed;
            Plant(f, point, normal);
            PierceStrike(point, normal);
        }

        // The piercing shot driven home: a hard white flash, a ring of air slammed out flat round it, pale
        // dust blown up and out and white sparks struck off the head. Nothing brown and no clods: the
        // crater of earth it used to throw up only read as dirt.
        void PierceStrike(Vector3 at, Vector3 normal)
        {
            normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector3.up;
            Quaternion flat = Quaternion.FromToRotation(Vector3.up, normal);
            Haze(orb, at + normal * .1f, Quaternion.identity, Vector3.one * .12f, Vector3.one * 2.4f, Alpha(Flash, .95f), .14f).fade = 2f;
            var shock = Emit(FineRing, at + normal * (normal.y > .7f ? Skim + .01f : .06f), flat, Vector3.one * .3f, Vector3.one * 6.2f, Alpha(Flash, .7f), .32f);
            shock.soft = 1.1f; shock.fade = 1.3f;
            // Cut fine: a hairline racing out past the ring, the face it struck scored in a star of thin
            // white rays, and a crown of thin blades of pale light thrown up out of it.
            Hairline(at, 8.2f, Alpha(Flash, .6f), .42f, .04f, .06f, normal);
            Score(at, 4.4f, Alpha(Flash, .85f), .44f, 0, normal);
            Crown(at, .5f, 2.4f, Alpha(Flash, .9f), .3f, .02f, false, normal);
            var column = Haze(orb, at + normal * .35f, flat, new Vector3(.35f, .45f, .35f), new Vector3(1.4f, 2.8f, 1.4f), Alpha(Chalk, .55f), .7f);
            column.velocity = normal * 2.2f; column.fade = 1.2f;
            Haze(orb, at + normal * .06f, flat, new Vector3(.6f, .12f, .6f), new Vector3(4.4f, .4f, 4.4f), Alpha(Chalk, .5f), .6f).fade = 1.2f;
            Vector3 side = Vector3.Cross(normal, Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up).normalized, other = Vector3.Cross(normal, side);
            for (int i = 0; i < 7; i++)
            {
                float a = i * .8976f + Random.Range(-.3f, .3f);
                Vector3 out_ = (side * Mathf.Cos(a) + other * Mathf.Sin(a) + normal * Random.Range(.25f, .55f)).normalized;
                var q = Haze(orb, at + out_ * .15f, Quaternion.identity, Vector3.one * .12f, Vector3.one * Random.Range(.55f, .8f), Alpha(Chalk, .6f), .5f);
                q.velocity = out_ * Random.Range(2.8f, 4f); q.fade = 1.1f;
            }
            for (int i = 0; i < 14; i++)
            {
                var way = (Random.insideUnitSphere * .85f + normal).normalized;
                var p = Emit(needle, at + way * .05f, Quaternion.LookRotation(way), new Vector3(.04f, .04f, .5f), new Vector3(.012f, .012f, .14f), Flash, Random.Range(.25f, .45f));
                p.velocity = way * Random.Range(6f, 11f); p.gravity = 12f; p.align = true; p.fade = .6f;
            }
        }

        // Where the piercing shot goes through a foe: the blow bursts where the shaft itself goes in, on
        // its own line, and comes out the far side with a ring of air torn off it and the splinters
        // sprayed on ahead.
        void PierceBite(Vector3 at, float reach)
        {
            Vector3 inside = pierceLast + waveDir * Vector3.Dot(at - pierceLast, waveDir);
            Thud(inside - waveDir * reach, true, waveDir);
            Thud(inside + waveDir * reach, false, waveDir);
            var air = Haze(ring, inside + waveDir * reach, Quaternion.LookRotation(waveDir) * Quaternion.Euler(90, 0, 0), Vector3.one * .3f, Vector3.one * 2.2f, Alpha(Air, .6f), .3f, 0, 0);
            air.velocity = waveDir * 6f; air.fade = 1.2f;
            // Cut fine where it comes out: a hairline torn off across its way and thin white lines thrown on
            // ahead of it in a narrow cone.
            HairBoom(inside + waveDir * reach, waveDir, 1.8f, Alpha(Flash, .7f), .24f, 0, .2f);
            Lance(inside + waveDir * reach, waveDir, 7, 2.8f, 15f, Flash, .2f);
        }

        // Past the end of its lane the shaft is let go to dip and plant itself a few strides on.
        void LetFall()
        {
            if (threads != null) foreach (var t in threads) t.emitting = false;
            if (pierce == null || pierce.state != Carried) { pierce = null; return; }
            pierce.state = Flying; pierce.age = .1f; pierce.life = 3; pierce.gravity = 12;
            pierce.velocity = (waveDir * .97f + Vector3.down * .14f) * waveSpeed;
            pierce = null;
        }

        // ---------------------------------------------------------------- 2: the storm

        // One shaft of fire loosed along the aim that flies on alone for nearly half the way, then bursts
        // in a flash into a fan of seven, the lead going on as the middle one. They fly out across 72 degrees and land
        // together in a line of blazes at the aimed spot's distance, the middle one hardest; each throws
        // its blast round it, and a foe takes the storm's blow once, from whichever finds it first.
        // Aimed at something on the ground (a foe, or the earth itself) the fan is sent down onto the
        // ground there, so a miss still lands in the fan instead of sailing on past; aimed up at a wall or
        // the sky the shafts fly the aim's own slope.
        public void Storm(Vector3 feet, Vector3 dir, float reach, Vector3 nock, int power)
        {
            dir = dir.sqrMagnitude < .001f ? Vector3.forward : dir.normalized;
            reach = Mathf.Clamp(reach, 4f, 40f);
            stormAim = nock + dir * reach; stormLow = stormAim.y - feet.y < 2.5f; stormFeet = feet.y;
            stormHit.Clear(); stormHitGuardian = false; stormPower = power; stormFrom = nock;
            TakeAim(out stormSkull, out stormSkullBoss);
            if (stormLead != null && stormLead.state == Flying) Split(stormLead.body.position);
            // It is seen to go on alone a good way before it bursts, and the fan still has room to open
            // out before the aimed spot; never so close that the burst is in the archer's eyes.
            float burst = Mathf.Min(Mathf.Clamp(reach * .45f, 3.2f, 11f), Mathf.Max(2.6f, reach - 2f));
            stormLead = Loose(nock, dir * StormLeadSpeed, 0, feet.y, 0, 3, true, .15f, .02f);
            Kindle(stormLead, .95f, Gold, .2f, .14f, true);
            // It is the arrow drawn on the string, and leaves filled as it was drawn.
            Wear(stormLead, 1, TakeWind(1), 1.4f);
            stormSplit = Time.time + burst / StormLeadSpeed;
            Blow(feet, dir, 1.3f);
            Hear("StormLoose", nock, .85f, 24f);
        }

        // The lead bursts at `at`, the place of its nock end, into the fan. A lead that ran into something
        // before it got so far bursts where it stopped, and its fan goes on from there.
        void Split(Vector3 at)
        {
            var lead = stormLead; stormLead = null; stormSplit = -1;
            if (lead == null) return;
            bool going = lead.state == Flying;
            Vector3 head = at + lead.body.forward * lead.length, way = lead.body.forward;
            for (int i = 0; i < StormArrows; i++)
            {
                int k = i - StormArrows / 2;
                float turn = k * (2 * StormFan / (StormArrows - 1)) + Random.Range(-2f, 2f);
                Vector3 v = Fan(at, turn, 1 + Random.Range(-.05f, .05f));
                // The fan is drawn in light an instant before the shafts fill it: a hairline thrown on
                // ahead along each one's way, the middle one whitest and longest.
                var line = Emit(needle, head, Quaternion.LookRotation(v), new Vector3(.05f, .05f, .5f), new Vector3(.014f, .014f, k == 0 ? 6.5f : 5f), Alpha(k == 0 ? Daylight : Gold, .8f), .2f, Mathf.Abs(k) * .012f);
                line.fade = 1.4f;
                Flight f;
                if (k == 0 && going)
                {
                    f = lead; f.velocity = v; f.gravity = Gravity; f.age = .06f;
                    f.body.rotation = Quaternion.LookRotation(v);
                }
                else
                {
                    // The outer shafts leave a breath after the middle ones, so the fan opens out.
                    f = Loose(at, v, Gravity, stormFeet, Mathf.Abs(k) * .012f, 3, true, .15f, .02f);
                    Kindle(f, k == 0 ? .95f : .75f, Gold, .22f, k == 0 ? .15f : .12f, Mathf.Abs(k) == 3);
                    // Born of the burst, already all changed.
                    Wear(f, 1, 1, 1.15f);
                    f.from = stormFrom;
                }
                f.kick = 1.2f; f.blaze = k == 0 ? 1.7f : 1.25f;
                // The blast round each lands on what is near where it falls; the farther out, the wider
                // the gaps between the shafts and the wider the blast.
                float far = Vector3.Distance(stormFrom, stormAim);
                f.area = Mathf.Min(1.4f + .055f * far, 2.8f) * (k == 0 ? 1.2f : 1f);
            }
            float near = Mathf.Clamp01((Vector3.Distance(head, stormFrom) - 2f) / 8f), glare = Mathf.Lerp(.35f, 1f, near);
            Flare(head, 1.5f * glare, Gold, .1f);
            Star(head, 2.7f * glare, Alpha(Daylight, .9f), .12f);
            // The air broken where it bursts: a ring of light struck across the way, opening out.
            Boom(head + way * .6f, way, 2.1f * glare, Alpha(Daylight, .75f), .16f);
            HairBoom(head + way * 1.1f, way, 3.3f * glare, Alpha(Gold, .6f), .24f, .03f);
            Rays(head, 10, 2.5f, Gold, .18f, way);
            Sparks(head, 16, 10f, way);
            Glow(head, Fire, 3f, 9f, .2f);
            Hear("Split", head, .95f, 30f);
            Jolt(head, .22f);
        }

        // A shaft of the fan from `nock`, turned `turn` degrees across the aim and sent `far` times as far
        // as the aimed spot: onto the ground there, or, aimed high, lifted just enough that the drop on
        // the way brings it back onto the aim's line.
        Vector3 Fan(Vector3 nock, float turn, float far)
        {
            Vector3 d = Quaternion.AngleAxis(turn, Vector3.up) * (stormAim - nock) * far;
            if (stormLow)
            {
                d.y = stormFeet - nock.y;
                float time = Mathf.Max(.08f, new Vector2(d.x, d.z).magnitude / StormSpeed);
                return new Vector3(d.x / time, (d.y + .5f * Gravity * time * time) / time, d.z / time);
            }
            float t = d.magnitude / StormSpeed;
            return d.normalized * StormSpeed + Vector3.up * (.5f * Gravity * t);
        }

        // The blast round a storm shaft where it lands: every foe in it not yet struck by the storm takes
        // its blow, and the guardian too.
        void StormBlast(Vector3 point, float radius)
        {
            if (actors != null && HitSlime != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    var s = actors[i];
                    if (!s || !s.Alive || stormHit.Contains(s)) continue;
                    Vector3 d = s.transform.position - point; d.y = 0;
                    float r = radius + s.HitRadius;
                    if (d.sqrMagnitude > r * r) continue;
                    stormHit.Add(s);
                    Vector3 at = s.transform.position + Vector3.up * s.AimHeight;
                    if (Smite(s, stormPower, s == stormSkull ? Bonus(stormPower) : 0, 1)) { Thud(at, true, d); Hear("Smite", at, .75f, 18f); }
                }
            var g = Guardian != null ? Guardian() : null;
            if (!stormHitGuardian && g && g.gameObject.activeInHierarchy && HitGuardian != null)
            {
                Vector3 d = g.position - point; d.y = 0;
                if (d.sqrMagnitude <= (radius + 1.1f) * (radius + 1.1f)) { stormHitGuardian = true; SmiteGuardian(stormPower, stormSkullBoss ? Bonus(stormPower) : 0, false, 1); }
            }
        }

        // ---------------------------------------------------------------- 3: the rain

        // The shaft of fire drawn on the string goes where it is aimed, as any arrow does, and the eyes stay
        // where the player holds them: aimed high it climbs into a long arch, aimed straight ahead it flies
        // flat and comes down soon, aimed at the ground it comes down sooner still. Where its arch comes down
        // (the first thing it meets: a foe, the guardian, a wall or the ground) is the middle of the circle,
        // and a moment before it gets there it bursts into the rain: shafts of fire stream out of the burst
        // one after another and come down onto the circle on their own arcs, the later ones thrown out
        // flatter, so they land one after another and every one of them in its own blaze; none of them ends
        // it with a bigger one. Each of the three beats of it carries a blow for every foe under the circle
        // as it bursts, on a shaft sent at that foe.
        public void Rain(Vector3 aim, Vector3 feet, Vector3 nock, int power)
        {
            // Never straight up or straight down.
            Vector3 shot = RainLoose(aim, feet, nock, out Vector3 ahead);
            float flight = Arch(nock + shot.normalized * Shaft, shot, RainGravity, feet.y, out Vector3 target);
            // Never on the archer's own feet: the middle is at least a few strides out.
            Vector3 flat = target - feet; flat.y = 0;
            if (Vector3.Dot(flat, ahead) < 3f) target = feet + ahead * 3f;
            target.y = feet.y;
            // One still in the air bursts now, over its own circle.
            if (rainLead != null) RainBurst(rainLead.body.position + rainLead.body.forward * rainLead.length);
            rainGround = feet.y; rainTarget = target; rainFeet = feet; rainAhead = ahead; rainFrom = nock; rainPower = power;
            // The foe whose head its arch comes down through takes the rain's worth over again (TrailSkills.Head.cs).
            TakeAim(out _, out _);
            bool onHead = RainSight(aim, feet, nock, out FieldSlime met, out bool metBoss, out bool metHead) && metHead;
            rainSkull = onHead ? met : null; rainSkullBoss = onHead && metBoss;
            rainLead = Loose(nock, shot, RainGravity, rainGround, 0, flight + 1.5f, false, .25f, .02f);
            Kindle(rainLead, .95f, Gold, .32f, .14f, true);
            // It is the arrow drawn on the string, and goes as the light it was changed into.
            Wear(rainLead, 2, TakeWind(2), 1.4f);
            rainBurst = Time.time + Mathf.Max(RainSoonest, flight - Mathf.Min(RainEarly, flight * .3f));
            Blow(feet, ahead, 1.1f);
            Hear("RainLoose", nock, .9f, 30f);
        }

        // Where a shaft whose point leaves `from` at `velocity` and drops at `gravity` comes down: the
        // first thing it meets on its way, as Travel would find it. Returns how long it is in the air.
        float Arch(Vector3 from, Vector3 velocity, float gravity, float ground, out Vector3 down)
        {
            const float step = 1f / 60f;
            Vector3 at = from;
            for (float t = 0; t < 4f; t += step)
            {
                velocity.y -= gravity * step;
                Vector3 next = at + velocity * step;
                if (Meet(at, next, ground, t > .05f, out _, out _, out Vector3 point, out _))
                {
                    down = point;
                    return t + step * Mathf.Clamp01(Vector3.Distance(at, point) / Mathf.Max(1e-4f, Vector3.Distance(at, next)));
                }
                at = next;
            }
            down = at;
            return 4f;
        }

        // The rain's shaft bursts at `at`: a moment before it comes down, or wherever it ran into something first.
        void RainBurst(Vector3 at)
        {
            var lead = rainLead; rainLead = null; rainBurst = -1;
            if (lead == null) return;
            Rest(lead);
            Vector3 target = rainTarget, feet = rainFeet, ahead = rainAhead;
            float R = MeteorRadius;
            int share = rainPower / RainWaves, last = rainPower - share * (RainWaves - 1);
            // Who is under the circle now: each beat sends a shaft at every one of them.
            var under = new List<FieldSlime>();
            if (actors != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    var s = actors[i];
                    if (!s || !s.Alive) continue;
                    Vector3 off = s.transform.position - target; off.y = 0;
                    float r = R + s.HitRadius;
                    if (off.sqrMagnitude <= r * r) under.Add(s);
                }
            var g = Guardian != null ? Guardian() : null;
            bool boss = false;
            if (g && g.gameObject.activeInHierarchy)
            {
                Vector3 off = g.position - target; off.y = 0;
                boss = off.sqrMagnitude <= (R + 1.1f) * (R + 1.1f);
            }
            int count = Mathf.Max(RainEach, under.Count + (boss ? 1 : 0));
            // Out of the burst one after another, each falling a little longer than the one before it.
            float step = Mathf.Min(RainStep, RainLong / (RainWaves * count)), leave = Mathf.Min(.025f, step * .5f);
            float spin = Random.value * 6.2832f; int n = 0;
            for (int w = 0; w < RainWaves; w++)
            {
                for (int i = 0; i < count; i++, n++)
                {
                    Vector3 spot; FieldSlime aim = null; bool aimBoss = false;
                    if (i < under.Count) { aim = under[i]; spot = aim.transform.position; }
                    else if (boss && i == under.Count) { aimBoss = true; spot = g.position; }
                    else spot = Spot(target, feet, ahead, n, spin, Vector3.Dot(at - feet, ahead) - .5f - 1.5f * Mathf.Max(0, at.y - rainGround));
                    spot.y = feet.y;
                    float delay = n * leave, fall = RainDrop + n * (step - leave);
                    Vector3 start = at + Random.insideUnitSphere * .25f, way = spot - start;
                    var f = Loose(start, way / fall + Vector3.up * (.5f * RainFall * fall), RainFall, rainGround, delay, fall + 1.5f, false, .25f, .02f);
                    f.kick = 1.25f;
                    // Born of the burst, burning and all fire from the first.
                    Kindle(f, .7f, Gold, .3f, .1f, i == 0);
                    Wear(f, 2, 1, 1.25f);
                    f.from = rainFrom; f.warm = 1;
                    f.blaze = 1.5f; f.rain = true;
                    if (aim || aimBoss) { f.target = aim; f.targetGuardian = aimBoss; f.strike = w == RainWaves - 1 ? last : share; }
                    // The first blow it brings the one it was aimed at through the head carries the headshot.
                    if (w == 0 && (aim ? aim == rainSkull : aimBoss && rainSkullBoss)) f.skull = Bonus(rainPower);
                    Foreglow(spot, .45f, delay + fall - .45f);
                }
            }
            // The burst: a star of light, a ring of it opening out flat over the circle, rays and sparks
            // thrown out and down. High up and out in front, its glare is cut down only when it went off
            // close to the archer.
            rainSkull = null; rainSkullBoss = false;
            float near = Mathf.Clamp01((Vector3.Distance(at, rainFrom) - 2f) / 8f), glare = Mathf.Lerp(.4f, 1f, near);
            Vector3 down = (Vector3.down + ahead * .05f).normalized;
            Flare(at, 1.7f * glare, Gold, .12f);
            Boom(at, down, 3.4f * glare, Alpha(Daylight, .7f), .26f);
            // Cut fine: hairlines opening out wide over the circle one after another, a star of thin rays
            // across the flare, and the rim of the circle the rain falls in drawn on the ground in a
            // hairline for as long as it falls.
            HairBoom(at, down, 5.4f * glare, Alpha(Gold, .6f), .36f, .04f);
            HairBoom(at, down, 7.4f * glare, Alpha(Gold, .38f), .46f, .1f);
            Star(at, 3.3f * glare, Alpha(Daylight, .9f), .14f);
            Vector3 rim = new Vector3(target.x, rainGround, target.z);
            var edge = Hairline(rim, R, Alpha(Gold, .5f), RainDrop + n * (step - leave) + .25f, 0, .93f);
            edge.fade = .6f; edge.soft = 1.5f;
            Hairline(rim, R * .96f, Alpha(Daylight, .45f), .45f, .02f).soft = 1.3f;
            Rays(at, 14, 3.2f, Gold, .22f, down);
            Sparks(at, 18, 9f, down);
            Glow(at, Fire, 3f, 10f, .22f);
            Hear("Split", at, .95f, 30f);
            Hear("Blaze", at, .6f, 24f);
            Jolt(at, .18f);
        }

        // A spot in the circle round `centre` for a shaft with no foe to go to, spread round it (the n-th
        // of a sunflower's seeds), never at the archer's feet nor behind them, nor short of `nearest` ahead
        // (so a rain burst low and close does not throw its shafts back towards the archer; one burst
        // high may pour back over the near side of its circle).
        static Vector3 Spot(Vector3 centre, Vector3 feet, Vector3 ahead, int n, float spin, float nearest)
        {
            float least = Mathf.Min(Mathf.Max(1.6f, nearest), Vector3.Dot(centre - feet, ahead));
            for (int tries = 0; tries < 8; tries++, n += 5)
            {
                float r = MeteorRadius * .9f * Mathf.Sqrt((n % 9 + .5f) / 9f), a = n * 2.39996f + spin;
                Vector3 p = centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r, off = p - feet;
                off.y = 0;
                if (Vector3.Dot(off, ahead) >= least && off.sqrMagnitude >= 4f) return p;
            }
            return centre;
        }
    }
}
