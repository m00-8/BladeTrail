using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BladeTrail.Foes.Sculpt;

namespace BladeTrail.Foes
{
    // The floor of the hollow as the succubus queen's court (HollowBoss, in the game). A star of five
    // points is cut into a wide round of paving, its first point towards the gate; a brazier stands on
    // either side of each point, dark until the point is walked. Between the points stand five seal
    // stones, each with a chain to the heart over the shrine. Across from the gate her likeness presides
    // from a stepped dais under a seal of light. The thorns and the crystal her patterns raise are built
    // here too, into a kit the game loads.
    public static partial class FoeBuilder
    {
        const float CourtRadius = 15.6f;
        static readonly Color Wax = new Color(.74f, .6f, .56f), Flame = new Color(1f, .62f, .42f), Coal = new Color(.75f, .1f, .08f);

        static Vector3 StarDirection(float degrees)
        {
            float a = (HuntMap.StarTurn + degrees) * Mathf.Deg2Rad;
            return V(Mathf.Cos(a), 0, Mathf.Sin(a));
        }

        // How far round, in degrees, a direction is from the nearest of five evenly spaced ones, the first at `first`.
        static float FromFifth(float degrees, float first)
        {
            float d = Mathf.Repeat(degrees - first + 36, 72) - 36;
            return Mathf.Abs(d);
        }

        // ---------------------------------------------------------------- the floor

        // The round of paving: laid in rings, darker where the rings of the seal run and at its edge.
        static Mesh Court(string name, Vector3 centre, float radius)
        {
            var v = new List<Vector3>(); var c = new List<Color32>(); var uv = new List<Vector2>(); var t = new List<int>();
            float[] rings = { 1.2f, 2.05f, 2.95f, 4.3f, 5.7f, 7.1f, 8.4f, 9.3f, 9.95f, 10.6f, 11.25f, 11.8f, 12.3f, 13.3f, 14.3f, 14.85f, 15.25f, radius };
            const int spokes = 90;
            v.Add(centre + Vector3.up * .055f); c.Add(Pave); uv.Add(new Vector2(centre.x, centre.z));
            for (int r = 0; r < rings.Length; r++)
                for (int s = 0; s < spokes; s++)
                {
                    bool edge = r == rings.Length - 1;
                    float a = s * Mathf.PI * 2 / spokes, far = rings[r] * (edge ? 1 + .02f * (Hash(s, 5, 1) - .5f) : 1);
                    Vector3 p = centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * far;
                    p.y = edge ? 0 : .055f;
                    float n = Fbm(p * .5f, 3), band = far > 11f && far < 12.4f || far > 14.7f ? -.3f : far < 3f ? .2f : far > 9.2f && far < 10f ? -.16f : 0;
                    v.Add(p); c.Add(Mix(PaveEdge, Pave, n * 1.6f - .25f + band)); uv.Add(new Vector2(p.x, p.z));
                }
            for (int s = 0; s < spokes; s++) { t.Add(0); t.Add(1 + (s + 1) % spokes); t.Add(1 + s); }
            for (int r = 1; r < rings.Length; r++)
                for (int s = 0; s < spokes; s++)
                {
                    int a = 1 + (r - 1) * spokes + s, b = 1 + (r - 1) * spokes + (s + 1) % spokes, d = a + spokes, e = b + spokes;
                    t.Add(a); t.Add(b); t.Add(e); t.Add(a); t.Add(e); t.Add(d);
                }
            var mesh = new Mesh { name = name };
            Finish(mesh, v, c, uv, t);
            return mesh;
        }

        // A ring of light with gaps in it: five of them, `gap` degrees either side of five directions.
        static void BrokenRing(Masonry m, Vector3 o, float radius, float width, float first, float gap)
        {
            for (int k = 0; k < 5; k++)
                m.Ring(o, radius, width, HuntMap.StarTurn + first + k * 72 + gap, HuntMap.StarTurn + first + (k + 1) * 72 - gap, Blood);
        }

