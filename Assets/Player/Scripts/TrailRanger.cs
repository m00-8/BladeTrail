using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Pt = System.Func<float, UnityEngine.Vector3>;

namespace BladeTrail
{
    // The archer's own body as the eyes find it on looking down: the laced leather jerkin over a
    // tunic, the quiver strap across it, the belt with its buckle, pouches and the two flasks at
    // the hips, the skirt of the tunic, and the legs and boots standing on the ground beyond.
    // It is modelled here, not loaded, stands upright under the eyes and turns with the rig; the legs
    // reach for the ground, so they bend on a duck, leave it on a hop and step when the rig walks.
    // In the headset the eyes move on their own, so the body stands under where they would be with
    // the head held level, is sized to the player and turns after the head, as a body does.
    [DefaultExecutionOrder(210)]
    [DisallowMultipleComponent]
    public sealed class TrailRanger : MonoBehaviour
    {
        // How far down the view tilts, in degrees. The body is laid out to be seen at this angle.
        public const float LookDown = 78f;
        // Where a flask stands, from the eyes, in the rig's own turn. side: -1 left, 1 right.
        public static Vector3 Flask(int side) { return new Vector3(.19f * side, BeltTop, .0f); }

        const int Jerkin = 0, Strap = 1, Brass = 2, Tunic = 3, Thread = 4, Dark = 5, Hose = 6, Boot = 7, Sole = 8, Count = 9;
        const float Thigh = .42f, Shin = .4f, Ankle = .085f, BeltTop = -.62f, BeltFoot = -.682f, Spine = -.13f;
        static readonly Vector3 Hip = new Vector3(.092f, -.72f, -.125f), Stand = new Vector3(.108f, 0, -.105f);

        // Where an arm leaves the trunk. A glove's wrist lies this far behind its palm, its own forearm
        // runs this far on to the elbow, and the upper arm is this long.
        static readonly Vector3 Shoulder = new Vector3(.2f, -.22f, -.08f);
        const float Wrist = .075f, Forearm = .2f, Upper = .3f;
        Transform frame, eye;
        readonly Transform[] thigh = new Transform[2], shin = new Transform[2], foot = new Transform[2];
        readonly Transform[] palm = new Transform[2], sleeve = new Transform[2], fore = new Transform[2], glove = new Transform[2];
        readonly Quaternion[] rest = new Quaternion[2];
        readonly Transform[] slots = new Transform[2];
        Material[] paints;
        readonly List<Object> owned = new List<Object>();
        Vector3 last, heading = Vector3.forward; bool moved;
        float pace, stride;

        // The headset: how far the eyes stand in front of and above the top of the neck with the head
        // level, how far the head turns before the body follows, and the body's own turn and size.
        static readonly Vector3 Neck = new Vector3(0, .11f, .09f);
        const float Dead = 28f;
        bool headset, measured;
        int turned = -1;
        float yaw, rigYaw, stand = EyeHeight, scale = 1;
        const float EyeHeight = 1.62f;

        // left and right are the palms the rig moves. Each glove brings its own forearm; an upper arm is
        // added at the elbow.
        public static TrailRanger Create(Transform stage, Transform frame, Transform eye, Transform left, Transform right, bool headset = false)
        {
            if (!frame || !eye) return null;
            var ranger = new GameObject("Ranger").AddComponent<TrailRanger>();
            ranger.transform.SetParent(stage, false);
            ranger.frame = frame; ranger.eye = eye; ranger.palm[0] = left; ranger.palm[1] = right;
            ranger.headset = headset;
            ranger.Build();
            return ranger;
        }

        // ---------------------------------------------------------------- placement

        // Where the body stands this frame: its origin is the eyes over it, its turn the way it faces.
        // Cheap, and safe to ask for more than once a frame: the turn only moves on the first call.
        void Place()
        {
            if (!headset) { transform.SetPositionAndRotation(eye.position, frame.rotation); return; }
            if (turned != Time.frameCount)
            {
                Vector3 look = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                // Looking straight down or up, the top of the head says where the body faces.
                if (look.sqrMagnitude < .04f) look = Vector3.ProjectOnPlane(eye.forward.y < 0 ? eye.up : -eye.up, Vector3.up);
                float gaze = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, rig = frame.eulerAngles.y;
                if (turned < 0) yaw = gaze;
                else
                {
                    float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
                    // A snap turn turns the whole body with the rig.
                    yaw += Mathf.DeltaAngle(rigYaw, rig);
                    // The hips turn once the head has turned far enough, and settle under it, faster on the move.
                    float delta = Mathf.DeltaAngle(yaw, gaze);
                    if (Mathf.Abs(delta) > Dead) yaw += delta - Mathf.Sign(delta) * Dead;
                    yaw = Mathf.LerpAngle(yaw, gaze, 1 - Mathf.Exp(-dt * (pace > .3f ? 5f : .8f)));
                }
                rigYaw = rig; turned = Time.frameCount;
            }
            Quaternion turn = Quaternion.Euler(0, yaw, 0);
            // The head nods and turns on the top of the neck, which stays where it is.
            Vector3 level = eye.position - eye.rotation * Neck + turn * Neck;
            // The player's height is the highest the eyes have stood since the headset was put on; a
            // crouch bends the legs. Until it is worn the eyes are not the player's.
            bool worn = UnityEngine.XR.XRSettings.isDeviceActive;
            if (worn && !measured) stand = 1.4f;
            measured = worn;
            if (worn) stand = Mathf.Clamp(Mathf.Max(stand, level.y - frame.position.y), 1.4f, 1.95f);
            scale = stand / EyeHeight;
            transform.SetPositionAndRotation(level, turn);
            transform.localScale = Vector3.one * scale;
        }

        // The eyes over the body and the way it faces, as they stand this frame. In the headset the
        // body has the player's size, which its scale carries.
        // Local rear surface of the assembled tunic, jerkin and belt.
        internal float BackDepth { get; private set; }
        public Transform Frame()
        {
            Place();
            return transform;
        }

        // A rig that hangs the flasks on this body hands over the transforms they rest on: each stands
        // in its cup on the belt, now and again once the body has been posed.
        // Where the cup at a hip is, in the world: -1 the left, 1 the right.
        public Vector3 CupAt(int side) { Place(); return transform.TransformPoint(Flask(side)); }

        public void Hold(bool left, Transform slot)
        {
            slots[left ? 0 : 1] = slot;
            if (!slot) return;
            Place();
            Rest(left ? 0 : 1);
        }

        void Rest(int i)
        {
            slots[i].SetPositionAndRotation(transform.TransformPoint(Flask(i == 0 ? -1 : 1)), transform.rotation);
        }

        // ---------------------------------------------------------------- surfaces

