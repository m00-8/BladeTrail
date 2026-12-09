using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BladeTrail.Foes.Sculpt;

namespace BladeTrail.Foes
{
    // The charmed hollow and the road to it, dressed as the succubi's own ground and not as a third copy
    // of the other two. The road is paved in dark stone between kerbs, with a thread of red light down
    // each side; great horns arch over it in pairs, taller the further in; caged blood crystals light it;
    // her likeness in black stone stands at its mouth and towers over a pointed gate with a horned crown.
    // Inside, a court is laid round a shrine where four claws hold a crystal heart, a seal burns in the
    // floor, rune stones stand at the four pillars, and the rim is a ring of horns, broken windows,
    // idols, briars and crystal. HollowMood, in the game, darkens the day as the player walks in.
    public static partial class FoeBuilder
    {
        const string HollowName = "Charmed hollow", WalkName = "Thorn walk", HollowLibrary = Art + "CharmedHollow.asset";
        const string Tiles = "Assets/Warrior/Valley/Resources/ValleyTiles/";
        static readonly Color Blood = new Color(1f, .14f, .15f), Rose = new Color(1f, .2f, .34f);
        static readonly Color Soot = new Color(.13f, .125f, .165f), Basalt = new Color(.23f, .215f, .285f), BasaltPale = new Color(.4f, .37f, .47f), Oxblood = new Color(.38f, .1f, .14f);
        static readonly Color NightSoil = new Color(.17f, .14f, .19f), NightAsh = new Color(.3f, .24f, .31f), NightPath = new Color(.36f, .21f, .25f);
        static readonly Color Pave = new Color(.5f, .45f, .55f), PaveEdge = new Color(.26f, .22f, .29f);

        static Material flag, seal, idolLook, emberLook, drape;

