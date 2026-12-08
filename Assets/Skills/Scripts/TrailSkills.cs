using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // The three skills as the world sees them: where the light goes, when it lands, and who is under it.
    // Costs and cooldowns live in WarriorRun; this only flies the effects and reports the hits.
    public sealed class TrailSkills : MonoBehaviour
    {
        public const float WaveSpeed = 26f, WaveRange = 20f, WaveWidth = 1.6f;
        public const float NovaRadius = 6.5f;
        public const float MeteorRadius = 4.8f, MeteorFall = 1.05f;

        // Damage goes back to the walker: a slime and the power, or the power against the guardian.
        public System.Func<FieldSlime, int, bool> HitSlime;
        public System.Func<int, int> HitGuardian;
        public System.Func<Transform> Guardian;
        public System.Action<string, Vector3> Sound;
        IReadOnlyList<FieldSlime> actors;

        sealed class Piece
        {
            public Transform t; public MeshRenderer r; public Mesh mesh;
            public float start, life, fade = 1.5f, gravity, soft = 1;
            public Vector3 from, to, velocity, spin; public Color colour;
            public bool busy;
        }
        readonly List<Piece> pieces = new List<Piece>(160);
        Material glow; MaterialPropertyBlock block;
        Mesh ring, thinRing, disc, crescent, beam, orb, shard, arrow;
        // The archer's skills are arrows, each with its own colours: green wind, violet frost, sunset gold.
        static readonly Color Leaf = new Color(.3f, 1f, .45f, 1), Lime = new Color(.85f, 1f, .5f, 1);
        static readonly Color Violet = new Color(.66f, .45f, 1f, 1), Frost = new Color(.5f, .88f, 1f, 1);
        static readonly Color Sun = new Color(1f, .8f, .28f, 1), Rose = new Color(1f, .42f, .6f, 1);
        static readonly float[] RainTicks = { .78f, 1.12f, 1.46f };
        bool waveArcher; Color novaColour = Color.cyan;
        int rainTick = 3; float rainStart; Vector3 rainPos; int rainPower;
        Light flash; float flashStart, flashLife, flashPeak;
        static readonly int Tint = Shader.PropertyToID("_Color"), Soft = Shader.PropertyToID("_Soft");

        // One of each can be in the air at a time; the cooldowns are longer than the flights.
        bool waving; Vector3 wavePos, waveDir; float waveGone, waveTrail; int wavePower; Color waveColour;
        readonly HashSet<FieldSlime> waveHit = new HashSet<FieldSlime>(); bool waveHitGuardian;
        Transform waveBlade, waveCross;
        float novaAt = -1; Vector3 novaPos; int novaPower;
        float meteorAt = -1, meteorCast; Vector3 meteorPos, meteorFrom; int meteorPower; Transform meteorHead; float meteorTrail;

        public void Build(IReadOnlyList<FieldSlime> pool)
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
            arrow = Arrow();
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
            block.SetColor(Tint, c); block.SetFloat(Soft, soft);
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

        // An arrow of light: two crossed silhouettes, tail at the origin, tip one unit along +Z.
        static Mesh Arrow()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            for (int plane = 0; plane < 2; plane++)
            {
                Vector3 side = plane == 0 ? Vector3.right : Vector3.up, z = Vector3.forward;
                System.Action<Vector3, Vector3, Vector3> tri = (a, b, c) =>
                {
                    int k = v.Count; v.Add(a); v.Add(b); v.Add(c);
                    for (int i = 0; i < 3; i++) uv.Add(new Vector2(0, .5f));
                    tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
                };
                // Shaft.
                tri(-side * .014f, side * .014f, side * .014f + z * .8f); tri(-side * .014f, side * .014f + z * .8f, -side * .014f + z * .8f);
                // Head, with swept-back barbs.
                tri(-side * .075f + z * .72f, z * .8f, z); tri(side * .075f + z * .72f, z, z * .8f);
                // Fletching.
                for (int s = -1; s <= 1; s += 2)
                {
                    tri(side * (.014f * s), side * (.07f * s) - z * .04f, side * (.07f * s) + z * .12f);
                    tri(side * (.014f * s), side * (.07f * s) + z * .12f, side * (.014f * s) + z * .2f);
                }
            }
            var mesh = new Mesh { name = "Skill | arrow" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            return mesh;
        }

        // One arrow in flight with its streak of light behind it.
        void Shot(Vector3 at, Vector3 dir, float speed, float size, Color colour, Color tail, float life, float delay = 0)
        {
            var p = Emit(arrow, at, Quaternion.LookRotation(dir), Vector3.one * size, Vector3.one * size, colour, life, delay);
            p.velocity = dir * speed; p.fade = .3f;
            var streak = new Vector3(size * .2f, size * 2.6f, size * .2f);
            var t = Emit(beam, at + dir * size * .5f, Quaternion.FromToRotation(Vector3.up, -dir), streak, streak, tail, life, delay);
            t.velocity = dir * speed; t.fade = .5f;
        }

        static Mesh Shard()
        {
            var p = new[] { Vector3.up * .5f, Vector3.down * .5f, Vector3.left * .5f, Vector3.forward * .5f, Vector3.right * .5f, Vector3.back * .5f };
            int[] t = { 0, 2, 3, 0, 3, 4, 0, 4, 5, 0, 5, 2, 1, 3, 2, 1, 4, 3, 1, 5, 4, 1, 2, 5 };
            var v = new Vector3[t.Length]; var uv = new Vector2[t.Length]; var tris = new int[t.Length];
            for (int i = 0; i < t.Length; i++) { v[i] = p[t[i]]; uv[i] = new Vector2(0, .5f); tris[i] = i; }
            var mesh = new Mesh { name = "Skill | shard", vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------------------------------------------------------- pieces

        Piece Emit(Mesh mesh, Vector3 at, Quaternion facing, Vector3 from, Vector3 to, Color colour, float life, float delay = 0)
        {
            Piece p = null;
            foreach (var old in pieces) if (!old.busy) { p = old; break; }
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
            p.busy = true; p.start = Time.time + delay; p.life = Mathf.Max(.01f, life);
            p.from = from; p.to = to; p.colour = colour; p.velocity = Vector3.zero; p.spin = Vector3.zero;
            p.fade = 1.5f; p.gravity = 0; p.soft = 1;
            p.t.SetPositionAndRotation(at, facing); p.t.localScale = from;
            p.t.gameObject.SetActive(delay <= 0);
            if (delay <= 0) Tone(p, 0);
            return p;
        }

        void Tone(Piece p, float progress)
        {
            var c = p.colour; c.a *= Mathf.Pow(1 - progress, p.fade);
            block.SetColor(Tint, c); block.SetFloat(Soft, p.soft);
            p.r.SetPropertyBlock(block);
        }

        void Glow(Vector3 at, Color colour, float intensity, float range, float life)
        {
            flash.transform.position = at; flash.color = colour; flash.range = range;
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
            wavePower = power; waveColour = archer ? Leaf : Theme(archer); waveHit.Clear(); waveHitGuardian = false;
            var facing = Quaternion.LookRotation(dir);
            waveArcher = archer;
            waveBlade.GetComponent<MeshFilter>().sharedMesh = archer ? arrow : crescent;
            waveCross.GetComponent<MeshFilter>().sharedMesh = archer ? thinRing : crescent;
            if (archer)
            {
                // A great arrow loosed from the bow, wrapped in wind.
                wavePos = feet + Vector3.up * 1.35f + dir * .6f;
                waveBlade.gameObject.SetActive(true); waveCross.gameObject.SetActive(true);
                waveBlade.localScale = Vector3.one * 3.4f; waveCross.localScale = Vector3.one * .9f;
                Paint(waveBlade, new Color(.95f, 1f, .8f, 1)); Paint(waveCross, Lime, .8f);
                for (int i = 0; i < 3; i++)
                    Emit(i == 1 ? ring : thinRing, wavePos + dir * i * .5f, facing * Quaternion.Euler(90, 0, 0), Vector3.one * .3f, Vector3.one * (2.6f - i * .6f), i == 1 ? Lime : Leaf, .4f, i * .05f);
                for (int i = -1; i <= 1; i += 2)
                    Shot(wavePos, (dir + Vector3.Cross(Vector3.up, dir) * i * .07f).normalized, WaveSpeed * .9f, 1.3f, Lime, Leaf, .45f, .06f);
                Shards(wavePos, Leaf, Lime, 10, 5f, .05f, .5f);
                Glow(wavePos, Leaf, 4.5f, 9f, .5f);
                return;
            }
            waveBlade.gameObject.SetActive(true); waveCross.gameObject.SetActive(true);
            waveBlade.localScale = new Vector3(2.5f, 1, 1.9f); waveCross.localScale = new Vector3(2.1f, 1, 1.6f);
            Paint(waveBlade, Pale(archer), .7f); Paint(waveCross, waveColour, .8f);
            // The swing that lets it go.
            Emit(crescent, wavePos - dir * .5f, facing * Quaternion.Euler(0, 0, 28), new Vector3(1.2f, 1, 1.2f), new Vector3(3.6f, 1, 2.2f), waveColour, .3f);
            Emit(ring, feet + Vector3.up * .05f, Quaternion.identity, Vector3.one * .4f, Vector3.one * 3f, waveColour, .4f);
            Glow(wavePos, waveColour, 4.5f, 9f, .5f);
        }

        // A ring of force around the caster.
        public void Nova(Vector3 feet, int power, bool archer)
        {
            if (archer) { Volley(feet, power); return; }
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

        // The archer's ring: two flights of arrows loosed in every direction at once.
        void Volley(Vector3 feet, int power)
        {
            novaAt = Time.time + .14f; novaPos = feet; novaPower = power; novaColour = Violet;
            Vector3 low = feet + Vector3.up * .08f, mid = feet + Vector3.up * 1.25f;
            float speed = NovaRadius / .3f;
            for (int i = 0; i < 28; i++)
            {
                float a = i * Mathf.PI * 2 / 28; bool second = i % 2 == 1;
                var dir = new Vector3(Mathf.Cos(a), second ? .06f : -.03f, Mathf.Sin(a)).normalized;
                Shot(mid + dir * .5f, dir, speed, second ? 1f : 1.25f, second ? Frost : new Color(.92f, .85f, 1f, 1), second ? Frost : Violet, .3f, second ? .08f : 0);
                // Where each one ends, a small bloom of frost.
                var end = mid + dir * (NovaRadius + .4f);
                Emit(thinRing, end, Quaternion.LookRotation(dir) * Quaternion.Euler(90, 0, 0), Vector3.one * .1f, Vector3.one * (second ? .7f : 1f), second ? Frost : Violet, .32f, (second ? .08f : 0) + .28f);
            }
            Emit(thinRing, low, Quaternion.identity, Vector3.one * .5f, Vector3.one * NovaRadius, Violet, .5f);
            Emit(ring, low, Quaternion.identity, Vector3.one * .4f, Vector3.one * NovaRadius * 1.06f, Frost, .6f, .08f);
            Emit(disc, low, Quaternion.identity, Vector3.one * .5f, Vector3.one * NovaRadius * .9f, new Color(Violet.r, Violet.g, Violet.b, .35f), .45f);
            // The bow's release: rings turning round the archer.
            for (int i = 0; i < 3; i++)
            {
                var p = Emit(thinRing, mid, Quaternion.Euler(60 * i + 30, 40 * i, 0), Vector3.one * .4f, Vector3.one * 1.7f, i == 1 ? Frost : Violet, .45f);
                p.spin = new Vector3(0, 0, 500); p.fade = 1f;
            }
            Shards(mid, Violet, Frost, 16, 7f, .06f, .6f);
            Glow(mid, Violet, 6f, 14f, .6f);
        }

        // Arrows sent up come down as rain on a marked place, over about a second, in three waves.
        public void Rain(Vector3 target, Vector3 from, int power)
        {
            target.y = from.y;
            float R = MeteorRadius;
            rainPos = target; rainPower = power; rainTick = 0; rainStart = Time.time;
            Vector3 toward = target - from; toward.y = 0;
            toward = toward.sqrMagnitude < .01f ? Vector3.forward : toward.normalized;
            Vector3 low = target + Vector3.up * .07f;
            // The volley leaves the bow.
            for (int i = 0; i < 6; i++)
            {
                var up = (Vector3.up + toward * .22f + Vector3.Cross(Vector3.up, toward) * (i - 2.5f) * .05f).normalized;
                Shot(from + Vector3.up * 1.4f + toward * .4f, up, 48f, 1.2f, Sun, Rose, .4f, i * .035f);
            }
            Emit(thinRing, from + Vector3.up * 1.4f, Quaternion.identity, Vector3.one * .3f, Vector3.one * 1.8f, Sun, .35f);
            // The mark on the ground.
            Emit(thinRing, low, Quaternion.identity, Vector3.one * R, Vector3.one * R, Rose, 1.7f).fade = .3f;
            Emit(ring, low, Quaternion.identity, Vector3.one * R * 1.5f, Vector3.one * R, Sun, .55f).fade = .3f;
            Emit(disc, low, Quaternion.identity, Vector3.one * .3f, Vector3.one * R, new Color(Rose.r, Rose.g, Rose.b, .32f), 1.7f).fade = .4f;
            // The rain itself, slanting in from behind the archer.
            Vector3 dir = (Vector3.down + toward * .24f).normalized;
            const float speed = 70f, fall = .26f;
            for (int i = 0; i < 42; i++)
            {
                Vector2 c = Random.insideUnitCircle * R * .95f;
                Vector3 ground = target + new Vector3(c.x, 0, c.y);
                float delay = .4f + i / 42f * .9f, landed = delay + fall;
                Color head = i % 3 == 0 ? new Color(1f, .97f, .85f, 1) : Sun, tail = i % 2 == 0 ? Rose : Sun;
                Shot(ground - dir * speed * fall, dir, speed, 1.5f, head, tail, fall, delay);
                Emit(ring, ground + Vector3.up * .05f, Quaternion.identity, Vector3.one * .1f, Vector3.one * 1.1f, tail, .32f, landed);
                Emit(beam, ground, Quaternion.identity, new Vector3(.3f, .2f, .3f), new Vector3(.04f, 2.4f, .04f), new Color(1f, .95f, .8f, 1), .26f, landed);
                // It stays standing in the ground for a moment.
                Emit(arrow, ground - dir * 1.15f, Quaternion.LookRotation(dir), Vector3.one * 1.2f, Vector3.one * 1.2f, new Color(Sun.r, Sun.g, Sun.b, .85f), .75f, landed).fade = 1.2f;
            }
            if (Sound != null) Sound("Arrow", from);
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
                if (d.sqrMagnitude <= (radius + 1.1f) * (radius + 1.1f) && HitGuardian(power) > 0) Bite(g.position + Vector3.up * 1.35f, colour);
            }
        }

        // A column of gold round the player when a level is gained.
        public void LevelUp(Vector3 feet)
        {
            Color gold = new Color(1f, .86f, .35f, 1), pale = new Color(1f, 1f, .8f, 1);
            Vector3 low = feet + Vector3.up * .06f;
            for (int i = 0; i < 4; i++)
            {
                var p = Emit(i % 2 == 0 ? ring : thinRing, low, Quaternion.identity, Vector3.one * 1.6f, Vector3.one * (.9f + i * .15f), i % 2 == 0 ? gold : pale, 1.1f, i * .14f);
                p.velocity = Vector3.up * 2.6f; p.fade = 1f;
            }
            Emit(beam, low, Quaternion.identity, new Vector3(2.2f, .5f, 2.2f), new Vector3(.5f, 9f, .5f), gold, 1f).fade = 1f;
            Emit(ring, low, Quaternion.identity, Vector3.one * .4f, Vector3.one * 4f, pale, .7f);
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI / 5;
                Emit(beam, feet + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.3f, Quaternion.identity, new Vector3(.2f, .2f, .2f), new Vector3(.35f, 3.5f, .35f), i % 2 == 0 ? gold : pale, .8f, .1f + i * .04f).fade = 1.2f;
            }
            Shards(feet + Vector3.up * 1.2f, gold, pale, 18, 6f, .06f, .9f);
            Glow(feet + Vector3.up, gold, 5f, 10f, .9f);
        }

        public void Clear()
        {
            waving = false; novaAt = meteorAt = -1; rainTick = RainTicks.Length;
            if (waveBlade) { waveBlade.gameObject.SetActive(false); waveCross.gameObject.SetActive(false); meteorHead.gameObject.SetActive(false); }
            foreach (var p in pieces) { p.busy = false; if (p.t) p.t.gameObject.SetActive(false); }
            if (flash) flash.enabled = false;
        }

        // ---------------------------------------------------------------- frame

        void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            if (waving) Fly(dt);
            if (novaAt >= 0 && now >= novaAt) { novaAt = -1; if (Sound != null) Sound("Perfect", novaPos); Area(novaPos, NovaRadius, novaPower, novaColour); }
            if (rainTick < RainTicks.Length && now >= rainStart + RainTicks[rainTick])
            {
                // The last wave carries whatever the split left over.
                int share = rainTick == RainTicks.Length - 1 ? rainPower - rainPower / RainTicks.Length * rainTick : rainPower / RainTicks.Length;
                rainTick++;
                if (Sound != null) { Sound("Arrow", rainPos); Sound("Trace", rainPos); }
                Glow(rainPos + Vector3.up, rainTick % 2 == 0 ? Rose : Sun, 5f, 16f, .35f);
                Area(rainPos, MeteorRadius, share, rainTick % 2 == 0 ? Rose : Sun);
            }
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
                if (p.velocity != Vector3.zero || p.gravity != 0)
                {
                    p.velocity.y -= p.gravity * dt;
                    p.t.position += p.velocity * dt;
                }
                if (p.spin != Vector3.zero) p.t.Rotate(p.spin * dt, Space.Self);
                Tone(p, progress);
            }
        }

        void Fly(float dt)
        {
            float step = Mathf.Min(WaveSpeed * dt, WaveRange - waveGone);
            Vector3 before = wavePos;
            wavePos += waveDir * step; waveGone += step;
            var facing = Quaternion.LookRotation(waveDir);
            float wobble = Mathf.Sin(Time.time * 40) * 6;
            if (waveArcher)
            {
                waveBlade.SetPositionAndRotation(wavePos, facing * Quaternion.Euler(0, 0, Time.time * 900));
                waveCross.SetPositionAndRotation(wavePos + waveDir * 2.6f, facing * Quaternion.Euler(90, 0, 0));
            }
            else
            {
                waveBlade.SetPositionAndRotation(wavePos, facing * Quaternion.Euler(0, 0, 12 + wobble));
                waveCross.SetPositionAndRotation(wavePos, facing * Quaternion.Euler(0, 0, 90 + 12));
            }
            flash.transform.position = wavePos;
            waveTrail -= dt;
            if (waveTrail <= 0 && waveArcher)
            {
                // Rings of wind peeling off the shaft, and the light it leaves behind.
                waveTrail = .03f;
                bool odd = Time.frameCount % 2 == 0;
                Emit(thinRing, wavePos + waveDir * 1.2f, facing * Quaternion.Euler(90, 0, 0), Vector3.one * .5f, Vector3.one * (odd ? 2.3f : 1.5f), odd ? Leaf : Lime, .36f).fade = 1.2f;
                Emit(beam, wavePos + waveDir * 3f, Quaternion.FromToRotation(Vector3.up, -waveDir), new Vector3(.55f, 5f, .55f), new Vector3(.05f, 5f, .05f), odd ? Lime : Leaf, .3f);
            }
            else if (waveTrail <= 0)
            {
                waveTrail = .022f;
                Emit(crescent, wavePos, facing * Quaternion.Euler(0, 0, 12), new Vector3(2.4f, 1, 1.8f), new Vector3(1.2f, 1, .5f), waveColour, .28f).fade = 1.2f;
                Emit(disc, new Vector3(wavePos.x, wavePos.y - 1f, wavePos.z), Quaternion.identity, new Vector3(1.4f, 1, 1.4f), new Vector3(.3f, 1, .3f), new Color(waveColour.r, waveColour.g, waveColour.b, .5f), .4f);
            }
            if (actors != null && HitSlime != null)
                for (int i = 0; i < actors.Count; i++)
                {
                    var s = actors[i];
                    if (!s || !s.Alive || waveHit.Contains(s)) continue;
                    if (!Crossed(before, s.transform.position, step, WaveWidth + s.HitRadius)) continue;
                    waveHit.Add(s);
                    Vector3 at = s.transform.position + Vector3.up * s.AimHeight;
                    if (HitSlime(s, wavePower)) { Bite(at, waveColour); if (Sound != null) Sound("Trace", at); }
                }
            var g = Guardian != null ? Guardian() : null;
            if (!waveHitGuardian && g && g.gameObject.activeInHierarchy && HitGuardian != null && Crossed(before, g.position, step, WaveWidth + 1f))
            {
                waveHitGuardian = true;
                if (HitGuardian(wavePower) > 0) { Bite(g.position + Vector3.up * 1.35f, waveColour); if (Sound != null) Sound("Trace", g.position); }
            }
            if (waveGone < WaveRange - .001f) return;
            waving = false;
            waveBlade.gameObject.SetActive(false); waveCross.gameObject.SetActive(false);
            Emit(ring, wavePos, facing * Quaternion.Euler(90, 0, 0), Vector3.one * .5f, Vector3.one * 3.4f, waveColour, .4f);
            Shards(wavePos, waveColour, Color.white, 10, 6f, .07f, .5f);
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
            foreach (var m in new[] { ring, thinRing, disc, crescent, beam, shard, arrow }) if (m) Destroy(m);
        }
    }
}
