#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeTrail.Editors
{
    // The bow of cleansing, the archer's last bow. Nothing of the camp bow is left in it: the smith makes
    // the grip and the limbs anew and then hangs the rest on them, so it is four meshes, two that take the
    // place of the camp bow's own and two that are worn over them as the hunter's fittings are.
    //
    //   PurifierGrip   the riser: a grip wound in white with a gold thread, the collar the arrow leaves
    //                  through with a star round it, and a turned gold neck above and below, each with a
    //                  star of lit stone on the side the archer sees.
    //   PurifierBlade  one limb: lit crystal cut in flat faces towards the string and a spine of white
    //                  behind it, gold rails between and along them, clasps, leaves at its root and a gold
    //                  sheath at its tip.
    //   PurifierRiser  worn on the riser: the halo. A broad ring of gold with a band of crystal inside it
    //                  stands in front of the hand, seen whole from beside the bow, in pierced tracery
    //                  with a star at each quarter; the arrow goes through it from edge to edge. A guard
    //                  runs to it from either neck.
    //   PurifierLimb   worn on a limb: a pair of white wings along its back, each feather cut by itself
    //                  and laid over the next, on a gold arm that ends in a scroll, the horn at the tip
    //                  and the star that hangs there on the string's line. PurifierLimbLow is the lower
    //                  limb's, whose wings may run further before they come to the halo.
    //
    // Parts of the riser's meshes: white, crystal, gold, stone. A limb's: feather, crystal, gold, stone.
    public static partial class TrailBowBuilder
    {
        const int Pale = 0, Lit = 1, Gilt = 2, Gem = 3;
        // The collar the arrow leaves through, measured along the arrow from the middle of the grip. Its
        // rear face is where the fletching of a nocked arrow ends, as the camp bow's was.
        const float HubRear = -.0195f, HubFore = .0195f;
        // The halo: how far in front of the grip its middle stands, the radius of its outside, of the
        // middle of the crystal's face and of the hole through it, and how far either cheek of the crystal
        // lies from the bow's own plane. Its near side is a finger's breadth in front of the knuckles of
        // the hand on the grip.
        const float HaloAt = .146f, HaloOuter = .084f, HaloMid = .0688f, HaloHole = .0542f, HaloCheek = .0096f;
        // Where on a feather's map nothing is drawn, for the plain white of the limbs.
        static readonly Vector2 Plain = new Vector2(.25f, .992f);

        static readonly Vector2[] EightCut =
        {
            new Vector2(.62f, 1), new Vector2(1, .42f), new Vector2(1, -.42f), new Vector2(.62f, -1),
            new Vector2(-.62f, -1), new Vector2(-1, -.42f), new Vector2(-1, .42f), new Vector2(-.62f, 1)
        };
        // How far along the bow a place on a limb lies, which the swell of light in the crystal runs along.
        static float Far(float t) { return .14f + .86f * Mathf.Clamp01(t); }
        // The sine of an angle from nothing to half a turn, never the least below nothing as it is at the end.
        static float Arch(float a) { return Mathf.Max(0, Mathf.Sin(a)); }
        static Color Lume(float bright, float far) { return new Color(bright, 1, 1, far); }
        static Color Shade(float s) { return new Color(s, s, s, 1); }

        // A limb of the bow of cleansing at one place along it. Towards the string it is crystal, cut in
        // flat faces; behind that lies a spine of white, deepest at the root. `wc`, `dc` are half the
        // crystal's width and depth and `cz` how far its middle lies to the belly of the limb's own line;
        // `wp`, `dp`, `sz` the same for the spine, to the back.
        struct Cut
        {
            public Vector3 at, along, through; public float wc, dc, cz, wp, dp, sz;
            public float Belly { get { return cz + dc; } }
            public float Back { get { return sz + dp; } }
            public float Wide { get { return Mathf.Max(wc, wp); } }
            public Vector3 Middle { get { return at + through * ((Back - Belly) * .5f); } }
            public float Deep { get { return (Back + Belly) * .5f; } }
        }

        static Cut LimbCut(LimbShape limb, float t)
        {
            var s = limb.At(t); t = Mathf.Clamp01(t);
            var c = new Cut { at = s.at, along = s.along, through = s.through };
            c.wc = Mathf.Lerp(.0078f, .0040f, Mathf.Pow(t, 1.1f));
            c.dc = Mathf.Lerp(.0100f, .0040f, t);
            c.cz = c.dc * .55f;
            float flare = 1 + .45f * Mathf.Exp(-t * t / (.11f * .11f));
            c.wp = Mathf.Lerp(.0064f, .0031f, t);
            c.dp = Mathf.Lerp(.0082f, .0033f, t) * flare;
            c.sz = c.dp * .82f;
            return c;
        }

        // ---- the limb ------------------------------------------------------------------

        static Mesh PurifierBlade()
        {
            var limb = new LimbShape();
            var cut = new Carver(4);
            Vector3 x = Vector3.right;
            const int rows = 46; const float bodyTo = .915f;

            // The crystal, and the white spine behind it.
            var crystal = new Vector3[rows + 1][]; var spine = new Vector3[rows + 1][];
            for (int i = 0; i <= rows; i++)
            {
                var c = LimbCut(limb, bodyTo * i / rows);
                crystal[i] = Carver.Section(c.at - c.through * c.cz, x, c.through, EightCut, c.wc, c.dc);
                spine[i] = Carver.Loop(c.at + c.through * c.sz, x, c.through, c.wp, c.dp, 12);
            }
            var flat = new[] { true, true, true, true, true, true, true, true };
            cut.Skin(crystal, true, Lit, false, false, flat, null, false, (r, c) => Lume(1, Far(bodyTo * r / rows)));
            cut.Skin(spine, true, Pale, false, false, null, null, false, (r, c) => Shade(c >= 7 && c <= 11 ? .82f : 1), (r, c) => Plain);

            // Gold: a rail down either edge of the crystal's face, one in each seam where the white meets
            // the crystal, and a hair along the ridge of the spine.
            Action<Func<Cut, Vector3>, float, float, float, int> rail = (where, from, thick, thin, sides) =>
            {
                var line = new List<Vector3>();
                for (int i = 0; i <= 44; i++) line.Add(where(LimbCut(limb, Mathf.Lerp(from, .93f, i / 44f))));
                cut.Wire(line, k => Mathf.Lerp(thick, thin, k), sides, Gilt, x);
            };
            foreach (int side in new[] { -1, 1 })
            {
                int s = side;
                rail(c => c.at + x * (s * (c.wc * .66f + .0004f)) - c.through * (c.Belly + .0001f), 0, .0017f, .0009f, 6);
                rail(c => c.at + x * (s * (c.wc + .0003f)) - c.through * (c.cz - c.dc * .5f), 0, .0015f, .0008f, 5);
            }
            rail(c => c.at + c.through * (c.Back + .0002f), .03f, .0013f, .0006f, 5);

            // Clasps round the whole of it, each with a small stone on the belly.
            foreach (float t in new[] { .19f, .40f, .60f, .775f })
            {
                float half = .0027f / limb.Length;
                float[] off = { -1, -.6f, 0, .6f, 1 }, proud = { .0001f, .0009f, .0013f, .0009f, .0001f };
                var band = new Vector3[5][];
                for (int i = 0; i < 5; i++)
                {
                    var c = LimbCut(limb, t + off[i] * half);
                    band[i] = Carver.Loop(c.Middle, x, c.through, c.Wide + .0021f + proud[i], c.Deep + .0012f + proud[i], 16);
                }
                cut.Ink = Color.white;
                cut.Skin(band, true, Gilt, true, true);
                var at = LimbCut(limb, t);
                cut.Ink = Lume(1, Far(t));
                cut.Stone(at.at - at.through * (at.Belly + .0024f), -at.through, x, .0021f, .0014f, .0006f, 6, Gem, 1.55f);
                cut.Ink = Color.white;
            }

            // The knuckle the limb turns on, which hides the joint however far the bow is drawn.
            var ball = new Vector3[9][];
            for (int i = 0; i <= 8; i++)
            {
                float a = Mathf.PI * i / 8, r = Mathf.Max(.00002f, Mathf.Sin(a));
                ball[i] = Carver.Loop(x * (-.0186f * Mathf.Cos(a)) + Vector3.forward * .003f, Vector3.up, Vector3.forward, .0124f * r, .0212f * r, 14);
            }
            cut.Skin(ball, true, Gilt);

            // Leaves of gold laid on the root: on the crystal's face, and on the back of the spine.
            foreach (int face in new[] { -1, 1 })
            {
                Petal(cut, limb, face, .012f, .17f, 0, 0, face < 0 ? .0046f : .0040f, .0016f);
                foreach (int side in new[] { -1, 1 }) Petal(cut, limb, face, .012f, .115f, side * .0036f, side * .0058f, .0026f, .0012f);
            }

            // The tip in a gold sheath.
            const int capRows = 7;
            var sheath = new Vector3[capRows + 1][];
            for (int i = 0; i <= capRows; i++)
            {
                float k = (float)i / capRows, t = Mathf.Lerp(.885f, 1, k);
                sheath[i] = TipLoop(limb, t, i == 0 ? .0004f : i == 1 ? .0016f : i == 2 ? .0019f : .0015f, 12);
            }
            cut.Skin(sheath, true, Gilt, true, true);
            return cut.Build("PurifierBlade");
        }

        // The round of the tip's sheath at a place on the limb, `proud` of what is under it.
        static Vector3[] TipLoop(LimbShape limb, float t, float proud, int sides)
        {
            var c = LimbCut(limb, t);
            return Carver.Loop(c.Middle, Vector3.right, c.through, c.Wide + .0011f + proud, c.Deep + .0009f + proud, sides);
        }

        // A leaf laid on the belly (face -1: the crystal's face) or the back (1: the spine) of the limb
        // from one place on it to another, its middle running from x0 to x1 across it. It lifts a little
        // at the point.
        static void Petal(Carver cut, LimbShape limb, int face, float from, float to, float x0, float x1, float half, float curl)
        {
            const int rows = 9;
            Vector3[] a = new Vector3[rows], b = new Vector3[rows], n = new Vector3[rows]; var vein = new List<Vector3>();
            for (int i = 0; i < rows; i++)
            {
                float k = (float)i / (rows - 1), t = Mathf.Lerp(from, to, k); var c = LimbCut(limb, t);
                float w = half * Mathf.Pow(Arch(Mathf.PI * Mathf.Pow(Mathf.Lerp(.1f, 1, k), .62f)), .8f);
                float across = Mathf.Lerp(x0, x1, k), lifted = .0007f + curl * k * k * k;
                Func<float, Vector3> on = px =>
                {
                    if (face < 0)
                    {
                        // On the flat of the crystal, and down its bevel where the leaf reaches past the flat.
                        px = Mathf.Clamp(px, -c.wc, c.wc);
                        float level = c.wc * .62f, over = Mathf.Max(0, Mathf.Abs(px) - level);
                        float drop = Mathf.Min(1, over / (c.wc - level)) * c.dc * .58f;
                        return c.at + Vector3.right * px - c.through * (c.Belly - drop + lifted);
                    }
                    // Round the back of the spine.
                    float r = Mathf.Clamp(px / c.wp, -.96f, .96f);
                    return c.at + Vector3.right * (r * (c.wp + lifted)) + c.through * (c.sz + (c.dp + lifted) * Mathf.Sqrt(1 - r * r));
                };
                a[i] = on(across + w); b[i] = on(across - w); n[i] = c.through * face;
                vein.Add(on(across) + c.through * (face * .0006f));
            }
            cut.Leaf(a, b, n, .0009f, Gilt, i => Shade(Mathf.Lerp(.78f, 1, i / (rows - 1f))));
            cut.Wire(vein, k => .00055f * (1 - k * .8f), 4, Gilt, Vector3.right);
        }

        // ---- what a limb wears: the wings and the tip --------------------------------------

        // The upper limb's and the lower's are not the same: the arrow, and so the halo, lies above the
        // middle of the grip, and each wing stops where it would come to the halo.
        static Mesh PurifierLimb(bool low)
        {
            var limb = new LimbShape();
            var cut = new Carver(4);
            foreach (int side in new[] { -1, 1 }) Wing(cut, limb, side, low);
            Finial(cut, limb);
            return cut.Build(low ? "PurifierLimbLow" : "PurifierLimb");
        }

        // One feather: from `root` along `dir`, flat to `face`, bending towards `lean` as it goes and
        // lifting off its own flat. It is two skins a hair apart, so it is a feather from either side, with
        // the shaft a ridge between two vanes that fall away from it; the vane towards the bend is the
        // narrower. It leaves the quill narrow, is soon as broad as it gets, and ends round.
        static void Plume(Carver cut, Vector3 root, Vector3 dir, Vector3 face, Vector3 lean, float length, float half,
            float sweep, float lift, float narrow, float tone, int rows)
        {
            dir.Normalize();
            face = (face - dir * Vector3.Dot(face, dir)).normalized;
            Vector3 side = Vector3.Cross(face, dir).normalized;
            if (Vector3.Dot(side, lean) < 0) side = -side;
            const int cols = 5; const float skin = .00016f;
            var front = new Vector3[rows + 1][]; var back = new Vector3[rows + 1][]; var along = new float[rows + 1];
            // Where it begins to round off: more than twice as far from its end as it is broad there, so
            // the end is long rather than blunt. The last rows are spent on that round.
            float round = Mathf.Clamp(half * 2.3f / length, .1f, .5f), body = 1 - round;
            const int tipRows = 4;
            for (int i = 0; i <= rows; i++)
            {
                float k, tip = 1;
                if (i <= rows - tipRows) k = body * i / (rows - tipRows);
                else { float turn = Mathf.PI * .5f * (i - (rows - tipRows)) / tipRows; k = body + round * Mathf.Sin(turn); tip = Mathf.Cos(turn); }
                along[i] = k;
                Vector3 mid = root + dir * (length * k) + side * (sweep * length * k * k) + face * (lift * length * k * k);
                Vector3 way = (dir + side * (2 * sweep * k) + face * (2 * lift * k)).normalized;
                Vector3 across = Vector3.Cross(face, way).normalized;
                if (Vector3.Dot(across, side) < 0) across = -across;
                Vector3 up = Vector3.Cross(way, across).normalized;
                if (Vector3.Dot(up, face) < 0) up = -up;
                float w = half * (.2f + .8f * Mathf.SmoothStep(0, 1, k / .2f)) * (1 - .12f * k) * tip;
                front[i] = new Vector3[cols]; back[i] = new Vector3[cols];
                for (int j = 0; j < cols; j++)
                {
                    float c = j * .5f - 1;
                    Vector3 p = mid + across * (c * w * (c > 0 ? narrow : 1)) - up * (.2f * w * c * c) + up * (j == 2 ? w * .05f : 0);
                    front[i][j] = p + up * skin; back[i][j] = p - up * skin;
                }
            }
            Func<int, int, Color> ink = (r, c) =>
            {
                float k = along[r], s = tone * Mathf.Lerp(.56f, 1, Mathf.SmoothStep(0, 1, k / .5f)) * (c == 0 || c == 4 ? .94f : 1);
                return new Color(s, s, s, k);
            };
            Func<int, int, Vector2> uv = (r, c) => new Vector2(c * .25f, along[r] * .95f);
            bool turned = Vector3.Dot(Vector3.Cross(front[1][3] - front[1][1], front[2][2] - front[0][2]), face) < 0;
            cut.Skin(front, false, Pale, false, false, null, null, turned, ink, uv);
            cut.Skin(back, false, Pale, false, false, null, null, !turned, ink, uv);
        }

        // A number between nothing and one that is always the same for the same two numbers.
        static float Chance(int a, int b)
        {
            float v = Mathf.Sin(a * 12.9898f + b * 78.233f) * 43758.5453f;
            return v - Mathf.Floor(v);
        }

        // A wing on one side of the limb. Its arm lies along the back of the limb for most of its
        // length; the feathers trail from it out over the back of the bow and in towards the grip, a
        // little to that side, so the pair is seen from beside the bow as one wing and from behind it as
        // two. They lie nearly alongside one another: out towards the tip they are short, further in
        // they lengthen and hang, the longest ending beside the halo. Over the long feathers lie three
        // rows of shorter ones, each covering the roots of the row under it and the last no more than
        // scales, and there is one row beneath. No two feathers are quite of a length.
        static void Wing(Carver cut, LimbShape limb, int side, bool low)
        {
            // The middle of the halo as this limb has it, and how near it a feather may come, seen from
            // beside the bow.
            Vector3 halo = new Vector3(0, low ? -(Joint + Shelf) : Shelf - Joint, HaloAt);
            const float keep = .116f;
            Func<Vector3, Vector3, float> room = (root, dir) =>
            {
                Vector2 p = new Vector2(root.y - halo.y, root.z - halo.z), d = new Vector2(dir.y, dir.z);
                float a = d.sqrMagnitude, b = Vector2.Dot(p, d), c = p.sqrMagnitude - keep * keep, under = b * b - a * c;
                if (c <= 0) return 0;
                if (a < 1e-6f || under <= 0 || b >= 0) return 9;
                return (-b - Mathf.Sqrt(under)) / a;
            };
            const float tipEnd = .74f, rootEnd = .14f;
            float splay = 15 * Mathf.Deg2Rad;
            Vector3 x = Vector3.right * side;
            Func<float, float> place = u => Mathf.LerpUnclamped(tipEnd, rootEnd, u);
            Func<Cut, Vector3> outward = c => (c.through * Mathf.Cos(splay) + x * Mathf.Sin(splay)).normalized;
            // The face of the wing that is seen from its own side, and from behind the bow.
            Func<Cut, Vector3> shown = c => (x * Mathf.Cos(splay) - c.through * Mathf.Sin(splay)).normalized;
            Func<float, Vector3> foot = u =>
            {
                var c = LimbCut(limb, place(u));
                return c.at + c.through * (c.sz + c.dp * .55f) + x * (c.wp * .8f);
            };
            Func<float, float> hang = u => Mathf.Lerp(38, 58, Mathf.Clamp01(u)) * Mathf.Deg2Rad;
            Func<float, float> reach = u =>
            {
                u = Mathf.Clamp01(u);
                return Mathf.Lerp(.07f, .25f, Mathf.SmoothStep(0, 1, u / .7f)) * (1 - .42f * Mathf.SmoothStep(0, 1, (u - .72f) / .28f));
            };

            // count, from where to where along the arm, how much less it hangs than the long feathers,
            // how long beside them, how broad for its length, how far it lies off the wing's own
            // surface, which face, its tone and how finely it is cut.
            int which = 0;
            Action<int, float, float, float, float, float, float, int, float, int> row =
                (count, u0, u1, less, part, broad, layer, facing, tone, rows) =>
                {
                    which++;
                    for (int i = 0; i < count; i++)
                    {
                        float u = Mathf.Lerp(u0, u1, count > 1 ? (float)i / (count - 1) : 0);
                        var c = LimbCut(limb, place(u));
                        Vector3 o = outward(c), n = shown(c);
                        float angle = hang(u) - (less + (Chance(i, which) - .5f) * 3.4f) * Mathf.Deg2Rad;
                        Vector3 dir = o * Mathf.Cos(angle) - c.along * Mathf.Sin(angle);
                        // As long as the long feather here may be before it comes to the halo.
                        Vector3 longWay = o * Mathf.Cos(hang(u)) - c.along * Mathf.Sin(hang(u));
                        float full = Mathf.Max(.05f, Mathf.Min(reach(u), room(foot(u), longWay)));
                        float length = full * part * (1 + (Chance(which, i + 7) - .5f) * .09f);
                        // Each is rolled a little about its own shaft, so its edge lies on its neighbour.
                        Vector3 face = Quaternion.AngleAxis(9f * side * facing, dir) * (n * facing);
                        Vector3 root = foot(u) + n * (layer + .00012f * i * facing);
                        Plume(cut, root, dir, face, -c.along, length, length * broad, .075f, .035f * facing, .82f, tone, rows);
                    }
                };
            row(13, 0, 1, 0, 1, .088f, 0, 1, 1, 12);
            row(14, .02f, .99f, 6, .58f, .14f, .0013f, 1, 1, 9);
            row(15, .03f, .98f, 11, .36f, .2f, .0024f, 1, 1, 7);
            row(17, 0, .97f, 17, .2f, .3f, .0034f, 1, .98f, 6);
            row(10, .05f, .96f, 5, .5f, .14f, -.0016f, -1, .9f, 7);

            // The arm: a band of gold over the roots, broadest at the shoulder, a row of pearls along it
            // and a scroll at either end.
            cut.Ink = Color.white;
            var arm = new List<Vector3>(); var pearls = new List<Vector3>();
            for (int i = 0; i <= 36; i++)
            {
                float u = Mathf.Lerp(-.05f, 1.06f, i / 36f); var c = LimbCut(limb, place(u));
                Vector3 p = foot(u) + shown(c) * .0064f + outward(c) * .0024f;
                arm.Add(p); pearls.Add(p + shown(c) * .0017f);
            }
            var first = LimbCut(limb, place(-.05f));
            cut.Sweep(arm, outward(first), Round(8, .0042f, .0017f), k => Mathf.Lerp(.5f, 1, Mathf.SmoothStep(0, 1, k / .8f)) * (1 - .35f * Mathf.SmoothStep(0, 1, (k - .9f) / .1f)), Gilt);
            cut.Beads(pearls, .00095f, .0034f, Gilt, x);
            var wrist = LimbCut(limb, place(-.05f)); var shoulder = LimbCut(limb, place(1.06f));
            var tail = Scroll(arm[0], wrist.along + outward(wrist) * .35f, Vector3.Cross(wrist.along, outward(wrist)).normalized, .0056f, 1.2f, .2f, 26);
            var head = Scroll(arm[arm.Count - 1], -shoulder.along + outward(shoulder) * .5f, -Vector3.Cross(shoulder.along, outward(shoulder)).normalized, .0105f, 1.3f, .18f, 32);
            cut.Wire(tail, k => Mathf.Lerp(.0014f, .0006f, k), 6, Gilt, x);
            cut.Wire(head, k => Mathf.Lerp(.0024f, .0008f, k), 6, Gilt, x);
            cut.Ball(tail[tail.Count - 1], .0012f, Gilt, 6, 4);
            cut.Ball(head[head.Count - 1], .0017f, Gilt, 6, 4);
            // A stone at the shoulder and one half way out.
            foreach (float u in new[] { .97f, .5f })
            {
                var c = LimbCut(limb, place(u));
                cut.Ink = Lume(1, Far(place(u)));
                cut.Stone(foot(u) + shown(c) * .0094f + outward(c) * .0024f, shown(c), c.along, u > .9f ? .0036f : .0026f, .0022f, .0008f, 6, Gem, 1.5f);
                cut.Ink = Color.white;
            }
        }

        // The tip: a horn that carries the limb's own curve on to a point, a prong curled out to either
        // side of its root, a ring of beads where the string is tied, and below that a star hung on the
        // string's own line, seen from beside the bow and from behind it alike.
        static void Finial(Carver cut, LimbShape limb)
        {
            Vector3 x = Vector3.right;
            var end = LimbCut(limb, 1);
            // The horn leans back from the string as it goes.
            Vector3 from = end.Middle;
            var horn = Curve(from, from + end.along * .02f, from + end.along * .042f - end.through * .007f, from + end.along * .066f - end.through * .022f, 12);
            Vector3[] along, u, v;
            Carver.Carry(horn, x, out along, out u, out v);
            var first = TipLoop(limb, 1, .0015f, 12);
            float wide = Vector3.Distance(first[0], from), deep = Vector3.Distance(first[3], from);
            var rings = new Vector3[horn.Count][];
            for (int i = 0; i < horn.Count; i++)
            {
                float k = (float)i / (horn.Count - 1), thin = Mathf.Pow(1 - k, .85f);
                rings[i] = Carver.Loop(horn[i], u[i], v[i], Mathf.Max(.00003f, wide * thin), Mathf.Max(.00003f, deep * thin), 12);
            }
            cut.Ink = Color.white;
            cut.Skin(rings, true, Gilt, true, false);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 start = from + x * (side * wide * .8f) - end.along * .004f;
                var prong = Scroll(start, end.along + x * (side * .55f), end.through * side, .0085f, 1.15f, .16f, 26);
                cut.Wire(prong, k => Mathf.Lerp(.0017f, .0006f, k), 5, Gilt, end.through);
                cut.Ball(prong[prong.Count - 1], .0012f, Gilt, 6, 4);
            }
            var tie = LimbCut(limb, .972f);
            cut.Beads(Carver.Loop(tie.Middle, x, tie.through, tie.Wide + .0031f, tie.Deep + .0029f, 28), .0009f, .0021f, Gilt, tie.along, true);

            // The string leaves the groove straight down the bow while it is braced.
            Vector3 down = Vector3.down, drop = Tip + down * .034f;
            foreach (Vector3 flat in new[] { Vector3.forward, Vector3.right })
            {
                cut.Ink = Color.white;
                cut.Star(drop, -down, flat, .019f, .0086f, .0028f, .0011f, Gilt, .027f);
                cut.Ink = Lume(1, 1);
                cut.Star(drop, -down, flat, .0135f, .0062f, .0019f, .0023f, Gem, .019f);
            }
            cut.Ink = Color.white;
            // What it hangs by.
            cut.Wire(new[] { Tip + down * .004f, Tip + down * .016f }, k => .0009f, 5, Gilt, x);
            cut.Ball(Tip + down * .0085f, .0019f, Gilt, 8, 5);
        }

        // ---- the riser -----------------------------------------------------------------

        static Mesh PurifierGrip()
        {
            var cut = new Carver(4);
            Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;

            // The grip, wound in white: each turn stands a little proud of the groove beside it.
            const float gripFrom = -.0478f, gripTo = .0195f, pitch = .0082f; const int sides = 18;
            int steps = Mathf.CeilToInt((gripTo - gripFrom) / (pitch / 7));
            var rings = new Vector3[steps + 1][]; var shade = new float[steps + 1, sides];
            for (int i = 0; i <= steps; i++)
            {
                float yy = Mathf.Lerp(gripFrom, gripTo, (float)i / steps);
                rings[i] = new Vector3[sides];
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2 / sides, ridge = Mathf.Pow(Arch(Mathf.PI * Mathf.Repeat(yy / pitch + a / (Mathf.PI * 2), 1)), .7f);
                    float proud = .0011f * ridge - .0007f;
                    rings[i][j] = RiserMiddle(yy) + x * ((RiserWide(yy) + proud) * Mathf.Cos(a)) + z * ((RiserDeep(yy) + proud) * Mathf.Sin(a));
                    shade[i, j] = Mathf.Lerp(.55f, 1, ridge);
                }
            }
            cut.Skin(rings, true, Pale, false, false, null, null, false, (r, c) => Shade(shade[r, c]), (r, c) => Plain);
            // A gold thread lying in the groove.
            var thread = new List<Vector3>();
            for (int i = 0; i <= steps * 2; i++)
            {
                float yy = Mathf.Lerp(gripFrom + .0012f, gripTo - .0012f, (float)i / (steps * 2)), a = -yy / pitch * Mathf.PI * 2;
                thread.Add(RiserMiddle(yy) + x * ((RiserWide(yy) - .0004f) * Mathf.Cos(a)) + z * ((RiserDeep(yy) - .0004f) * Mathf.Sin(a)));
            }
            cut.Wire(thread, k => .00055f, 4, Gilt, y);

            // Turned gold along the riser: a list of heights with the half width and half depth at each.
            Action<float[], float[], float[], bool, bool> turned = (ys, w, d, first, last) =>
            {
                var band = new Vector3[ys.Length][];
                for (int i = 0; i < ys.Length; i++) band[i] = Carver.Loop(RiserMiddle(ys[i]), x, z, w[i], d[i], 20);
                cut.Skin(band, true, Gilt, first, last);
            };
            // A ferrule at either end of the grip.
            foreach (float at in new[] { -.0505f, .0215f })
            {
                float[] off = { -.0034f, -.0026f, -.0012f, 0, .0012f, .0026f, .0034f }, proud = { .0002f, .0019f, .0026f, .0015f, .0026f, .0019f, .0002f };
                float[] hs = new float[7], ws = new float[7], ds = new float[7];
                for (int i = 0; i < 7; i++) { hs[i] = at + off[i]; ws[i] = RiserWide(hs[i]) + proud[i]; ds[i] = RiserDeep(hs[i]) + proud[i]; }
                turned(hs, ws, ds, true, true);
            }
            // The necks: a knop, a waist, and a flare out to the root of the limb.
            float[] rise = { .0415f, .049f, .052f, .0545f, .057f, .0595f, .066f, .074f, .083f, .091f, .0965f, .0995f };
            float[] wideAt = { .0072f, .0070f, .0084f, .0098f, .0084f, .0066f, .0064f, .0074f, .0100f, .0140f, .0166f, .0172f };
            float[] deepAt = { .0088f, .0086f, .0100f, .0114f, .0100f, .0080f, .0078f, .0086f, .0104f, .0124f, .0140f, .0146f };
            turned(rise, wideAt, deepAt, true, true);
            var fall = new float[rise.Length];
            for (int i = 0; i < rise.Length; i++) fall[i] = -Mathf.Lerp(.0525f, .0995f, (rise[i] - rise[0]) / (rise[rise.Length - 1] - rise[0]));
            turned(fall, wideAt, deepAt, true, true);

            // A star of lit stone on the belly of each neck, on a star of gold a little larger, and a long
            // stone let into each cheek.
            foreach (int end in new[] { -1, 1 })
            {
                float at = end > 0 ? .0745f : -.079f, belly = RiserMiddle(at).z - .0092f;
                float toLimb = .0168f, toGrip = .0128f;
                Vector3 centre = new Vector3(0, at, belly);
                cut.Ink = Color.white;
                cut.Star(centre - z * .0006f, y, x, (end > 0 ? toLimb : toGrip) + .0022f, .0102f, .0036f, .0012f, Gilt, (end > 0 ? toGrip : toLimb) + .0022f);
                cut.Ink = Lume(1, .1f);
                cut.Star(centre - z * .0018f, y, x, end > 0 ? toLimb : toGrip, .0084f, .0026f, .0025f, Gem, end > 0 ? toGrip : toLimb);
                foreach (int side in new[] { -1, 1 })
                {
                    float cy = end > 0 ? .0795f : -.084f;
                    cut.Stone(new Vector3(side * .0086f, cy, RiserMiddle(cy).z), x * side, y, .0088f, .0021f, .0006f, 4, Lit, .3f);
                }
                cut.Ink = Color.white;
            }

            // The collar the arrow leaves through, lined with light, and the star round it that the archer
            // looks at over the hand.
            Vector3 hub = RiserMiddle(Shelf);
            const float rear = HubRear, fore = HubFore, lining = Bore + .0002f;
            cut.Lathe(hub, z, x, new[]
            {
                new Vector2(lining, rear), new Vector2(.0104f, rear), new Vector2(.0104f, rear),
                new Vector2(.0123f, rear + .0012f), new Vector2(.0123f, rear + .0027f), new Vector2(.0123f, rear + .0027f),
                new Vector2(.0101f, rear + .0040f), new Vector2(.0101f, fore - .0045f),
                new Vector2(.0119f, fore - .0030f), new Vector2(.0119f, fore - .0015f), new Vector2(.0119f, fore - .0015f),
                new Vector2(.0100f, fore), new Vector2(.0100f, fore), new Vector2(lining, fore)
            }, 24, Gilt);
            cut.Ink = Lume(1, 0);
            var bore = new[] { Carver.Loop(hub + z * rear, x, y, lining, lining, 20), Carver.Loop(hub + z * fore, x, y, lining, lining, 20) };
            cut.Skin(bore, true, Lit, false, false, null, null, true);
            cut.Ink = Color.white;
            Vector3 faceAt = hub + z * (rear + .0006f);
            Action<Vector3, float, float, float, int> ray = (dir, length, half, ridge, part) =>
                cut.Spike(faceAt + dir * .0112f, faceAt + dir * length, -z, half, ridge, part);
            ray(x, .0245f, .0027f, .0013f, Gilt); ray(-x, .0245f, .0027f, .0013f, Gilt);
            ray(y, .0205f, .0027f, .0013f, Gilt); ray(-y, .0148f, .0024f, .0011f, Gilt);
            cut.Ink = Lume(1, 0);
            foreach (float a in new[] { 45f, 135f, 225f, 315f })
                ray(Quaternion.AngleAxis(a, z) * x, a > 180 ? .0152f : .0178f, .0014f, .0009f, Gem);
            cut.Ink = Color.white;
            return cut.Build("PurifierGrip");
        }

        // ---- what the riser wears: the halo ------------------------------------------------

        // A place on the halo: so many degrees round it from where the arrow leaves (90 is its top), so
        // far from its middle, and so far to one side of the bow.
        static Vector3 OnHalo(float degrees, float radius, float across = 0)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(across, Shelf + Mathf.Sin(a) * radius, HaloAt + Mathf.Cos(a) * radius);
        }
        static Vector3 HaloOut(float degrees) { float a = degrees * Mathf.Deg2Rad; return new Vector3(0, Mathf.Sin(a), Mathf.Cos(a)); }

        // The band cut across, carried round at the radius of its outside: x is in towards the middle of
        // the halo and y across it. A rim of gold outside, a lip of gold inside, and between them the
        // crystal, flat on either cheek and cut away to both.
        static readonly Vector2[] HaloRim =
        {
            new Vector2(0, -.0090f), new Vector2(0, .0090f), new Vector2(.0011f, .0104f), new Vector2(.0036f, .0104f),
            new Vector2(.0048f, .0092f), new Vector2(.0048f, -.0092f), new Vector2(.0036f, -.0104f), new Vector2(.0011f, -.0104f)
        };
        static readonly Vector2[] HaloGlass =
        {
            new Vector2(.0042f, -.0078f), new Vector2(.0042f, .0078f), new Vector2(.0080f, HaloCheek), new Vector2(.0224f, HaloCheek),
            new Vector2(.0262f, .0078f), new Vector2(.0262f, -.0078f), new Vector2(.0224f, -HaloCheek), new Vector2(.0080f, -HaloCheek)
        };
        static readonly Vector2[] HaloLip =
        {
            new Vector2(.0254f, -.0090f), new Vector2(.0254f, .0090f), new Vector2(.0266f, .0103f), new Vector2(.0287f, .0103f),
            new Vector2(.0298f, .0090f), new Vector2(.0298f, -.0090f), new Vector2(.0287f, -.0103f), new Vector2(.0266f, -.0103f)
        };

        // A star on one cheek of the halo and its twin on the other: gold, with a star of lit stone on it.
        // Its rays reach `outward` from the halo's middle and `inward` towards it, and `wide` to either
        // side along the halo.
        static void HaloStar(Carver cut, float degrees, float outward, float inward, float wide, float size = 1, float proud = 0)
        {
            Vector3 up = HaloOut(degrees), right = Vector3.Cross(Vector3.right, up);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 centre = OnHalo(degrees, HaloMid, side * (HaloCheek + .0012f + proud));
                cut.Ink = Color.white;
                cut.Star(centre, up, right, outward, wide, .0052f * size, .0014f, Gilt, inward);
                cut.Ink = Lume(1, .05f);
                cut.Star(centre + Vector3.right * (side * .001f), up, right, outward * .74f, wide * .7f, .0034f * size, .0034f, Gem, inward * .74f);
            }
            cut.Ink = Color.white;
        }

        // Gold thread laid on one cheek of the halo, in one of the four spaces between its stars: a vine
        // that runs out to either side from a stone cut long at the middle of the space, with a tendril
        // curled in on itself at every turn of it.
        static void HaloScrolls(Carver cut, float degrees, int cheek)
        {
            float across = cheek * (HaloCheek + .0007f);
            Func<Vector3, Vector3> laid = p => OnHalo(degrees + p.x / HaloMid * Mathf.Rad2Deg, HaloMid + p.y, across);
            Action<List<Vector3>, float, float> thread = (flat, thick, thin) =>
            {
                var line = new List<Vector3>();
                foreach (var p in flat) line.Add(laid(p));
                cut.Wire(line, k => Mathf.Lerp(thick, thin, k), 4, Gilt, Vector3.right);
            };
            cut.Ink = Color.white;
            const float from = .0050f, wave = .0087f, swing = .0021f;
            foreach (int m in new[] { -1, 1 })
            {
                // The stem rises and falls along the middle of the band, away from the stone.
                var stem = new List<Vector3>();
                for (int i = 0; i <= 36; i++)
                {
                    float u = from + wave * 3 * i / 36f;
                    stem.Add(new Vector3(m * u, swing * Mathf.Cos(Mathf.PI * (u - from) / wave), 0));
                }
                thread(stem, .0009f, .0007f);
                // A tendril leaves it at each rise and each fall, and curls to that side.
                for (int j = 0; j <= 3; j++)
                {
                    int curl = j % 2 == 0 ? 1 : -1;
                    var tendril = Scroll(new Vector3(m * (from + wave * j), swing * curl, 0), new Vector3(m, 0, 0), new Vector3(0, 0, m * curl), j == 3 ? .0029f : .0034f, 1.35f, .2f, 20);
                    thread(tendril, .00085f, .00045f);
                    cut.Ball(laid(tendril[tendril.Count - 1]), .00085f, Gilt, 6, 3);
                }
            }
            Vector3 at = OnHalo(degrees, HaloMid + .0012f, cheek * HaloCheek), face = Vector3.right * cheek, out_ = HaloOut(degrees);
            cut.Stone(at, face, out_, .0052f, .0009f, .0002f, 4, Gilt, .62f);
            cut.Ink = Lume(1, .05f);
            cut.Stone(at + face * .0006f, face, out_, .0040f, .0019f, .0002f, 4, Gem, .6f);
            cut.Ink = Color.white;
        }

        // A blade of gold standing out from the halo's rim, flat in the halo's own plane, turning aside as
        // it goes, with a ridge down either face.
        static void Flame(Carver cut, float degrees, float bend, float length, float half)
        {
            const int rows = 9;
            Vector3 x = Vector3.right;
            Vector3[] a = new Vector3[rows], b = new Vector3[rows], n = new Vector3[rows]; var vein = new List<Vector3>();
            Vector3 at = OnHalo(degrees, HaloOuter - .0012f), way = HaloOut(degrees);
            for (int i = 0; i < rows; i++)
            {
                float k = (float)i / (rows - 1);
                Vector3 across = Vector3.Cross(x, way).normalized;
                float w = half * Mathf.Pow(1 - k, .75f) * (.55f + .45f * Mathf.SmoothStep(0, 1, k / .25f));
                a[i] = at + across * w; b[i] = at - across * w; n[i] = x; vein.Add(at);
                way = Quaternion.AngleAxis(bend / (rows - 1), x) * way;
                at += way * (length / (rows - 1));
            }
            cut.Ink = Color.white;
            cut.Leaf(a, b, n, .0022f, Gilt, i => Shade(Mathf.Lerp(.8f, 1, (float)i / (rows - 1))));
            foreach (int s in new[] { -1, 1 })
            {
                var ridge = new List<Vector3>();
                foreach (var p in vein) ridge.Add(p + x * (s * .0011f));
                cut.Wire(ridge, k => .0007f * (1 - k * .85f), 4, Gilt, x);
            }
        }

        static Mesh PurifierRiser()
        {
            var cut = new Carver(4);
            Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;
            Vector3 hub = RiserMiddle(Shelf), middle = new Vector3(0, Shelf, HaloAt), line = new Vector3(0, Shelf, 0);
            const float lining = Bore + .0002f, bossIn = HaloHole - .0015f, bossOut = HaloOuter + .0025f, bossRound = .0116f;

            // The band, in two halves that meet where the arrow goes through it, in at the near side and
            // out at the far.
            const float gap = 7f;
            var all = new[] { true, true, true, true, true, true, true, true };
            foreach (float from in new[] { 0f, 180f })
            {
                var arc = Arc(middle, z, y, HaloOuter, from + gap, from + 180 - gap, 48);
                cut.Ink = Color.white;
                cut.Mould(arc, -x, HaloRim, null, Gilt, all);
                cut.Mould(arc, -x, HaloLip, null, Gilt, all);
                cut.Ink = Lume(1, .05f);
                cut.Mould(arc, -x, HaloGlass, null, Lit, all);
            }
            cut.Ink = Color.white;
            // A boss where the arrow enters and one where it leaves, bored through and lined with light.
            foreach (int end in new[] { -1, 1 })
            {
                float mid = HaloAt + end * (bossIn + bossOut) * .5f, h = (bossOut - bossIn) * .5f;
                cut.Lathe(line + z * mid, z, x, new[]
                {
                    new Vector2(lining, -h), new Vector2(.0100f, -h), new Vector2(.0100f, -h),
                    new Vector2(bossRound, -h + .0016f), new Vector2(bossRound, -h + .0046f), new Vector2(bossRound, -h + .0046f),
                    new Vector2(.0102f, -h + .0060f), new Vector2(.0102f, h - .0060f),
                    new Vector2(bossRound, h - .0046f), new Vector2(bossRound, h - .0046f), new Vector2(bossRound, h - .0016f),
                    new Vector2(.0100f, h), new Vector2(.0100f, h), new Vector2(lining, h)
                }, 22, Gilt);
                cut.Ink = Lume(1, .05f);
                cut.Skin(new[] { Carver.Loop(line + z * (mid - h), x, y, lining, lining, 18), Carver.Loop(line + z * (mid + h), x, y, lining, lining, 18) }, true, Lit, false, false, null, null, true);
                cut.Ink = Color.white;
            }
            // The barrel that carries the arrow from the collar to the halo.
            float barrelFrom = hub.z + HubFore, barrelTo = HaloAt - bossOut, half = (barrelFrom + barrelTo) * .5f;
            cut.Lathe(line, z, x, new[]
            {
                new Vector2(.0080f, barrelFrom), new Vector2(.0080f, half - .0042f), new Vector2(.0080f, half - .0042f),
                new Vector2(.0095f, half - .0026f), new Vector2(.0095f, half + .0026f), new Vector2(.0095f, half + .0026f),
                new Vector2(.0080f, half + .0042f), new Vector2(.0080f, barrelTo)
            }, 20, Gilt);
            cut.Ink = Lume(.8f, .03f);
            cut.Skin(new[] { Carver.Loop(line + z * barrelFrom, x, y, lining, lining, 16), Carver.Loop(line + z * barrelTo, x, y, lining, lining, 16) }, true, Lit, false, false, null, null, true);
            cut.Ink = Color.white;

            // A row of pearls round either edge of the rim.
            foreach (int side in new[] { -1, 1 })
            {
                var pearls = new List<Vector3>();
                for (int i = 0; i < 120; i++) pearls.Add(OnHalo(i * 3f, HaloOuter + .0003f, side * .0092f));
                cut.Beads(pearls, .0012f, .0042f, Gilt, x, true);
            }

            // Gold thread on the crystal, between the stars.
            foreach (float a in new[] { 45f, 135f, 225f, 315f })
                foreach (int cheek in new[] { -1, 1 }) HaloScrolls(cut, a, cheek);

            // Blades of gold round the rim: three together on each diagonal, the middle one the longest,
            // and a small one half way to each star, but for where the guard comes in.
            foreach (float a in new[] { 45f, 135f, 225f, 315f })
            {
                Flame(cut, a, 0, .027f, .0052f);
                Flame(cut, a + 7.5f, -40, .018f, .0038f);
                Flame(cut, a - 7.5f, 40, .018f, .0038f);
            }
            foreach (float a in new[] { 22.5f, 67.5f, 112.5f, 157.5f, 202.5f, 247.5f, 292.5f, 337.5f }) Flame(cut, a, 0, .0125f, .0031f);

            // The stars: one on the crown of the halo and one under it, each with a spire between its two
            // faces, one where the arrow leaves, and a small one where it enters.
            HaloStar(cut, 90, .050f, .024f, .024f);
            HaloStar(cut, 270, .040f, .024f, .021f);
            HaloStar(cut, 0, .034f, .022f, .022f, 1, .0014f);
            HaloStar(cut, 180, .016f, .020f, .015f, .8f, .0014f);
            cut.Spike(OnHalo(90, HaloOuter - .0005f), OnHalo(90, .134f), x, .0042f, .0042f, Gilt);
            cut.Spike(OnHalo(270, HaloOuter - .0005f), OnHalo(270, .118f), x, .0037f, .0037f, Gilt);

            // The star the arrow leaves by, facing the mark.
            Vector3 mouth = line + z * (HaloAt + bossOut + .0008f);
            Action<Vector3, float, float, float, int> ray = (dir, length, wide, ridge, part) =>
                cut.Spike(mouth + dir * .0104f, mouth + dir * length, z, wide, ridge, part);
            ray(y, .0300f, .0029f, .0014f, Gilt); ray(-y, .0300f, .0029f, .0014f, Gilt);
            ray(x, .0235f, .0029f, .0014f, Gilt); ray(-x, .0235f, .0029f, .0014f, Gilt);
            cut.Ink = Lume(1, .05f);
            foreach (float a in new[] { 45f, 135f, 225f, 315f }) ray(Quaternion.AngleAxis(a, z) * x, .0172f, .0015f, .001f, Gem);
            cut.Ink = Color.white;

            // The guard: an arm from each neck to the rim, the lower one passing under the fingers and
            // up in front of them.
            var upper = Curve(new Vector3(0, .0815f, RiserMiddle(.0815f).z + .0086f), new Vector3(0, .110f, .040f), new Vector3(0, .118f, .070f), OnHalo(128, HaloOuter + .0012f), 24);
            var lower = Curve(new Vector3(0, -.0835f, RiserMiddle(-.0835f).z + .0086f), new Vector3(0, -.098f, .055f), new Vector3(0, -.070f, .085f), OnHalo(232, HaloOuter + .0012f), 28);
            var oval = Round(8, .0020f, .0030f);
            foreach (var arm in new[] { upper, lower })
            {
                cut.Sweep(arm, x, oval, k => Mathf.Lerp(1.35f, .8f, k), Gilt);
                // A curl leaves the arm near the neck and another half way along, to either side.
                foreach (int side in new[] { -1, 1 })
                    foreach (int where in new[] { 3, 12 })
                    {
                        Vector3 from = arm[where], heading = (arm[where + 1] - arm[where - 1]).normalized;
                        Vector3 lift = arm == upper ? y : -y;
                        var curl = Scroll(from, heading + x * (side * .5f) + lift * .25f, (lift * side + z * (.2f * side)).normalized, where == 3 ? .0072f : .0054f, 1.15f, .2f, 22);
                        cut.Wire(curl, k => Mathf.Lerp(.0015f, .0006f, k), 5, Gilt, y);
                        cut.Ball(curl[curl.Count - 1], .0012f, Gilt, 6, 4);
                    }
                cut.Ball(arm[arm.Count - 1], .0034f, Gilt, 8, 5);
            }
            return cut.Build("PurifierRiser");
        }

        // ---- what it is made of ------------------------------------------------------------

        const string RelicFolder = Own + "Relic/";

        static Material RelicSkin(string name, string shader, Action<Material> set)
        {
            string path = RelicFolder + name + ".mat";
            var look = Shader.Find(shader);
            if (!look) throw new InvalidOperationException("Missing shader " + shader);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(look) { name = name }; AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != look) m.shader = look;
            set(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        // The materials of the bow of cleansing, kept beside its shaders: gold, crystal, the brighter
        // crystal of its stones, feather, the white of its grip and its string.
        static void Relic()
        {
            if (!AssetDatabase.IsValidFolder(Own + "Relic")) AssetDatabase.CreateFolder(Own.TrimEnd('/'), "Relic");
            var barbs = Barbs();
            RelicSkin("Relic gold", "BladeTrail/Relic Gold", m =>
            {
                m.color = new Color(1f, .77f, .33f); m.SetFloat("_Glossiness", .82f); m.SetFloat("_Metallic", 1);
                m.SetFloat("_Studio", .85f); m.SetColor("_Cool", new Color(.35f, .6f, .9f));
            });
            RelicSkin("Relic crystal", "BladeTrail/Relic Crystal", m =>
            {
                m.color = new Color(.03f, .2f, .62f); m.SetColor("_Bright", new Color(.3f, .82f, 1f)); m.SetColor("_Core", new Color(.82f, 1f, 1f));
                m.SetFloat("_Glow", 1f); m.SetFloat("_Veins", .55f); m.SetFloat("_Swell", .6f); m.SetFloat("_Glossiness", .92f);
                // What the smith's fire shows of it while it is on the anvil.
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(.08f, .45f, .65f));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            });
            RelicSkin("Relic gem", "BladeTrail/Relic Crystal", m =>
            {
                m.color = new Color(.08f, .42f, .85f); m.SetColor("_Bright", new Color(.5f, .95f, 1f)); m.SetColor("_Core", Color.white);
                m.SetFloat("_Glow", 1.2f); m.SetFloat("_Veins", .2f); m.SetFloat("_Swell", .85f); m.SetFloat("_Scale", 240); m.SetFloat("_Glossiness", .95f);
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(.2f, .8f, 1f));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            });
            RelicSkin("Relic feather", "BladeTrail/Relic Feather", m =>
            {
                // Not quite white, so that a feather turned to the light still shows its barbs and its neighbour's shade.
                m.color = new Color(.86f, .86f, .88f); m.SetTexture("_BumpMap", barbs); m.SetFloat("_BumpScale", 1f);
                m.SetColor("_Shade", new Color(.66f, .74f, .92f)); m.SetFloat("_Through", .3f); m.SetFloat("_Self", .05f); m.SetFloat("_Sky", .4f);
                m.SetFloat("_Glossiness", .3f); m.SetFloat("_Metallic", 0);
            });
            RelicSkin("Relic wrap", "BladeTrail/Relic Feather", m =>
            {
                m.color = new Color(.84f, .82f, .78f); m.SetTexture("_BumpMap", null); m.SetFloat("_BumpScale", 0);
                m.SetColor("_Shade", new Color(.6f, .58f, .62f)); m.SetFloat("_Through", 0); m.SetFloat("_Self", .04f); m.SetFloat("_Sky", .6f);
                m.SetColor("_Rim", new Color(.2f, .25f, .3f)); m.SetFloat("_Glossiness", .35f); m.SetFloat("_Metallic", 0);
            });
            RelicSkin("Relic cord", "Unlit/Color", m => m.color = new Color(.62f, 1.02f, 1.15f));
        }

        // The barbs of a feather as a normal map: u across the feather with the shaft at its middle, v
        // along it from the root. The barbs leave the shaft at half a right angle towards the tip.
        static Texture2D Barbs()
        {
            const int W = 256, H = 512;
            string path = RelicFolder + "Relic barbs.png";
            var high = new float[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + .5f) / W, v = (y + .5f) / H, off = Mathf.Abs(u - .5f) * 2;
                    // No two barbs lie quite alike.
                    float wander = .35f * Mathf.PerlinNoise(u * 9f + 3.1f, v * 7f) + .12f * Mathf.PerlinNoise(u * 31f, v * 23f + 5.7f);
                    float phase = v * 58f - off * 8.5f + wander;
                    float barb = Mathf.Pow(.5f + .5f * Mathf.Cos(phase * Mathf.PI * 2), .8f);
                    float vane = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.04f, .16f, off));
                    float shaft = Mathf.Exp(-off * off / (.045f * .045f));
                    // The top of the map is left plain, for the white of the limbs and the grip.
                    float drawn = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.955f, .975f, v));
                    high[y * W + x] = (barb * .34f * vane + shaft * 1.15f) * drawn;
                }
            var map = new Texture2D(W, H, TextureFormat.RGB24, false);
            var pixels = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = high[y * W + Mathf.Min(W - 1, x + 1)] - high[y * W + Mathf.Max(0, x - 1)];
                    float dy = high[Mathf.Min(H - 1, y + 1) * W + x] - high[Mathf.Max(0, y - 1) * W + x];
                    Vector3 n = new Vector3(-dx * 1.7f, -dy * 2.6f, 1).normalized;
                    pixels[y * W + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
            map.SetPixels(pixels); map.Apply();
            File.WriteAllBytes(path, map.EncodeToPNG());
            Object.DestroyImmediate(map);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer && (importer.textureType != TextureImporterType.NormalMap || importer.wrapMode != TextureWrapMode.Clamp || importer.anisoLevel != 8))
            {
                importer.textureType = TextureImporterType.NormalMap; importer.wrapMode = TextureWrapMode.Clamp;
                importer.anisoLevel = 8; importer.mipmapEnabled = true; importer.sRGBTexture = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---- a look at it ------------------------------------------------------------------

        static Mesh Kept(string name)
        {
            foreach (var item in AssetDatabase.LoadAllAssetsAtPath(Meshes)) if (item is Mesh mesh && mesh.name == name) return mesh;
            throw new InvalidOperationException("No mesh " + name + " in " + Meshes);
        }

        // A picture of the bow of cleansing as its meshes and materials stand, by itself under lamps of its
        // own, written to `file`. `eye` and `look` are in the bow's own space (+Y along the limbs, +Z where
        // the arrow flies); `draw` is how far the string is drawn, 0 to 1; `night` puts the lamps out but
        // for a little. For looking at the work while it is being cut: nothing in the project is changed.
        public static string Preview(string file, Vector3 eye, Vector3 look, float fov = 30, int width = 1400, int height = 1400,
            float draw = 0, float night = 0, bool nocked = false, float roll = 0)
        {
            const int layer = 31;
            Vector3 origin = new Vector3(0, -700, 0);
            var made = new List<Object>();
            var dimmed = new List<Light>();
            RenderTexture target = null;
            try
            {
                Func<string, Material> skin = n => AssetDatabase.LoadAssetAtPath<Material>(RelicFolder + n + ".mat");
                Material gold = skin("Relic gold"), crystal = skin("Relic crystal"), gem = skin("Relic gem"), feather = skin("Relic feather"),
                    wrap = skin("Relic wrap"), cord = skin("Relic cord");
                var riserLook = new[] { wrap, crystal, gold, gem }; var limbLook = new[] { feather, crystal, gold, gem };
                var root = new GameObject("Purifier preview") { hideFlags = HideFlags.HideAndDontSave };
                made.Add(root);
                root.transform.position = origin;
                Func<string, Transform, Mesh, Material[], Transform> part = (name, parent, mesh, looks) =>
                {
                    var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave, layer = layer };
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = looks;
                    return go.transform;
                };
                var riser = part("Riser", root.transform, Kept("PurifierGrip"), riserLook);
                part("Trim", riser, Kept("PurifierRiser"), riserLook);
                var upper = part("UpperLimb", root.transform, Kept("PurifierBlade"), limbLook);
                var lower = part("LowerLimb", root.transform, Kept("PurifierBlade"), limbLook);
                upper.localPosition = new Vector3(0, Joint, 0); lower.localPosition = new Vector3(0, -Joint, 0); lower.localScale = new Vector3(1, -1, 1);
                part("Trim", upper, Kept("PurifierLimb"), limbLook); part("Trim", lower, Kept("PurifierLimbLow"), limbLook);

                // The string keeps its length, as CampBow has it.
                const float brace = .15f, fullDraw = .42f, limbFlex = 30f;
                float length = brace + fullDraw * Mathf.Clamp01(draw);
                Func<float, Vector3> tip = degrees => new Vector3(0, Joint, 0) + Quaternion.Euler(-degrees, 0, 0) * Tip;
                float half = Vector3.Distance(tip(0), new Vector3(0, Shelf, -brace)), low = 0, high = limbFlex;
                Vector3 nock = new Vector3(0, Shelf, -length);
                for (int i = 0; i < 12; i++) { float mid = (low + high) * .5f; if (Vector3.Distance(tip(mid), nock) > half) low = mid; else high = mid; }
                float flex = (low + high) * .5f;
                upper.localRotation = Quaternion.Euler(-flex, 0, 0); lower.localRotation = Quaternion.Euler(flex, 0, 0);
                Vector3 top = tip(flex);
                var line = new GameObject("String") { hideFlags = HideFlags.HideAndDontSave, layer = layer }.AddComponent<LineRenderer>();
                line.transform.SetParent(root.transform, false);
                line.useWorldSpace = false; line.sharedMaterial = cord; line.widthMultiplier = .0036f; line.positionCount = 3; line.numCornerVertices = 2;
                line.SetPositions(new[] { top, nock, new Vector3(top.x, -top.y, top.z) });
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (nocked || draw > 0)
                {
                    var shaft = part("Arrow", root.transform, Kept("Arrow"), new[] { Skin("Oiled oak"), Skin("Polished steel"), Skin("Moonstone"), Skin("Engraved brass") });
                    shaft.localPosition = nock;
                }

                // Every other lamp is put out for the moment, and three of the bow's own are lit.
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (l.enabled) { l.enabled = false; dimmed.Add(l); }
                Action<Vector3, Color, float, bool> lamp = (way, colour, power, shade) =>
                {
                    var go = new GameObject("Preview lamp") { hideFlags = HideFlags.HideAndDontSave };
                    made.Add(go);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Directional; l.color = colour; l.intensity = power; l.cullingMask = 1 << layer;
                    l.shadows = shade ? LightShadows.Soft : LightShadows.None; l.shadowStrength = .75f; l.shadowBias = .01f; l.shadowNormalBias = .1f;
                    go.transform.rotation = Quaternion.LookRotation(way);
                };
                float lit = 1 - .85f * Mathf.Clamp01(night);
                lamp(new Vector3(.45f, -.75f, .5f), new Color(1f, .96f, .88f), 1.15f * lit, true);
                lamp(new Vector3(-.7f, -.2f, .55f), new Color(.6f, .72f, 1f), .45f * lit, false);
                lamp(new Vector3(.2f, .5f, -.85f), new Color(1f, .9f, .8f), .35f * lit, false);

                var seen = new GameObject("Preview eye") { hideFlags = HideFlags.HideAndDontSave };
                made.Add(seen);
                var cam = seen.AddComponent<Camera>();
                cam.enabled = false; cam.cullingMask = 1 << layer; cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.Lerp(new Color(.2f, .21f, .25f), new Color(.035f, .04f, .06f), Mathf.Clamp01(night));
                cam.fieldOfView = fov; cam.nearClipPlane = .02f; cam.farClipPlane = 20; cam.allowHDR = false; cam.allowMSAA = true;
                seen.transform.position = origin + eye;
                seen.transform.rotation = Quaternion.LookRotation(look - eye, Vector3.up) * Quaternion.Euler(0, 0, roll);
                target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
                cam.targetTexture = target;
                cam.Render();
                var before = RenderTexture.active;
                RenderTexture.active = target;
                var shot = new Texture2D(width, height, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0, 0, width, height), 0, 0); shot.Apply();
                RenderTexture.active = before;
                cam.targetTexture = null;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, shot.EncodeToPNG());
                Object.DestroyImmediate(shot);
                int triangles = 0;
                foreach (var f in root.GetComponentsInChildren<MeshFilter>())
                    for (int k = 0; k < f.sharedMesh.subMeshCount; k++) triangles += (int)f.sharedMesh.GetIndexCount(k) / 3;
                return file + "  ·  " + triangles + " triangles";
            }
            finally
            {
                foreach (var l in dimmed) if (l) l.enabled = true;
                if (target) { target.Release(); Object.DestroyImmediate(target); }
                foreach (var o in made) if (o) Object.DestroyImmediate(o);
            }
        }

        // The same handful of views every time, so one cut can be set beside the last. Written to
        // Temp/Captures as bow_<tag>_<view>.png.
        public static string Look(string tag, string which = "profile,quarter,behind,hand,orb,wing,tip,drawn")
        {
            string dir = Path.GetFullPath("Temp/Captures/") , said = "";
            foreach (string view in which.Split(','))
            {
                string file = dir + "bow_" + tag + "_" + view + ".png";
                switch (view)
                {
                    case "profile": said += Preview(file, new Vector3(1.9f, 0, 0), Vector3.zero, 36, 1000, 1400); break;
                    case "quarter": said += Preview(file, new Vector3(1.25f, .25f, 1.35f), Vector3.zero, 36, 1000, 1400); break;
                    case "behind": said += Preview(file, new Vector3(-.4f, .2f, -1.75f), Vector3.zero, 36, 1000, 1400); break;
                    case "hand": said += Preview(file, new Vector3(-.16f, .17f, -.5f), new Vector3(0, .06f, .05f), 52, 1400, 1400, 0, 0, true); break;
                    case "orb": said += Preview(file, new Vector3(.36f, .15f, -.13f), new Vector3(0, .035f, .09f), 34, 1400, 1400, 0, 0, true); break;
                    case "orbside": said += Preview(file, new Vector3(.5f, .04f, .1f), new Vector3(0, .035f, .09f), 30, 1400, 1400, 0, 0, true); break;
                    case "orbfront": said += Preview(file, new Vector3(.22f, .12f, .55f), new Vector3(0, .035f, .1f), 30, 1400, 1400, 0, 0, true); break;
                    case "wing": said += Preview(file, new Vector3(.42f, .3f, .3f), new Vector3(0, .2f, .03f), 34, 1400, 1400); break;
                    case "wingback": said += Preview(file, new Vector3(-.2f, .28f, -.5f), new Vector3(0, .2f, .02f), 34, 1400, 1400); break;
                    case "tip": said += Preview(file, new Vector3(.2f, .62f, -.38f), new Vector3(0, .52f, -.15f), 30, 1400, 1400); break;
                    case "drawn": said += Preview(file, new Vector3(1.9f, 0, -.15f), new Vector3(0, 0, -.15f), 36, 1000, 1400, 1); break;
                    case "night": said += Preview(file, new Vector3(1.25f, .25f, 1.35f), Vector3.zero, 36, 1000, 1400, 0, 1); break;
                    case "aim": said += Preview(file, new Vector3(-.03f, .1f, -.5f), new Vector3(0, .045f, .2f), 60, 1400, 1400, 1); break;
                    default: said += "no view " + view; break;
                }
                said += "\n";
            }
            return said;
        }
    }
}
#endif