        static void HollowMaterials()
        {
            Materials();
            flag = Finish("FoeFlagstone", "Stone", .4f, 0, 2.6f);
            var tile = AssetDatabase.LoadAssetAtPath<Texture2D>(Tiles + "Flagstone.png"); var relief = AssetDatabase.LoadAssetAtPath<Texture2D>(Tiles + "Flagstone_N.png");
            if (tile) flag.SetTexture("_MainTex", tile);
            if (relief) flag.SetTexture("_Relief", relief);
            EditorUtility.SetDirty(flag);
            // The seal in the floor has a finish of its own, so the game can make it breathe.
            seal = Finish("FoeSeal", "Marble", .5f, 1.2f);
            drape = Finish("FoeDrape", "Cloth", .3f, .03f);

            var stone = new Material(Shader.Find("Standard")) { name = "FoeIdol" };
            stone.SetTexture("_MainTex", StoneSkin());
            stone.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Model + "SuccubusNormal.png")); stone.EnableKeyword("_NORMALMAP");
            stone.SetFloat("_Metallic", .08f); stone.SetFloat("_Glossiness", .34f);
            stone.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Model + "SuccubusGlow.png")); stone.SetColor("_EmissionColor", SuccubusGlow * 1.15f); stone.EnableKeyword("_EMISSION");
            stone.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            idolLook = Keep(stone, Art + "FoeIdol.mat");

            var sparks = new Material(Shader.Find("BladeTrail/Valley/Firelight")) { name = "FoeEmber" };
            emberLook = Keep(sparks, Art + "FoeEmber.mat");
        }

        // Her own colours with the colour taken out: black stone that keeps every fold she was painted with.
        static Texture2D StoneSkin()
        {
            string path = Model + "SuccubusStone.png";
            var colour = ReadPicture(Model + "SuccubusColor.png");
            int w = colour.width / 2, h = colour.height / 2;
            var from = colour.GetPixels32(); var to = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float light = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 c = from[(y * 2 + (k >> 1)) * colour.width + x * 2 + (k & 1)];
                        light += (c.r * .3f + c.g * .5f + c.b * .2f) / 1020f;
                    }
                    float grey = .1f + .5f * Mathf.Pow(light, .75f);
                    to[y * w + x] = new Color(grey * .92f, grey * .84f, grey, 1);
                }
            var stone = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            stone.SetPixels32(to);
            Object.DestroyImmediate(colour);
            return SavePicture(stone, path, true);
        }

        // Unity's own SmoothStep blends two values; this one is the step between two edges.
        static float Edge(float from, float to, float v) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, v));

        // ---------------------------------------------------------------- sculpted: rock and crystal

        static Color NightColour(Vector3 p, Vector3 n)
        {
            Cells(p * 1.6f, out _, out _, out float id);
            Color c = Mix(Soot, BasaltPale, Fbm(p * 1.8f, 3) * .7f + id * .35f);
            // Ash lies where the stone faces the sky.
            return Mix(c, new Color(.4f, .32f, .38f), Mathf.Clamp01((n.y - .55f) * 2.2f) * Mathf.Clamp01((Fbm(p * 1.3f + V(5, 1, 2), 3) - .4f) * 5) * .6f);
        }

        // ---------------------------------------------------------------- built: briar and horns

        // A thicket of briar: canes that climb out of one root, arch over and come down again, hooked all
        // the way, with a rose alight at the end of some.
        static Mesh Thicket(string name, int seed, int canes, float spread, float tall)
        {
            var m = new Masonry { Shade = .9f };
            const int cuts = 22;
            for (int i = 0; i < canes; i++)
            {
                float a = i * 2.399f + Hash(seed, i, 1) * .8f, reach = spread * (.55f + .75f * Hash(seed, i, 2)), high = tall * (.45f + .75f * Hash(seed, i, 3));
                Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a)), side = V(-way.z, 0, way.x);
                float swerve = (Hash(seed, i, 4) - .5f) * .9f;
                Vector3 p0 = way * .12f + V(0, -.15f, 0), p1 = way * (reach * .2f) + V(0, high * 1.25f, 0) + side * (swerve * .3f);
                Vector3 p2 = way * (reach * .85f) + V(0, high * 1.15f, 0) + side * swerve, p3 = way * reach + V(0, Hash(seed, i, 5) < .45f ? .03f : high * .35f, 0) + side * (swerve * .6f);
                var path = new List<Vector3>();
                for (int k = 0; k <= cuts; k++) path.Add(Bend(p0, p1, p2, p3, k / (float)cuts));
                float girth = .05f + .035f * Hash(seed, i, 6);
                Color bark = Mix(Soot, new Color(.3f, .13f, .17f), Hash(seed, i, 7));
                m.Limb(path, t => Mathf.Lerp(girth, girth * .28f, t), t => Mix(bark, Oxblood, t * .5f), 6);
                for (int k = 1; k < cuts; k++)
                {
                    if (Hash(seed, i * 31 + k, 8) < .22f) continue;
                    Vector3 at = path[k], run = (path[k + 1] - path[k - 1]).normalized;
                    Vector3 off = Vector3.Cross(run, V(Hash(seed, k, i) - .5f, Hash(seed, k, i + 9) - .5f, Hash(seed, k, i + 17) - .5f)).normalized;
                    float r = Mathf.Lerp(girth, girth * .28f, k / (float)cuts);
                    m.Spike(at + off * (r * .5f), at + off * (r + .12f + .1f * Hash(seed, k, i + 3)) + run * .05f, r * .55f, 4, Mix(bark, Oxblood, .5f));
                }
                if (i == 0 || Hash(seed, i, 9) < .4f) m.Gem(p3 + V(0, .08f, 0), .06f, .07f, .1f, 5, Rose);
            }
            return m.Bake(name);
        }

        static Vector3 Bend(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1 - t;
            return a * (u * u * u) + b * (3 * u * u * t) + c * (3 * u * t * t) + d * (t * t * t);
        }

        // A great horn that rises from the ground, leans back, and comes over towards +z, ringed along its
        // length and hooked down its back. Its tip burns. `kept` under 1 snaps it off part of the way up.
        static Mesh Horn(string name, float tall, float kept, int seed)
        {
            var m = new Masonry { Shade = 2.2f };
            Vector3 p0 = V(0, -.5f, 0), p1 = V(0, tall * .52f, -tall * .2f), p2 = V(0, tall * 1.1f, tall * .08f), p3 = V(0, tall * .84f, tall * .62f);
            float girth = tall / 5.6f;
            System.Func<float, float> thick = t => Mathf.Lerp(.5f, .04f, Mathf.Pow(t, .8f)) * girth * (1 + .07f * Mathf.Pow(.5f + .5f * Mathf.Cos(t * Mathf.PI * 2 * 15), 4));
            System.Func<float, Color> shade = t => Mix(Mix(Soot, Basalt, Hash(seed, (int)(t * 40), 3)), Oxblood, t * 1.25f - .4f);
            float burn = kept < 1 ? kept : .93f;
            const int rings = 70;
            var path = new List<Vector3>();
            for (int i = 0; i <= rings; i++) { float t = burn * i / rings; path.Add(Bend(p0, p1, p2, p3, t)); }
            m.Limb(path, t => thick(t * burn), t => shade(t * burn), 10, 0, .82f);
            if (kept >= 1)
            {
                var tip = new List<Vector3>();
                for (int i = 0; i <= 8; i++) tip.Add(Bend(p0, p1, p2, p3, Mathf.Lerp(burn - .004f, 1, i / 8f)));
                m.Limb(tip, t => thick(Mathf.Lerp(burn, 1, t)) * (1 - t * .96f) + .004f, t => Blood, 10, 1, .82f);
            }
            else
            {
                // Where it broke: a few splinters standing in the stump.
                Vector3 end = Bend(p0, p1, p2, p3, kept), along = (end - Bend(p0, p1, p2, p3, kept - .02f)).normalized;
                float r = thick(kept);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * 1.7f + seed;
                    Vector3 off = V(Mathf.Cos(a), 0, Mathf.Sin(a) * .8f) * (r * .5f);
                    m.Spike(end + off - along * .1f, end + off * 1.2f + along * (r * (1.2f + 1.6f * Hash(seed, k, 8))), r * .45f, 5, Mix(Basalt, Oxblood, .4f));
                }
            }
            // Bands of light cut into it low down, and hooks along the back.
            foreach (float at in new[] { .2f, .245f })
            {
                if (at > kept - .05f) continue;
                var band = new List<Vector3>();
                for (int i = 0; i <= 3; i++) band.Add(Bend(p0, p1, p2, p3, at + (i - 1.5f) * .0035f));
                m.Limb(band, t => thick(at) * 1.02f + .006f, t => Blood, 10, 1, .82f);
            }
            for (int k = 0; k < 7; k++)
            {
                float t = .1f + k * .115f;
                if (t > kept - .04f || t > .9f) break;
                Vector3 at = Bend(p0, p1, p2, p3, t), run = (Bend(p0, p1, p2, p3, t + .01f) - at).normalized, back = V(0, run.z, -run.y);
                float r = thick(t);
                m.Spike(at + back * (r * .5f), at + back * (r * .55f + (.62f - .05f * k) * girth) + run * (.3f * girth), r * .42f, 5, Mix(Soot, Oxblood, t));
            }
            return m.Bake(name);
        }

        // ---------------------------------------------------------------- built: lantern, plinths, rune stone

        // A blood crystal held in an iron claw on a slender post.
        static Mesh Lantern(string name)
        {
            var m = new Masonry { Shade = .8f };
            m.Drum(V(0, 0, 0), .46f, .4f, .26f, 8, Basalt);
            m.Drum(V(0, .26f, 0), .32f, .27f, .2f, 8, BasaltPale * .8f, Mathf.PI / 8);
            m.Drum(V(0, .46f, 0), .085f, .06f, 2.1f, 6, Soot);
            m.Drum(V(0, 1.2f, 0), .12f, .12f, .07f, 6, Soot);
            m.Drum(V(0, 2.5f, 0), .16f, .1f, .1f, 6, Soot);
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * .5f + .4f; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                var claw = new List<Vector3>();
                for (int i = 0; i <= 10; i++) claw.Add(Bend(V(0, 2.56f, 0) + way * .08f, V(0, 2.6f, 0) + way * .42f, V(0, 3.2f, 0) + way * .42f, V(0, 3.42f, 0) + way * .1f, i / 10f));
                m.Limb(claw, t => Mathf.Lerp(.04f, .012f, t), t => Soot, 6);
            }
            m.Gem(V(0, 2.98f, 0), .16f, .24f, .34f, 6, Blood);
            m.Spike(V(0, 3.38f, 0), V(0, 3.75f, 0), .035f, 5, Soot);
            return m.Bake(name);
        }

        // What an idol stands on. `tall` raises it on a column for the two that look down over the gate.
        static Mesh Plinth(string name, float tall)
        {
            var m = new Masonry { Shade = 1.2f };
            float y = 0;
            if (tall > 0)
            {
                // A square footing sunk in the rock, a slender shaft with fins at its corners, and a head that spreads to carry her.
                m.Drum(V(0, -2.5f, 0), 1.6f, 1.38f, 3.1f, 4, Soot, Mathf.PI / 4);
                m.Drum(V(0, .6f, 0), 1.2f, 1.12f, .2f, 8, Basalt, Mathf.PI / 8);
                m.Drum(V(0, .8f, 0), .88f, .74f, tall - 1.3f, 8, Soot, Mathf.PI / 8);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * Mathf.PI * .5f + Mathf.PI / 4; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                    m.Spike(V(0, .8f, 0) + way * .95f, V(0, tall - .9f, 0) + way * .7f, .26f, 4, Basalt);
                }
                m.Drum(V(0, tall - .5f, 0), .74f, 1.22f, .5f, 8, Basalt, Mathf.PI / 8);
                y = tall;
            }
            m.Drum(V(0, y, 0), 1.22f, 1.16f, .3f, 8, Basalt, Mathf.PI / 8);
            m.Drum(V(0, y + .3f, 0), 1f, .95f, .55f, 8, BasaltPale * .85f, Mathf.PI / 8);
            m.Drum(V(0, y + .85f, 0), 1.1f, 1.04f, .14f, 8, Basalt, Mathf.PI / 8);
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Rune(V(0, y + .57f, 0) + way * (.975f * Mathf.Cos(Mathf.PI / 8) + .012f), V(way.z, 0, -way.x), Vector3.up, .34f, 40 + k, .035f, Blood);
            }
            return m.Bake(name);
        }

        // One of the four stones in the court: a tapering shaft, runes down each face, a point of light.
        static Mesh RuneStone(string name)
        {
            var m = new Masonry { Shade = 1.6f };
            m.Box(V(0, .16f, 0), V(.62f, .16f, .62f), Basalt);
            m.Box(V(0, .42f, 0), V(.5f, .1f, .5f), BasaltPale * .8f);
            const float foot = .52f, tall = 4.3f, low = .52f, high = .3f;
            m.Drum(V(0, foot, 0), low, high, tall, 4, Soot, Mathf.PI / 4);
            m.Drum(V(0, foot + tall, 0), high * 1.25f, high * 1.25f, .09f, 4, Basalt, Mathf.PI / 4);
            m.Drum(V(0, foot + tall + .09f, 0), high * 1.05f, 0, .7f, 4, Blood, Mathf.PI / 4, 1);
            float lean = (low - high) * .7071f / tall;
            for (int f = 0; f < 4; f++)
            {
                float a = f * Mathf.PI * .5f; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a)), up = (Vector3.up - way * lean).normalized;
                for (int k = 0; k < 5; k++)
                {
                    float y = .55f + k * .72f, wide = Mathf.Lerp(low, high, y / tall) * .7071f;
                    m.Rune(V(0, foot + y, 0) + way * (wide + .014f), V(way.z, 0, -way.x), up, Mathf.Lerp(.42f, .3f, k / 4f), 100 + f * 7 + k, .034f, Blood);
                }
            }
            return m.Bake(name);
        }

        // ---------------------------------------------------------------- built: arches

        // The two sides of a pointed arch, block by block. The ring's middle line springs from x = half at
        // the height `spring`; each side is struck from a point `inset` beyond the middle.
        static float PointedArch(Masonry m, float half, float spring, float inset, float thick, float deep, int blocks, int keep, Color colour, bool hooks)
        {
            float reach = half + inset, top = Mathf.Acos(inset / reach);
            for (int side = -1; side <= 1; side += 2)
                for (int k = 0; k < blocks; k++)
                {
                    if (side > 0 && k >= keep) break;
                    float a = top * k / blocks, b = top * (k + 1) / blocks, proud = k % 2 == 0 ? 1 : .86f;
                    System.Func<float, float, float, Vector3> at = (r, angle, z) => V(side * (-inset + r * Mathf.Cos(angle)), spring + r * Mathf.Sin(angle), z);
                    float inner = reach - thick, outer = reach + thick, d = deep * proud;
                    m.Block(new[] { at(inner, a, -d), at(outer, a, -d), at(outer, a, d), at(inner, a, d) }, new[] { at(inner, b, -d), at(outer, b, -d), at(outer, b, d), at(inner, b, d) }, Mix(colour, k % 2 == 0 ? BasaltPale : Soot, .3f));
                    if (hooks && k > 0)
                    {
                        Vector3 root = at(outer - .05f, a, 0), away = (root - V(-side * inset, spring, 0)).normalized;
                        m.Spike(root, root + away * .7f + Vector3.up * .25f, .16f, 5, Mix(Soot, Oxblood, .5f));
                    }
                    // A line of light follows the inside of the arch on both faces.
                    for (int face = -1; face <= 1; face += 2)
                        m.Stroke(at(inner + .14f, a, face * (d + .012f)), at(inner + .14f, b, face * (d + .012f)), V(0, 0, face), .07f, Blood);
                }
            return spring + Mathf.Sqrt(reach * reach - inset * inset);
        }

        // The gate into the hollow, seen from the road: +z looks back down the road.
        static Mesh ThornGate(string name)
        {
            var m = new Masonry { Shade = 2.4f };
            const float half = 4.5f, spring = 4.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * half;
                m.Box(V(x, .34f, 0), V(1f, .36f, 1f), Basalt);
                m.Box(V(x, .84f, 0), V(.84f, .14f, .84f), BasaltPale * .8f);
                m.Drum(V(x, .98f, 0), .66f, .6f, spring - 1.5f, 8, Soot, Mathf.PI / 8);
                for (int k = 0; k < 4; k++)
                    m.Drum(V(x + (k % 2 == 0 ? -.58f : .58f), .98f, k < 2 ? -.58f : .58f), .15f, .13f, spring - 1.5f, 6, Basalt);
                m.Box(V(x, spring - .38f, 0), V(.9f, .14f, .9f), BasaltPale * .8f);
                m.Box(V(x, spring - .12f, 0), V(.74f, .12f, .74f), Basalt);
                // A pinnacle outside each shoulder of the arch.
                m.Drum(V(x + side * .15f, spring, 0), .46f, .34f, 2.1f, 4, Soot, Mathf.PI / 4);
                m.Spike(V(x + side * .15f, spring + 2.1f, 0), V(x + side * .15f, spring + 5.2f, 0), .36f, 4, Mix(Soot, Oxblood, .45f));
                for (int k = 0; k < 4; k++)
                {
                    float a = k * Mathf.PI * .5f; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                    m.Spike(V(x + side * .15f, spring + 2.2f, 0) + way * .2f, V(x + side * .15f, spring + 2.75f, 0) + way * .62f, .1f, 4, Soot);
                }
                // Runes down the faces of the pier that look along the road.
                for (int face = -1; face <= 1; face += 2)
                    for (int k = 0; k < 3; k++)
                        m.Rune(V(x, 1.7f + k * .78f, face * (.62f * Mathf.Cos(Mathf.PI / 8) + .014f)), V(face, 0, 0), Vector3.up, .5f, 300 + k + (side + 1) * 5 + (face + 1) * 11, .045f, Blood);
            }
            float apex = PointedArch(m, half, spring, half * .22f, .5f, .56f, 9, 9, Basalt, true);
            // The keystone, the spire on it, and a horn curving up and in on each side of that.
            m.Box(V(0, apex + .05f, 0), V(.6f, .78f, .7f), BasaltPale * .85f);
            m.Spike(V(0, apex + .7f, 0), V(0, apex + 4.1f, 0), .38f, 6, Mix(Soot, Oxblood, .5f));
            for (int side = -1; side <= 1; side += 2)
            {
                var horn = new List<Vector3>();
                for (int i = 0; i <= 26; i++) horn.Add(Bend(V(side * .5f, apex + .3f, 0), V(side * 2.3f, apex + .5f, 0), V(side * 2.7f, apex + 2.4f, 0), V(side * 1.3f, apex + 3.5f, 0), i / 26f));
                m.Limb(horn, t => Mathf.Lerp(.34f, .03f, Mathf.Pow(t, .85f)) * (1 + .07f * Mathf.Pow(.5f + .5f * Mathf.Cos(t * 70), 4)), t => Mix(Soot, Oxblood, t * 1.3f - .2f), 9, 0, .85f);
            }
            m.Gem(V(0, apex + .1f, .74f), .24f, .34f, .34f, 6, Blood);
            m.Gem(V(0, apex + .1f, -.74f), .24f, .34f, .34f, 6, Blood);
            return m.Bake(name);
        }

        // A seal of light: two rings, a star across them and letters between. It lies flat with both faces lit.
        static Mesh SealDisc(string name, float radius, int points, int letters, int seed)
        {
            var m = new Masonry();
            for (int face = 0; face < 2; face++)
            {
                m.At = face == 0 ? Matrix4x4.identity : Matrix4x4.Scale(V(1, -1, 1));
                m.Ring(Vector3.zero, radius, radius * .05f, 0, 360, Blood);
                m.Ring(Vector3.zero, radius * .74f, radius * .035f, 0, 360, Blood);
                for (int k = 0; k < points; k++)
                {
                    float a = k * Mathf.PI * 2 / points, b = (k + 2) * Mathf.PI * 2 / points;
                    m.Stroke(V(Mathf.Cos(a), 0, Mathf.Sin(a)) * (radius * .72f), V(Mathf.Cos(b), 0, Mathf.Sin(b)) * (radius * .72f), Vector3.up, radius * .035f, Blood);
                }
                for (int k = 0; k < letters; k++)
                {
                    float a = (k + .5f) * Mathf.PI * 2 / letters; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                    m.Rune(way * (radius * .87f), V(-way.z, 0, way.x), way, radius * .17f, seed + k, radius * .03f, Blood);
                }
            }
            return m.Bake(name);
        }

        // A tall window of a fallen hall: two piers, a pointed head and a bar down the middle. The broken
        // one has lost half its head and the top of a pier.
        static Mesh Lancet(string name, bool broken)
        {
            var m = new Masonry { Shade = 2f };
            const float half = 1.55f, spring = 5f;
            m.Box(V(0, .28f, 0), V(2.3f, .3f, .7f), Basalt);
            for (int side = -1; side <= 1; side += 2)
            {
                float tall = broken && side > 0 ? 3.1f : spring;
                m.Box(V(side * half, .58f + tall * .5f - .29f, 0), V(.42f, tall * .5f - .29f, .5f), Mix(Soot, Basalt, .5f));
                m.Box(V(side * half, 1.1f, 0), V(.5f, .12f, .58f), BasaltPale * .8f);
                if (tall < spring)
                    for (int k = 0; k < 3; k++) m.Spike(V(side * half + (k - 1) * .25f, tall + .25f, (k - 1) * .12f), V(side * half + (k - 1) * .3f, tall + .7f + .35f * Hash(k, 3, 1), 0), .2f, 4, Soot);
                else m.Box(V(side * half, spring + .1f, 0), V(.5f, .12f, .58f), BasaltPale * .8f);
            }
            if (!broken) m.Box(V(0, 3f, 0), V(.13f, 2.4f, .2f), Soot);
            float apex = PointedArch(m, half, spring + .2f, half * .3f, .32f, .44f, 6, broken ? 0 : 6, Soot, false);
            if (!broken) m.Spike(V(0, apex + .2f, 0), V(0, apex + 1.7f, 0), .22f, 4, Mix(Soot, Oxblood, .4f));
            return m.Bake(name);
        }

        // A long pennon with a forked tail and a rune on it. Hangs from its top edge, faces +z.
        static void Pennon(Transform parent, Vector3 at, float yaw, float wide, float tall, int seed, string library)
        {
            var cloth = new Masonry();
            Color deep = new Color(.5f, .06f, .09f, 1), dark = new Color(.24f, .03f, .06f, 1);
            const int rows = 6;
            for (int r = 0; r < rows; r++)
            {
                float y0 = -tall * r / rows, y1 = -tall * (r + 1) / rows, s0 = .04f * Mathf.Sin(r * 1.3f + seed), s1 = .04f * Mathf.Sin((r + 1) * 1.3f + seed);
                cloth.Face(V(-wide * .5f, y0, s0), V(wide * .5f, y0, s0), V(wide * .5f, y1, s1), V(-wide * .5f, y1, s1), V(0, (y0 + y1) * .5f, -1), Mix(deep, dark, r / (float)rows));
            }
            float end = -tall, sway = .04f * Mathf.Sin(rows * 1.3f + seed);
            cloth.Corner(V(-wide * .5f, end, sway), V(0, end, sway), V(-wide * .32f, end - wide * .9f, sway), V(0, end, -1), dark);
            cloth.Corner(V(0, end, sway), V(wide * .5f, end, sway), V(wide * .3f, end - wide * .65f, sway), V(0, end, -1), dark);
            var mesh = cloth.Bake("Pennon" + seed); AssetDatabase.AddObjectToAsset(mesh, library);
            var hung = Part("Pennon", parent, at, mesh, drape);
            hung.localRotation = Quaternion.Euler(0, yaw, 0);
            var mark = new Masonry();
            mark.Rune(V(0, -tall * .45f, .06f), Vector3.right, Vector3.up, wide * .7f, 500 + seed, wide * .08f, Blood);
            var sign = mark.Bake("PennonMark" + seed); AssetDatabase.AddObjectToAsset(sign, library);
            var lit = Part("Mark", hung, Vector3.zero, sign, glow);
            lit.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------------------------------------------------------------- built: the shrine

        static Mesh Shrine(string name)
        {
            var m = new Masonry { Shade = 1f };
            m.Drum(V(0, 0, 0), 1.64f, 1.56f, .24f, 8, Basalt, Mathf.PI / 8);
            m.Drum(V(0, .24f, 0), 1.24f, 1.17f, .22f, 8, BasaltPale * .85f);
            m.Drum(V(0, .46f, 0), .88f, .82f, .2f, 8, Basalt, Mathf.PI / 8);
            m.Ring(V(0, .672f, 0), .58f, .05f, 0, 360, Blood);
            m.Ring(V(0, .672f, 0), .3f, .035f, 0, 360, Blood);
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4 + Mathf.PI / 8; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Rune(V(0, .35f, 0) + way * (1.205f * Mathf.Cos(Mathf.PI / 8) + .012f), V(way.z, 0, -way.x), Vector3.up, .2f, 200 + k, .028f, Blood);
            }
            // Four claws come up round the heart and close over it.
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * .5f + Mathf.PI / 4; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                var claw = new List<Vector3>(); var tip = new List<Vector3>();
                Vector3 p0 = way * .95f + V(0, .4f, 0), p1 = way * 1.75f + V(0, 1.1f, 0), p2 = way * 1.5f + V(0, 2.9f, 0), p3 = way * .5f + V(0, 3.45f, 0);
                for (int i = 0; i <= 30; i++) claw.Add(Bend(p0, p1, p2, p3, .93f * i / 30f));
                for (int i = 0; i <= 6; i++) tip.Add(Bend(p0, p1, p2, p3, Mathf.Lerp(.926f, 1, i / 6f)));
                System.Func<float, float> thick = t => Mathf.Lerp(.24f, .03f, Mathf.Pow(t, .8f)) * (1 + .08f * Mathf.Pow(.5f + .5f * Mathf.Cos(t * 60), 4));
                m.Limb(claw, t => thick(t * .93f), t => Mix(Soot, Oxblood, t * 1.2f - .3f), 8, 0, .8f);
                m.Limb(tip, t => thick(Mathf.Lerp(.93f, 1, t)) * (1 - .95f * t) + .003f, t => Blood, 8, 1, .8f);
            }
            return m.Bake(name);
        }

        static Mesh Heart(string name, float radius)
        {
            var m = new Masonry();
            m.Gem(Vector3.zero, radius, radius * 2.1f, radius * 3.1f, 6, Blood);
            return m.Bake(name);
        }

        // ---------------------------------------------------------------- built: what lies on the ground

        // The court round the shrine: a paved round with a broken ring of kerb.
        static Mesh Court(string name, Vector3 centre, float radius)
        {
            var v = new List<Vector3>(); var c = new List<Color32>(); var uv = new List<Vector2>(); var t = new List<int>();
            const int rings = 10, spokes = 72;
            v.Add(centre + Vector3.up * .055f); c.Add(Pave); uv.Add(new Vector2(centre.x, centre.z));
            for (int r = 1; r <= rings; r++)
                for (int s = 0; s < spokes; s++)
                {
                    float a = s * Mathf.PI * 2 / spokes, far = radius * r / rings * (r == rings ? 1 + .03f * (Hash(s, 5, 1) - .5f) : 1);
                    Vector3 p = centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * far;
                    p.y = r == rings ? .0f : .055f;
                    float n = Fbm(p * .5f, 3);
                    Color tone = Mix(PaveEdge, Pave, n * 1.6f - .25f + (r < 3 ? .2f : 0));
                    v.Add(p); c.Add(tone); uv.Add(new Vector2(p.x, p.z));
                }
            for (int s = 0; s < spokes; s++) { t.Add(0); t.Add(1 + (s + 1) % spokes); t.Add(1 + s); }
            for (int r = 1; r < rings; r++)
                for (int s = 0; s < spokes; s++)
                {
                    int a = 1 + (r - 1) * spokes + s, b = 1 + (r - 1) * spokes + (s + 1) % spokes, d = a + spokes, e = b + spokes;
                    t.Add(a); t.Add(b); t.Add(e); t.Add(a); t.Add(e); t.Add(d);
                }
            var mesh = new Mesh { name = name };
            Finish(mesh, v, c, uv, t);
            return mesh;
        }

        // The seal in the floor of the court, as large as the court itself.
        static Mesh FloorSeal(string name, Vector3 centre)
        {
            var m = new Masonry();
            Vector3 o = centre + V(0, .085f, 0);
            m.Ring(o, 3.3f, .09f, 0, 360, Blood); m.Ring(o, 4.5f, .06f, 0, 360, Blood);
            m.Ring(o, 9.6f, .1f, 0, 360, Blood); m.Ring(o, 10.9f, .06f, 0, 360, Blood);
            for (int k = 0; k < 5; k++)
            {
                float a = (k * 72 + 18) * Mathf.Deg2Rad, b = ((k + 2) * 72 + 18) * Mathf.Deg2Rad;
                Vector3 pa = V(Mathf.Cos(a), 0, Mathf.Sin(a)) * 9.55f, pb = V(Mathf.Cos(b), 0, Mathf.Sin(b)) * 9.55f;
                // The star's lines stop at the inner ring instead of running under the shrine.
                for (int piece = 0; piece < 24; piece++)
                {
                    Vector3 x = Vector3.Lerp(pa, pb, piece / 24f), y = Vector3.Lerp(pa, pb, (piece + 1) / 24f);
                    if (Mathf.Min(x.magnitude, y.magnitude) < 3.34f) continue;
                    m.Stroke(o + x, o + y, Vector3.up, .07f, Blood);
                }
                Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Ring(o + way * 9.6f, .62f, .05f, 0, 360, Blood);
            }
            for (int k = 0; k < 12; k++)
            {
                float a = (k + .5f) * Mathf.PI / 6; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Rune(o + way * 3.9f, V(-way.z, 0, way.x), way, .8f, 600 + k, .055f, Blood);
            }
            for (int k = 0; k < 30; k++)
            {
                float a = (k + .5f) * Mathf.PI / 15; Vector3 way = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Rune(o + way * 10.25f, V(-way.z, 0, way.x), way, .85f, 640 + k, .055f, Blood);
            }
            // A ring round each of the four stones, tied to the seal by a line.
            foreach (var spot in HuntMap.Pillars)
            {
                Vector3 at = V(spot.x, 0, spot.y), way = at.normalized;
                m.Ring(o + at, 1.5f, .06f, 0, 360, Blood);
                m.Stroke(o + way * 10.95f, o + at - way * 1.5f, Vector3.up, .06f, Blood);
            }
            return m.Bake(name);
        }

        // Kerbs down both sides of the road, a thread of light inside each, and three seals in its paving.
        static Mesh WalkEdges(string name, HuntMap.Road road, float length)
        {
            var m = new Masonry { Shade = .2f };
            Vector3 along = (road.to - road.from).normalized, across = new Vector3(along.z, 0, -along.x);
            Quaternion turn = Quaternion.LookRotation(along);
            for (int side = -1; side <= 1; side += 2)
            {
                int n = 0;
                for (float s = -3f; s < length; s += 1.18f, n++)
                {
                    float chance = Hash(n, side + 2, 77);
                    Vector3 at = road.from + along * (s + .55f) + across * (side * (road.half + .52f));
                    if (chance > .1f)
                    {
                        m.At = Matrix4x4.TRS(at + Vector3.up * (.1f - .05f * Hash(n, side, 5)), turn * Quaternion.Euler((Hash(n, 3, side) - .5f) * 7, (Hash(n, 7, side) - .5f) * 9, (Hash(n, 9, side) - .5f) * 9), Vector3.one);
                        m.Box(Vector3.zero, V(.21f, .15f, .52f + .04f * Hash(n, 1, side)), Mix(Soot, BasaltPale, Hash(n, 4, side) * .7f));
                    }
                    m.At = Matrix4x4.identity;
                    if (n % 5 != 4)
                    {
                        Vector3 a = road.from + along * (s + .1f) + across * (side * (road.half + .13f)) + Vector3.up * .082f;
                        m.Stroke(a, a + along * 1f, Vector3.up, .05f, Blood);
                    }
                    else
                    {
                        Vector3 a = road.from + along * (s + .55f) + across * (side * (road.half - .1f)) + Vector3.up * .082f;
                        m.Rune(a, across * -side, along * side, .42f, 700 + n + side, .04f, Blood);
                    }
                }
            }
            foreach (float s in new[] { 13.5f, 31.5f, 49.5f })
            {
                if (s > length) continue;
                Vector3 o = road.from + along * s + Vector3.up * .084f;
                m.Ring(o, 1.3f, .06f, 0, 360, Blood); m.Ring(o, .95f, .04f, 0, 360, Blood);
                for (int k = 0; k < 5; k++)
                {
                    float a = (k * 72) * Mathf.Deg2Rad, b = ((k + 2) * 72) * Mathf.Deg2Rad;
                    m.Stroke(o + V(Mathf.Cos(a), 0, Mathf.Sin(a)) * .93f, o + V(Mathf.Cos(b), 0, Mathf.Sin(b)) * .93f, Vector3.up, .04f, Blood);
                }
            }
            return m.Bake(name);
        }

        // Embers and motes: one mesh of specks that the valley's firelight shader moves on its own.
        static Mesh Embers(string name, HuntMap.Road road, float length, System.Random rng)
        {
            var pos = new List<Vector3>(); var corner = new List<Vector2>(); var flow = new List<Vector4>(); var tint = new List<Color32>(); var faces = new List<int>();
            System.Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);
            System.Action<Vector3, Color32, float, float, float> add = (p, c, mode, width, speed) =>
            {
                int j = pos.Count; var data = new Vector4(mode, width, speed, R(.002f, .998f));
                for (int i = 0; i < 4; i++) { pos.Add(p); flow.Add(data); tint.Add(c); corner.Add(new Vector2(i == 1 || i == 2 ? 1 : -1, i < 2 ? -1 : 1)); }
                faces.Add(j); faces.Add(j + 1); faces.Add(j + 2); faces.Add(j); faces.Add(j + 2); faces.Add(j + 3);
            };
            Vector3 along = (road.to - road.from).normalized, across = new Vector3(along.z, 0, -along.x);
            // Thin at the mouth of the road, thick at the gate.
            for (int i = 0; i < 420; i++)
            {
                float s = length * Mathf.Sqrt(R(0, 1)), x = R(-4.6f, 4.6f);
                Vector3 p = road.from + along * s + across * x;
                bool rising = i % 3 != 0;
                var c = i % 5 == 0 ? new Color32(255, 120, 170, 190) : new Color32(255, (byte)rng.Next(40, 110), (byte)rng.Next(30, 70), 205);
                add(p + Vector3.up * (rising ? R(.1f, 2.2f) : R(.6f, 3.4f)), c, rising ? 1 : 0, R(.016f, .05f), rising ? R(.22f, .5f) : R(.4f, 1f));
            }
            for (int i = 0; i < 900; i++)
            {
                float a = R(0, Mathf.PI * 2), r = (HuntMap.Radius + 2.5f) * Mathf.Sqrt(R(.004f, 1));
                Vector3 p = HuntMap.Hollow + V(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                bool rising = i % 3 != 0;
                var c = i % 5 == 0 ? new Color32(255, 120, 170, 190) : new Color32(255, (byte)rng.Next(40, 110), (byte)rng.Next(30, 70), 205);
                add(p + Vector3.up * (rising ? R(.1f, 2.6f) : R(.6f, 4.2f)), c, rising ? 1 : 0, R(.016f, .055f), rising ? R(.2f, .5f) : R(.4f, 1f));
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(pos); mesh.SetUVs(0, corner); mesh.SetUVs(1, flow); mesh.SetColors(tint); mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();
            var box = mesh.bounds; box.Expand(6); mesh.bounds = box;
            return mesh;
        }

        // ---------------------------------------------------------------- the idols

        // Her likeness, cast from the model itself in three stances: at rest, calling a charm up, and with
        // the back of her hand thrown out. Each stands with the hem of its gown at the origin.
        static Mesh[] Idols(string library)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Loaded + "Succubus.prefab");
            if (!prefab) throw new System.InvalidOperationException("Missing " + Loaded + "Succubus.prefab; rebuild the succubus first.");
            var owner = new GameObject("Idol cast");
            var made = Object.Instantiate(prefab, owner.transform);
            var body = made.GetComponent<FoeBody>(); var drawn = made.GetComponentInChildren<SkinnedMeshRenderer>();
            float[][] stances = { new[] { 3.1f, -1, -1, -.9f }, new[] { 2f, .3f, -1, 1.2f }, new[] { 5.3f, -1, .37f, .4f } };
            var meshes = new Mesh[stances.Length];
            try
            {
                for (int k = 0; k < stances.Length; k++)
                {
                    body.Stand(stances[k][0], stances[k][1], stances[k][2], stances[k][3]);
                    var m = new Mesh { name = "Idol" + k };
                    drawn.BakeMesh(m, true);
                    Matrix4x4 into = owner.transform.worldToLocalMatrix * drawn.transform.localToWorldMatrix;
                    var v = m.vertices; var n = m.normals; var t = m.tangents; float floor = float.PositiveInfinity;
                    for (int i = 0; i < v.Length; i++)
                    {
                        v[i] = into.MultiplyPoint3x4(v[i]); floor = Mathf.Min(floor, v[i].y);
                        n[i] = into.MultiplyVector(n[i]).normalized;
                        Vector3 run = into.MultiplyVector(t[i]).normalized; t[i] = new Vector4(run.x, run.y, run.z, t[i].w);
                    }
                    for (int i = 0; i < v.Length; i++) v[i].y -= floor;
                    m.vertices = v; m.normals = n; m.tangents = t; m.RecalculateBounds();
                    AssetDatabase.AddObjectToAsset(m, library);
                    meshes[k] = m;
                }
            }
            finally { Object.DestroyImmediate(owner); }
            return meshes;
        }

        // An idol on its plinth, `size` times life, facing along `look`. `flip` makes a mirror image, so
        // a pair can face each other across a road.
        static Transform Idol(Transform parent, Mesh stance, Mesh plinth, Vector3 at, Vector3 look, float size, float stand, bool flip)
        {
            var root = new GameObject("Idol").transform;
            root.SetParent(parent, false); root.localPosition = at; root.localRotation = Quaternion.LookRotation(look); root.localScale = Vector3.one * size;
            Part("Plinth", root, Vector3.zero, plinth, rock, glow);
            var figure = Part("Figure", root, V(0, stand, 0), stance, idolLook);
            if (flip) figure.localScale = V(-1, 1, 1);
            return root;
        }

        // ---------------------------------------------------------------- the mountains round it

        // The slopes that close in round the road and the hollow lose their green: dark, ashen rock.
        static void DarkenPeaks(Transform scenery)
        {
            var peaks = scenery.Find("High peaks");
            var filter = peaks ? peaks.GetComponentInChildren<MeshFilter>() : null;
            var original = AssetDatabase.LoadAssetAtPath<Mesh>(Art + "HighPeaksOriginal.asset");
            if (!filter || !filter.sharedMesh || !original || original.vertexCount != filter.sharedMesh.vertexCount) { Debug.LogWarning("Blade Trail: the mountains round the hollow were left green."); return; }
            var live = filter.sharedMesh; var tint = original.colors32; var points = live.vertices; var frame = filter.transform;
            var road = HuntMap.Roads[HuntMap.ToHollow];
            Vector3 along = (road.to - road.from).normalized;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 w = frame.TransformPoint(points[i]);
                float fromGround = new Vector2(w.x - HuntMap.Hollow.x, w.z - HuntMap.Hollow.z).magnitude;
                float s = Vector3.Dot(w - road.from, along), fromRoad = HuntMap.FromRoad(road, w.x, w.z);
                float near = Mathf.Max(1 - Edge(HuntMap.Radius + 22, HuntMap.Radius + 58, fromGround), (1 - Edge(14, 34, fromRoad)) * Edge(-2, 20, s));
                if (near <= 0) continue;
                float grain = Fbm(w * .11f, 3), streak = Fbm(w * .05f + V(9, 2, 4), 2);
                Color dark = Mix(new Color(.16f, .14f, .19f), new Color(.3f, .25f, .32f), grain * 1.4f - .2f);
                dark = Mix(dark, new Color(.34f, .13f, .17f), Mathf.Clamp01((streak - .58f) * 5) * .7f);
                Color was = tint[i];
                Color now = Mix(was, dark, near);
                tint[i] = new Color(now.r, now.g, now.b, was.a);
            }
            live.colors32 = tint; live.UploadMeshData(false);
            EditorUtility.SetDirty(live);
        }

        // ---------------------------------------------------------------- the scene

        [MenuItem("Tools/Blade Trail/Rebuild Charmed Hollow")]
        public static void RebuildHollow()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("Blade Trail: leave play mode before rebuilding the hollow."); return; }
            var scenery = GameObject.Find("Trail scenery");
            var root = scenery ? scenery.transform.Find(GroundsName) : null;
            if (!root) { Debug.LogWarning("Blade Trail: open the MountainPass scene, with its hunting grounds laid out, before rebuilding the hollow."); return; }
            try { EditorUtility.DisplayProgressBar("Blade Trail", "Raising the charmed hollow", .5f); DressHollow(scenery.transform, root); }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scenery.scene);
            EditorSceneManager.SaveScene(scenery.scene);
            Debug.Log("Blade Trail: charmed hollow raised.");
        }

        // Whatever the other grounds' builder left for the hollow, and whatever this one built before.
        static void ClearHollow(Transform root)
        {
            foreach (string name in new[] { HollowName, WalkName })
                for (Transform old = root.Find(name); old; old = root.Find(name)) Object.DestroyImmediate(old.gameObject);
            var roads = root.Find("Roads"); var plain = roads ? roads.Find("HollowRoad") : null;
            if (plain) Object.DestroyImmediate(plain.gameObject);
            var dressing = root.Find("Road dressing");
            if (!dressing) return;
            var road = HuntMap.Roads[HuntMap.ToHollow];
            for (int i = dressing.childCount - 1; i >= 0; i--)
            {
                Vector3 p = dressing.GetChild(i).position;
                bool here = HuntMap.FromRoad(road, p.x, p.z) < road.half + 4f || (p - HuntMap.Hollow).magnitude < HuntMap.Radius + 6f;
                if (here) Object.DestroyImmediate(dressing.GetChild(i).gameObject);
            }
        }

        static void DressHollow(Transform scenery, Transform root)
        {
            HollowMaterials();
            ClearHollow(root);
            string library = HollowLibrary;
            AssetDatabase.DeleteAsset(library);
            var road = HuntMap.Roads[HuntMap.ToHollow];
            Vector3 centre = HuntMap.Hollow, along = (road.to - road.from).normalized, across = new Vector3(along.z, 0, -along.x);
            float toGate = (centre - road.from).magnitude - (HuntMap.Radius + 2.5f);
            var rng = new System.Random(977);
            System.Func<float, float, float> between = (a, b) => a + (float)rng.NextDouble() * (b - a);

            // ---- meshes
            var floor = Floor("HollowFloor", centre, road, NightSoil, NightAsh, NightPath);
            AssetDatabase.CreateAsset(floor, library);
            System.Action<Mesh> keep = mesh => AssetDatabase.AddObjectToAsset(mesh, library);
            var paving = RoadFloor("ThornRoad", road, 4f, 2f, PaveEdge, Pave); keep(paving);
            var edges = WalkEdges("ThornRoadEdges", road, toGate - 1.5f); keep(edges);
            var court = Court("Court", centre, 11.6f); keep(court);
            var floorSeal = FloorSeal("FloorSeal", centre); keep(floorSeal);
            var hornA = Horn("HornA", 5.6f, 1, 1); keep(hornA);
            var hornB = Horn("HornB", 5.6f, 1, 2); keep(hornB);
            var hornStump = Horn("HornStump", 5.6f, .4f, 3); keep(hornStump);
            var lantern = Lantern("BloodLantern"); keep(lantern);
            var plinth = Plinth("IdolPlinth", 0); keep(plinth);
            var tower = Plinth("IdolTower", 3f); keep(tower);
            var stone = RuneStone("RuneStone"); keep(stone);
            var gate = ThornGate("ThornGate"); keep(gate);
            var gateSeal = SealDisc("GateSeal", 1.5f, 7, 14, 900); keep(gateSeal);
            var lancet = Lancet("Lancet", false); keep(lancet);
            var ruin = Lancet("LancetBroken", true); keep(ruin);
            var shrine = Shrine("Shrine"); keep(shrine);
            var heart = Heart("HeartCrystal", .36f); keep(heart);
            var shard = Heart("HeartShard", .08f); keep(shard);
            System.Func<Vector3, Vector3, Color> night = NightColour;
            var boulder = Prop("NightBoulder", V(-2.6f, -.5f, -2.3f), V(3f, 3f, 2.3f), .085f, (Vector3 p, out int id) => Boulder(p, false, out id), night, Blood, library);
            var crystals = Prop("BloodCrystals", V(-2f, -.4f, -2f), V(2f, 3.3f, 2f), .05f, Crystals, night, Blood, library);
            var briarA = Thicket("BriarA", 11, 12, 1.9f, 1.5f); keep(briarA);
            var briarB = Thicket("BriarB", 23, 9, 1.4f, 2.1f); keep(briarB);
            var idols = Idols(library);
            var embers = Embers("HollowEmbers", road, toGate, rng); keep(embers);

            // ---- the road
            var walk = new GameObject(WalkName).transform; walk.SetParent(root, false);
            Part("Paving", walk, Vector3.zero, paving, flag);
            Part("Kerbs", walk, Vector3.zero, edges, rock, glow);
            System.Func<float, float, Vector3> onRoad = (s, x) => road.from + along * s + across * x;
            // Horns in pairs, the first of them broken, each pair taller than the last.
            float[] pairs = { 9f, 18f, 27f, 36f, 45f };
            for (int i = 0; i < pairs.Length; i++)
            {
                float size = Mathf.Lerp(.72f, 1.16f, i / (float)(pairs.Length - 1));
                for (int side = -1; side <= 1; side += 2)
                {
                    var mesh = i == 0 && side > 0 ? hornStump : (i + side) % 2 == 0 ? hornA : hornB;
                    var horn = Part("Horn", walk, onRoad(pairs[i] + between(-.4f, .4f), side * (road.half + 1.55f)), mesh, rock, glow);
                    horn.localRotation = Quaternion.LookRotation(across * -side) * Quaternion.Euler(0, between(-7, 7), 0);
                    horn.localScale = Vector3.one * size * between(.95f, 1.05f);
                }
            }
            // Lanterns between them, a pair at the mouth of the road.
            float[] posts = { 3.5f, 3.5f, 13.5f, 22.5f, 31.5f, 40.5f, 50.5f, 50.5f };
            for (int i = 0; i < posts.Length; i++)
            {
                int side = i % 2 == 0 ? 1 : -1;
                Vector3 at = onRoad(posts[i], side * (road.half + 1.15f));
                Put("Blood lantern", walk, lantern, at, between(0, 360), 1.05f, rock, glow);
                Lamp("Lantern light", walk, at + V(0, 3.15f, 0) - across * (side * .5f), Blood, 1.5f, 9.5f);
            }
            // Her likeness on either side where the road begins, each turned a little towards whoever comes.
            for (int side = -1; side <= 1; side += 2)
                Idol(walk, idols[0], plinth, HuntMap.Warden(side), (-along - across * (side * .45f)).normalized, 1.25f, .98f, side > 0);
            // Briars and crystal along the verges, thicker towards the gate.
            for (float s = 2f; s < toGate - 3f; s += between(2.2f, 3.6f))
            {
                int side = rng.Next(2) == 0 ? 1 : -1;
                bool taken = false;
                foreach (float p in pairs) if (Mathf.Abs(p - s) < 1.7f) taken = true;
                foreach (float p in posts) if (Mathf.Abs(p - s) < 1.3f) taken = true;
                if (taken) continue;
                Vector3 at = onRoad(s, side * (road.half + between(1.7f, 2.5f)));
                if (rng.NextDouble() < .28f + .3f * s / toGate)
                {
                    Put("Blood crystals", walk, crystals, at, between(0, 360), between(.55f, .95f), rock, glow);
                }
                else Put("Briar", walk, rng.Next(2) == 0 ? briarA : briarB, at, between(0, 360), between(.8f, 1.25f), rock, glow);
            }

            // ---- the gate
            Vector3 back = -along;
            var gateway = new GameObject("Thorn gate").transform;
            gateway.SetParent(walk, false); gateway.localPosition = centre + back * (HuntMap.Radius + 2.5f); gateway.localRotation = Quaternion.LookRotation(back);
            Part("Arch", gateway, Vector3.zero, gate, rock, glow);
            var hung = Part("Gate seal", gateway, V(0, 7.4f, 0), gateSeal, seal);
            hung.localRotation = Quaternion.Euler(90, 0, 0);
            hung.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            for (int side = -1; side <= 1; side += 2)
                for (int face = -1; face <= 1; face += 2)
                    Pennon(gateway, V(side * 4.5f, 4.05f, face * .78f), face > 0 ? 0 : 180, .8f, 2.4f, (side + 1) + (face + 1) * 3, library);
            Lamp("Gate light", gateway, V(0, 6.6f, 1.2f), Blood, 2.1f, 15);
            // Two of her, far larger than life, look down over it from the rock on either side.
            for (int side = -1; side <= 1; side += 2)
            {
                var idol = Idol(walk, idols[1], tower, gateway.localPosition + across * (side * 8.4f) + back * 1.2f, (back - across * (side * .32f)).normalized, 2.3f, 3.98f, side < 0);
                Lamp("Idol light", walk, idol.localPosition + V(0, 12f, 0) + back * 3.4f, Blood, 1.3f, 12);
            }

            // ---- the hollow
            var hollow = new GameObject(HollowName).transform; hollow.SetParent(root, false);
            Part("Floor", hollow, Vector3.zero, floor, Finish("FoeGround", "Stone", .1f, 0, 3.2f));
            Part("Court", hollow, Vector3.zero, court, flag);
            var burning = Part("Floor seal", hollow, Vector3.zero, floorSeal, seal);
            burning.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Part("Shrine", hollow, centre, shrine, rock, glow);
            var core = Part("Heart crystal", hollow, centre + V(0, 2.2f, 0), heart, glow);
            core.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI * 2 / 3;
                var piece = Part("Shard", core, V(Mathf.Cos(a) * .78f, .25f * (k - 1), Mathf.Sin(a) * .78f), shard, glow);
                piece.localRotation = Quaternion.Euler(between(-25, 25), between(0, 360), between(-25, 25));
                piece.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            Lamp("Heart light", hollow, centre + V(0, 3.1f, 0), Blood, 2.5f, 27);
            foreach (var spot in HuntMap.Pillars)
            {
                Vector3 at = centre + V(spot.x, 0, spot.y);
                Put("Rune stone", hollow, stone, at, Mathf.Atan2(spot.x, spot.y) * Mathf.Rad2Deg + 45, 1, rock, glow);
                Lamp("Rune light", hollow, at + V(0, 4.4f, 0), Blood, 1.2f, 9);
            }

            // The rim, measured round from the gate: 0 at the gate, 180 straight across from it.
            float open = Opening(HuntMap.ToHollow, centre);
            System.Func<float, float, Vector3> rim = (turn, far) => centre + Quaternion.Euler(0, -(open + turn), 0) * Vector3.right * far;
            System.Func<Vector3, Vector3> inward = at => { Vector3 d = centre - at; d.y = 0; return d.normalized; };
            // A crown of horns leaning in over the fight.
            float[] crown = { 31, 60, 88, 133, 149 };
            foreach (float turn in crown)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 at = rim(side * turn + between(-2, 2), HuntMap.Radius + between(2.6f, 3.4f));
                    var horn = Part("Crown horn", hollow, at, rng.Next(2) == 0 ? hornA : hornB, rock, glow);
                    horn.localRotation = Quaternion.LookRotation(inward(at)) * Quaternion.Euler(0, between(-9, 9), 0);
                    horn.localScale = Vector3.one * between(1.55f, 1.95f);
                }
            // She presides from the far side, larger than any of them, with two more of her a third of the way round.
            Vector3 throne = rim(180, HuntMap.Radius + 4.6f);
            Idol(hollow, idols[1], plinth, throne, inward(throne), 3.4f, .98f, false);
            Lamp("Idol light", hollow, throne + inward(throne) * 5.6f + V(0, 8f, 0), Rose, 2.6f, 21);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 at = rim(side * 110, HuntMap.Radius + 3.1f);
                Idol(hollow, idols[2], plinth, at, inward(at), 2.05f, .98f, side > 0);
                Lamp("Idol light", hollow, at + inward(at) * 3.2f + V(0, 5f, 0), Rose, 1.7f, 13);
            }
            // Windows of whatever hall once stood here, behind the horns.
            float[] windows = { 163, -163, 46, -74, 122 };
            for (int i = 0; i < windows.Length; i++)
            {
                Vector3 at = rim(windows[i], HuntMap.Radius + between(4.6f, 5.4f));
                var window = Part("Lancet", hollow, at - V(0, .3f, 0), i >= 2 && i % 2 == 0 ? ruin : lancet, rock, glow);
                window.localRotation = Quaternion.LookRotation(inward(at)) * Quaternion.Euler(0, between(-8, 8), between(-2.5f, 2.5f));
                window.localScale = Vector3.one * (i < 2 ? 1.75f : between(1.2f, 1.6f));
            }
            // Crystal, rock and briar in the gaps at their feet.
            for (float turn = -172; turn <= 172; turn += between(7.5f, 10.5f))
            {
                if (Mathf.Abs(turn) < 19) continue;
                bool taken = Mathf.Abs(Mathf.Abs(turn) - 110) < 6 || Mathf.Abs(Mathf.Abs(turn) - 180) < 11;
                foreach (float c in crown) if (Mathf.Abs(Mathf.Abs(turn) - c) < 3.2f) taken = true;
                if (taken) continue;
                Vector3 at = rim(turn, HuntMap.Radius + between(1.9f, 3.9f));
                double pick = rng.NextDouble();
                if (pick < .2)
                {
                    Put("Blood crystals", hollow, crystals, at, between(0, 360), between(1.1f, 2f), rock, glow);
                    Lamp("Crystal light", hollow, at + V(0, 2.2f, 0), Blood, 1.25f, 9);
                }
                else if (pick < .52) Put("Night boulder", hollow, boulder, at, between(0, 360), between(1.2f, 2.1f), rock, glow);
                else Put("Briar", hollow, rng.Next(2) == 0 ? briarA : briarB, at, between(0, 360), between(1.5f, 2.4f), rock, glow);
            }

            var air = Part("Embers", hollow, Vector3.zero, embers, emberLook);
            var drawnAir = air.GetComponent<MeshRenderer>(); drawnAir.shadowCastingMode = ShadowCastingMode.Off; drawnAir.receiveShadows = false;

            DarkenPeaks(scenery);
        }
    }
}
