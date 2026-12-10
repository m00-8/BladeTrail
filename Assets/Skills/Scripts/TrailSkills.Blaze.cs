using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // The look the archer's 2, 3 and 4 share: real arrows filled with the skill's light as they are drawn
    // (TrailSkills.Windup.cs), that run to a sharp white point at the head and draw a streak of light behind them,
    // and blows that go off in a star of light with sharp rays, sparks and streaks of earth, scorching the
    // ground under them. It is all pointed and drawn out, never a ball. How much of it a skill gets is what
    // sets them apart: the storm's shafts burn small, the rain's arches burn long and each leaves the
    // ground cracked with fire, and the ultimate burns hottest of all.
    // Only what was drawn on the string leaves burning; the rest kindles a couple of metres off it, and a
    // blow close to the archer has its light cut down, so none of it goes off in front of the eyes.
    public sealed partial class TrailSkills
    {
        // Pointed glows along +Z from 0 to 1, soft across: a needle widest in the middle, a comet widest
        // near its front, with a long tail.
        Mesh needle, comet;
        Material streakLine;
        Light[] lamps; Flight[] lampOwners;
        Transform view;
        const float BlazeCool = .3f;
        static readonly Color Gold = new Color(1f, .74f, .32f, 1);

        void PrepareBlaze(Shader glowShader)
        {
            needle = Spindle("Skill | needle", .5f);
            comet = Spindle("Skill | comet", .8f);
            streakLine = new Material(glowShader) { name = "Skill • streak" };
            streakLine.SetFloat(VertexId, 1);
            lamps = new Light[4]; lampOwners = new Flight[lamps.Length];
            for (int i = 0; i < lamps.Length; i++)
            {
                var l = new GameObject("Skill • lamp " + (i + 1)).AddComponent<Light>();
                l.transform.SetParent(transform, false);
                l.type = LightType.Point; l.shadows = LightShadows.None; l.range = 7f; l.enabled = false;
                lamps[i] = l;
            }
        }

        // Three diamonds crossed along +Z, pointed at both ends, `widest` of the way along.
        static Mesh Spindle(string name, float widest)
        {
            var v = new Vector3[12]; var uv = new Vector2[12]; var tris = new int[18];
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI / 3;
                Vector3 side = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * .5f, at = Vector3.forward * widest;
                int b = i * 4, k = i * 6;
                v[b] = Vector3.zero; v[b + 1] = at + side; v[b + 2] = Vector3.forward; v[b + 3] = at - side;
                uv[b] = new Vector2(0, .5f); uv[b + 1] = new Vector2(widest, 1); uv[b + 2] = new Vector2(1, .5f); uv[b + 3] = new Vector2(widest, 0);
                tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 2; tris[k + 3] = b; tris[k + 4] = b + 2; tris[k + 5] = b + 3;
            }
            var mesh = new Mesh { name = name, vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // The eye the light is seen from: the camera the player looks through.
        void FindView()
        {
            var eye = Camera.main;
            if (eye && eye.isActiveAndEnabled) { view = eye.transform; return; }
            if (view && view.gameObject.activeInHierarchy) return;
            foreach (var c in Camera.allCameras) if (c.isActiveAndEnabled && c.targetTexture == null) { view = c.transform; return; }
        }

        // A flat disc turned so its face is to the eye.
        Quaternion ToEye(Vector3 at)
        {
            Vector3 to = view ? view.position - at : Vector3.back;
            if (to.sqrMagnitude < 1e-6f) to = Vector3.back;
            return Quaternion.LookRotation(to) * Quaternion.Euler(90, 0, 0);
        }

        void Shine(Renderer r, Color c, float soft)
        {
            block.SetColor(Tint, c); block.SetFloat(Soft, soft); block.SetFloat(PuffId, 0); block.SetFloat(RimId, 0); block.SetFloat(LitId, 0);
            r.SetPropertyBlock(block);
        }

        // ---------------------------------------------------------------- blazing shafts

        // Sets a shaft burning: `heat` is the size of the blaze at its head, the streak of light it draws
        // lasts `streakTime` and is `streakWidth` across, and a lit one carries a real light that shows on
        // the ground it passes over.
        void Kindle(Flight f, float heat, Color tint, float streakTime, float streakWidth, bool lit)
        {
            if (!f.flame)
            {
                f.flame = Hold("Skill • flame", comet); f.flameR = f.flame.GetComponent<MeshRenderer>();
                f.halo = Hold("Skill • halo", disc); f.haloR = f.halo.GetComponent<MeshRenderer>();
                f.streak = Streak(f.body, Shaft * .9f);
            }
            f.heat = heat; f.tint = tint; f.cooled = -1; f.seed = Random.value * 10;
            f.streak.time = streakTime; f.streak.widthMultiplier = streakWidth; f.streak.Clear(); f.streak.emitting = false;
            Shine(f.streak, tint, 1.1f);
            // Its pale wake is all but lost under the light.
            f.wake.widthMultiplier = .02f; f.wake.time = .15f;
            if (lit) f.lamp = Lamp(f);
        }

        // A streak of light drawn behind whatever carries it, `z` along it (in its own units): white-hot
        // where it leaves the head, burning down through gold to nothing, narrowing as it goes.
        TrailRenderer Streak(Transform parent, float z)
        {
            var tail = new GameObject("Streak").transform; tail.SetParent(parent, false);
            tail.localPosition = new Vector3(0, 0, z);
            var s = tail.gameObject.AddComponent<TrailRenderer>();
            s.sharedMaterial = streakLine; s.shadowCastingMode = ShadowCastingMode.Off; s.receiveShadows = false;
            s.minVertexDistance = .06f; s.numCapVertices = 0; s.autodestruct = false; s.emitting = false;
            s.widthCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(.3f, .65f), new Keyframe(1, 0));
            var burn = new Gradient();
            burn.SetKeys(new[] { new GradientColorKey(new Color(1f, .97f, .88f), 0), new GradientColorKey(new Color(1f, .78f, .42f), .3f), new GradientColorKey(new Color(1f, .42f, .14f), 1) },
                         new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.6f, .3f), new GradientAlphaKey(0, 1) });
            s.colorGradient = burn;
            return s;
        }

        Light Lamp(Flight f)
        {
            for (int i = 0; i < lamps.Length; i++)
                if (lampOwners[i] == null) { lampOwners[i] = f; return lamps[i]; }
            return null;
        }

        // Every frame of a burning shaft: the head kindles off the string, flickers in flight and cools
        // once it has stopped.
        void Blaze(Flight f, float now)
        {
            float hot = f.cooled < 0 ? 1 : 1 - (now - f.cooled) / BlazeCool;
            if (hot <= 0 || !f.body.gameObject.activeInHierarchy) { Douse(f); return; }
            Vector3 fwd = f.body.forward, tip = f.body.position + fwd * f.length;
            float off = Vector3.Distance(tip, f.from);
            float kindle = Mathf.Max(f.warm, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.8f, 2.6f, off)));
            if (f.cooled < 0 && f.state == Flying && kindle > .35f && !f.streak.emitting) f.streak.emitting = true;
            float flicker = 1 + .13f * Mathf.Sin(now * 57f + f.seed) + .08f * Mathf.Sin(now * 31f + f.seed * 3);
            // Any change left runs on in the air, and the fire of the shaft dies down as it cools, until
            // nothing of it is left where it landed.
            if (f.look > 0) Imbue(f.bodyR, f.changed + (1 - f.changed) * Mathf.SmoothStep(0, 1, f.age / ChangeTime), f.glow * hot * flicker, f.look);
            float size = f.heat * kindle * Mathf.Lerp(.35f, 1f, hot) * flicker;
            bool show = size > .01f;
            f.flame.gameObject.SetActive(show); f.halo.gameObject.SetActive(show);
            if (f.lamp)
            {
                // In flight it only warms what it passes over; where it lands it flares up and dies.
                float flare = f.cooled >= 0 ? 5f * f.heat * hot * hot : 0;
                f.lamp.enabled = show || flare > .05f;
                f.lamp.transform.position = f.cooled >= 0 ? tip + Vector3.up * .5f : tip;
                f.lamp.color = f.tint; f.lamp.intensity = 1.1f * size * hot + flare;
                f.lamp.range = 4f + 3f * f.heat + (f.cooled >= 0 ? 5f * hot : 0);
            }
            if (!show) return;
            // Rings of fine light shed off the head as it goes, each left hanging where it was struck.
            if (f.cooled < 0 && f.state == Flying && kindle > .7f)
            {
                f.shed -= f.velocity.magnitude * Time.deltaTime;
                if (f.shed <= 0)
                {
                    f.shed = 2.4f;
                    HairBoom(tip - fwd * .25f, fwd, .42f * f.heat + .1f, Alpha(f.tint, .6f), .24f, 0, .3f);
                }
            }
            // A point of light drawn out along the shaft, narrow, so even seen from behind as it goes it is a
            // sharp point and not a ball of fire.
            float len = 1.05f * size;
            f.flame.SetPositionAndRotation(tip - fwd * len * .82f, f.body.rotation);
            f.flame.localScale = new Vector3(.1f * size, .1f * size, len);
            Shine(f.flameR, Alpha(Color.Lerp(WhiteHot, f.tint, .3f), .95f * hot), .9f);
            f.halo.SetPositionAndRotation(tip, ToEye(tip));
            // The glow stays as small as it was on the string until the shaft is a few metres off.
            f.halo.localScale = Vector3.one * .3f * size * Mathf.Lerp(.4f, 1f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1f, 4f, off)));
            Shine(f.haloR, Alpha(f.tint, .35f * hot), 1.4f);
        }

        // It has stopped: the streak ends and the head begins to cool.
        static void Cool(Flight f)
        {
            if (f.heat <= 0 || f.cooled >= 0) return;
            f.cooled = Time.time;
            if (f.streak) f.streak.emitting = false;
        }

        void Douse(Flight f)
        {
            f.heat = 0;
            // A shaft of fire is gone once it is out: nothing of the real arrow was left in it.
            if (f.look > 0 && f.bodyR) Imbue(f.bodyR, 1, 0, f.look);
            if (f.flame) { f.flame.gameObject.SetActive(false); f.halo.gameObject.SetActive(false); }
            if (f.streak) f.streak.emitting = false;
            if (f.lamp)
            {
                f.lamp.enabled = false;
                for (int i = 0; i < lamps.Length; i++) if (lampOwners[i] == f) lampOwners[i] = null;
                f.lamp = null;
            }
        }

        // ---------------------------------------------------------------- light

        // A soft round glare, face on to the eye.
        Piece Halo(Vector3 at, float size, Color colour, float life, float delay = 0)
        {
            var p = Emit(disc, at, ToEye(at), Vector3.one * size * .35f, Vector3.one * size, colour, life, delay);
            p.soft = 1.4f; p.fade = 1.6f;
            return p;
        }

        // The instant a blazing blow lands: a glare with a hard star of light across it, wider than it is
        // tall, gone in a tenth of a second.
        void Flare(Vector3 at, float size, Color colour, float life = .12f)
        {
            Halo(at, size * .8f, Alpha(colour, .75f), life * 1.5f);
            Halo(at, size * .3f, Alpha(WhiteHot, 1f), life);
            Vector3 to = view ? view.position - at : Vector3.back;
            to = to.sqrMagnitude < 1e-6f ? Vector3.back : to.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, to);
            right = right.sqrMagnitude < 1e-4f ? Vector3.right : right.normalized;
            Vector3 up = Vector3.Cross(to, right);
            for (int s = -1; s <= 1; s += 2)
            {
                Emit(needle, at, Quaternion.LookRotation(right * s, to), new Vector3(.07f, .07f, .4f) * size, new Vector3(.025f, .025f, 2.8f) * size, colour, life).fade = 1.3f;
                Emit(needle, at, Quaternion.LookRotation(up * s, to), new Vector3(.06f, .06f, .25f) * size, new Vector3(.02f, .02f, 1.1f) * size, colour, life * .8f).fade = 1.3f;
            }
        }

        // Rays of light thrown out of a blow, most of them up and out, or on along `lean`.
        void Rays(Vector3 at, int count, float length, Color colour, float life, Vector3 lean = default)
        {
            Vector3 bias = lean.sqrMagnitude < 1e-4f ? Vector3.up * .5f : lean.normalized * .55f + Vector3.up * .35f;
            float w = .05f * Mathf.Sqrt(length);
            for (int i = 0; i < count; i++)
            {
                float turn = i * 2.39996f + Random.Range(-.25f, .25f);
                Vector3 way = (new Vector3(Mathf.Cos(turn), Random.Range(-.05f, .6f), Mathf.Sin(turn)) + bias).normalized;
                if (way.y < .08f) way = (way + Vector3.up * .25f).normalized;
                float len = length * Random.Range(.6f, 1f);
                var p = Emit(needle, at, Quaternion.LookRotation(way), new Vector3(w, w, len * .12f), new Vector3(w * .3f, w * .3f, len), colour, life * Random.Range(.75f, 1f));
                p.fade = 1.2f; p.velocity = way * len * 1.1f;
            }
        }

        // A shaft of light standing up off a blow, narrowing as it climbs.
        void Pillar(Vector3 ground, float height, float width, Color colour, float life)
        {
            Emit(beam, ground, Quaternion.identity, new Vector3(width, height * .5f, width), new Vector3(width * .12f, height, width * .12f), colour, life).fade = 1.3f;
            Emit(beam, ground, Quaternion.identity, new Vector3(width * .4f, height * .6f, width * .4f), new Vector3(width * .05f, height * 1.2f, width * .05f), Alpha(WhiteHot, 1f), life * .7f).fade = 1.3f;
        }

        // Cracks of fire run out across the ground from a heavy blow and glow on after it. Given the
        // archer close by, none runs at their feet.
        void Cracks(Vector3 ground, int count, float reach, float life, Vector3 spare = default)
        {
            Vector3 toward = spare - ground; toward.y = 0;
            bool near = spare != Vector3.zero && toward.sqrMagnitude < reach * reach * 1.5f;
            toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.Range(-.35f, .35f)) * Mathf.PI * 2 / count;
                Vector3 way = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                if (near && Vector3.Dot(way, toward) > .6f) continue;
                float len = reach * Random.Range(.55f, 1f), d = i * .012f;
                Vector3 low = ground + Vector3.up * Skim;
                var c = Emit(needle, low + way * .25f, Quaternion.LookRotation(way), new Vector3(.1f, .01f, len * .2f), new Vector3(.16f, .01f, len), Alpha(Ember, .95f), life, d);
                c.fade = .9f; c.soft = .8f;
                // A branch off it, part way along.
                Vector3 fork = Quaternion.AngleAxis(Random.Range(25f, 40f) * (i % 2 == 0 ? 1 : -1), Vector3.up) * way;
                var b = Emit(needle, low + way * (.25f + len * Random.Range(.35f, .6f)), Quaternion.LookRotation(fork), new Vector3(.07f, .01f, len * .1f), new Vector3(.1f, .01f, len * .4f), Alpha(Ember, .85f), life * .85f, d + .03f);
                b.fade = .9f; b.soft = .8f;
            }
        }

        // The ground under a blazing blow glowing for a moment, then cooling away (a dark scar left on the
        // grass only looked like a stain).
        void Scorch(Vector3 ground, float size, float life)
        {
            var m = Emit(disc, ground + Vector3.up * Skim, Quaternion.identity, Vector3.one * size * .3f, Vector3.one * size, Alpha(Ember, .85f), life);
            m.soft = .9f; m.fade = 1.1f;
        }

        // Earth thrown out of a blow in streaks, each drawn out along the way it flies.
        void Jets(Vector3 ground, int count, float speed, float size, Vector3 lean = default)
        {
            Vector3 push = lean.sqrMagnitude < 1e-4f ? Vector3.zero : new Vector3(lean.x, 0, lean.z).normalized * .5f;
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f + Random.Range(-.3f, .3f);
                Vector3 way = (new Vector3(Mathf.Cos(a) * .6f, Random.Range(.8f, 1.4f), Mathf.Sin(a) * .6f) + push).normalized;
                var p = Haze(needle, ground + way * .2f, Quaternion.LookRotation(way), new Vector3(.14f, .14f, .4f) * size, new Vector3(.24f, .24f, 1.4f) * size, Alpha(i % 3 == 0 ? Soil : Dirt, .92f), Random.Range(.55f, .8f), 0, 0);
                p.velocity = way * speed * Random.Range(.7f, 1.1f); p.gravity = 14f; p.align = true; p.fade = .8f;
            }
        }

        // A ring of light racing out over the ground from a blow: thin, hard-edged, gone as it spreads.
        Piece Shockwave(Vector3 ground, float radius, Color colour, float life, float delay = 0)
        {
            var p = Emit(FineRing, ground + Vector3.up * (Skim + .01f), Quaternion.identity, Vector3.one * radius * .08f, Vector3.one * radius, colour, life, delay);
            // A wide ring is drawn sharper across its width, so it stays a line however far it runs.
            p.soft = Mathf.Lerp(.7f, 2.4f, Mathf.InverseLerp(3f, 16f, radius)); p.fade = 1.3f;
            return p;
        }

        // A ring of light struck across the way a shaft goes, where it breaks through the air or a foe.
        Piece Boom(Vector3 at, Vector3 way, float radius, Color colour, float life, float delay = 0)
        {
            var p = Emit(FineRing, at, Quaternion.LookRotation(way) * Quaternion.Euler(90, 0, 0), Vector3.one * radius * .15f, Vector3.one * radius, colour, life, delay);
            p.soft = Mathf.Lerp(.7f, 2f, Mathf.InverseLerp(2.5f, 8f, radius)); p.fade = 1.3f;
            return p;
        }

        // The edge of a blast: a shell of light swelling out, bright at its outline and clear inside, so
        // what it hit stays in sight through it. `squat` below 1 flattens it into a dome on the ground.
        Piece Shell(Vector3 at, float radius, float squat, Color colour, float life, float delay = 0)
        {
            Vector3 shape = new Vector3(2f, 2f * squat, 2f);
            var p = Emit(orb, at, Quaternion.identity, shape * radius * .12f, shape * radius, colour, life, delay);
            p.rim = 1; p.soft = 1.2f; p.fade = 1.4f;
            if (delay <= 0) Tone(p, 0);
            return p;
        }

        // Tongues of fire thrown up out of a blow: pointed, licking up and out, and gone.
        void Tongues(Vector3 ground, int count, float height, float life, Vector3 lean = default)
        {
            Vector3 push = lean.sqrMagnitude < 1e-4f ? Vector3.zero : new Vector3(lean.x, 0, lean.z).normalized * .35f;
            float wide = .1f + .07f * height;
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f + Random.Range(-.4f, .4f), tall = height * Random.Range(.65f, 1f);
                Vector3 up = (new Vector3(Mathf.Cos(a) * .45f, 1.25f, Mathf.Sin(a) * .45f) + push).normalized;
                var t = Emit(needle, ground + Vector3.up * .1f, Quaternion.LookRotation(up), new Vector3(wide * 1.6f, wide * 1.6f, tall * .2f), new Vector3(wide * .4f, wide * .4f, tall), i % 2 == 0 ? Ember : Gold, life * Random.Range(.75f, 1f), i * .012f);
                t.velocity = up * tall * .8f; t.fade = 1.1f;
            }
        }

        // Rocks broken out of the ground glowing hot: hard-edged lumps tumbling as they fly and falling
        // back under their own weight, gone before they could cool dark (brown rocks read as dirt).
        // Never a soft ball.
        void Rocks(Vector3 at, int count, float slow, float fast, float size, float lift = 1)
        {
            for (int i = 0; i < count; i++)
            {
                var way = (Random.insideUnitSphere * .8f + Vector3.up * lift).normalized;
                Vector3 shape = new Vector3(Random.Range(.8f, 1.2f), Random.Range(.55f, .8f), Random.Range(.7f, 1f)) * size * Random.Range(.6f, 1.25f);
                var r = Emit(shard, at + way * .15f + Vector3.up * .05f, Random.rotation, shape, shape * .6f, Color.Lerp(Ember, Hot, Random.value * .7f), Random.Range(.75f, 1.05f));
                r.velocity = way * Random.Range(slow, fast); r.gravity = 14f; r.fade = .6f;
                r.spin = new Vector3(Random.Range(-380f, 380f), Random.Range(-260f, 260f), Random.Range(-200f, 200f));
                Tone(r, 0);
            }
        }

        // A blazing shaft's blow, `size` 1 for one of the storm's side shafts: a star of light with a
        // glare of fire round it, rays and sparks, a ring of light run out over the ground and, in the
        // ground, tongues of fire, a column of earth, rocks and streaks of earth flung out and the ground
        // scorched. The heaviest light up what is round them. Close to the archer the light is cut down.
        static readonly string[] RainHits = { "RainHit1", "RainHit2", "RainHit3" };
        int rainHitLast;
        void Blast(Vector3 point, float ground, float size, Vector3 lean, Vector3 from, Color tint, bool earth, bool rain = false)
        {
            Vector3 g = new Vector3(point.x, ground, point.z);
            float near = Mathf.Clamp01((Vector3.Distance(point, from) - 2f) / 8f), glare = Mathf.Lerp(.35f, 1f, near);
            Flare(point + Vector3.up * .15f, 1.45f * size * glare, tint);
            Halo(point + Vector3.up * .35f, 1.2f * size * glare, Alpha(Fire, .42f), .22f);
            Rays(point, Mathf.RoundToInt(6 + 4 * size), 2.5f * size, tint, .28f, lean);
            Sparks(point, Mathf.RoundToInt(8 + 7 * size), 6f + 3f * size, lean);
            float spread = Mathf.Lerp(.6f, 1f, near);
            Shockwave(g, (1.3f + 1.9f * size) * spread, Alpha(Gold, .8f), .3f);
            // Cut fine round it: a hairline racing out past the ring, the ground scored in a star of thin
            // rays, a star of fine rays across the flare and, out of the earth, a crown of blades of light.
            Hairline(g, (1.7f + 2.2f * size) * spread, Alpha(Daylight, .7f), .36f, .04f);
            Score(g, (1.3f + 1.5f * size) * spread, Alpha(tint, .9f), .45f);
            Star(point + Vector3.up * .15f, 2.1f * size * glare, Alpha(Daylight, .9f), .13f);
            if (earth) Crown(g, .42f * size, 2.1f * size * spread, Alpha(Color.Lerp(tint, Daylight, .45f), .95f), .3f, .02f);
            // A rain shaft comes down heavy into the earth: one of three, never the one just heard, so a
            // volley never repeats itself.
            if (rain) { rainHitLast = (rainHitLast + Random.Range(1, 3)) % 3; Hear(RainHits[rainHitLast], point, Mathf.Clamp01(.6f + .25f * size), 26f + 8f * size); }
            else Hear("Blast", point, Mathf.Clamp01(.5f + .25f * size), 24f + 8f * size);
            Jolt(point, .14f + .1f * size);
            if (size >= 1.2f) Glow(point + Vector3.up * .6f, Fire, 2.4f * size, 6f + 2.5f * size, .28f);
            if (!earth) return;
            Tongues(g, Mathf.RoundToInt(2 + 1.5f * size), 1.5f * size, .32f, lean);
            Plume(g, size * .75f, 0);
            Rocks(g, Mathf.RoundToInt(2 + 2 * size), 3.5f, 6f, .1f * size);
            Jets(g, Mathf.RoundToInt(2 + 2 * size), 6f * size, .8f * size, lean);
            Scorch(g, .9f * size, 1.3f);
        }
    }
}
