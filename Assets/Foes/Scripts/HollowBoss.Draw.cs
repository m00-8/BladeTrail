using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // What the queen's court shows: the star's lines and points as they are lit, the fires in the
    // braziers beside each point, the ward, and everything her patterns put on the floor. A pattern marks
    // its ground first with a sign (HollowSign.shader): a frame, a hairline and a row of teeth that hold
    // their width whatever the sign's shape, and a floor that fills as the blow comes. Then it lands:
    // thorns out of the kit the builder made (FoeBuilder.Court.cs), a sheet of fire (HollowFlame.shader),
    // a fang of crystal, an edge of wind. The bursts are TrailSkills.Hollow.cs.
    public sealed partial class HollowBoss
    {
        public const float SignLift = .13f;
        static readonly Color Blood = new Color(1f, .14f, .15f, 1), Rose = new Color(1f, .3f, .42f, 1), Blush = new Color(1f, .8f, .78f, 1), Pale = new Color(1f, .95f, .8f, 1);
        static readonly int ColorId = Shader.PropertyToID("_Color"), FillId = Shader.PropertyToID("_Fill"), SizeId = Shader.PropertyToID("_Size"),
            PolarId = Shader.PropertyToID("_Polar"), SidesId = Shader.PropertyToID("_Sides"), PowerId = Shader.PropertyToID("_Power"),
            CoreId = Shader.PropertyToID("_Core"), SeedId = Shader.PropertyToID("_Seed"), RoundId = Shader.PropertyToID("_Round"),
            SoftId = Shader.PropertyToID("_Soft"), RimId = Shader.PropertyToID("_Rim");

        sealed class Part
        {
            public Transform t; public MeshRenderer r; public int key; public bool busy;
            // A sign's size in metres and its kind; a fire's length and height.
            public Vector4 size; public float polar, sides;
        }
        readonly List<Part> parts = new List<Part>(128);
        // Signs a pattern is holding itself, to be taken away if it is broken off.
        readonly List<Part> loose = new List<Part>(8);
        Transform root; MaterialPropertyBlock block;
        Material signLook, fireLook, glowLook;
        Mesh quad, disc, fan, ribbon, column, strip, ringMesh, arcFlat, arcWall, arcWake, beam, orb, needle;
        readonly List<Transform> kitProps = new List<Transform>(4);
        const int SignQuad = 0, SignDisc = 1, SignFan = 2, FireRibbon = 3, FireColumn = 4, GlowStrip = 5, GlowRing = 6, GlowArc = 7, GlowArcWall = 8, GlowBeam = 9, GlowOrb = 10, GlowNeedle = 11, GlowArcWake = 12, KitFirst = 100;
        const int ThornKinds = 3, FangProp = 3;
        Light[] lamps; bool[] lampTaken;

        // The court itself.
        readonly float[] strokeLitAt = { -1, -1, -1, -1, -1 }, tipLitAt = { -1, -1, -1, -1, -1 }, doomLitAt = { -1, -1, -1, -1, -1 }, flameNow = new float[5];
        float doomRingAt = -1, sealWant = 1, sealNow = 1;
        readonly Part[] strokes = new Part[5], tipRings = new Part[5], tipSigns = new Part[5], flames = new Part[10];
        readonly Light[] tipLamps = new Light[5];
        readonly GameObject[] chains = new GameObject[5];
        Part dart, guide, doomRing;
        int wardTip = -1; float wardAt; Part wardSign, wardDome, wardBeam; readonly Part[] wardBars = new Part[10]; Light wardLamp;
        float StrokeLength => 2 * HuntMap.StarRadius * Mathf.Sin(Mathf.PI * 2 / 5);

        // Where the brazier on one side of a point of the star stands: out beyond it and off to the side,
        // so whoever stands on the point has the fires either side of them and not in their face.
        public static Vector3 Brazier(int tip, int side)
        {
            Vector3 way = HuntMap.StarWay(tip), across = new Vector3(-way.z, 0, way.x);
            return HuntMap.Hollow + way * (HuntMap.StarRadius + 1.55f) + across * (side * 1.6f);
        }
        public const float BrazierTall = 1.05f;

        void PrepareDraw()
        {
            block = new MaterialPropertyBlock();
            root = new GameObject("Hollow court").transform;
            root.SetParent(transform, false);
            var sign = Resources.Load<Shader>(HuntGround.ResourcePath + "HollowSign");
            var fire = Resources.Load<Shader>(HuntGround.ResourcePath + "HollowFlame");
            var glow = Resources.Load<Shader>("TrailFX/SkillGlow");
            if (!glow) glow = Shader.Find("Sprites/Default");
            signLook = new Material(sign ? sign : glow) { name = "Hollow sign" };
            fireLook = new Material(fire ? fire : glow) { name = "Hollow fire" };
            glowLook = new Material(glow) { name = "Hollow glow" };
            glowLook.SetFloat("_Vertex", 1);
            quad = Quad(); disc = Polar("Hollow | disc", 180, 72); fan = Polar("Hollow | fan", EdgeHalf, 14);
            ribbon = Ribbon(); column = Column(); strip = Strip(); ringMesh = Ring(.9f, 72);
            arcFlat = Arc("Hollow | edge", EdgeHalf, .962f, false, 20); arcWall = Arc("Hollow | edge wall", EdgeHalf, 1, true, 20);
            arcWake = Arc("Hollow | edge wake", EdgeHalf, .84f, false, 20, .5f);
            beam = Beam(); needle = Needle();
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb = ball.GetComponent<MeshFilter>().sharedMesh;
            Destroy(ball);
            var kit = Resources.Load<GameObject>(HuntGround.ResourcePath + "HollowKit");
            foreach (string name in new[] { "Thorn0", "Thorn1", "Thorn2", "Fang" }) kitProps.Add(kit ? kit.transform.Find(name) : null);
            lamps = new Light[8]; lampTaken = new bool[lamps.Length];
            for (int i = 0; i < lamps.Length; i++) lamps[i] = Lamp("Hollow lamp " + i, Blood);
            float length = StrokeLength;
            for (int j = 0; j < 5; j++)
            {
                Vector3 a = HuntMap.StarTip(Path[j]), b = HuntMap.StarTip(Path[j + 1]);
                strokes[j] = Borrow(GlowStrip, strip, glowLook);
                strokes[j].t.SetPositionAndRotation(a + Vector3.up * (SignLift - .02f), Quaternion.LookRotation(b - a));
            }
            for (int k = 0; k < 5; k++)
            {
                Vector3 at = HuntMap.StarTip(k);
                tipRings[k] = Borrow(GlowRing, ringMesh, glowLook);
                tipRings[k].t.position = at + Vector3.up * SignLift;
                tipSigns[k] = Borrow(SignDisc, disc, signLook);
                tipSigns[k].t.position = at + Vector3.up * (SignLift + .01f);
                tipSigns[k].t.localScale = new Vector3(TipReach, 1, TipReach);
                tipSigns[k].size = new Vector4(TipReach * 2 * Mathf.PI, TipReach); tipSigns[k].polar = 1; tipSigns[k].sides = 0;
                for (int s = 0; s < 2; s++)
                {
                    var f = flames[k * 2 + s] = Borrow(FireColumn, column, fireLook);
                    f.t.position = Brazier(k, s == 0 ? -1 : 1) + Vector3.up * BrazierTall;
                    f.t.localScale = new Vector3(.95f, 1.7f, .95f); f.size = new Vector4(.95f, 1.7f);
                }
                tipLamps[k] = Lamp("Hollow point light " + k, Blood);
                tipLamps[k].transform.position = at + HuntMap.StarWay(k) * 1.55f + Vector3.up * 2.3f;
                tipLamps[k].range = 10f;
                var chain = GameObject.Find("Seal chain " + k);
                chains[k] = chain;
            }
            dart = Borrow(GlowNeedle, needle, glowLook);
            guide = Borrow(GlowStrip, strip, glowLook);
            doomRing = Borrow(GlowRing, ringMesh, glowLook);
            doomRing.t.position = centre + Vector3.up * (SignLift + .02f);
            doomRing.t.localScale = new Vector3(HuntMap.StarRadius / .95f, 1, HuntMap.StarRadius / .95f);
            wardLamp = Lamp("Hollow ward light", Pale);
            wardLamp.range = 10f;
            HideCourt();
        }

        Light Lamp(string name, Color colour)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(root, false);
            l.type = LightType.Point; l.shadows = LightShadows.None; l.color = colour; l.range = 11f; l.enabled = false;
            return l;
        }

        // ---------------------------------------------------------------- parts

        Part Borrow(int key, Mesh mesh, Material look)
        {
            foreach (var old in parts)
                if (!old.busy && old.key == key) { old.busy = true; old.t.gameObject.SetActive(true); old.t.localScale = Vector3.one; old.t.rotation = Quaternion.identity; return old; }
            var go = new GameObject("Hollow • " + (mesh ? mesh.name : "part"));
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = look; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            var made = new Part { t = go.transform, r = r, key = key, busy = true };
            parts.Add(made);
            return made;
        }

        // A solid thing out of the kit: a thicket of thorns or a fang of crystal. Null if the kit was never built.
        Part Prop(int index)
        {
            if (index < 0 || index >= kitProps.Count || !kitProps[index]) return null;
            int key = KitFirst + index;
            foreach (var old in parts)
                if (!old.busy && old.key == key) { old.busy = true; old.t.gameObject.SetActive(true); return old; }
            var go = Instantiate(kitProps[index].gameObject, root);
            go.name = "Hollow • " + kitProps[index].name;
            var r = go.GetComponent<MeshRenderer>();
            if (r) r.shadowCastingMode = ShadowCastingMode.Off;
            go.SetActive(true);
            var made = new Part { t = go.transform, r = r, key = key, busy = true };
            parts.Add(made);
            return made;
        }

        void Release(Part p)
        {
            if (p == null) return;
            p.busy = false; loose.Remove(p);
            if (p.t) p.t.gameObject.SetActive(false);
        }

        void SignLook(Part p, Color c, float fill, float power)
        {
            block.Clear();
            block.SetColor(ColorId, c); block.SetFloat(FillId, Mathf.Clamp01(fill)); block.SetVector(SizeId, p.size);
            block.SetFloat(PolarId, p.polar); block.SetFloat(SidesId, p.sides); block.SetFloat(PowerId, power);
            p.r.SetPropertyBlock(block);
        }

        void FireLook(Part p, Color c, Color core, float power, float seed, float round)
        {
            block.Clear();
            block.SetColor(ColorId, c); block.SetColor(CoreId, core); block.SetFloat(PowerId, power); block.SetVector(SizeId, p.size);
            block.SetFloat(SeedId, seed); block.SetFloat(RoundId, round);
            p.r.SetPropertyBlock(block);
        }

        void GlowLook(Part p, Color c, float soft, float rim = 0)
        {
            block.Clear();
            block.SetColor(ColorId, c); block.SetFloat(SoftId, soft); block.SetFloat(RimId, rim);
            p.r.SetPropertyBlock(block);
        }

        static Color Faded(Color c, float a) { c.a *= a; return c; }

        Part LaneSign(Vector3 from, Vector3 way, float length, float half)
        {
            var p = Borrow(SignQuad, quad, signLook);
            p.t.SetPositionAndRotation(from + Vector3.up * SignLift, Quaternion.LookRotation(way));
            p.t.localScale = new Vector3(half * 2, 1, length);
            p.size = new Vector4(half * 2, length); p.polar = 0; p.sides = 1;
            SignLook(p, Blood, 0, 1);
            return p;
        }

        Part DiscSign(Vector3 at, float radius)
        {
            var p = Borrow(SignDisc, disc, signLook);
            p.t.SetPositionAndRotation(at + Vector3.up * SignLift, Quaternion.identity);
            p.t.localScale = new Vector3(radius, 1, radius);
            p.size = new Vector4(radius * 2 * Mathf.PI, radius); p.polar = 1; p.sides = 0;
            SignLook(p, Blood, 0, 1);
            return p;
        }

        // A ring a pattern moves about by hand; it gives it back with Release.
        Part RingSign(Vector3 at, float radius) { var p = DiscSign(at, radius); loose.Add(p); return p; }

        Part FanSign(Vector3 at, Vector3 way, float radius, float halfDegrees)
        {
            var p = Borrow(SignFan, fan, signLook);
            p.t.SetPositionAndRotation(at + Vector3.up * SignLift, Quaternion.LookRotation(way));
            p.t.localScale = new Vector3(radius, 1, radius);
            p.size = new Vector4(radius * halfDegrees * 2 * Mathf.Deg2Rad, radius); p.polar = 1; p.sides = 1;
            SignLook(p, Blood, 0, 1);
            loose.Add(p);
            return p;
        }

        Light TakeLamp(Vector3 at, Color colour, float range)
        {
            for (int i = 0; i < lamps.Length; i++)
                if (!lampTaken[i])
                {
                    lampTaken[i] = true;
                    lamps[i].transform.position = at; lamps[i].color = colour; lamps[i].range = range; lamps[i].intensity = 0; lamps[i].enabled = true;
                    return lamps[i];
                }
            return null;
        }

        void GiveLamp(Light l)
        {
            if (!l) return;
            for (int i = 0; i < lamps.Length; i++) if (lamps[i] == l) { lampTaken[i] = false; l.enabled = false; }
        }

        // ---------------------------------------------------------------- what the patterns put down

        const int LaneKind = 0, WallKind = 1, FangKind = 2, EdgeKind = 3;
        sealed class Thorn { public Part p; public float late; public Vector3 size; }
        sealed class Hazard
        {
            public int kind; public Vector3 at, way, end; public float length, half, radius;
            public float born, warn, hold, tick, seed, gone, spark;
            public bool landed, struck, silent;
            public Part sign, fire, wall, wake, back; public Light lamp;
            public readonly List<Thorn> thorns = new List<Thorn>(40);
        }
        readonly List<Hazard> hazards = new List<Hazard>(24);
        readonly Stack<Hazard> spare = new Stack<Hazard>();
        bool fireHeard;

        Hazard New(int kind, Vector3 at, float warn, float hold)
        {
            var h = spare.Count > 0 ? spare.Pop() : new Hazard();
            h.kind = kind; h.at = at; h.born = Time.time; h.warn = warn; h.hold = hold; h.tick = h.born + warn;
            h.landed = h.struck = h.silent = false; h.seed = Random.value * 10; h.gone = 0; h.spark = 0;
            h.sign = h.fire = h.wall = h.wake = h.back = null; h.lamp = null; h.thorns.Clear();
            hazards.Add(h);
            return h;
        }

        void Lane(Vector3 from, Vector3 way, float length, float half, float warn, float hold)
        {
            var h = New(LaneKind, Flat(from) + Vector3.up * centre.y, warn, hold);
            h.way = way; h.length = length; h.half = half;
            h.sign = LaneSign(h.at, way, length, half);
        }

        void Wall(Vector3 a, Vector3 b, float warn, float hold, bool silent)
        {
            var h = New(WallKind, a, warn, hold);
            h.end = b; h.way = (b - a).normalized; h.length = (b - a).magnitude; h.silent = silent;
            if (!silent) h.sign = LaneSign(a, h.way, h.length, FireHalf);
            fireHeard = false;
        }

        void Fang(Vector3 at, float radius, float warn)
        {
            var h = New(FangKind, Flat(at) + Vector3.up * centre.y, warn, 3.2f);
            h.radius = radius;
            h.sign = DiscSign(h.at, radius);
        }

        void Edge(Vector3 from, Vector3 way)
        {
            var h = New(EdgeKind, Flat(from) + Vector3.up * centre.y, 0, EdgeRange / EdgeSpeed);
            h.way = way;
            h.sign = Borrow(GlowArc, arcFlat, glowLook); h.wall = Borrow(GlowArcWall, arcWall, glowLook); h.fire = Borrow(GlowArc, arcFlat, glowLook);
            h.wake = Borrow(GlowArcWake, arcWake, glowLook); h.back = Borrow(GlowArcWall, arcWall, glowLook);
            // Nothing of it shows until its first step has put it where it starts.
            foreach (var p in new[] { h.sign, h.wall, h.fire, h.wake, h.back }) p.t.localScale = Vector3.zero;
            h.lamp = TakeLamp(h.at + Vector3.up * 1.3f, Blood, 13f);
        }

        void Drop(Hazard h)
        {
            Release(h.sign); Release(h.fire); Release(h.wall); Release(h.wake); Release(h.back); GiveLamp(h.lamp);
            foreach (var t in h.thorns) Release(t.p);
            h.thorns.Clear(); h.sign = h.fire = h.wall = h.wake = h.back = null; h.lamp = null;
            spare.Push(h);
        }

        void ClearHazards()
        {
            foreach (var h in hazards) Drop(h);
            hazards.Clear();
            for (int i = loose.Count - 1; i >= 0; i--) Release(loose[i]);
            ClearDoom(); WardOff();
            for (int i = 0; i < lamps.Length; i++) { lampTaken[i] = false; lamps[i].enabled = false; }
        }

        static float Rise(float t) { t = Mathf.Clamp01(t); return Mathf.Sin(t * Mathf.PI * .5f) * (1 + .28f * Mathf.Sin(t * Mathf.PI)); }

        void Hazards(float now, float dt, Vector3 feet)
        {
            for (int i = hazards.Count - 1; i >= 0; i--)
            {
                var h = hazards[i];
                float age = now - h.born;
                bool over = false;
                switch (h.kind)
                {
                    case LaneKind: over = LaneStep(h, now, age, feet); break;
                    case WallKind: over = WallStep(h, now, age, feet); break;
                    case FangKind: over = FangStep(h, now, age, feet); break;
                    default: over = EdgeStep(h, now, dt, feet); break;
                }
                if (over) { Drop(h); hazards.RemoveAt(i); }
            }
        }

        bool LaneStep(Hazard h, float now, float age, Vector3 feet)
        {
            if (age < h.warn) { SignLook(h.sign, Blood, age / h.warn, 1); return false; }
            if (!h.landed)
            {
                h.landed = true;
                // The thorns come up as a wave running out along the road from her hand: a thicket to
                // every metre and a bit of the road's width, so a wide road is as thick with them as a narrow one.
                Vector3 side = new Vector3(h.way.z, 0, -h.way.x);
                int row = 0, across = Mathf.Max(2, Mathf.RoundToInt(h.half * 2 / 2.2f));
                for (float z = .5f; z < h.length - .4f; z += 1.15f, row++)
                    for (int s = 0; s < across; s++)
                    {
                        var p = Prop(Random.Range(0, ThornKinds));
                        if (p == null) continue;
                        float band = h.half * 2 * .9f / across;
                        float x = -h.half * .9f + band * (s + Random.Range(.15f, .85f)) + (row % 2 == 0 ? .2f : -.2f);
                        p.t.SetPositionAndRotation(h.at + h.way * (z + Random.Range(-.3f, .3f)) + side * x, Quaternion.Euler(Random.Range(-7f, 7f), Random.Range(0f, 360f), Random.Range(-7f, 7f)));
                        p.t.localScale = Vector3.zero;
                        float size = Random.Range(.85f, 1.45f);
                        h.thorns.Add(new Thorn { p = p, late = z / 40f + Random.Range(0, .05f), size = new Vector3(size, size * Random.Range(.9f, 1.25f), size) });
                    }
                if (fx) fx.ThornBreak(h.at, h.way, h.length, h.half);
                Hear("ThornRise", h.at + h.way * (h.length * .35f) + Vector3.up, 1f, 70);
                Jolt(h.at + h.way * 4, .35f);
            }
            float held = age - h.warn, sink = Mathf.Clamp01((h.warn + h.hold - age) / .45f);
            foreach (var t in h.thorns)
            {
                float up = Rise((held - t.late) / .17f) * sink;
                t.p.t.localScale = new Vector3(t.size.x * Mathf.Min(1, up * 1.6f), t.size.y * up, t.size.z * Mathf.Min(1, up * 1.6f));
            }
            SignLook(h.sign, Blood, 1, .5f * sink);
            if (sink > .5f && now >= h.tick)
            {
                Vector3 d = feet - h.at; float along = Vector3.Dot(d, h.way), off = Mathf.Abs(Vector3.Dot(d, new Vector3(h.way.z, 0, -h.way.x)));
                if (along >= -.2f && along <= h.length + .2f && off <= h.half)
                {
                    h.tick = now + .5f;
                    Hit(7, feet - h.way, 0, true);
                }
            }
            return age >= h.warn + h.hold;
        }

        bool WallStep(Hazard h, float now, float age, Vector3 feet)
        {
            if (age < h.warn) { if (h.sign != null) SignLook(h.sign, Blood, age / h.warn, 1); return false; }
            float tall = h.silent ? 1.25f : 3.8f;
            if (!h.landed)
            {
                h.landed = true;
                h.fire = Borrow(FireRibbon, ribbon, fireLook);
                h.fire.t.SetPositionAndRotation(h.at + Vector3.up * .05f, Quaternion.LookRotation(h.way));
                h.fire.t.localScale = new Vector3(1, tall, h.length); h.fire.size = new Vector4(h.length, tall);
                if (!h.silent)
                {
                    h.lamp = TakeLamp((h.at + h.end) * .5f + Vector3.up * 1.6f, Blood, 12f);
                    if (fx) fx.FireCatch(h.at, h.end);
                    if (!fireHeard) { fireHeard = true; Hear("FireWall", centre + Vector3.up * 2, 1f, 80); Jolt(centre, .3f); }
                }
            }
            float held = age - h.warn, power = Mathf.Min(Mathf.Clamp01(held / .3f), Mathf.Clamp01((h.warn + h.hold - age) / .5f));
            FireLook(h.fire, h.silent ? Rose : Blood, Blush, power * (h.silent ? .7f : 1), h.seed, 0);
            if (h.sign != null) SignLook(h.sign, Blood, 1, .45f * power);
            if (h.lamp) h.lamp.intensity = 2.1f * power * (1 + .1f * Mathf.Sin(now * 19 + h.seed));
            if (!h.silent && power > .6f && now >= h.tick)
            {
                Vector3 d = feet - h.at; float along = Mathf.Clamp(Vector3.Dot(d, h.way), 0, h.length);
                Vector3 near = h.at + h.way * along;
                if (Flat(feet - near).sqrMagnitude < (FireHalf + .1f) * (FireHalf + .1f)) { h.tick = now + .5f; Hit(9, near, 0, true); }
            }
            return age >= h.warn + h.hold;
        }

        bool FangStep(Hazard h, float now, float age, Vector3 feet)
        {
            const float fall = .34f, tall = 38f;
            if (age < h.warn)
            {
                bool coming = age >= h.warn - fall;
                SignLook(h.sign, Blood, age / h.warn, coming ? 1.6f : 1);
                if (coming)
                {
                    if (h.fire == null)
                    {
                        h.fire = Prop(FangProp);
                        if (h.fire != null) { h.fire.t.rotation = Quaternion.Euler(Random.Range(-9f, 9f), Random.Range(0f, 360f), Random.Range(-9f, 9f)); h.fire.t.localScale = Vector3.one * Random.Range(.9f, 1.15f); }
                        if (fx) fx.FangStreak(h.at + Vector3.up * tall, h.at, fall);
                    }
                    float k = (age - (h.warn - fall)) / fall;
                    if (h.fire != null) h.fire.t.position = h.at + Vector3.up * Mathf.Lerp(tall, -.3f, k * k);
                }
                return false;
            }
            if (!h.landed)
            {
                h.landed = true;
                if (h.fire != null) h.fire.t.position = h.at + Vector3.down * .3f;
                Release(h.sign); h.sign = null;
                h.lamp = TakeLamp(h.at + Vector3.up * 1.4f, Blood, 9f);
                if (fx) fx.FangLand(h.at, h.radius);
                Hear("FangHit", h.at + Vector3.up, 1f, 70, Random.Range(.88f, 1f));
                Jolt(h.at, .4f);
                if (Flat(feet - h.at).magnitude <= h.radius) Hit(20, h.at, 9f, true);
            }
            float held = age - h.warn;
            if (h.lamp) h.lamp.intensity = Mathf.Lerp(4f, 1.1f, Mathf.Clamp01(held / .5f)) * Mathf.Clamp01((h.hold - held) / .4f);
            if (held < h.hold) return false;
            // It stands in the floor a little while and then breaks up.
            if (fx) fx.FangShatter(h.at + Vector3.up * 1.1f);
            return true;
        }

        bool EdgeStep(Hazard h, float now, float dt, Vector3 feet)
        {
            const float lead = 1.6f;
            float before = h.gone;
            h.gone += EdgeSpeed * dt;
            float r = h.gone + lead, fade = Mathf.Clamp01((EdgeRange - h.gone) / 5f) * Mathf.Clamp01(h.gone / 1.2f + .35f);
            Quaternion facing = Quaternion.LookRotation(h.way);
            Vector3 low = h.at + Vector3.up * .16f;
            // The edge itself: a hard pale line on the ground and a red one a little behind it. The floor
            // behind those is left burning in a band that thins away to nothing, and two curtains of red
            // light stand on it one behind the other, so that it comes on as a thing with a body to it
            // and not as a line.
            h.sign.t.SetPositionAndRotation(low, facing); h.sign.t.localScale = new Vector3(r, 1, r);
            GlowLook(h.sign, Faded(Blush, fade), 1.5f);
            h.fire.t.SetPositionAndRotation(low, facing); h.fire.t.localScale = new Vector3(r - .55f, 1, r - .55f);
            GlowLook(h.fire, Faded(Blood, fade * .8f), .8f);
            h.wake.t.SetPositionAndRotation(low + Vector3.down * .02f, facing); h.wake.t.localScale = new Vector3(r - .2f, 1, r - .2f);
            GlowLook(h.wake, Faded(Blood, fade * .5f), 1.4f);
            float swell = 1 + .08f * Mathf.Sin(now * 9f + h.seed * 6f), behind = Mathf.Max(.3f, r - 1.2f);
            Vector3 to = Flat(feet - h.at); float far = to.magnitude;
            // Nothing of hers is to stand in front of the player's eyes: for the moment a curtain is on
            // top of whoever is in its way it all but goes out, and only what is on the floor passes.
            bool inWay = Vector3.Angle(h.way, to) <= EdgeHalf + 12f;
            float clear = inWay ? Mathf.Clamp01((Mathf.Abs(r - far) - 1.2f) / 3.2f) : 1, clearBack = inWay ? Mathf.Clamp01((Mathf.Abs(behind - far) - 1.2f) / 3.2f) : 1;
            h.wall.t.SetPositionAndRotation(low, facing); h.wall.t.localScale = new Vector3(r, 2.9f * swell, r);
            GlowLook(h.wall, Faded(Blood, fade * .6f * Mathf.Lerp(.08f, 1, clear)), 1.1f);
            h.back.t.SetPositionAndRotation(low, facing); h.back.t.localScale = new Vector3(behind, 1.7f, behind);
            GlowLook(h.back, Faded(Blood, fade * .4f * Mathf.Lerp(.08f, 1, clearBack)), .9f);
            // Its light goes with the part of it that is nearest the player, and is turned down as it goes over them.
            if (h.lamp)
            {
                float side = far > .01f ? Mathf.Clamp(Vector3.SignedAngle(h.way, to, Vector3.up), -EdgeHalf, EdgeHalf) : 0;
                h.lamp.transform.position = h.at + Quaternion.AngleAxis(side, Vector3.up) * h.way * Mathf.Max(0, r - .8f) + Vector3.up * 1.3f;
                h.lamp.intensity = 2.4f * fade * Mathf.Lerp(.3f, 1, clear);
            }
            h.spark -= dt;
            if (h.spark <= 0 && fx)
            {
                h.spark = .07f;
                Vector3 out_ = Quaternion.AngleAxis(Random.Range(-EdgeHalf, EdgeHalf), Vector3.up) * h.way;
                fx.EdgeTear(h.at + out_ * r + Vector3.up * .1f, out_);
            }
            if (!h.struck && far >= before + lead - .7f && far <= r + .7f && Vector3.Angle(h.way, to) <= EdgeHalf + 1f)
            {
                h.struck = true;
                Hit(24, h.at, 17f, true);
            }
            // The floor shakes under whoever it goes by, caught or not.
            if (!h.landed && r >= far)
            {
                h.landed = true;
                if (!h.struck && far > lead && Vector3.Angle(h.way, to) <= EdgeHalf + 24f) Jolt(feet, .16f);
            }
            return h.gone >= EdgeRange;
        }

        // ---------------------------------------------------------------- the chains, the ward, the doom

        void Snap(int k)
        {
            Vector3 stone = HuntMap.SealStone(k) + Vector3.up * 5.7f, heart = centre + Vector3.up * 3.2f;
            if (chains[k]) chains[k].SetActive(false);
            if (fx) fx.ChainSnap(stone, heart);
            // Each chain that goes sounds heavier than the last, not higher.
            Hear("ChainSnap", Vector3.Lerp(stone, heart, .4f), 1f, 60, 1.03f - .045f * k);
            Jolt(stone, .16f);
        }

        void DoomLine(int j)
        {
            doomLitAt[j] = Time.time;
            Vector3 a = HuntMap.StarTip(Path[j]), b = HuntMap.StarTip(Path[j + 1]);
            Wall(a, b, 0, 90f, true);
            if (fx) fx.DoomToll(a, b);
        }

        void ClearDoom()
        {
            float now = Time.time;
            foreach (var h in hazards) if (h.kind == WallKind && h.silent) h.hold = Mathf.Min(h.hold, now - h.born + .45f);
            for (int j = 0; j < 5; j++) doomLitAt[j] = -1;
            doomRingAt = -1;
        }

        void WardOn(int tip)
        {
            WardOff();
            wardTip = tip; wardAt = Time.time;
            Vector3 at = HuntMap.StarTip(tip);
            wardSign = DiscSign(at + Vector3.up * .02f, WardRadius);
            wardDome = Borrow(GlowOrb, orb, glowLook);
            wardDome.t.position = at; wardDome.t.localScale = Vector3.one * (WardRadius * 2);
            // A shaft of pale light that starts well over anyone's head, to be seen from across the court.
            wardBeam = Borrow(GlowBeam, beam, glowLook);
            wardBeam.t.position = at + Vector3.up * 4.6f; wardBeam.t.localScale = new Vector3(1.2f, 34f, 1.2f);
            for (int i = 0; i < wardBars.Length; i++)
            {
                float a = i * Mathf.PI * 2 / wardBars.Length;
                wardBars[i] = Borrow(GlowBeam, beam, glowLook);
                wardBars[i].t.position = at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * WardRadius;
                wardBars[i].t.localScale = new Vector3(.16f, 3.4f, .16f);
            }
            wardLamp.transform.position = at + Vector3.up * 2.4f; wardLamp.enabled = true; wardLamp.intensity = 0;
            if (fx) fx.WardRise(at, WardRadius);
            Hear("WardRise", at + Vector3.up, 1f, 90);
        }

        void WardOff()
        {
            if (wardTip < 0) return;
            wardTip = -1;
            Release(wardSign); Release(wardDome); Release(wardBeam);
            for (int i = 0; i < wardBars.Length; i++) { Release(wardBars[i]); wardBars[i] = null; }
            wardSign = wardDome = wardBeam = null;
            if (wardLamp) wardLamp.enabled = false;
        }

        // ---------------------------------------------------------------- the court, every frame

        void HideCourt()
        {
            for (int j = 0; j < 5; j++)
            {
                if (strokes[j] != null) strokes[j].t.gameObject.SetActive(false);
                if (tipRings[j] != null) tipRings[j].t.gameObject.SetActive(false);
                if (tipSigns[j] != null) tipSigns[j].t.gameObject.SetActive(false);
                if (tipLamps[j]) tipLamps[j].enabled = false;
                flameNow[j] = 0;
            }
            foreach (var f in flames) if (f != null) f.t.gameObject.SetActive(false);
            if (dart != null) dart.t.gameObject.SetActive(false);
            if (guide != null) guide.t.gameObject.SetActive(false);
            if (doomRing != null) doomRing.t.gameObject.SetActive(false);
            sealNow = 1;
            if (mood) mood.SealPower = 1;
        }

        static void Show(Part p, bool on) { if (p.t.gameObject.activeSelf != on) p.t.gameObject.SetActive(on); }

        void Court(float now, float dt, Vector3 feet)
        {
            sealNow = Mathf.Lerp(sealNow, sealWant, 1 - Mathf.Exp(-dt * 2.5f));
            if (mood) mood.SealPower = sealNow;
            bool ritual = State == Stage.Ritual;
            float length = StrokeLength, dim = State == Stage.Fight || State == Stage.Dying ? .45f : 1;
            for (int j = 0; j < 5; j++)
            {
                // A line of the star: lit by the ritual from the point left to the point reached, or by the
                // spell that ends everything, which draws it hot.
                float lit = strokeLitAt[j] >= 0 ? Mathf.Clamp01((now - strokeLitAt[j]) / .55f) : 0;
                float doom = doomLitAt[j] >= 0 ? Mathf.Clamp01((now - doomLitAt[j]) / .28f) : 0;
                float grow = Mathf.Max(lit, doom);
                Show(strokes[j], grow > 0);
                if (grow > 0)
                {
                    float fresh = strokeLitAt[j] >= 0 ? Mathf.Clamp01(1 - (now - strokeLitAt[j] - .55f) / .8f) : 0;
                    strokes[j].t.localScale = new Vector3(doom > 0 ? .8f : .46f + .3f * fresh, 1, length * (1 - Mathf.Pow(1 - grow, 3)));
                    GlowLook(strokes[j], doom > 0 ? Faded(Blush, .9f) : Faded(Color.Lerp(Blood, Blush, fresh * .7f), (.7f + .3f * fresh) * dim), doom > 0 ? 2.2f : 1.5f);
                }
            }
            // A star still asleep shows no way in.
            int next = ritual && lacking == null ? Path[Lit] : -1;
            float pulse = .5f + .5f * Mathf.Sin(now * 3.4f);
            for (int k = 0; k < 5; k++)
            {
                bool lit = tipLitAt[k] >= 0;
                Show(tipRings[k], State != Stage.Quiet || lit);
                float wide = lit ? 1.05f : k == next ? 1.1f + .16f * pulse : .92f;
                tipRings[k].t.localScale = new Vector3(wide, 1, wide);
                // A point stepped on in vain sputters for a moment and dies down again.
                float deny = k == deniedTip ? Mathf.Clamp01(1 - (now - deniedAt) / 1.1f) : 0;
                GlowLook(tipRings[k], lit ? Faded(Blood, .95f) : k == next ? Faded(Rose, .55f + .45f * pulse) :
                    Faded(Blood, .22f + .6f * deny * Mathf.Abs(Mathf.Sin(now * 23))), lit ? 1.2f : 1.6f);
                Show(tipSigns[k], k == next);
                if (k == next) SignLook(tipSigns[k], Rose, Mathf.Repeat(now * .55f, 1), .9f + .5f * pulse);
                flameNow[k] = Mathf.MoveTowards(flameNow[k], lit ? 1 : 0, dt * (lit ? 3.2f : 1.6f));
                for (int s = 0; s < 2; s++)
                {
                    var f = flames[k * 2 + s];
                    Show(f, flameNow[k] > .01f);
                    if (flameNow[k] > .01f) FireLook(f, Blood, Blush, flameNow[k], k * 2.3f + s * 5.1f, 2.2f);
                }
                tipLamps[k].enabled = flameNow[k] > .02f;
                if (tipLamps[k].enabled) tipLamps[k].intensity = 1.7f * flameNow[k] * (1 + .1f * Mathf.Sin(now * 17 + k * 2));
            }
            // Between the last point lit and the next, a dart of light runs the line again and again.
            bool guiding = ritual && Lit > 0;
            Show(dart, guiding); Show(guide, guiding);
            if (guiding)
            {
                Vector3 a = HuntMap.StarTip(Path[Lit - 1]), b = HuntMap.StarTip(Path[Lit]);
                Quaternion along = Quaternion.LookRotation(b - a);
                float run = Mathf.Repeat((now - litAt) / 1.15f, 1), ends = Mathf.Sin(run * Mathf.PI);
                dart.t.SetPositionAndRotation(Vector3.Lerp(a, b, run) + Vector3.up * .3f, along);
                dart.t.localScale = new Vector3(.34f, .34f, 2.8f);
                GlowLook(dart, Faded(Blush, Mathf.Sqrt(ends)), 1.3f);
                guide.t.SetPositionAndRotation(a + Vector3.up * (SignLift - .03f), along);
                guide.t.localScale = new Vector3(.3f, 1, length);
                GlowLook(guide, Faded(Rose, .16f + .08f * pulse), 2f);
            }
            Show(doomRing, doomRingAt >= 0);
            if (doomRingAt >= 0)
            {
                float k = Mathf.Clamp01((now - doomRingAt) / .9f);
                GlowLook(doomRing, Faded(Blush, k * k), 1.4f - k * .6f);
            }
            if (wardTip >= 0)
            {
                float up = Mathf.Clamp01((now - wardAt) / .5f), shimmer = .85f + .15f * Mathf.Sin(now * 6f);
                SignLook(wardSign, Pale, Mathf.Repeat(now * .7f, 1), 1.3f * up);
                GlowLook(wardDome, Faded(Pale, .55f * up * shimmer), 1.1f, 1);
                GlowLook(wardBeam, Faded(Pale, .5f * up), 1.5f);
                for (int i = 0; i < wardBars.Length; i++)
                    if (wardBars[i] != null) GlowLook(wardBars[i], Faded(Pale, up * (.55f + .3f * Mathf.Sin(now * 5 + i * 1.3f))), 1.6f);
                wardLamp.intensity = 2.2f * up * shimmer;
            }
        }

        // ---------------------------------------------------------------- meshes

        static Mesh Bake(string name, List<Vector3> v, List<Vector2> uv, List<int> t, List<Color> tint = null)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetUVs(0, uv);
            if (tint != null) mesh.SetColors(tint);
            mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            return mesh;
        }

        static void Sheet(List<Vector3> v, List<Vector2> uv, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d); uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
            t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        static List<Color> White(int count) { var c = new List<Color>(count); for (int i = 0; i < count; i++) c.Add(Color.white); return c; }

        // A sign's rectangle: one across, one along +Z from its near edge. u across, v along.
        static Mesh Quad()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Sheet(v, uv, t, new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), new Vector3(.5f, 0, 1), new Vector3(-.5f, 0, 1), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
            return Bake("Hollow | lane", v, uv, t);
        }

        // A sign's circle, or a fan of it about +Z: radius one. u round it, v out from the middle.
        static Mesh Polar(string name, float halfDegrees, int cuts)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= cuts; i++)
            {
                float k = i / (float)cuts, a = Mathf.Lerp(-halfDegrees, halfDegrees, k) * Mathf.Deg2Rad;
                v.Add(Vector3.zero); v.Add(new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)));
                uv.Add(new Vector2(k, 0)); uv.Add(new Vector2(k, 1));
                if (i == cuts) break;
                int b = i * 2;
                t.Add(b); t.Add(b + 1); t.Add(b + 3); t.Add(b); t.Add(b + 3); t.Add(b + 2);
            }
            return Bake(name, v, uv, t);
        }

        // A wall of fire: two sheets standing on the same line and leaning a little apart, so it is not
        // lost when seen along its length. One along +Z, one tall. u along, v up.
        static Mesh Ribbon()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int s = -1; s <= 1; s += 2)
                Sheet(v, uv, t, new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(s * .3f, 1, 1), new Vector3(s * .3f, 1, 0), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
            return Bake("Hollow | fire wall", v, uv, t);
        }

        // One flame: three sheets crossed, one wide and one tall. u across, v up.
        static Mesh Column()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI / 3; Vector3 side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .5f;
                Sheet(v, uv, t, -side, side, side + Vector3.up, -side + Vector3.up, new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
            }
            return Bake("Hollow | flame", v, uv, t);
        }

        // A line of light on the floor: one wide, one along +Z, soft across.
        static Mesh Strip()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Sheet(v, uv, t, new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), new Vector3(.5f, 0, 1), new Vector3(-.5f, 0, 1), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            return Bake("Hollow | line", v, uv, t, White(4));
        }

        static Mesh Ring(float inner, int cuts)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= cuts; i++)
            {
                float a = i * Mathf.PI * 2 / cuts; Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(d * inner); v.Add(d); uv.Add(new Vector2(i / (float)cuts, 0)); uv.Add(new Vector2(i / (float)cuts, 1));
                if (i == cuts) break;
                int b = i * 2;
                t.Add(b); t.Add(b + 1); t.Add(b + 3); t.Add(b); t.Add(b + 3); t.Add(b + 2);
            }
            return Bake("Hollow | ring", v, uv, t, White(v.Count));
        }

        // An edge of wind, radius one about +Z: flat on the ground, or standing as a low curtain that is
        // brightest at its foot. Both thin away to nothing at their two ends.
        static Mesh Arc(string name, float halfDegrees, float inner, bool wall, int cuts, float crest = 1)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); var tint = new List<Color>();
            for (int i = 0; i <= cuts; i++)
            {
                float k = i / (float)cuts, a = Mathf.Lerp(-halfDegrees, halfDegrees, k) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                float full = Mathf.Pow(Mathf.Max(0, Mathf.Sin(k * Mathf.PI)), .55f);
                if (wall) { v.Add(d); v.Add(d + Vector3.up); uv.Add(new Vector2(k, .5f)); uv.Add(new Vector2(k, 1)); }
                else { v.Add(d * Mathf.Lerp(1, inner, full)); v.Add(d); uv.Add(new Vector2(k, 0)); uv.Add(new Vector2(k, crest)); }
                tint.Add(new Color(1, 1, 1, full)); tint.Add(new Color(1, 1, 1, full));
                if (i == cuts) break;
                int b = i * 2;
                t.Add(b); t.Add(b + 1); t.Add(b + 3); t.Add(b); t.Add(b + 3); t.Add(b + 2);
            }
            return Bake(name, v, uv, t, tint);
        }

        // A shaft of light: three sheets crossed, one wide, one tall along +Y, soft across.
        static Mesh Beam()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI / 3; Vector3 side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .5f;
                Sheet(v, uv, t, -side, side, side + Vector3.up, -side + Vector3.up, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            }
            return Bake("Hollow | shaft", v, uv, t, White(v.Count));
        }

        // A dart: two diamonds crossed along +Z from 0 to 1, pointed at both ends.
        static Mesh Needle()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i < 2; i++)
            {
                Vector3 side = (i == 0 ? Vector3.right : Vector3.up) * .5f, mid = Vector3.forward * .62f;
                Sheet(v, uv, t, Vector3.zero, mid + side, Vector3.forward, mid - side, new Vector2(0, .5f), new Vector2(.62f, 1), new Vector2(1, .5f), new Vector2(.62f, 0));
            }
            return Bake("Hollow | dart", v, uv, t, White(v.Count));
        }

        void OnDestroy()
        {
            foreach (var m in new Object[] { signLook, fireLook, glowLook, quad, disc, fan, ribbon, column, strip, ringMesh, arcFlat, arcWall, arcWake, beam, needle }) if (m) Destroy(m);
        }
    }
}