        // Noise that repeats over the unit square, so a texture made of it tiles.
        static float Noise(float u, float v, float fu, float fv, float seed)
        {
            float a = Mathf.PerlinNoise(u * fu + seed, v * fv + seed), b = Mathf.PerlinNoise((u - 1) * fu + seed, v * fv + seed);
            float c = Mathf.PerlinNoise(u * fu + seed, (v - 1) * fv + seed), d = Mathf.PerlinNoise((u - 1) * fu + seed, (v - 1) * fv + seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }
        static float Grain(float u, float v, float fu, float fv, float seed)
        {
            return Noise(u, v, fu, fv, seed) * .55f + Noise(u, v, fu * 2.1f, fv * 2.1f, seed + 7) * .3f + Noise(u, v, fu * 4.3f, fv * 4.3f, seed + 13) * .15f;
        }
        // 0 along the creases of a hide, 1 between them.
        static float Crease(float u, float v, float fu, float fv)
        {
            return Mathf.SmoothStep(0, 1, Mathf.Abs(Noise(u, v, fu, fv, 21) - .5f) * 9f);
        }
        static float Bell(float x, float at, float wide) { float k = (x - at) / wide; return Mathf.Exp(-k * k); }

        // Colour detail, a normal map from the heights, and metal with smoothness, as the Standard shader reads them.
        Texture2D[] Maps(int w, int h, System.Func<float, float, float> height, System.Func<float, float, float> shade,
            float metal, System.Func<float, float, float> gloss, float bump)
        {
            var high = new float[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) high[y * w + x] = height((x + .5f) / w, (y + .5f) / h);
            var colour = new Color32[w * h]; var normal = new Color32[w * h]; var surface = new Color32[w * h];
            byte metallic = (byte)(Mathf.Clamp01(metal) * 255);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float u = (x + .5f) / w, v = (y + .5f) / h;
                int i = y * w + x;
                float dx = high[y * w + (x + w - 1) % w] - high[y * w + (x + 1) % w], dy = high[((y + h - 1) % h) * w + x] - high[((y + 1) % h) * w + x];
                Vector3 n = new Vector3(dx * bump * w / 256f, dy * bump * h / 256f, 1).normalized;
                normal[i] = new Color32((byte)(n.x * 127.5f + 127.5f), (byte)(n.y * 127.5f + 127.5f), (byte)(n.z * 127.5f + 127.5f), 255);
                byte s = (byte)(Mathf.Clamp01(shade(u, v)) * 255);
                colour[i] = new Color32(s, s, s, 255);
                surface[i] = new Color32(metallic, metallic, metallic, (byte)(Mathf.Clamp01(gloss(u, v)) * 255));
            }
            var set = new[] { new Texture2D(w, h, TextureFormat.RGBA32, true, false), new Texture2D(w, h, TextureFormat.RGBA32, true, true), new Texture2D(w, h, TextureFormat.RGBA32, true, true) };
            var pixels = new[] { colour, normal, surface };
            for (int i = 0; i < 3; i++)
            {
                set[i].wrapMode = TextureWrapMode.Repeat; set[i].anisoLevel = 6; set[i].filterMode = FilterMode.Trilinear;
                set[i].SetPixels32(pixels[i]); set[i].Apply(true, true);
                owned.Add(set[i]);
            }
            return set;
        }

        Material Paint(Color tint, Texture2D[] maps)
        {
            var material = new Material(Shader.Find("Standard"));
            material.EnableKeyword("_NORMALMAP"); material.EnableKeyword("_METALLICGLOSSMAP");
            material.color = tint;
            material.SetTexture("_MainTex", maps[0]); material.SetTexture("_BumpMap", maps[1]); material.SetTexture("_MetallicGlossMap", maps[2]);
            material.SetFloat("_GlossMapScale", 1f); material.SetFloat("_BumpScale", 1f);
            owned.Add(material);
            return material;
        }

        Material[] Skins()
        {
            // Hide: pores, a few creases, and a worn sheen.
            var hide = Maps(256, 256,
                (u, v) => Grain(u, v, 22, 22, 3) * .5f + Crease(u, v, 7, 7) * .15f + Noise(u, v, 70, 70, 5) * .2f,
                (u, v) => (.74f + .26f * Grain(u, v, 5, 5, 40)) * (.82f + .18f * Crease(u, v, 7, 7)),
                0, (u, v) => .22f + .26f * Grain(u, v, 9, 9, 15), 3.2f);
            // Strap: the same hide, pressed with a line inside each edge and burnished dark towards them.
            var band = Maps(512, 128,
                (u, v) => Grain(u, v, 40, 10, 3) * .5f + Crease(u, v, 14, 4) * .12f + Noise(u, v, 120, 30, 5) * .2f
                    - (Bell(v, .2f, .022f) + Bell(v, .8f, .022f)) * 1.1f + Mathf.SmoothStep(0, 1, Mathf.Min(v, 1 - v) / .09f) * .9f,
                (u, v) => (.72f + .28f * Grain(u, v, 9, 3, 40)) * (.8f + .2f * Crease(u, v, 14, 4))
                    * Mathf.Lerp(.5f, 1f, Mathf.SmoothStep(0, 1, Mathf.Min(v, 1 - v) / .16f)) * (1 - .4f * (Bell(v, .2f, .02f) + Bell(v, .8f, .02f))),
                0, (u, v) => .26f + .26f * Grain(u, v, 16, 5, 15), 2.4f);
            // Brass: brushed along its length, a little tarnished.
            var brass = Maps(256, 256,
                (u, v) => Noise(u, v, 6, 90, 3) * .35f + Noise(u, v, 11, 11, 8) * .3f,
                (u, v) => .8f + .2f * Noise(u, v, 9, 9, 2),
                .7f, (u, v) => .5f + .3f * Noise(u, v, 5, 40, 6), .5f);
            // Cloth: a soft weave with slubs in it.
            var cloth = Maps(256, 256,
                (u, v) => .5f + .1f * Mathf.Sin(u * Mathf.PI * 2 * 30) * Mathf.Sin(v * Mathf.PI * 2 * 30) + Grain(u, v, 12, 12, 9) * .5f,
                (u, v) => .82f + .18f * Grain(u, v, 6, 6, 33),
                0, (u, v) => .08f + .1f * Grain(u, v, 8, 8, 4), 1.2f);
            return new[]
            {
                Paint(new Color(.37f, .21f, .11f), hide), Paint(new Color(.52f, .31f, .16f), band), Paint(new Color(1f, .8f, .42f), brass),
                Paint(new Color(.07f, .15f, .26f), cloth), Paint(new Color(.86f, .76f, .56f), cloth), Paint(new Color(.035f, .03f, .03f), cloth),
                Paint(new Color(.36f, .3f, .22f), cloth), Paint(new Color(.25f, .14f, .075f), hide), Paint(new Color(.07f, .055f, .045f), hide)
            };
        }

        // ---------------------------------------------------------------- tools