        // The seal in the floor. Its star is the one the game lights line by line: here it is only two
        // hairlines either side of where each line of fire will run, and everything round it is drawn
        // fine, so the floor reads as engraved from across the court and stays quiet underfoot.
        static Mesh FloorSeal(string name, Vector3 centre)
        {
            var m = new Masonry();
            Vector3 o = centre + V(0, .085f, 0);
            const float R = HuntMap.StarRadius, tip = 1.32f;
            // Round the shrine.
            m.Ring(o, 2.28f, .045f, 0, 360, Blood); m.Ring(o, 2.8f, .085f, 0, 360, Blood);
            for (int k = 0; k < 16; k++)
            {
                Vector3 way = StarDirection((k + .5f) * 22.5f);
                m.Rune(o + way * 2.53f, V(-way.z, 0, way.x), way, .34f, 600 + k, .028f, Blood);
            }
            for (int k = 0; k < 5; k++)
            {
                // A line of the star, stopping short of the medallion at each end.
                Vector3 a = StarDirection(k * 72) * R, b = StarDirection((k + 2) * 72) * R, along = (b - a).normalized, side = V(-along.z, 0, along.x);
                for (int s = -1; s <= 1; s += 2)
                    m.Stroke(o + a + along * tip + side * (s * .3f), o + b - along * tip + side * (s * .3f), Vector3.up, .04f, Blood);
                // Ticks across it, as on a rule.
                float length = (b - a).magnitude;
                for (float d = tip + .6f; d < length - tip - .3f; d += 1.2f)
                    m.Stroke(o + a + along * d - side * .3f, o + a + along * d + side * .3f, Vector3.up, .028f, Blood);

                // The medallion at the point: two rings, ticks between them and a small star within.
                Vector3 way = StarDirection(k * 72), at = o + way * R;
                m.Ring(at, tip, .06f, 0, 360, Blood); m.Ring(at, .78f, .03f, 0, 360, Blood);
                for (int i = 0; i < 20; i++)
                {
                    Vector3 out_ = StarDirection(k * 72 + i * 18);
                    m.Stroke(at + out_ * (i % 5 == 0 ? .84f : .98f), at + out_ * 1.24f, Vector3.up, .028f, Blood);
                }
                for (int i = 0; i < 5; i++)
                    m.Stroke(at + StarDirection(k * 72 + i * 72) * .56f, at + StarDirection(k * 72 + (i + 2) * 72) * .56f, Vector3.up, .026f, Blood);
                // The two braziers beside it, each on a ring of its own and tied to the medallion.
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 bowl = HollowBoss.Brazier(k, s) + V(0, .085f, 0), to = (bowl - at).normalized;
                    m.Ring(bowl, .64f, .04f, 0, 360, Blood);
                    m.Stroke(at + to * tip, bowl - to * .64f, Vector3.up, .035f, Blood);
                }
                // Where two lines cross inside the star, a small ring; a letter in each arm and a larger one between the arms.
                Vector3 between = StarDirection(k * 72 + 36);
                m.Ring(o + between * (R * Mathf.Cos(72 * Mathf.Deg2Rad) / Mathf.Cos(36 * Mathf.Deg2Rad)), .34f, .03f, 0, 360, Blood);
                m.Rune(o + way * 6.5f, V(-way.z, 0, way.x), way, .8f, 700 + k, .04f, Blood);
                m.Rune(o + between * 7.3f, V(-between.z, 0, between.x), between, 1.25f, 720 + k, .05f, Blood);
                m.Ring(o + between * 7.3f, 1.15f, .028f, 0, 360, Blood);

                // The seal stone between this point and the next, in rings of its own.
                Vector3 stone = HuntMap.SealStone(k) - centre + o;
                m.Ring(stone, 1.55f, .06f, 0, 360, Blood); m.Ring(stone, 1.28f, .028f, 0, 360, Blood);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 out_ = StarDirection(k * 72 + 36 + i * 30);
                    m.Stroke(stone + out_ * 1.6f, stone + out_ * (i % 3 == 0 ? 1.95f : 1.78f), Vector3.up, .03f, Blood);
                }
                m.Stroke(o + between * 12.2f, stone - between * 1.55f, Vector3.up, .04f, Blood);
                // Out beyond the point, three letters between the stones.
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 far = StarDirection(k * 72 + i * 13.5f);
                    m.Rune(o + far * 13.5f, V(-far.z, 0, far.x), far, i == 0 ? 1.15f : .9f, 760 + k * 3 + i, .05f, Blood);
                }
            }
            // The rings through the points and outside them, open where a medallion, a brazier or a stone sits.
            BrokenRing(m, o, R, .07f, 0, 8.3f); BrokenRing(m, o, R + .42f, .03f, 0, 9.4f);
            BrokenRing(m, o, 11.42f, .055f, 0, 12.5f);
            BrokenRing(m, o, 12.2f, .05f, 36, 7.6f);
            m.Ring(o, 14.75f, .03f, 0, 360, Blood); m.Ring(o, 15.08f, .08f, 0, 360, Blood);
            for (int k = 0; k < 40; k++)
            {
                float turn = (k + .5f) * 9;
                if (FromFifth(turn, 0) < 13) continue;
                Vector3 way = StarDirection(turn);
                m.Rune(o + way * 10.72f, V(-way.z, 0, way.x), way, .6f, 640 + k, .04f, Blood);
            }
            for (int k = 0; k < 120; k++)
            {
                float turn = k * 3;
                if (FromFifth(turn, 0) < 12.5f) continue;
                bool long_ = k % 5 == 0;
                if (long_ && FromFifth(turn, 36) < 4.5f) continue;
                Vector3 way = StarDirection(turn);
                m.Stroke(o + way * 11.45f, o + way * (long_ ? 11.98f : 11.72f), Vector3.up, .03f, Blood);
            }
            for (int k = 0; k < 180; k++)
            {
                Vector3 way = StarDirection(k * 2);
                m.Stroke(o + way * 14.78f, o + way * (k % 5 == 0 ? 14.48f : 14.62f), Vector3.up, .026f, Blood);
            }
            return m.Bake(name);
        }

        // The kerb round the court: stones set on edge, some gone, a fang of black stone here and there,
        // and a thread of light inside what is left. Open where the road comes in.
        static Mesh CourtKerb(string name, Vector3 centre, float radius, System.Random rng)
        {
            var m = new Masonry { Shade = .3f };
            System.Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);
            for (int k = 0; k < 96; k++)
            {
                float turn = k * 3.75f;
                if (Mathf.Abs(Mathf.DeltaAngle(turn, 0)) < 16) continue;
                Vector3 way = StarDirection(turn + 1.8f), at = centre + way * (radius + .12f);
                Quaternion facing = Quaternion.LookRotation(V(-way.z, 0, way.x));
                if (rng.NextDouble() > .13)
                {
                    m.At = Matrix4x4.TRS(at + Vector3.up * R(.08f, .15f), facing * Quaternion.Euler(R(-4, 4), R(-5, 5), R(-6, 6)), Vector3.one);
                    m.Box(Vector3.zero, V(.2f, R(.14f, .2f), R(.42f, .5f)), Mix(Soot, BasaltPale, R(0, .7f)));
                    m.At = Matrix4x4.identity;
                    Vector3 a = centre + StarDirection(turn + .2f) * (radius - .26f) + Vector3.up * .084f, b = centre + StarDirection(turn + 3.4f) * (radius - .26f) + Vector3.up * .084f;
                    m.Stroke(a, b, Vector3.up, .045f, Blood);
                }
                if (k % 6 == 3)
                {
                    Vector3 foot = centre + StarDirection(turn + 3.7f) * (radius + .45f);
                    m.Spike(foot + V(0, -.1f, 0), foot + way * R(.2f, .5f) + V(0, R(.85f, 1.35f), 0), .2f, 5, Mix(Soot, Oxblood, R(.2f, .6f)));
                    m.Spike(foot + way * .3f + V(0, -.1f, 0), foot + way * .75f + V(0, R(.4f, .6f), 0), .12f, 4, Soot);
                }
            }
            return m.Bake(name);
        }

        // ---------------------------------------------------------------- what stands on it

        // One of the five stones that hold the seal: a tall tapering shaft cut with letters, banded with
        // light, crowned with spikes round a crystal. Its +z face carries the bolt the chain hangs from.
        static Mesh SealStone(string name)
        {
            var m = new Masonry { Shade = 2.2f };
            m.Drum(V(0, 0, 0), 1.02f, .96f, .26f, 8, Basalt, Mathf.PI / 8);
            m.Drum(V(0, .26f, 0), .84f, .78f, .22f, 8, BasaltPale * .8f);
            m.Drum(V(0, .48f, 0), .74f, .68f, .16f, 4, Basalt, Mathf.PI / 4);
            const float foot = .64f, tall = 5.2f, low = .6f, high = .36f;
            m.Drum(V(0, foot, 0), low, high, tall, 4, Soot, Mathf.PI / 4);
            System.Func<float, float> wide = y => Mathf.Lerp(low, high, y / tall);
            foreach (float y in new[] { .32f, 4.62f })
                m.Drum(V(0, foot + y, 0), wide(y) + .014f, wide(y + .07f) + .014f, .07f, 4, Blood, Mathf.PI / 4, 1);
            float lean = (low - high) * .7071f / tall;
            for (int f = 0; f < 4; f++)
            {
                float a = f * Mathf.PI * .5f; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a)), up = (Vector3.up - way * lean).normalized;
                for (int k = 0; k < 6; k++)
                {
                    float y = .78f + k * .68f;
                    m.Rune(V(0, foot + y, 0) + way * (wide(y) * .7071f + .014f), V(way.z, 0, -way.x), up, Mathf.Lerp(.44f, .3f, k / 5f), 100 + f * 7 + k, .034f, Blood);
                }
                // A fin up each corner, and a spike of the crown above it.
                float c = a + Mathf.PI / 4; Vector3 corner = V(Mathf.Cos(c), 0, Mathf.Sin(c));
                m.Spike(V(0, foot, 0) + corner * (low + .1f), V(0, foot + 1.5f, 0) + corner * (wide(1.5f) - .02f), .16f, 4, Basalt);
                m.Spike(V(0, foot + tall + .1f, 0) + corner * .32f, V(0, foot + tall + 1.05f, 0) + corner * .72f, .11f, 4, Mix(Soot, Oxblood, .5f));
            }
            float top = foot + tall;
            m.Drum(V(0, top, 0), high * 1.32f, high * 1.32f, .13f, 4, Basalt, Mathf.PI / 4);
            m.Drum(V(0, top + .13f, 0), high * .9f, high * .5f, .2f, 8, Soot);
            m.Gem(V(0, top + .95f, 0), .26f, .5f, .86f, 6, Blood);
            // The iron that takes the chain: a collar, a bolt and a ring.
            m.Drum(V(0, 5.56f, 0), wide(4.92f) + .03f, wide(5.12f) + .03f, .2f, 4, Mix(Soot, Basalt, .4f), Mathf.PI / 4);
            m.Box(V(0, 5.66f, wide(5f) * .7071f + .1f), V(.09f, .09f, .12f), Soot);
            var ring = new List<Vector3>();
            for (int i = 0; i <= 12; i++) { float a = i * Mathf.PI / 6; ring.Add(V(0, 5.66f + Mathf.Sin(a) * .17f, wide(5f) * .7071f + .34f + Mathf.Cos(a) * .17f)); }
            m.Limb(ring, t => .045f, t => Soot, 6);
            return m.Bake(name);
        }

        // A chain hanging between two points in the world, link through link, one in seven of them alight.
        static Mesh SealChain(string name, Vector3 from, Vector3 to, float sag, int seed)
        {
            var m = new Masonry { Shade = .01f };
            const float pitch = .47f;
            int links = Mathf.CeilToInt(((to - from).magnitude + sag * .6f) / pitch);
            var oval = new List<Vector3>();
            for (int i = 0; i <= 12; i++) { float a = i * Mathf.PI / 6; oval.Add(V(Mathf.Cos(a) * .15f, 0, Mathf.Sin(a) * .3f)); }
            for (int i = 0; i < links; i++)
            {
                float t = (i + .5f) / links;
                Vector3 at = Vector3.Lerp(from, to, t) + Vector3.down * (sag * Mathf.Sin(t * Mathf.PI));
                Vector3 run = (to - from) + Vector3.down * (sag * Mathf.PI * Mathf.Cos(t * Mathf.PI));
                m.At = Matrix4x4.TRS(at, Quaternion.LookRotation(run.normalized) * Quaternion.Euler(0, 0, i % 2 == 0 ? 8 : 98), Vector3.one);
                bool lit = i % 7 == 3;
                Color iron = Mix(Soot, Basalt, Hash(seed, i, 3));
                m.Limb(oval, k => .052f, k => lit ? Blood : iron, 6, lit ? 1 : 0);
            }
            m.At = Matrix4x4.identity;
            return m.Bake(name);
        }

        // A bowl of coals on three clawed legs. The rim is at HollowBoss.BrazierTall, where the game stands its fire.
        static Mesh Brazier(string name)
        {
            var m = new Masonry { Shade = .9f };
            const float rim = HollowBoss.BrazierTall;
            m.Drum(V(0, 0, 0), .4f, .34f, .09f, 6, Basalt);
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI * 2 / 3 + .5f; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                var leg = new List<Vector3>();
                for (int i = 0; i <= 14; i++) leg.Add(Bend(way * .3f + V(0, .06f, 0), way * .62f + V(0, .34f, 0), way * .02f + V(0, .66f, 0), way * .44f + V(0, rim - .12f, 0), i / 14f));
                m.Limb(leg, t => Mathf.Lerp(.05f, .034f, t), t => Mix(Soot, Basalt, t * .6f), 6);
                m.Spike(way * .44f + V(0, rim - .14f, 0), way * .7f + V(0, rim + .3f, 0), .05f, 4, Mix(Soot, Oxblood, .45f));
                float b = a + Mathf.PI / 3; Vector3 gap = V(Mathf.Cos(b), 0, Mathf.Sin(b));
                m.Spike(gap * .46f + V(0, rim - .04f, 0), gap * .7f + V(0, rim + .12f, 0), .04f, 4, Soot);
            }
            m.Drum(V(0, rim - .34f, 0), .12f, .12f, .1f, 6, Soot);
            m.Drum(V(0, rim - .24f, 0), .16f, .5f, .2f, 10, Soot);
            m.Drum(V(0, rim - .04f, 0), .54f, .54f, .05f, 10, Mix(Soot, Basalt, .6f));
            m.Gem(V(0, rim - .02f, 0), .42f, .03f, .1f, 10, Coal);
            for (int k = 0; k < 10; k++)
            {
                float a = k * Mathf.PI / 5 + .3f; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Rune(way * (.34f) + V(0, rim - .13f, 0) + way * .02f, V(way.z, 0, -way.x), (Vector3.up + way * .9f).normalized, .11f, 820 + k, .016f, Blood);
            }
            return m.Bake(name);
        }

        // A few candles burnt down to different heights, standing in their own wax.
        static Mesh Candles(string name, int seed, int count, float spread)
        {
            var m = new Masonry { Shade = .5f };
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.399f + Hash(seed, i, 1), far = i == 0 ? 0 : spread * (.45f + .55f * Hash(seed, i, 2));
                Vector3 at = V(Mathf.Cos(a) * far, 0, Mathf.Sin(a) * far);
                float tall = .16f + .5f * Hash(seed, i, 3) * (i == 0 ? 1.2f : 1), thick = .034f + .02f * Hash(seed, i, 4);
                m.Drum(at, thick * 2f, thick * 1.2f, .025f, 6, Wax * .85f);
                m.Drum(at + V(0, .025f, 0), thick, thick * .92f, tall, 6, Mix(Wax, Oxblood, Hash(seed, i, 5) * .5f), Hash(seed, i, 6));
                m.Gem(at + V(0, tall + .085f, 0), .024f, .035f, .1f, 5, Flame);
            }
            return m.Bake(name);
        }

        // The steps her great likeness stands on: three of them, lettered, ringed with light, with a
        // horned post at each corner of the front.
        static Mesh Dais(string name)
        {
            var m = new Masonry { Shade = 1.2f };
            float[] wide = { 5.2f, 4.3f, 3.4f };
            for (int k = 0; k < 3; k++)
            {
                m.Drum(V(0, k * .3f, 0), wide[k], wide[k] - .08f, .3f, 12, k == 1 ? BasaltPale * .82f : Basalt, Mathf.PI / 12);
                m.Ring(V(0, (k + 1) * .3f + .006f, 0), wide[k] - .34f, .05f, 0, 360, Blood);
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Mathf.PI / 6; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                    m.Rune(V(0, k * .3f + .15f, 0) + way * ((wide[k] - .04f) * Mathf.Cos(Mathf.PI / 12) + .012f), V(way.z, 0, -way.x), Vector3.up, .2f, 860 + k * 12 + i, .026f, Blood);
                }
            }
            // The front is +z. A post at each side of it, a horn curling in over its head.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 at = V(side * 3.5f, .3f, 3.1f);
                m.Drum(at, .5f, .44f, .3f, 4, Basalt, Mathf.PI / 4);
                m.Drum(at + V(0, .3f, 0), .34f, .24f, 2.5f, 4, Soot, Mathf.PI / 4);
                m.Drum(at + V(0, 2.8f, 0), .32f, .32f, .1f, 4, Basalt, Mathf.PI / 4);
                m.Gem(at + V(0, 3.4f, 0), .2f, .36f, .6f, 6, Blood);
                var horn = new List<Vector3>();
                for (int i = 0; i <= 18; i++) horn.Add(Bend(at + V(side * .2f, 2.85f, 0), at + V(side * 1f, 3.1f, 0), at + V(side * 1.1f, 4.5f, 0), at + V(side * .25f, 4.9f, 0), i / 18f));
                m.Limb(horn, t => Mathf.Lerp(.17f, .02f, Mathf.Pow(t, .85f)), t => Mix(Soot, Oxblood, t * 1.3f - .2f), 7, 0, .85f);
                for (int k = 0; k < 3; k++)
                    m.Rune(at + V(0, .85f + k * .62f, .34f * .7071f * Mathf.Lerp(1, .78f, k / 2f) + .03f), Vector3.right, Vector3.up, .3f, 900 + k + side, .03f, Blood);
            }
            return m.Bake(name);
        }

        // A tall iron standard: a pole on a block, a crossbar for a pennon, a spike and two horns at its head.
        static Mesh Standard(string name, float tall)
        {
            var m = new Masonry { Shade = 1.5f };
            m.Box(V(0, .2f, 0), V(.36f, .2f, .36f), Basalt);
            m.Box(V(0, .47f, 0), V(.26f, .07f, .26f), BasaltPale * .8f);
            m.Drum(V(0, .54f, 0), .085f, .06f, tall - .54f, 6, Soot);
            m.Drum(V(0, tall * .42f, 0), .12f, .12f, .08f, 6, Mix(Soot, Basalt, .5f));
            m.Box(V(0, tall - .4f, 0), V(.62f, .045f, .045f), Soot);
            for (int side = -1; side <= 1; side += 2)
            {
                m.Spike(V(side * .62f, tall - .4f, 0), V(side * .84f, tall - .3f, 0), .05f, 4, Soot);
                var horn = new List<Vector3>();
                for (int i = 0; i <= 12; i++) horn.Add(Bend(V(side * .06f, tall - .1f, 0), V(side * .5f, tall, 0), V(side * .58f, tall + .6f, 0), V(side * .2f, tall + .86f, 0), i / 12f));
                m.Limb(horn, t => Mathf.Lerp(.07f, .012f, t), t => Mix(Soot, Oxblood, t), 6);
            }
            m.Spike(V(0, tall - .1f, 0), V(0, tall + 1.1f, 0), .07f, 5, Mix(Soot, Oxblood, .5f));
            m.Gem(V(0, tall + .05f, 0), .11f, .14f, .2f, 6, Blood);
            return m.Bake(name);
        }

        // ---------------------------------------------------------------- what her patterns raise

        // A stand of thorns as it is when fully out of the floor: one tall, the rest leaning away from
        // it, each hooked at the tip and barbed, with the tip alight. The game brings it up from nothing.
        static Mesh ThornCluster(string name, int seed)
        {
            var m = new Masonry { Shade = 1.2f };
            int thorns = 4 + seed % 3;
            for (int i = 0; i < thorns; i++)
            {
                float a = i * 2.399f + Hash(seed, i, 1) * 1.3f, tall = i == 0 ? 1.85f : .75f + .8f * Hash(seed, i, 3), lean = i == 0 ? .1f : .3f + .4f * Hash(seed, i, 2);
                Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a)), root = way * (i == 0 ? 0 : .2f + .22f * Hash(seed, i, 4)) + V(0, -.25f, 0);
                Vector3 p1 = root + way * (lean * tall * .25f) + V(0, tall * .45f, 0), p2 = root + way * (lean * tall * 1.15f) + V(0, tall * .8f, 0), p3 = root + way * (lean * tall * .7f) + V(0, tall + .25f, 0);
                float girth = .075f + .05f * tall;
                System.Func<float, float> thick = t => Mathf.Lerp(girth, .008f, Mathf.Pow(t, .7f));
                var body = new List<Vector3>(); var tip = new List<Vector3>();
                const float burn = .74f;
                for (int k = 0; k <= 11; k++) body.Add(Bend(root, p1, p2, p3, burn * k / 11f));
                for (int k = 0; k <= 5; k++) tip.Add(Bend(root, p1, p2, p3, Mathf.Lerp(burn - .01f, 1, k / 5f)));
                Color bark = Mix(Soot, new Color(.26f, .1f, .14f), Hash(seed, i, 5));
                m.Limb(body, t => thick(t * burn), t => Mix(bark, Oxblood, t * 1.1f), 6);
                m.Limb(tip, t => thick(Mathf.Lerp(burn, 1, t)), t => Blood, 6, 1);
                for (int k = 2; k < 10; k += 2)
                {
                    Vector3 at = body[k], run = (body[k + 1] - body[k - 1]).normalized;
                    Vector3 off = Vector3.Cross(run, V(Hash(seed, k, i) - .5f, Hash(seed, k, i + 9) - .5f, Hash(seed, k, i + 17) - .5f)).normalized;
                    float r = thick(burn * k / 11f);
                    m.Spike(at + off * (r * .4f), at + off * (r + .16f + .12f * Hash(seed, k, i + 3)) + run * .1f, r * .6f, 4, Mix(bark, Oxblood, .6f));
                }
            }
            // The floor broken open round its root.
            for (int k = 0; k < 5; k++)
            {
                float a = k * 1.257f + seed; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Spike(way * .32f + V(0, -.1f, 0), way * (.5f + .15f * Hash(seed, k, 7)) + V(0, .12f + .14f * Hash(seed, k, 8), 0), .13f, 4, Mix(Soot, Basalt, Hash(seed, k, 9)));
            }
            return m.Bake(name);
        }

        // A fang of blood crystal as it stands after it has fallen: the great shard, lesser ones leaning
        // off it, and the floor thrown up in black splinters round where it went in.
        static Mesh CrystalFang(string name)
        {
            var m = new Masonry { Shade = 1.4f };
            m.Gem(V(0, 1.2f, 0), .56f, 1.4f, 3.5f, 6, Blood);
            for (int k = 0; k < 4; k++)
            {
                float a = k * 1.571f + .6f, size = .5f + .35f * Hash(k, 3, 7);
                m.At = Matrix4x4.TRS(V(Mathf.Cos(a) * .5f, .2f, Mathf.Sin(a) * .5f), Quaternion.Euler(Mathf.Sin(a) * -26, k * 40, Mathf.Cos(a) * 26), Vector3.one * size);
                m.Gem(V(0, .6f, 0), .3f, .8f, 1.9f, 5, k % 2 == 0 ? Rose : Blood);
            }
            m.At = Matrix4x4.identity;
            for (int k = 0; k < 9; k++)
            {
                float a = k * .698f + .2f, h = Hash(k, 5, 3); Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Spike(way * .7f + V(0, -.1f, 0), way * (1.05f + .35f * h) + V(0, .3f + .55f * Hash(k, 6, 3), 0), .2f, 4, Mix(Soot, Basalt, h));
            }
            return m.Bake(name);
        }

        static void HollowKit(System.Action<Mesh> keep)
        {
            var kit = new GameObject("HollowKit");
            try
            {
                for (int k = 0; k < 3; k++)
                {
                    var thorn = ThornCluster("Thorn" + k, 31 + k * 17); keep(thorn);
                    Part("Thorn" + k, kit.transform, Vector3.zero, thorn, rock, glow);
                }
                var fang = CrystalFang("Fang"); keep(fang);
                Part("Fang", kit.transform, Vector3.zero, fang, rock, glow);
                foreach (var drawn in kit.GetComponentsInChildren<MeshRenderer>()) { drawn.shadowCastingMode = ShadowCastingMode.Off; drawn.lightProbeUsage = LightProbeUsage.Off; drawn.reflectionProbeUsage = ReflectionProbeUsage.Off; }
                PrefabUtility.SaveAsPrefabAsset(kit, Loaded + "HollowKit.prefab");
            }
            finally { Object.DestroyImmediate(kit); }
        }

        // ---------------------------------------------------------------- laid out

        static void DressCourt(Transform hollow, Vector3 centre, string library, System.Random rng, System.Action<Mesh> keep)
        {
            System.Func<float, float, float> between = (a, b) => a + (float)rng.NextDouble() * (b - a);
            var kerb = CourtKerb("CourtKerb", centre, CourtRadius, rng); keep(kerb);
            Part("Court kerb", hollow, Vector3.zero, kerb, rock, glow);
            var stone = SealStone("SealStone"); keep(stone);
            var brazier = Brazier("Brazier"); keep(brazier);
            var candles = new[] { Candles("CandlesA", 3, 3, .15f), Candles("CandlesB", 8, 5, .3f), Candles("CandlesC", 14, 7, .42f) };
            foreach (var mesh in candles) keep(mesh);
            System.Action<Transform, Vector3, int> light = (parent, at, kind) =>
            {
                var set = Put("Candles", parent, candles[kind], at, between(0, 360), between(.9f, 1.2f), rock, glow);
                set.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            };

            for (int k = 0; k < HuntMap.StarPoints; k++)
            {
                // A seal stone between each two points of the star, turned to face the shrine, chained to the heart.
                Vector3 at = HuntMap.SealStone(k), inward = (centre - at).normalized, across = V(-inward.z, 0, inward.x);
                var standing = Part("Seal stone", hollow, at, stone, rock, glow);
                standing.localRotation = Quaternion.LookRotation(inward);
                Lamp("Seal stone light", hollow, at + V(0, 6.3f, 0) + inward * .8f, Blood, 1.3f, 10);
                var chain = SealChain("SealChain" + k, at + inward * .62f + V(0, 5.6f, 0), centre - inward * .5f + V(0, 3.05f, 0), 1.2f, 40 + k); keep(chain);
                var hung = Part("Seal chain " + k, hollow, Vector3.zero, chain, rock, glow);
                hung.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                light(hollow, at + across * 1.2f + inward * .35f + V(0, .06f, 0), 1);
                light(hollow, at - across * 1.15f - inward * .2f + V(0, .06f, 0), 2);
                // A brazier either side of each point.
                for (int side = -1; side <= 1; side += 2)
                    Put("Brazier", hollow, brazier, HollowBoss.Brazier(k, side) + V(0, .05f, 0), between(0, 360), 1, rock, glow);
            }
            // Candles on the steps of the shrine.
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI / 3 + .2f;
                light(hollow, centre + V(Mathf.Cos(a) * 1.43f, .24f, Mathf.Sin(a) * 1.43f), 0);
            }
        }

        // Across from the gate: the dais, her likeness on it, a seal of light standing behind her head,
        // a standard either side and candles up the steps.
        static void DressThrone(Transform hollow, Vector3 centre, Vector3 throne, Vector3 inward, Mesh figure, Mesh plinth, string library, System.Random rng, System.Action<Mesh> keep)
        {
            System.Func<float, float, float> between = (a, b) => a + (float)rng.NextDouble() * (b - a);
            Vector3 across = V(-inward.z, 0, inward.x);
            var dais = Dais("ThroneDais"); keep(dais);
            var steps = Part("Throne dais", hollow, throne, dais, rock, glow);
            steps.localRotation = Quaternion.LookRotation(inward);
            Idol(hollow, figure, plinth, throne + V(0, .9f, 0), inward, 3.4f, .98f, false);
            var halo = SealDisc("ThroneSeal", 4.6f, 5, 20, 950); keep(halo);
            var ring = Part("Throne seal", hollow, throne - inward * 2.4f + V(0, 10.6f, 0), halo, seal);
            ring.localRotation = Quaternion.LookRotation(inward) * Quaternion.Euler(90, 18, 0);
            ring.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Lamp("Idol light", hollow, throne + inward * 5.6f + V(0, 8.6f, 0), Rose, 2.6f, 22);
            Lamp("Throne seal light", hollow, throne - inward * .6f + V(0, 12f, 0), Blood, 1.6f, 16);
            var pole = Standard("Standard", 7.4f); keep(pole);
            var small = Candles("CandlesD", 21, 4, .2f); keep(small);
            for (int side = -1; side <= 1; side += 2)
            {
                var standard = new GameObject("Standard").transform;
                standard.SetParent(hollow, false); standard.localPosition = throne + across * (side * 6.3f) + inward * 2.6f;
                standard.localRotation = Quaternion.LookRotation((inward - across * (side * .25f)).normalized);
                Part("Pole", standard, Vector3.zero, pole, rock, glow);
                Pennon(standard, V(0, 6.95f, .07f), 0, 1.05f, 3.4f, 30 + side, library);
                // Candles up the steps on this side.
                for (int k = 0; k < 4; k++)
                {
                    float a = (38 + k * 26) * Mathf.Deg2Rad, far = k % 2 == 0 ? 4.75f : 3.85f;
                    Vector3 at = throne + inward * (Mathf.Cos(a) * far) + across * (side * Mathf.Sin(a) * far) + V(0, k % 2 == 0 ? .3f : .6f, 0);
                    var set = Put("Candles", hollow, small, at, between(0, 360), between(1f, 1.4f), rock, glow);
                    set.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }
    }
}
