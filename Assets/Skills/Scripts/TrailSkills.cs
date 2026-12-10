using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // The four skills as the world sees them: where the light goes, when it lands, and who is under it.
    // Costs and cooldowns live in WarriorRun; this only flies the effects and reports the hits.
    // The archer's skills are real arrows and live in TrailSkills.Archer.cs.
    public sealed partial class TrailSkills : MonoBehaviour
    {
        public const float WaveSpeed = 26f, WaveRange = 20f, WaveWidth = 1.6f;
        // The warrior's ultimate is the same blade, far bigger, and it breaks the guardian.
        public const float GreatSpeed = 30f, GreatRange = 26f, GreatWidth = 3.4f, GreatSize = 2.4f;
        public const float NovaRadius = 6.5f;
        public const float MeteorRadius = 4.8f, MeteorFall = 1.05f;

        // Damage goes back to the walker: a slime and the power, or the power against the guardian.
        public System.Func<FieldSlime, int, bool> HitSlime;
        public System.Func<int, int> HitGuardian;
        // The ultimates' blow on the guardian: whole through armour, and it breaks its stance.
        public System.Func<int, int> Sunder;
        public System.Func<Transform> Guardian;
        public System.Action<string, Vector3> Sound;
        // A placed sound with its own loudness, reach and pitch, so the archer's blasts carry across the field.
        public System.Action<string, Vector3, float, float, float> Loud;
        readonly Dictionary<string, float> heard = new Dictionary<string, float>();
        // A blow felt through the archer's view: where it went off and how hard, 0..1.
        public System.Action<Vector3, float> Shake;
        void Jolt(Vector3 at, float amount) { if (Shake != null) Shake(at, amount); }
        // The archer's sounds. The same one twice in a breath (a fan of shafts going off together) is heard
        // once, and each is pitched a little apart so a run of them does not sound copied.
        void Hear(string key, Vector3 at, float volume, float reach) { Hear(key, at, volume, reach, Random.Range(.94f, 1.06f)); }
        void Hear(string key, Vector3 at, float volume, float reach, float pitch)
        {
            float now = Time.unscaledTime;
            if (heard.TryGetValue(key, out float last) && now - last < .07f) return;
            heard[key] = now;
            if (Loud != null) Loud(key, at, volume, reach, pitch);
            else if (Sound != null) Sound(key, at);
        }
        IReadOnlyList<FieldSlime> actors;

        sealed class Piece
        {
            public Transform t; public MeshRenderer r; public Mesh mesh;
            public float start, life, fade = 1.5f, gravity, soft = 1, puff;
            // A shell of light bright only at its outline (glow), or a solid lump shaded face by face (dust).
            public float rim, lit;
            public Vector3 from, to, velocity, spin; public Color colour;
            public bool busy;
            // Earth, dust or air (TrailSkills.Archer's Haze): the bow of cleansing leaves its colour alone.
            public bool dull;
            // Turned to face the way it flies every frame, so a stretched spark streaks along its path.
            public bool align;
            // Drawn in to the head of the arrow on the string wherever it is now (gatherTo), or to a spot
            // on something that moves (`spot` in the space of `onto`), so as to get there by the end of
            // its life, `stop` short of it.
            public bool home; public float stop; public Transform onto; public Vector3 spot;
        }
        readonly List<Piece> pieces = new List<Piece>(160); int seek;
        Material glow; MaterialPropertyBlock block;
        Mesh ring, thinRing, disc, crescent, beam, orb, shard;
        bool waveArcher; Color novaColour = Color.cyan;
        Light flash; float flashStart, flashLife, flashPeak;
        static readonly int Tint = Shader.PropertyToID("_Color"), Soft = Shader.PropertyToID("_Soft"), PuffId = Shader.PropertyToID("_Puff"),
            RimId = Shader.PropertyToID("_Rim"), LitId = Shader.PropertyToID("_Lit");

        // One of each can be in the air at a time; the cooldowns are longer than the flights.
        bool waving; Vector3 wavePos, waveDir; float waveGone, waveTrail, waveSpeed = WaveSpeed; int wavePower; Color waveColour;
        bool waveGreat; float waveRange = WaveRange, waveWidth = WaveWidth, waveSize = 1;
        readonly HashSet<FieldSlime> waveHit = new HashSet<FieldSlime>(); bool waveHitGuardian;
        Transform waveBlade, waveCross;
        float novaAt = -1; Vector3 novaPos; int novaPower;
        float meteorAt = -1, meteorCast; Vector3 meteorPos, meteorFrom; int meteorPower; Transform meteorHead; float meteorTrail;

        // The arrow is the bow's own, copied for every shaft a skill looses.
        public void Build(IReadOnlyList<FieldSlime> pool, GameObject arrowModel = null)
        {
            actors = pool;
            block = new MaterialPropertyBlock();
            var shader = Resources.Load<Shader>("TrailFX/SkillGlow");
            if (!shader) shader = Resources.Load<Shader>("TrailFX/Sigil");
            glow = new Material(shader) { name = "Skill • glow" };
            ring = Annulus("Skill | ring", .72f, 48);
            thinRing = Annulus("Skill | thin ring", .93f, 56);
            disc = Annulus("Skill | disc", 0f, 40);
            crescent = Crescent();
            beam = Beam();
            shard = Shard();
            PrepareArrows(arrowModel, shader);
            PrepareBlaze(shader);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb = ball.GetComponent<MeshFilter>().sharedMesh;
            Destroy(ball);
            flash = new GameObject("Skill • flash").AddComponent<Light>();
            flash.transform.SetParent(transform, false);
            flash.type = LightType.Point; flash.shadows = LightShadows.None; flash.enabled = false;
            waveBlade = Hold("Skill • wave blade", crescent);
            waveCross = Hold("Skill • wave cross", crescent);
            meteorHead = Hold("Skill • meteor", orb);
        }

        Transform Hold(string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = glow; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            go.SetActive(false);
            return go.transform;
        }

        void Paint(Transform t, Color c, float soft = 1)
        {
            block.SetColor(Tint, Dye(c)); block.SetFloat(Soft, soft); block.SetFloat(RimId, 0); block.SetFloat(LitId, 0);
            t.GetComponent<MeshRenderer>().SetPropertyBlock(block);
        }

        // ---------------------------------------------------------------- meshes

        // Flat in XZ, outer radius 1. v runs 0 at the inner edge to 1 at the outer one;
        // a disc (inner 0) starts at .5 so its middle is the bright part.
        static Mesh Annulus(string name, float inner, int segments)
        {
            var v = new Vector3[(segments + 1) * 2]; var uv = new Vector2[v.Length]; var tris = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2 / segments; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v[i * 2] = d * inner; v[i * 2 + 1] = d;
                uv[i * 2] = new Vector2(i / (float)segments, inner <= 0 ? .5f : 0); uv[i * 2 + 1] = new Vector2(i / (float)segments, 1);
                if (i == segments) break;
                int k = i * 6, b = i * 2;
                tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 3; tris[k + 3] = b; tris[k + 4] = b + 3; tris[k + 5] = b + 2;
            }
            var mesh = new Mesh { name = name, vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // A blade of light in the XZ plane, bulging towards +Z, a little under two metres from tip to tip at scale 1.
        static Mesh Crescent()
        {
            const int n = 28;
            var v = new Vector3[(n + 1) * 2]; var uv = new Vector2[v.Length]; var tris = new int[n * 6];
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, a = Mathf.Lerp(-78, 78, t) * Mathf.Deg2Rad;
                float thick = .34f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * Mathf.PI)), .8f);
                var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                v[i * 2] = d * (1 - thick) - Vector3.forward * .55f; v[i * 2 + 1] = d - Vector3.forward * .55f;
                uv[i * 2] = new Vector2(t, .12f); uv[i * 2 + 1] = new Vector2(t, .8f);
                if (i == n) break;
                int k = i * 6, b = i * 2;
                tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 3; tris[k + 3] = b; tris[k + 4] = b + 3; tris[k + 5] = b + 2;
            }
            var mesh = new Mesh { name = "Skill | crescent", vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Three crossed quads, one unit tall along +Y from the origin and one unit wide. Soft across the width.
        static Mesh Beam()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI / 3; var side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .5f;
                int b = v.Count;
                v.Add(-side); v.Add(side); v.Add(side + Vector3.up); v.Add(-side + Vector3.up);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2); tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }
            var mesh = new Mesh { name = "Skill | beam" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh Shard()
        {
            var p = new[] { Vector3.up * .5f, Vector3.down * .5f, Vector3.left * .5f, Vector3.forward * .5f, Vector3.right * .5f, Vector3.back * .5f };
            int[] t = { 0, 2, 3, 0, 3, 4, 0, 4, 5, 0, 5, 2, 1, 3, 2, 1, 4, 3, 1, 5, 4, 1, 2, 5 };
            var v = new Vector3[t.Length]; var uv = new Vector2[t.Length]; var tris = new int[t.Length];
            for (int i = 0; i < t.Length; i++) { v[i] = p[t[i]]; uv[i] = new Vector2(0, .5f); tris[i] = i; }
            var mesh = new Mesh { name = "Skill | shard", vertices = v, uv = uv, triangles = tris };
            // Flat faces, so a rock is shaded facet by facet; nothing else reads them.
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------------------------------------------------------- pieces

        Piece Emit(Mesh mesh, Vector3 at, Quaternion facing, Vector3 from, Vector3 to, Color colour, float life, float delay = 0)
        {
            // The search for an idle piece starts past the last one taken: a volley asks for hundreds.
            Piece p = null;
            for (int k = 0, n = pieces.Count; k < n; k++)
            {
                var old = pieces[(seek + k) % n];
                if (!old.busy) { p = old; seek = (seek + k + 1) % n; break; }
            }
            if (p == null)
            {
                var go = new GameObject("Skill • light");
                go.transform.SetParent(transform, false);
                p = new Piece { t = go.transform };
                go.AddComponent<MeshFilter>();
                p.r = go.AddComponent<MeshRenderer>();
                p.r.sharedMaterial = glow; p.r.shadowCastingMode = ShadowCastingMode.Off; p.r.receiveShadows = false;
                pieces.Add(p);
            }
            if (p.mesh != mesh) { p.t.GetComponent<MeshFilter>().sharedMesh = mesh; p.mesh = mesh; }
            if (p.r.sharedMaterial != glow) p.r.sharedMaterial = glow;
            p.puff = 0;
            p.busy = true; p.start = Time.time + delay; p.life = Mathf.Max(.01f, life);
            p.from = from; p.to = to; p.colour = colour; p.velocity = Vector3.zero; p.spin = Vector3.zero; p.align = false; p.home = false; p.onto = null;
            p.fade = 1.5f; p.gravity = 0; p.soft = 1; p.rim = 0; p.lit = 0; p.dull = false;
            p.t.SetPositionAndRotation(at, facing); p.t.localScale = from;
            p.t.gameObject.SetActive(delay <= 0);
            if (delay <= 0) Tone(p, 0);
            return p;
        }

        void Tone(Piece p, float progress)
        {
            var c = Dye(p.colour, p.dull); c.a *= Mathf.Pow(1 - progress, p.fade);
            block.SetColor(Tint, c); block.SetFloat(Soft, p.soft); block.SetFloat(PuffId, p.puff); block.SetFloat(RimId, p.rim); block.SetFloat(LitId, p.lit);
            p.r.SetPropertyBlock(block);
        }

        void Glow(Vector3 at, Color colour, float intensity, float range, float life)
        {
            flash.transform.position = at; flash.color = Dye(colour); flash.range = range;
            flashPeak = intensity; flashStart = Time.time; flashLife = life; flash.intensity = intensity; flash.enabled = true;
        }

        void Shards(Vector3 at, Color a, Color b, int count, float speed, float size, float life)
        {
            for (int i = 0; i < count; i++)
            {
                float turn = i * 2.39996f, lift = .25f + .75f * ((i * 7) % 10) / 10f;
                var way = new Vector3(Mathf.Cos(turn) * (1 - lift * .5f), lift, Mathf.Sin(turn) * (1 - lift * .5f)).normalized;
                var p = Emit(shard, at, Random.rotation, new Vector3(size, size * 3.2f, size), Vector3.zero, i % 2 == 0 ? a : b, life * (.7f + .3f * ((i * 3) % 5) / 5f));
                p.velocity = way * speed * (.55f + .45f * ((i * 5) % 7) / 7f); p.gravity = 9f; p.spin = new Vector3(400, 300, 200); p.fade = .6f;
            }
        }

        // The burst where a skill bites something.
        void Bite(Vector3 at, Color colour)
        {
            Emit(orb, at, Quaternion.identity, Vector3.one * .3f, Vector3.one * 1.8f, new Color(1, 1, 1, .5f), .2f).soft = 1.6f;
            Emit(ring, at, Quaternion.identity, Vector3.one * .3f, Vector3.one * 2.6f, colour, .35f);
            Emit(ring, at, Quaternion.Euler(90, Random.value * 180, 0), Vector3.one * .3f, Vector3.one * 2.2f, colour, .3f);
            Shards(at, colour, Color.white, 9, 6f, .07f, .5f);
        }

        // ---------------------------------------------------------------- casts

        static Color Theme(bool archer) { return archer ? new Color(1f, .78f, .25f, 1) : new Color(.2f, 1f, .92f, 1); }
        static Color Pale(bool archer) { return archer ? new Color(1f, .95f, .7f, 1) : new Color(.8f, 1f, 1f, 1); }

        // A blade of light that runs along the ground and cuts through everything in its lane.
        public void Wave(Vector3 feet, Vector3 dir, int power, bool archer)
        {
            dir.y = 0; dir = dir.sqrMagnitude < .001f ? Vector3.forward : dir.normalized;
            waving = true; wavePos = feet + Vector3.up * 1.05f + dir * .9f; waveDir = dir; waveGone = 0; waveTrail = 0;
            wavePower = power; waveColour = Theme(archer); waveHit.Clear(); waveHitGuardian = false;
            var facing = Quaternion.LookRotation(dir);
            waveArcher = false; waveSpeed = WaveSpeed;
            waveGreat = false; waveRange = WaveRange; waveWidth = WaveWidth; waveSize = 1;
            waveBlade.gameObject.SetActive(true); waveCross.gameObject.SetActive(true);
            waveBlade.localScale = new Vector3(2.5f, 1, 1.9f); waveCross.localScale = new Vector3(2.1f, 1, 1.6f);
            Paint(waveBlade, Pale(archer), .7f); Paint(waveCross, waveColour, .8f);
            // The swing that lets it go.
            Emit(crescent, wavePos - dir * .5f, facing * Quaternion.Euler(0, 0, 28), new Vector3(1.2f, 1, 1.2f), new Vector3(3.6f, 1, 2.2f), waveColour, .3f);
            Emit(ring, feet + Vector3.up * .05f, Quaternion.identity, Vector3.one * .4f, Vector3.one * 3f, waveColour, .4f);
            Glow(wavePos, waveColour, 4.5f, 9f, .5f);
        }

        // The warrior's ultimate: a blade of white gold more than twice the size of the star blade,
        // let go from a cross of light on the ground. It cuts through everything in a wide lane and,
        // meeting the guardian, breaks it open.
        public void Judgement(Vector3 feet, Vector3 dir, int power)
        {
            Wave(feet, dir, power, false);
            waveGreat = true; waveSpeed = GreatSpeed; waveRange = GreatRange; waveWidth = GreatWidth; waveSize = GreatSize;
            waveColour = new Color(1f, .86f, .5f, 1);
            wavePos = feet + Vector3.up * 1.6f + waveDir * 1.2f;
            var facing = Quaternion.LookRotation(waveDir);
            waveBlade.localScale = new Vector3(2.5f, 1, 1.9f) * GreatSize; waveCross.localScale = new Vector3(2.1f, 1, 1.6f) * GreatSize;
            Paint(waveBlade, new Color(1f, .98f, .9f, 1), .65f); Paint(waveCross, waveColour, .8f);
            // Two swings crossed, the cross burnt into the ground under them and a pillar of light.
            Emit(crescent, wavePos - waveDir * .5f, facing * Quaternion.Euler(0, 0, 28), new Vector3(2f, 1, 2f), new Vector3(8f, 1, 5f), waveColour, .4f);
            Emit(crescent, wavePos - waveDir * .4f, facing * Quaternion.Euler(0, 0, -28), new Vector3(2f, 1, 2f), new Vector3(8f, 1, 5f), Color.white, .36f);
            Emit(ring, feet + Vector3.up * .05f, Quaternion.identity, Vector3.one * .6f, Vector3.one * 8f, waveColour, .55f);
            Emit(thinRing, feet + Vector3.up * .07f, Quaternion.identity, Vector3.one * .4f, Vector3.one * 11f, Color.white, .7f);
            Emit(beam, feet, Quaternion.identity, new Vector3(1.6f, 9f, 1.6f), new Vector3(.2f, 14f, .2f), waveColour, .5f);
            Shards(wavePos, waveColour, Color.white, 18, 7f, .08f, .6f);
            Glow(wavePos, waveColour, 8f, 16f, .7f);
        }

        // A ring of force around the caster.
        public void Nova(Vector3 feet, int power, bool archer)
        {
            Color main = Theme(archer), pale = Pale(archer);
            novaAt = Time.time + .12f; novaPos = feet; novaPower = power; novaColour = main;
            Vector3 low = feet + Vector3.up * .08f, mid = feet + Vector3.up * 1.0f;
            for (int i = 0; i < 3; i++)
                Emit(i == 1 ? thinRing : ring, low + Vector3.up * i * .03f, Quaternion.identity, Vector3.one * .5f, Vector3.one * NovaRadius * (1 + i * .08f), i == 1 ? pale : main, .55f + i * .1f, i * .07f);
            Emit(disc, low, Quaternion.identity, Vector3.one * .5f, Vector3.one * NovaRadius * .9f, new Color(main.r, main.g, main.b, .45f), .4f);
            // Blades that sweep round as they open out.
            for (int i = 0; i < 6; i++)
            {
                var p = Emit(crescent, mid + Vector3.up * (i % 2 == 0 ? .25f : -.35f), Quaternion.Euler(i % 2 == 0 ? 8 : -8, i * 60, 0), new Vector3(1.2f, 1, 1.2f), new Vector3(NovaRadius * .95f, 1, NovaRadius * .8f), i % 2 == 0 ? pale : main, .5f, i * .015f);
                p.spin = new Vector3(0, 620, 0); p.fade = 1.1f; p.soft = .8f;
            }
            // Pillars of light standing round the rim.
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6;
                var at = feet + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * NovaRadius * .78f;
                Emit(beam, at, Quaternion.identity, new Vector3(.25f, .2f, .25f), new Vector3(.9f, 5.5f + (i % 3), .9f), i % 2 == 0 ? main : pale, .55f, .1f + i * .012f).fade = 1.2f;
            }
            Emit(orb, mid, Quaternion.identity, Vector3.one * .5f, Vector3.one * 3.2f, new Color(main.r, main.g, main.b, .4f), .26f).soft = 1.8f;
            Shards(mid, main, pale, 20, 9f, .08f, .7f);
            Glow(mid, main, 6f, 14f, .6f);
        }

        // A star called down on a place. The ground is marked first; the blow lands MeteorFall seconds later.
        public void Meteor(Vector3 target, Vector3 from, int power)
        {
            target.y = from.y;
            meteorCast = Time.time; meteorAt = Time.time + MeteorFall; meteorPos = target; meteorPower = power; meteorTrail = 0;
            Vector3 back = from - target; back.y = 0;
            back = back.sqrMagnitude < .01f ? Vector3.back : back.normalized;
            meteorFrom = target + back * 9f + Vector3.up * 26f + Vector3.Cross(Vector3.up, back) * 5f;
            Color fire = new Color(1f, .45f, .12f, 1), gold = new Color(1f, .85f, .35f, 1);
            Vector3 low = target + Vector3.up * .07f;
            // The mark: a rim that holds, a floor that fills, and a thread of light from the sky.
            Emit(thinRing, low, Quaternion.identity, Vector3.one * MeteorRadius, Vector3.one * MeteorRadius, fire, MeteorFall + .1f).fade = .25f;
            Emit(ring, low, Quaternion.identity, Vector3.one * MeteorRadius * 1.5f, Vector3.one * MeteorRadius, gold, MeteorFall).fade = .2f;
            Emit(disc, low, Quaternion.identity, Vector3.one * .2f, Vector3.one * MeteorRadius, new Color(1f, .3f, .08f, .55f), MeteorFall + .05f).fade = .3f;
            Emit(beam, low, Quaternion.identity, new Vector3(.12f, 30, .12f), new Vector3(.5f, 30, .5f), gold, MeteorFall).fade = .4f;
            meteorHead.gameObject.SetActive(true); meteorHead.position = meteorFrom; meteorHead.localScale = Vector3.one * 1.5f;
            Paint(meteorHead, new Color(1f, .9f, .6f, 1), .45f);
            if (Sound != null) Sound("Warning", target);
        }

        void Land()
        {
            Color fire = new Color(1f, .42f, .1f, 1), gold = new Color(1f, .88f, .4f, 1), white = new Color(1, 1, 1, 1);
            Vector3 low = meteorPos + Vector3.up * .08f, mid = meteorPos + Vector3.up * 1.1f;
            meteorHead.gameObject.SetActive(false);
            Emit(orb, mid, Quaternion.identity, Vector3.one, Vector3.one * MeteorRadius * 1.5f, new Color(1, .95f, .8f, .45f), .24f).soft = 1.8f;
            Emit(orb, mid, Quaternion.identity, Vector3.one * .6f, Vector3.one * MeteorRadius * 1.5f, new Color(1f, .42f, .1f, .7f), .6f).soft = 1.6f;
            for (int i = 0; i < 4; i++)
                Emit(i % 2 == 0 ? ring : thinRing, low + Vector3.up * i * .04f, Quaternion.identity, Vector3.one * .6f, Vector3.one * MeteorRadius * (1.25f + i * .32f), i % 2 == 0 ? fire : gold, .6f + i * .13f, i * .06f);
            Emit(disc, low, Quaternion.identity, Vector3.one * MeteorRadius * .5f, Vector3.one * MeteorRadius * 1.2f, new Color(1f, .5f, .15f, .8f), .9f).fade = 2f;
            Emit(beam, low, Quaternion.identity, new Vector3(3.2f, 2, 3.2f), new Vector3(.4f, 34, .4f), gold, .55f);
            Emit(beam, low, Quaternion.identity, new Vector3(1.2f, 2, 1.2f), new Vector3(5f, 16, 5f), fire, .45f).fade = 2f;
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI / 5 + .3f;
                var at = meteorPos + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * MeteorRadius * (.45f + .35f * (i % 2));
                Emit(beam, at, Quaternion.Euler(Mathf.Sin(a) * 14, 0, -Mathf.Cos(a) * 14), new Vector3(.3f, .3f, .3f), new Vector3(1.1f, 6f + i % 4 * 1.5f, 1.1f), i % 2 == 0 ? fire : gold, .6f, .05f + i * .02f).fade = 1.3f;
            }
            Shards(mid, fire, gold, 34, 13f, .12f, 1.1f);
            Glow(mid, new Color(1f, .6f, .25f), 9f, 24f, .9f);
            if (Sound != null) { Sound("Pop", meteorPos); Sound("Guard", meteorPos); }
            Area(meteorPos, MeteorRadius, meteorPower, fire);
        }

        // An arrow's hit is a thud of dust and splinters; a spell's is a burst of its light.
        void Area(Vector3 centre, float radius, int power, Color colour)
        {
            if (actors != null && HitSlime != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    var s = actors[i];
                    if (!s || !s.Alive) continue;
                    Vector3 d = s.transform.position - centre; d.y = 0;
                    float reach = radius + s.HitRadius;
                    if (d.sqrMagnitude > reach * reach) continue;
                    Vector3 at = s.transform.position + Vector3.up * s.AimHeight;
                    if (HitSlime(s, power)) Bite(at, colour);
                }
            var g = Guardian != null ? Guardian() : null;
            if (g && g.gameObject.activeInHierarchy && HitGuardian != null)
            {
                Vector3 d = g.position - centre; d.y = 0;
                if (d.sqrMagnitude <= (radius + 1.1f) * (radius + 1.1f) && HitGuardian(power) > 0)
                {
                    Bite(g.position + Vector3.up * 1.35f, colour);
                }
            }
        }

        // A column of gold round the player when a level is gained. It stands round them, never on them:
        // the rings rise only to the waist and the light stands in a circle out of arm's reach, so none of
        // it passes over the eyes. (A beam stood up through the player once whited the whole view out.)
        public void LevelUp(Vector3 feet)
        {
            Color gold = new Color(1f, .86f, .35f, 1), pale = new Color(1f, 1f, .8f, 1);
            Vector3 low = feet + Vector3.up * .06f;
            for (int i = 0; i < 4; i++)
            {
                var p = Emit(i % 2 == 0 ? ring : thinRing, low, Quaternion.identity, Vector3.one * 2.5f, Vector3.one * (2.1f + i * .3f), Alpha(i % 2 == 0 ? gold : pale, .6f), .9f, i * .14f);
                p.velocity = Vector3.up * 1.1f; p.fade = 1.2f;
            }
            Emit(ring, low, Quaternion.identity, Vector3.one * .4f, Vector3.one * 4f, pale, .7f);
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI / 5;
                Emit(beam, feet + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 2f, Quaternion.identity, new Vector3(.2f, .2f, .2f), new Vector3(.3f, 4.5f, .3f), Alpha(i % 2 == 0 ? gold : pale, .65f), .85f, .1f + i * .04f).fade = 1.2f;
            }
            Shards(feet + Vector3.up * .4f, gold, pale, 18, 5f, .06f, .9f);
            Glow(feet + Vector3.up * .5f, gold, 2.4f, 7f, .8f);
        }

        public void Clear()
        {
            waving = false; novaAt = meteorAt = -1;
            if (waveBlade) { waveBlade.gameObject.SetActive(false); waveCross.gameObject.SetActive(false); meteorHead.gameObject.SetActive(false); }
            foreach (var p in pieces) { p.busy = false; if (p.t) p.t.gameObject.SetActive(false); }
            if (flash) flash.enabled = false;
            ClearArrows();
        }

        // ---------------------------------------------------------------- frame

        void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            FindView();
            if (waving) Fly(dt);
            Arrows(now, dt);
            if (novaAt >= 0 && now >= novaAt) { novaAt = -1; if (Sound != null) Sound("Perfect", novaPos); Area(novaPos, NovaRadius, novaPower, novaColour); }
            if (meteorAt >= 0)
            {
                // The star falls faster as it comes: most of the way is covered at the end.
                float t = Mathf.Clamp01((now - meteorCast) / MeteorFall), fall = t * t * t;
                Vector3 at = Vector3.Lerp(meteorFrom, meteorPos + Vector3.up * .9f, fall);
                Vector3 moved = at - meteorHead.position;
                meteorHead.position = at;
                meteorTrail -= dt;
                if (meteorTrail <= 0 && moved.sqrMagnitude > .0004f)
                {
                    meteorTrail = .018f;
                    var along = Quaternion.FromToRotation(Vector3.up, -moved.normalized);
                    Emit(beam, at, along, new Vector3(1.3f, Mathf.Max(1.5f, moved.magnitude * 9), 1.3f), new Vector3(.1f, 1, .1f), new Color(1f, .55f, .15f, 1), .32f);
                    Emit(orb, at, Quaternion.identity, Vector3.one * 1.2f, Vector3.one * .2f, new Color(1f, .8f, .35f, .8f), .25f).soft = .6f;
                }
                if (now >= meteorAt) { meteorAt = -1; Land(); }
            }
            if (flash.enabled)
            {
                float p = (now - flashStart) / flashLife;
                if (p >= 1) flash.enabled = false; else flash.intensity = flashPeak * (1 - p) * (1 - p);
            }
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (!p.busy) continue;
                float progress = (now - p.start) / p.life;
                if (progress < 0) continue;
                if (progress >= 1) { p.busy = false; p.t.gameObject.SetActive(false); continue; }
                if (!p.t.gameObject.activeSelf) p.t.gameObject.SetActive(true);
                float ease = 1 - (1 - progress) * (1 - progress) * (1 - progress);
                p.t.localScale = Vector3.LerpUnclamped(p.from, p.to, ease);
                if (p.home)
                {
                    // The archer may turn while drawing: it goes on to where the arrow's head is now.
                    Vector3 way = (p.onto != null ? p.onto.TransformPoint(p.spot) : gatherTo) - p.t.position; float far = way.magnitude, left = Mathf.Max(dt, p.start + p.life - now);
                    p.velocity = far > 1e-4f ? way * (Mathf.Min(Mathf.Max(0, far - p.stop) / left, HomeFastest) / far) : Vector3.zero;
                }
                if (p.velocity != Vector3.zero || p.gravity != 0)
                {
                    p.velocity.y -= p.gravity * dt;
                    p.t.position += p.velocity * dt;
                }
                if (p.align) { if (p.velocity.sqrMagnitude > 1e-4f) p.t.rotation = Quaternion.LookRotation(p.velocity); }
                else if (p.spin != Vector3.zero) p.t.Rotate(p.spin * dt, Space.Self);
                Tone(p, progress);
            }
        }

        void Fly(float dt)
        {
            float step = Mathf.Min(waveSpeed * dt, waveRange - waveGone);
            Vector3 before = wavePos;
            wavePos += waveDir * step; waveGone += step;
            // The piercing shot ends where its head runs into the ground or a wall.
            bool stopped = false; Vector3 stopPoint = default, stopNormal = Vector3.up;
            if (waveArcher && Stopped(before, wavePos, out float cut, out stopPoint, out stopNormal))
            {
                stopped = true; waveGone -= step * (1 - cut); step *= cut; wavePos = before + waveDir * step;
            }
            var facing = Quaternion.LookRotation(waveDir);
            float wobble = Mathf.Sin(Time.time * 40) * 6;
            if (waveArcher) Carry(step);
            else
            {
                waveBlade.SetPositionAndRotation(wavePos, facing * Quaternion.Euler(0, 0, 12 + wobble));
                waveCross.SetPositionAndRotation(wavePos, facing * Quaternion.Euler(0, 0, 90 + 12));
            }
            flash.transform.position = wavePos;
            waveTrail -= dt;
            if (waveTrail <= 0 && !waveArcher)
            {
                waveTrail = .022f;
                Emit(crescent, wavePos, facing * Quaternion.Euler(0, 0, 12), new Vector3(2.4f, 1, 1.8f) * waveSize, new Vector3(1.2f, 1, .5f) * waveSize, waveColour, .28f).fade = 1.2f;
                Emit(disc, new Vector3(wavePos.x, wavePos.y - 1f * waveSize, wavePos.z), Quaternion.identity, new Vector3(1.4f, 1, 1.4f) * waveSize, new Vector3(.3f, 1, .3f) * waveSize, new Color(waveColour.r, waveColour.g, waveColour.b, .5f), .4f);
                // The great blade scores the ground it passes over.
                if (waveGreat) Emit(beam, new Vector3(wavePos.x, wavePos.y - 1.5f, wavePos.z), facing * Quaternion.Euler(-90, 0, 0), new Vector3(.6f, 1.4f, .6f), new Vector3(.1f, 1.4f, .1f), new Color(1f, .95f, .8f, .7f), .6f);
            }
            if (actors != null && HitSlime != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    var s = actors[i];
                    if (!s || !s.Alive || waveHit.Contains(s)) continue;
                    Vector3 foot = s.transform.position;
                    if (waveArcher ? !Pierced(before, foot, foot.y + s.Crown, step, waveWidth + s.HitRadius) : !Crossed(before, foot, step, waveWidth + s.HitRadius)) continue;
                    waveHit.Add(s);
                    Vector3 at = s.transform.position + Vector3.up * s.AimHeight;
                    if (waveArcher ? Smite(s, wavePower, PierceHead(s, stopped), 0) : HitSlime(s, wavePower)) { WaveBite(at, s.HitRadius); WaveHeard(at); }
                    // The great blade flings what it cuts through on and away from its lane.
                    if (waveGreat && s.Alive)
                    {
                        Vector3 side = Vector3.Cross(Vector3.up, waveDir);
                        float sign = Vector3.Dot(foot - wavePos, side) >= 0 ? 1 : -1;
                        s.Shove((waveDir * .75f + side * sign * .65f).normalized * GiantShove);
                    }
                }
            var g = Guardian != null ? Guardian() : null;
            if (!waveHitGuardian && g && g.gameObject.activeInHierarchy && HitGuardian != null
                && (waveArcher ? Pierced(before, g.position, g.position.y + 2.8f, step, waveWidth + 1f) : Crossed(before, g.position, step, waveWidth + 1f)))
            {
                waveHitGuardian = true;
                int dealt = waveArcher ? SmiteGuardian(wavePower, PierceBossHead(stopped), false, 0) : waveGreat && Sunder != null ? Sunder(wavePower) : HitGuardian(wavePower);
                if (dealt > 0)
                {
                    WaveBite(g.position + Vector3.up * 1.35f, .8f); WaveHeard(g.position + Vector3.up * 1.35f);
                    if (waveGreat) Broken(g.position);
                }
            }
            if (stopped) { waving = false; Smash(stopPoint, stopNormal); return; }
            if (waveGone < waveRange - .001f) return;
            waving = false;
            if (waveArcher) { LetFall(); return; }
            waveBlade.gameObject.SetActive(false); waveCross.gameObject.SetActive(false);
            Emit(ring, wavePos, facing * Quaternion.Euler(90, 0, 0), Vector3.one * .5f * waveSize, Vector3.one * 3.4f * waveSize, waveColour, .4f);
            Shards(wavePos, waveColour, Color.white, waveGreat ? 22 : 10, 6f, .07f, .5f);
        }

        // The great blade breaks the guardian: a cross of light stands on it for a moment.
        void Broken(Vector3 at)
        {
            Emit(beam, at, Quaternion.identity, new Vector3(2.2f, 8f, 2.2f), new Vector3(.2f, 12f, .2f), Color.white, .55f);
            Emit(ring, at + Vector3.up * .06f, Quaternion.identity, Vector3.one * .8f, Vector3.one * 9f, waveColour, .6f);
            Emit(crescent, at + Vector3.up * 1.4f, Quaternion.LookRotation(waveDir) * Quaternion.Euler(0, 0, 90), new Vector3(3f, 1, 3f), new Vector3(6f, 1, 4f), Color.white, .35f);
            Shards(at + Vector3.up * 1.4f, waveColour, Color.white, 24, 9f, .09f, .7f);
            Glow(at + Vector3.up * 1.5f, Color.white, 9f, 14f, .6f);
            if (Sound != null) Sound("Perfect", at);
        }

        // The sound of the wave going through a foe: the warrior's slash, or the piercing shot tearing
        // through it.
        void WaveHeard(Vector3 at)
        {
            if (waveArcher) Hear("PierceHit", at, .85f, 20f);
            else if (Sound != null) Sound("Trace", at);
        }

        // A foe brought down by the archer bursts and slumps; several at once are heard once.
        public void Felled(Vector3 at) { Hear("Fell", at, .8f, 18f); }

        // A blow of the wave on a foe: the warrior's bite, or where the piercing shot goes through.
        void WaveBite(Vector3 at, float reach)
        {
            if (waveArcher) PierceBite(at, reach);
            else Bite(at, waveColour);
        }

        // True if the point lies in the strip the wave swept this frame.
        bool Crossed(Vector3 from, Vector3 point, float step, float halfWidth)
        {
            Vector3 d = point - from; d.y = 0;
            float along = Vector3.Dot(d, waveDir);
            if (along < -halfWidth * .5f || along > step + halfWidth * .5f) return false;
            return (d - waveDir * along).sqrMagnitude <= halfWidth * halfWidth;
        }

        void OnDestroy()
        {
            if (glow) Destroy(glow);
            if (dust) Destroy(dust);
            if (cloud) Destroy(cloud);
            if (wakeLine) Destroy(wakeLine);
            if (streakLine) Destroy(streakLine);
            if (fireLine) Destroy(fireLine);
            // The bow outlives this: its arrow goes back to its own skins before the changed ones go.
            if (windDressed) Undress();
            if (imbuedSkins != null) foreach (var m in imbuedSkins) if (m) Destroy(m);
            foreach (var m in new[] { ring, thinRing, disc, crescent, beam, shard, needle, comet }) if (m) Destroy(m);
        }
    }
}