        // A smooth curve through the values vs at the places xs.
        static float Curve(float[] xs, float[] vs, float x)
        {
            int n = xs.Length;
            if (x <= xs[0]) return vs[0];
            if (x >= xs[n - 1]) return vs[n - 1];
            int i = 0; while (x > xs[i + 1]) i++;
            float t = (x - xs[i]) / (xs[i + 1] - xs[i]);
            float p0 = vs[Mathf.Max(i - 1, 0)], p1 = vs[i], p2 = vs[i + 1], p3 = vs[Mathf.Min(i + 2, n - 1)];
            return .5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t);
        }
        // Points right round, from the back.
        static Vector3[] Loop(int count, Pt at)
        {
            var row = new Vector3[count];
            for (int i = 0; i < count; i++) row[i] = at(Mathf.PI + i * Mathf.PI * 2f / count);
            return row;
        }
        static Vector3[] Row(int count, float from, float to, Pt at)
        {
            var row = new Vector3[count];
            for (int i = 0; i < count; i++) row[i] = at(Mathf.Lerp(from, to, i / (count - 1f)));
            return row;
        }
        // A line of stitches along the points, lying on a surface that faces the way facing gives.
        static void Stitch(TrailKit kit, IList<Vector3> line, System.Func<int, Vector3> facing)
        {
            for (int i = 0; i + 1 < line.Count; i++)
            {
                Vector3 a = line[i], b = line[i + 1], n = facing(i);
                if ((b - a).sqrMagnitude < 1e-8f) continue;
                kit.Slab((a + b) * .5f + n * .0006f, Quaternion.LookRotation(b - a, n), new Vector3(.0018f, .0015f, (b - a).magnitude * .62f), Thread);
            }
        }
        // A brass frame with rounded corners, its bar and its prong, lying on a surface that faces out.
        static void Buckle(TrailKit kit, Vector3 at, Vector3 right, Vector3 up, Vector3 facing, float halfWide, float halfTall, float bar)
        {
            float corner = Mathf.Min(halfWide, halfTall) * .42f;
            var rim = new List<Vector3>();
            for (int quarter = 0; quarter < 4; quarter++)
            {
                float sx = quarter == 0 || quarter == 3 ? 1 : -1, sy = quarter < 2 ? 1 : -1;
                for (int step = 0; step <= 6; step++)
                {
                    float a = (quarter * 90f + step * 15f) * Mathf.Deg2Rad;
                    rim.Add(at + right * (sx * (halfWide - corner) + Mathf.Cos(a) * corner) + up * (sy * (halfTall - corner) + Mathf.Sin(a) * corner));
                }
            }
            kit.Path(rim, true, bar, 10, Brass);
            Vector3 post = at - right * (halfWide * .45f);
            kit.Tube(post + up * halfTall, post - up * halfTall, bar * .8f, bar * .8f, 10, Brass);
            kit.Tube(post + facing * (bar * .9f), at + right * (halfWide * 1.08f) + facing * (bar * 1.5f), bar * .78f, bar * .45f, 10, Brass);
            kit.Ring(post + facing * (bar * .6f), up, bar * 1.25f, bar * .5f, 12, Brass, 6);
        }
        // A hole in the leather with a brass eyelet set in it.
        static void Eyelet(TrailKit kit, Vector3 at, Vector3 n, float size = .0056f)
        {
            kit.Ring(at + n * .0008f, n, size, size * .36f, 14, Brass, 6);
            kit.Tube(at - n * .001f, at + n * .0005f, size * .85f, size * .85f, 12, Dark);
        }
        static void Stud(TrailKit kit, Vector3 at, Vector3 n, float size = .0075f)
        {
            kit.Ring(at + n * .001f, n, size * 1.15f, size * .26f, 16, Brass, 6);
            kit.Tube(at, at + n * (size * .75f), size, size * .35f, 14, Brass);
        }

        Transform Part(string name, TrailKit kit)
        {
            var part = new GameObject(name);
            part.transform.SetParent(transform, false);
            var mesh = kit.Bake(name, paints, out var worn); owned.Add(mesh);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = worn;
            // Without arms or a head the shadow would not be the archer's.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return part.transform;
        }

        void Build()
        {
            paints = Skins();
            var torso=Part("Torso", Torso());
            BackDepth=torso.GetComponent<MeshFilter>().sharedMesh.bounds.min.z;
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                thigh[i] = Part(i == 0 ? "Thigh L" : "Thigh R", UpperLeg(side));
                shin[i] = Part(i == 0 ? "Shin L" : "Shin R", LowerLeg(side));
                foot[i] = Part(i == 0 ? "Boot L" : "Boot R", Shoe(side));
                if (!palm[i]) continue;
                sleeve[i] = Part(i == 0 ? "Sleeve L" : "Sleeve R", Sleeve());
            }
            quiver = Part("Quiver", QuiverKit());
            quiver.gameObject.SetActive(false);
            Pose();
        }

        // ---------------------------------------------------------------- quiver

        // The archer's quiver hangs on the right of the back from the strap, its mouth behind the right
        // shoulder, leaning out a little to that side. The bow lies flat on the back with its grip beside
        // the spine, next to the quiver, and leans as far the other way with its string outward (SlungBow):
        // from behind the two make a V and never touch. The bow's upper tip stands at the left shoulder and
        // the fletchings over the right one, where the hand reaches for them; the lower limb swings left,
        // away from the foot of the quiver.
        public static readonly Vector3 QuiverFoot = new Vector3(.045f, -.72f, -.297f), QuiverMouth = new Vector3(.14f, -.17f, -.311f);
        // Where the bow rides on the back, in the same space: the middle of its grip and its turn.
        public static readonly Vector3 SlungBow = new Vector3(-.04f, -.45f, -.27f);
        public static readonly Quaternion SlungBowTurn = Quaternion.Euler(0, 0, 8) * Quaternion.Euler(0, 90, 0);
        const int Sheaf = 9;
        Transform quiver;
        readonly List<GameObject> sheaf = new List<GameObject>();

        public bool Quiver { set { if (quiver) quiver.gameObject.SetActive(value); } }
        // The mouth of the quiver in the world, and which way the arrows come out of it.
        public Vector3 QuiverMouthWorld => transform.TransformPoint(QuiverMouth);
        public Vector3 QuiverOut => transform.TransformDirection(QuiverMouth - QuiverFoot).normalized;

        TrailKit QuiverKit()
        {
            var kit = new TrailKit(Count);
            Vector3 foot = QuiverFoot, mouth = QuiverMouth, axis = (mouth - foot).normalized;
            float length = (mouth - foot).magnitude;
            Vector3 middle = (foot + mouth) * .5f;
            // Across the back and out from it, square to the quiver.
            Vector3 across = Vector3.Cross(Vector3.forward, axis).normalized, outward = Vector3.Cross(axis, across).normalized;
            if (outward.z > 0) outward = -outward;
            System.Func<float, float> width = t => Mathf.Lerp(.049f, .058f, t);
            // The leather body, a stiff cap of darker hide at the foot, and a flared collar at the mouth
            // with a rolled rim; inside it is dark.
            kit.Tube(foot + axis * .02f, mouth - axis * .03f, width(.03f), width(.95f), 28, Jerkin);
            kit.Tube(foot - axis * .012f, foot + axis * .045f, .046f, .052f, 28, Boot);
            kit.Ring(foot + axis * .045f, axis, .0525f, .0032f, 30, Brass);
            kit.Tube(mouth - axis * .045f, mouth, .059f, .065f, 28, Strap);
            kit.Ring(mouth, axis, .065f, .0055f, 32, Strap);
            kit.Tube(mouth - axis * .004f, mouth + axis * .0008f, .06f, .06f, 28, Dark);
            kit.Ring(mouth - axis * .056f, axis, .0596f, .0034f, 30, Brass);
            // Two loops of strap hold it, each with a brass stud on its outer face.
            foreach (float t in new[] { .32f, .74f })
            {
                Vector3 at = foot + axis * (length * t);
                float r = width(t) + .0045f;
                var band = new[] { Loop(40, a => at + axis * .017f + (across * Mathf.Sin(a) + outward * Mathf.Cos(a)) * r),
                                   Loop(40, a => at - axis * .017f + (across * Mathf.Sin(a) + outward * Mathf.Cos(a)) * r) };
                kit.Grid(band, true, Strap, at, 6.25f, 1f / .034f);
                kit.Ring(at + axis * .017f, axis, r, .0022f, 40, Strap);
                kit.Ring(at - axis * .017f, axis, r, .0022f, 40, Strap);
                Stud(kit, at + outward * (r + .001f), outward, .0068f);
            }
            // A seam down the outer face, and three brass studs set along it between the loops.
            var seam = new List<Vector3>();
            for (float s = .06f; s < length - .06f; s += .011f)
            {
                float t = s / length;
                if (Mathf.Abs(t - .32f) < .05f || Mathf.Abs(t - .74f) < .05f) continue;
                seam.Add(foot + axis * s + (outward * Mathf.Cos(.5f) + across * Mathf.Sin(.5f)) * (width(t) + .0008f));
            }
            Vector3 seamFace = outward * Mathf.Cos(.5f) + across * Mathf.Sin(.5f);
            Stitch(kit, seam, i => seamFace);
            foreach (float t in new[] { .45f, .53f, .61f })
                Stud(kit, foot + axis * (length * t) + outward * width(t), outward, .0052f);
            return kit;
        }

        // Copies of the arrow stand in the mouth of the quiver, nocks up and fletchings showing.
        public void Stock(GameObject arrow)
        {
            if (!quiver || !arrow || sheaf.Count > 0) return;
            Vector3 axis = (QuiverMouth - QuiverFoot).normalized;
            Vector3 across = Vector3.Cross(Vector3.forward, axis).normalized, outward = Vector3.Cross(axis, across).normalized;
            for (int i = 0; i < Sheaf; i++)
            {
                // Spread over the mouth, a little apart at the top as arrows fall in a quiver.
                float a = i * 2.4f, r = Mathf.Sqrt((i + .5f) / Sheaf) * .035f;
                Vector3 off = across * (Mathf.Cos(a) * r) + outward * (Mathf.Sin(a) * r);
                float stick = .19f + .035f * ((i * 7) % 5) / 4f;
                var copy = Instantiate(arrow, quiver, false);
                copy.name = "Arrow " + (i + 1);
                Vector3 down = -(axis + off * 1.4f).normalized;
                copy.transform.localPosition = QuiverMouth + off - down * stick;
                copy.transform.localRotation = Quaternion.LookRotation(down, outward) * Quaternion.Euler(0, 0, i * 47);
                copy.transform.localScale = Vector3.one;
                foreach (var r2 in copy.GetComponentsInChildren<Renderer>(true)) r2.shadowCastingMode = ShadowCastingMode.Off;
                copy.SetActive(true);
                sheaf.Add(copy);
            }
        }

        // The fingers take the arrow nearest them: it moves to the end of those that show, so that it is
        // the one that goes when one fewer shows. Returns where its nock stands.
        public Vector3 Take(Vector3 near)
        {
            int shown = 0;
            while (shown < sheaf.Count && sheaf[shown].activeSelf) shown++;
            if (shown == 0) return near;
            int best = 0; float least = float.MaxValue;
            for (int i = 0; i < shown; i++)
            {
                float d = (sheaf[i].transform.position - near).sqrMagnitude;
                if (d < least) { least = d; best = i; }
            }
            var taken = sheaf[best]; sheaf[best] = sheaf[shown - 1]; sheaf[shown - 1] = taken;
            return taken.transform.position;
        }

        // As many arrows show as are left in the quiver, up to a sheaf. While one is still being drawn
        // out of the mouth its place stays empty, even when there are more behind it.
        public void ShowArrows(int count, bool drawing = false)
        {
            if (drawing) count = Mathf.Min(count, sheaf.Count - 1);
            for (int i = 0; i < sheaf.Count; i++) if (sheaf[i].activeSelf != i < count) sheaf[i].SetActive(i < count);
        }

        // ---------------------------------------------------------------- torso

        // The trunk from the seat to the neck, standing straight, its middle a hand behind the eyes so
        // that they see down past the chest: height from the eyes, half its width, half its depth,
        // and how far ahead of the eyes its middle lies.
        static readonly float[] High = { -.82f, -.75f, -.68f, -.62f, -.55f, -.45f, -.34f, -.24f, -.17f, -.12f };
        static readonly float[] Wide = { .15f, .172f, .178f, .168f, .168f, .178f, .195f, .205f, .185f, .075f };
        static readonly float[] Deep = { .105f, .118f, .12f, .115f, .114f, .112f, .11f, .105f, .09f, .065f };
        static readonly float[] Fore = { Spine, Spine, Spine, Spine, Spine, -.132f, -.136f, -.14f, -.145f, -.15f };

        // On the trunk at an angle round it (0 straight ahead, positive to the right), off from its surface.
        static Vector3 Skin(float angle, float y, float off)
        {
            return new Vector3((Curve(High, Wide, y) + off) * Mathf.Sin(angle), y, Curve(High, Fore, y) + (Curve(High, Deep, y) + off) * Mathf.Cos(angle));
        }
        static Vector3 Out(float angle, float y)
        {
            return new Vector3(Mathf.Sin(angle) / Curve(High, Wide, y), 0, Mathf.Cos(angle) / Curve(High, Deep, y)).normalized;
        }
        static Vector3 Along(float angle, float y) { return (Skin(angle + .01f, y, 0) - Skin(angle - .01f, y, 0)).normalized; }

        TrailKit Torso()
        {
            var kit = new TrailKit(Count);
            Vector3 core = new Vector3(0, -.42f, Spine);

            // The tunic.
            var cloth = new Vector3[40][];
            for (int r = 0; r < cloth.Length; r++) { float y = Mathf.Lerp(High[0], -.12f, r / 39f); cloth[r] = Loop(72, a => Skin(a, y, 0)); }
            kit.Grid(cloth, true, Tunic, core, 7f, 7f);

            // The jerkin over it: two leather halves that meet at the lacing, with a scalloped skirt under the belt.
            for (int side = -1; side <= 1; side += 2)
            {
                const int Rows = 34, Cols = 46;
                var half = new Vector3[Rows][];
                for (int r = 0; r < Rows; r++)
                {
                    half[r] = new Vector3[Cols];
                    for (int c = 0; c < Cols; c++)
                    {
                        float u = c / (Cols - 1f);
                        float hem = BeltTop - .107f - .014f * Mathf.Abs(Mathf.Sin(Mathf.Lerp(.12f, 2.88f, u) * 8f));
                        float y = Mathf.Lerp(hem, -.14f, r / (Rows - 1f));
                        float angle = side * Mathf.Lerp(Mathf.Asin(.02f / Curve(High, Wide, y)), 2.88f, u);
                        half[r][c] = Skin(angle, y, .006f + Mathf.Max(0, BeltFoot - y) * 1.2f);
                    }
                }
                kit.Grid(half, false, Jerkin, core, 8f, 8f);
                // Its edges are rolled.
                var front = new Vector3[Rows];
                for (int r = 0; r < Rows; r++) front[r] = half[r][0];
                kit.Path(front, false, .0036f, 8, Jerkin);
                kit.Path(half[0], false, .0032f, 8, Jerkin);
                // A seam down each side of the front, piped and stitched.
                var seam = new List<Vector3>(); var piping = new List<Vector3>();
                for (float y = BeltTop + .005f; y < -.2f; y += .0115f) { seam.Add(Skin(side * .66f, y, .0064f)); piping.Add(Skin(side * .72f, y, .0062f)); }
                int at = side;
                Stitch(kit, seam, i => Out(at * .66f, seam[i].y));
                kit.Path(piping, false, .0024f, 6, Jerkin);
            }

            // The lacing: brass eyelets down both edges and a cord crossing between them.
            var holes = new List<Vector3>[] { new List<Vector3>(), new List<Vector3>() };
            for (float y = BeltTop + .022f; y < -.19f; y += .03f)
                for (int i = 0; i < 2; i++)
                {
                    float angle = (i == 0 ? -1 : 1) * Mathf.Asin(.036f / Curve(High, Wide, y));
                    Vector3 hole = Skin(angle, y, .0068f);
                    Eyelet(kit, hole, Out(angle, y));
                    holes[i].Add(hole + Vector3.forward * .0032f);
                }
            for (int i = 0; i + 1 < holes[0].Count; i++)
            {
                kit.Tube(holes[0][i], holes[1][i + 1], .0023f, .0023f, 8, Thread);
                kit.Tube(holes[1][i], holes[0][i + 1], .0023f, .0023f, 8, Thread);
            }
            kit.Tube(holes[0][0], holes[1][0], .0023f, .0023f, 8, Thread);

            // The quiver's strap, from the right shoulder across to the left hip.
            const int Links = 44;
            var upper = new Vector3[Links + 1]; var lower = new Vector3[Links + 1]; var mid = new Vector3[Links + 1];
            System.Func<float, float> turn = t => Mathf.Lerp(.74f, -1.36f, t), rise = t => Mathf.Lerp(-.17f, BeltTop, t);
            for (int i = 0; i <= Links; i++)
            {
                float t = i / (float)Links;
                upper[i] = Skin(turn(t), rise(t) + .023f, .0112f); lower[i] = Skin(turn(t), rise(t) - .023f, .0112f); mid[i] = Skin(turn(t), rise(t), .0118f);
            }
            kit.Grid(new[] { upper, lower }, false, Strap, core, 6.25f, 1f / .046f);
            kit.Path(upper, false, .0027f, 6, Strap);
            kit.Path(lower, false, .0027f, 6, Strap);
            var sewnHigh = new List<Vector3>(); var sewnLow = new List<Vector3>();
            for (float t = 0; t <= 1f; t += .0155f)
            {
                if (Mathf.Abs(t - .5f) < .06f) continue;
                sewnHigh.Add(Skin(turn(t), rise(t) + .0145f, .0116f)); sewnLow.Add(Skin(turn(t), rise(t) - .0145f, .0116f));
            }
            Stitch(kit, sewnHigh, i => Out(0, sewnHigh[i].y));
            Stitch(kit, sewnLow, i => Out(0, sewnLow[i].y));
            {
                Vector3 run = (mid[Links / 2 + 1] - mid[Links / 2 - 1]).normalized, face = Out(turn(.5f), rise(.5f));
                Buckle(kit, mid[Links / 2] + face * .004f, run, Vector3.Cross(face, run).normalized, face, .03f, .033f, .0052f);
                foreach (float t in new[] { .64f, .7f, .76f, .82f, .88f })
                    Eyelet(kit, Skin(turn(t), rise(t), .0118f), Out(turn(t), rise(t)), .0048f);
            }
            // And on round the back, from the left hip up under the quiver to the right shoulder.
            {
                const int Back = 72;
                var high = new Vector3[Back + 1]; var low = new Vector3[Back + 1];
                System.Func<float, float> round = t => Mathf.Lerp(-1.36f, .74f - Mathf.PI * 2, t), climb = t => Mathf.Lerp(BeltTop, -.17f, t);
                for (int i = 0; i <= Back; i++)
                {
                    float t = i / (float)Back;
                    high[i] = Skin(round(t), climb(t) + .023f, .0112f); low[i] = Skin(round(t), climb(t) - .023f, .0112f);
                }
                kit.Grid(new[] { high, low }, false, Strap, core, 6.25f, 1f / .046f);
                kit.Path(high, false, .0027f, 6, Strap);
                kit.Path(low, false, .0027f, 6, Strap);
            }

            // The belt.
            var hoop = new[]
            {
                Loop(96, a => Skin(a, BeltTop, .002f)), Loop(96, a => Skin(a, BeltTop, .0125f)), Loop(96, a => Skin(a, BeltTop - .0035f, .0145f)),
                Loop(96, a => Skin(a, BeltFoot + .0035f, .0145f)), Loop(96, a => Skin(a, BeltFoot, .0125f)), Loop(96, a => Skin(a, BeltFoot, .002f))
            };
            kit.Grid(hoop, true, Strap, core, 6.25f, 1f / .078f);
            kit.Path(hoop[1], true, .0028f, 6, Strap);
            kit.Path(hoop[4], true, .0028f, 6, Strap);
            var beltHigh = new List<Vector3>(); var beltLow = new List<Vector3>(); var turns = new List<float>();
            for (float a = .26f; a < Mathf.PI * 2 - .26f; a += .037f)
            {
                beltHigh.Add(Skin(a, BeltTop - .012f, .0148f)); beltLow.Add(Skin(a, BeltFoot + .012f, .0148f)); turns.Add(a);
            }
            Stitch(kit, beltHigh, i => Out(turns[i], BeltTop));
            Stitch(kit, beltLow, i => Out(turns[i], BeltTop));
            float waist = (BeltTop + BeltFoot) * .5f;
            Buckle(kit, Skin(0, waist, .0225f), Vector3.right, Vector3.up, Vector3.forward, .041f, .043f, .0068f);
            // The end of the belt comes through the buckle and under its keeper, with spare holes in it.
            var tongue = new[] { Row(14, -.06f, .5f, a => Skin(a, waist + .021f, .0185f)), Row(14, -.06f, .5f, a => Skin(a, waist - .021f, .0185f)) };
            kit.Grid(tongue, false, Strap, core, 6.25f, 1f / .042f);
            kit.Path(tongue[0], false, .0024f, 6, Strap);
            kit.Path(tongue[1], false, .0024f, 6, Strap);
            kit.Slab(Skin(.36f, waist, .019f), Quaternion.LookRotation(Along(.36f, waist), Out(.36f, waist)), new Vector3(.072f, .009f, .014f), Jerkin);
            foreach (float a in new[] { .2f, .28f, .44f }) Eyelet(kit, Skin(a, waist, .0192f), Out(a, waist), .0046f);
            foreach (float a in new[] { -.2f, -.29f, -.38f }) Stud(kit, Skin(a, waist, .0148f), Out(a, waist));

            // A flapped pouch on the left of the buckle.
            {
                const float Angle = -1.5f;
                Vector3 n = Out(Angle, waist), right = Along(Angle, waist), middle = Skin(Angle, BeltTop - .047f, .0145f + .03f);
                float[] level = { -.058f, -.05f, -.03f, .03f, .045f, .051f, .054f, .0552f }, size = { .55f, .9f, 1f, 1f, .97f, .84f, .55f, .2f };
                var box = new Vector3[level.Length][];
                for (int r = 0; r < level.Length; r++)
                {
                    float y = level[r], s = size[r];
                    box[r] = Loop(44, a =>
                    {
                        float c = Mathf.Cos(a), q = Mathf.Sin(a);
                        return middle + Vector3.up * y + right * (.046f * s * Mathf.Sign(q) * Mathf.Pow(Mathf.Abs(q), .5f)) + n * (.03f * s * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), .5f));
                    });
                }
                kit.Grid(box, true, Jerkin, middle, 9f, 9f);
                // The edge of its flap, the strap that shuts it and its stud.
                var lip = Row(26, -Mathf.PI * .5f, Mathf.PI * .5f, a =>
                {
                    float c = Mathf.Cos(a), q = Mathf.Sin(a);
                    return middle + Vector3.up * (.012f - .012f * c) + right * (.048f * Mathf.Sign(q) * Mathf.Pow(Mathf.Abs(q), .5f)) + n * (.032f * Mathf.Pow(Mathf.Abs(c), .5f));
                });
                kit.Path(lip, false, .003f, 8, Strap);
                kit.Slab(middle + Vector3.up * .056f + n * .002f, Quaternion.LookRotation(n, Vector3.up), new Vector3(.02f, .004f, .068f), Strap);
                kit.Slab(middle + Vector3.up * .028f + n * .0325f, Quaternion.LookRotation(Vector3.up, n), new Vector3(.02f, .004f, .06f), Strap);
                Stud(kit, middle + Vector3.up * .006f + n * .0345f, n, .0065f);
                Stud(kit, middle + Vector3.up * .0545f, Vector3.up, .0075f);
                var sewn = Loop(40, a => middle + Vector3.up * .0525f + right * (.035f * Mathf.Sin(a)) + n * (.021f * Mathf.Cos(a)));
                Stitch(kit, sewn, i => Vector3.up);
            }
            // A drawstring purse on the right.
            {
                const float Angle = 1.5f;
                Vector3 n = Out(Angle, waist), middle = Skin(Angle, BeltTop - .052f, .0145f + .034f);
                float[] level = { -.052f, -.046f, -.022f, .006f, .026f, .034f, .04f }, girth = { .008f, .028f, .037f, .031f, .014f, .02f, .013f };
                var bag = new Vector3[level.Length][];
                for (int r = 0; r < level.Length; r++)
                {
                    float y = level[r], g = girth[r], pleat = Mathf.InverseLerp(-.022f, .026f, y) * .1f;
                    bag[r] = Loop(48, a => middle + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (g * (1 + pleat * Mathf.Sin(a * 9f))) + Vector3.up * y);
                }
                kit.Grid(bag, true, Jerkin, middle, 9f, 9f);
                kit.Ring(middle + Vector3.up * .026f, Vector3.up, .0155f, .0024f, 20, Thread, 6);
                kit.Tube(middle + Vector3.up * .028f - n * .014f, Skin(Angle, BeltTop - .006f, .015f), .0022f, .0022f, 6, Thread);
                kit.Tube(middle + Vector3.up * .026f + n * .016f, middle + Vector3.up * .004f + n * .034f, .0022f, .0022f, 6, Thread);
                kit.Tube(middle + Vector3.up * .004f + n * .034f, middle + Vector3.up * -.004f + n * .035f, .0042f, .0042f, 10, Brass);
            }

            // A cup at each hip for a flask: tooled leather between two brass bands, studded, hung from the belt.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 at = Flask(side), hang = Skin(side * .82f, waist, .0145f);
                kit.Tube(at + Vector3.down * .101f, at + Vector3.down * .047f, .044f, .0655f, 32, Jerkin);
                kit.Ring(at + Vector3.down * .047f, Vector3.up, .0665f, .0056f, 36, Brass, 8);
                kit.Ring(at + Vector3.down * .09f, Vector3.up, .0495f, .004f, 30, Brass, 8);
                Vector3 inward = hang - at; inward.y = 0; inward.Normalize();
                Vector3 rim = at + inward * .062f + Vector3.down * .05f, grip = hang + Vector3.down * .004f;
                kit.Slab((rim + grip) * .5f, Quaternion.LookRotation(grip - rim, Vector3.up), new Vector3(.03f, .036f, (grip - rim).magnitude + .012f), Strap);
                Stud(kit, (rim + grip) * .5f + Vector3.up * .018f, Vector3.up, .0052f);
                float facing = Mathf.Atan2(-inward.x, -inward.z);
                for (int stud = -2; stud <= 2; stud++)
                {
                    float a = facing + stud * 24f * Mathf.Deg2Rad;
                    Vector3 away = new Vector3(Mathf.Sin(a), .28f, Mathf.Cos(a)).normalized;
                    Vector3 set = at + new Vector3(Mathf.Sin(a) * .058f, -.068f, Mathf.Cos(a) * .058f);
                    kit.Tube(set - away * .001f, set + away * .0046f, .0046f, .002f, 10, Brass);
                }
            }

            // The skirt of the tunic, split at the front, spreading over the thighs in folds, with a gold hem.
            for (int side = -1; side <= 1; side += 2)
            {
                const int Rows = 16, Cols = 44;
                var fall = new Vector3[Rows][];
                for (int r = 0; r < Rows; r++)
                {
                    float t = r / (Rows - 1f), y = Mathf.Lerp(BeltFoot + .004f, BeltTop - .3f, t);
                    fall[r] = Row(Cols, .14f, 2.9f, a => Skin(side * a, y, .008f + .07f * Mathf.Pow(t, .9f) + .011f * t * Mathf.Sin(a * 13f)));
                }
                kit.Grid(fall, false, Tunic, new Vector3(0, BeltTop - .2f, Spine), 7f, 7f);
                kit.Path(fall[Rows - 1], false, .0034f, 8, Brass);
                var edge = new Vector3[Rows]; var band = new Vector3[Cols];
                for (int r = 0; r < Rows; r++) edge[r] = fall[r][0];
                for (int c = 0; c < Cols; c++) band[c] = Vector3.Lerp(fall[Rows - 3][c], fall[Rows - 2][c], .5f) + Out(side * Mathf.Lerp(.14f, 2.9f, c / (Cols - 1f)), BeltTop - .2f) * .002f;
                kit.Path(edge, false, .003f, 8, Brass);
                kit.Path(band, false, .0022f, 6, Brass);
            }
            return kit;
        }

        // ---------------------------------------------------------------- legs

        // On the thigh: from 0 at the hip to 1 at the knee, down its own -Y, with +Z to the front.
        static Vector3 OnThigh(float angle, float s, float off)
        {
            float k = Mathf.Clamp01(s), cap = s < 0 ? Mathf.Sqrt(Mathf.Max(0, 1 - s * s / .0049f)) : 1;
            float x = Mathf.Lerp(.09f, .064f, k) * cap + off, z = Mathf.Lerp(.094f, .068f, k) * cap + off;
            return new Vector3(x * Mathf.Sin(angle), -Thigh * s, .012f * Mathf.Sin(Mathf.PI * k) + z * Mathf.Cos(angle));
        }
        TrailKit UpperLeg(int side)
        {
            var kit = new TrailKit(Count);
            Vector3 core = new Vector3(0, -Thigh * .5f, 0);
            var rows = new Vector3[30][];
            for (int r = 0; r < rows.Length; r++) { float s = Mathf.Lerp(-.07f, 1.03f, r / 29f); rows[r] = Loop(44, a => OnThigh(a, s, 0)); }
            kit.Grid(rows, true, Hose, core, 7f, 7f);
            // The seam down the outside.
            kit.Path(Row(24, .02f, 1f, s => OnThigh(side * Mathf.PI * .5f, s, .0008f)), false, .0022f, 6, Dark);
            // A strap round the thigh with its buckle to the front.
            var band = new[] { Loop(44, a => OnThigh(a, .5f, .0045f)), Loop(44, a => OnThigh(a, .57f, .0045f)) };
            kit.Grid(band, true, Strap, core, 6.25f, 1f / .0385f);
            kit.Path(band[0], true, .0024f, 6, Strap);
            kit.Path(band[1], true, .0024f, 6, Strap);
            float turn = side * .5f;
            Vector3 face = new Vector3(Mathf.Sin(turn), 0, Mathf.Cos(turn));
            Buckle(kit, OnThigh(turn, .535f, .0085f), Vector3.Cross(Vector3.up, face), Vector3.up, face, .017f, .022f, .0036f);
            return kit;
        }

        static readonly float[] Down = { 0, .22f, .5f, .8f, 1f }, Girth = { .058f, .061f, .05f, .044f, .045f };
        // On the shin: from 0 at the knee to 1 at the ankle.
        static Vector3 OnShin(float angle, float s, float off)
        {
            float cap = s < 0 ? Mathf.Sqrt(Mathf.Max(0, 1 - s * s / .0064f)) : 1;
            float r = Curve(Down, Girth, Mathf.Clamp01(s)) * cap + off;
            return new Vector3(r * Mathf.Sin(angle), -Shin * s, -.012f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(s)) + r * Mathf.Cos(angle));
        }
        TrailKit LowerLeg(int side)
        {
            var kit = new TrailKit(Count);
            Vector3 core = new Vector3(0, -Shin * .5f, 0);
            var rows = new Vector3[16][];
            for (int r = 0; r < rows.Length; r++) { float s = Mathf.Lerp(-.079f, .46f, r / 15f); rows[r] = Loop(40, a => OnShin(a, s, 0)); }
            kit.Grid(rows, true, Hose, core, 7f, 7f);

            // The boot: its shaft to the ankle and a cuff turned down at the top.
            var shaft = new Vector3[20][];
            for (int r = 0; r < shaft.Length; r++) { float s = Mathf.Lerp(.36f, 1.04f, r / 19f); shaft[r] = Loop(40, a => OnShin(a, s, .009f)); }
            kit.Grid(shaft, true, Boot, core, 8f, 8f);
            var cuff = new[]
            {
                Loop(40, a => OnShin(a, .3f, .008f)), Loop(40, a => OnShin(a, .295f, .018f)), Loop(40, a => OnShin(a, .31f, .0235f)),
                Loop(40, a => OnShin(a, .42f, .022f)), Loop(40, a => OnShin(a, .435f, .016f)), Loop(40, a => OnShin(a, .43f, .009f))
            };
            kit.Grid(cuff, true, Boot, core, 8f, 8f);
            kit.Path(cuff[2], true, .0034f, 8, Boot);
            kit.Path(cuff[3], true, .0034f, 8, Boot);
            Stitch(kit, Loop(64, a => OnShin(a, .4f, .0228f)), i => { float a = Mathf.PI + i * Mathf.PI * 2f / 64; return new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); });
            // Two straps buckled on the outside.
            foreach (float s in new[] { .6f, .82f })
            {
                var band = new[] { Loop(40, a => OnShin(a, s - .016f, .0118f)), Loop(40, a => OnShin(a, s + .016f, .0118f)) };
                kit.Grid(band, true, Strap, core, 6.25f, 1f / .0166f);
                kit.Path(band[0], true, .002f, 6, Strap);
                kit.Path(band[1], true, .002f, 6, Strap);
                float turn = side * .9f;
                Vector3 face = new Vector3(Mathf.Sin(turn), 0, Mathf.Cos(turn));
                Buckle(kit, OnShin(turn, s, .015f), Vector3.Cross(Vector3.up, face), Vector3.up, face, .013f, .017f, .003f);
            }
            // The seam up the front of the shaft.
            kit.Path(Row(16, .44f, 1f, s => OnShin(0, s, .0098f)), false, .0022f, 6, Dark);

            // A leather cop over the knee, rimmed, riveted and strapped behind.
            const int Rows = 12, Cols = 22;
            var cop = new Vector3[Rows][];
            for (int r = 0; r < Rows; r++)
            {
                float v = Mathf.Lerp(-1, 1, r / (Rows - 1f));
                cop[r] = Row(Cols, -1, 1, u =>
                {
                    float off = .011f + .017f * Mathf.Cos(u * Mathf.PI * .5f) * Mathf.Cos(v * Mathf.PI * .5f), a = u * 1.15f * (1 - .25f * v * v);
                    return new Vector3((.062f + off) * Mathf.Sin(a), -.012f - v * .068f, .004f + (.062f + off) * Mathf.Cos(a));
                });
            }
            kit.Grid(cop, false, Jerkin, new Vector3(0, -.01f, 0), 9f, 9f);
            var rim = new List<Vector3>();
            for (int c = 0; c < Cols; c++) rim.Add(cop[0][c]);
            for (int r = 1; r < Rows; r++) rim.Add(cop[r][Cols - 1]);
            for (int c = Cols - 2; c >= 0; c--) rim.Add(cop[Rows - 1][c]);
            for (int r = Rows - 2; r > 0; r--) rim.Add(cop[r][0]);
            kit.Path(rim, true, .0034f, 8, Strap);
            foreach (int r in new[] { 2, Rows - 3 }) foreach (int c in new[] { 2, Cols - 3 })
                Stud(kit, cop[r][c], (cop[r][c] - new Vector3(0, cop[r][c].y, 0)).normalized, .0052f);
            kit.Ring(new Vector3(0, -.012f, .002f), Vector3.up, .066f, .0042f, 30, Strap, 6);
            return kit;
        }

        // The boot's foot, from the ankle: how far along, half its width, and how high its top stands.
        static readonly float[] Fore2 = { -.075f, -.06f, -.02f, .03f, .09f, .15f, .19f, .212f };
        static readonly float[] Broad = { .012f, .038f, .047f, .05f, .055f, .052f, .038f, .01f };
        static readonly float[] Crown = { -.03f, .02f, .05f, .034f, -.012f, -.03f, -.04f, -.055f };
        const float Tread = -.068f;
        static Vector3 OnFoot(float angle, float z, float off)
        {
            float w = Curve(Fore2, Broad, z) + off, top = Curve(Fore2, Crown, z) + off, middle = (top + Tread) * .5f, half = (top - Tread) * .5f, q = Mathf.Sin(angle);
            return new Vector3(w * Mathf.Cos(angle), middle + half * (q >= 0 ? q : -Mathf.Pow(-q, .55f)), z);
        }
        TrailKit Shoe(int side)
        {
            var kit = new TrailKit(Count);
            Vector3 core = new Vector3(0, -.03f, .06f);
            var rows = new Vector3[30][];
            for (int r = 0; r < rows.Length; r++) { float z = Mathf.Lerp(-.075f, .212f, r / 29f); rows[r] = Loop(36, a => OnFoot(a, z, 0)); }
            kit.Grid(rows, true, Boot, core, 8f, 8f);
            // The sole, a little wider than the boot.
            Pt edge = a =>
            {
                float z = .0685f - .1435f * Mathf.Cos(a);
                return new Vector3((Curve(Fore2, Broad, z) + .006f) * Mathf.Clamp(Mathf.Sin(a) * 3f, -1, 1), 0, z);
            };
            var sole = new[]
            {
                Loop(56, a => Vector3.Scale(edge(a), new Vector3(.9f, 0, 1)) + Vector3.up * (Tread + .008f)), Loop(56, a => edge(a) + Vector3.up * (Tread + .002f)),
                Loop(56, a => edge(a) + Vector3.up * -Ankle), Loop(56, a => Vector3.Scale(edge(a), new Vector3(.8f, 0, .96f)) + Vector3.up * -Ankle)
            };
            kit.Grid(sole, true, Sole, new Vector3(0, -.075f, .06f), 8f, 8f);
            // The seam of the toe cap, and a strap over the instep buckled on the outside.
            kit.Path(Row(18, .12f, Mathf.PI - .12f, a => OnFoot(a, .135f, .0012f)), false, .0024f, 6, Dark);
            var over = Row(20, .05f, Mathf.PI - .05f, a => OnFoot(a, .035f, .003f));
            var back = Row(20, .05f, Mathf.PI - .05f, a => OnFoot(a, .06f, .003f));
            kit.Grid(new[] { back, over }, false, Strap, core, 6.25f, 1f / .026f);
            kit.Path(over, false, .0022f, 6, Strap);
            kit.Path(back, false, .0022f, 6, Strap);
            float turn = side > 0 ? .5f : Mathf.PI - .5f;
            Vector3 at = OnFoot(turn, .0475f, .006f), face = new Vector3(Mathf.Cos(turn), Mathf.Sin(turn), 0).normalized;
            Buckle(kit, at, Vector3.Cross(face, Vector3.forward).normalized, Vector3.forward, face, .012f, .015f, .0028f);
            return kit;
        }

        // ---------------------------------------------------------------- arms

        // The upper arm, up its own +Y from the elbow, as long as an upper arm is.
        TrailKit Sleeve()
        {
            var kit = new TrailKit(Count);
            const int Rows = 30;
            var rows = new Vector3[Rows][];
            for (int r = 0; r < Rows; r++)
            {
                float s = Mathf.Lerp(-.19f, 1.12f, r / (Rows - 1f));
                // Round at the elbow, filling out towards the shoulder, in soft folds.
                float cap = s < 0 ? Mathf.Sqrt(Mathf.Max(0, 1 - s * s / .0361f)) : s > 1 ? Mathf.Sqrt(Mathf.Max(0, 1 - (s - 1) * (s - 1) / .0144f)) : 1;
                float girth = (Mathf.Lerp(.055f, .068f, Mathf.Clamp01(s)) + .0025f * Mathf.Sin(s * 26f)) * cap;
                rows[r] = Loop(40, a => new Vector3(girth * Mathf.Sin(a), Upper * s, girth * .94f * Mathf.Cos(a)));
            }
            kit.Grid(rows, true, Tunic, new Vector3(0, Upper * .5f, 0), 7f, 7f);
            return kit;
        }

        // An arm bends twice. At the wrist the glove's own forearm turns away from the line of the
        // hand, towards an elbow that hangs below and outside it; from that elbow the upper arm
        // heads for the shoulder. The forearm is as long as it is; the upper arm, which the eyes only
        // ever see end on, runs as far as the shoulder so that it never stops short in view.
        // In the headset the hands float: a glove and its gauntlet, no arm behind them to twist when the
        // hand moves faster or further than an arm could.
        public static bool FloatingHands = true;

        void Arms()
        {
            for (int i = 0; i < 2; i++)
            {
                if (!sleeve[i]) continue;
                if (headset && FloatingHands)
                {
                    if (sleeve[i].gameObject.activeSelf) sleeve[i].gameObject.SetActive(false);
                    if (fore[i]) fore[i].localRotation = rest[i];
                    continue;
                }
                int side = i == 0 ? -1 : 1;
                // A controller that has lost its tracking leaves its hand far out of any arm's reach.
                bool shown = palm[i] && palm[i].gameObject.activeInHierarchy &&
                    (palm[i].position - transform.TransformPoint(new Vector3(Shoulder.x * side, Shoulder.y, Shoulder.z))).sqrMagnitude < 1.21f * scale * scale;
                if (sleeve[i].gameObject.activeSelf != shown) sleeve[i].gameObject.SetActive(shown);
                if (!shown) continue;
                if (!fore[i])
                {
                    foreach (var bone in palm[i].GetComponentsInChildren<Transform>(true))
                        if (bone.name.StartsWith("Forearm")) { fore[i] = bone; rest[i] = bone.localRotation; break; }
                    // The glove is turned on its palm while it holds the bow in the headset.
                    glove[i] = palm[i].Find(i == 0 ? "Hand_L" : "Hand_R");
                }
                Vector3 wrist = fore[i] ? fore[i].position : palm[i].TransformPoint(0, 0, -Wrist);
                Vector3 root = transform.TransformPoint(new Vector3(Shoulder.x * side, Shoulder.y, Shoulder.z));
                Vector3 hang = transform.TransformDirection(new Vector3(.45f * side, -.85f, -.25f).normalized);
                Vector3 straight = -(glove[i] ? glove[i] : palm[i]).forward;
                // A wrist bends only a little, so the arm runs straight on from the hand as it was posed.
                Vector3 along = Vector3.RotateTowards(straight, ((root - wrist).normalized + hang).normalized, 14f * Mathf.Deg2Rad, 0);
                if (fore[i])
                {
                    fore[i].localRotation = rest[i];
                    fore[i].rotation = Quaternion.FromToRotation(straight, along) * fore[i].rotation;
                }
                Vector3 bend = wrist + along * Forearm, up = (root - bend).normalized;
                Vector3 front = Vector3.ProjectOnPlane(-along, up);
                if (front.sqrMagnitude < 1e-4f) front = Vector3.ProjectOnPlane(transform.forward, up);
                sleeve[i].SetPositionAndRotation(bend, Quaternion.LookRotation(front.normalized, up));
                sleeve[i].localScale = new Vector3(1, Mathf.Max(1, (root - bend).magnitude / (Upper * scale)), 1);
            }
        }

        // ---------------------------------------------------------------- motion

        static void Aim(Transform part, Vector3 from, Vector3 to, Vector3 front)
        {
            Vector3 up = (from - to).normalized;
            part.SetPositionAndRotation(from, Quaternion.LookRotation(Vector3.ProjectOnPlane(front, up).normalized, up));
        }

        void Pose()
        {
            if (!frame || !eye) return;
            Place();
            float floor = frame.position.y, dt = Time.deltaTime;
            // The body walks where its middle goes: in the headset the eyes also lean and turn on the spot.
            Vector3 spot = transform.position; spot.y = 0;
            if (moved && dt > 1e-5f)
            {
                Vector3 velocity = (spot - last) / dt;
                float speed = velocity.magnitude;
                // A jump across the map is far faster than a run: an archer with the haste elixir runs at 11 m/s.
                if (speed > 16f) speed = 0;
                pace = Mathf.MoveTowards(pace, Mathf.Clamp01(speed / 2.2f), dt * 4f);
                if (speed > .2f) heading = Vector3.Lerp(heading, velocity / speed, Mathf.Clamp01(dt * 10f)).normalized;
                stride += speed * dt / (.8f * scale) * Mathf.PI;
            }
            last = spot; moved = true;
            float thighLength = Thigh * scale, shinLength = Shin * scale;
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                Vector3 hip = transform.TransformPoint(new Vector3(Hip.x * side, Hip.y, Hip.z));
                float phase = stride + (i == 0 ? 0 : Mathf.PI), swing = Mathf.Max(0, Mathf.Sin(phase)) * pace;
                Vector3 ankle = transform.TransformPoint(new Vector3(Stand.x * side, 0, Stand.z)); ankle.y = floor + Ankle * scale;
                ankle += (heading * (-Mathf.Cos(phase) * .16f * pace) + Vector3.up * (swing * .07f)) * scale;
                // The leg is only so long: past its reach the foot leaves the ground.
                Vector3 to = ankle - hip; float reach = to.magnitude, most = thighLength + shinLength - .004f;
                if (reach > most) { ankle = hip + to / reach * most; reach = most; }
                Vector3 line = (ankle - hip) / reach;
                float along = (thighLength * thighLength - shinLength * shinLength + reach * reach) / (2 * reach), bend = Mathf.Sqrt(Mathf.Max(0, thighLength * thighLength - along * along));
                Vector3 front = transform.TransformDirection(new Vector3(.12f * side, 0, 1).normalized);
                Vector3 knee = hip + line * along + Vector3.ProjectOnPlane(front, line).normalized * bend;
                Aim(thigh[i], hip, knee, front);
                Aim(shin[i], knee, ankle, front);
                foot[i].SetPositionAndRotation(ankle, transform.rotation * Quaternion.Euler(swing * 16f, 9f * side, 0));
            }
            Arms();
            for (int i = 0; i < 2; i++) if (slots[i]) Rest(i);
        }

        void LateUpdate() { Pose(); }

        void OnDestroy()
        {
            foreach (var item in owned) if (item) Destroy(item);
        }
    }
}
