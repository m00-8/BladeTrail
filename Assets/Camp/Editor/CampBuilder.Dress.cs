using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Editors
{
    // What makes the camp look lived in: the fire, the arms and the armour of the smithy, the stock
    // and the displays of the potion stall, and the furniture of the yard between them.
    public static partial class CampBuilder
    {
        // ---------------------------------------------------------------- shared pieces

        // A sword with its guard at the origin and the blade along +Y.
        static void Blade(Shape s, Matrix4x4 m, float length, int steel, int gold, int grip)
        {
            s.Block(m, 0, new Vector2(.036f, .008f), length, new Vector2(.01f, .004f), steel);
            s.Box(m, new Vector3(0, -.012f, 0), new Vector3(.2f, .03f, .036f), gold);
            s.Box(m, new Vector3(0, -.1f, 0), new Vector3(.03f, .16f, .03f), grip);
            s.Box(m, new Vector3(0, -.195f, 0), new Vector3(.05f, .04f, .05f), gold);
        }

        // A round shield lying on the plane of the frame, its face towards +Y.
        static void Shield(Shape s, Matrix4x4 m, float radius, int face, int rim, int boss)
        {
            float k = radius / .42f;
            s.Lathe(m, new[] { 0, 0, .4f * k, 0, .42f * k, .03f * k, .38f * k, .05f * k, .12f * k, .075f * k }, 18, face);
            s.Lathe(m, new[] { .385f * k, .045f * k, .425f * k, .05f * k, .425f * k, .07f * k, .385f * k, .075f * k }, 18, rim);
            s.Lathe(m, new[] { .12f * k, .07f * k, .1f * k, .12f * k, .04f * k, .15f * k, 0, .155f * k }, 12, boss);
        }

        static void Spear(Shape s, Matrix4x4 m, float length, int wood, int steel)
        {
            s.Box(m, new Vector3(0, length * .5f, 0), new Vector3(.03f, length, .03f), wood);
            s.Lathe(m * At(0, length, 0), new[] { .034f, 0, .03f, .05f, 0, .27f }, 6, steel);
        }

        // A suit of plate on its stand, facing +Z.
        static void ArmourStand(Shape s, Matrix4x4 m, int wood, int steel, int gold, int plume)
        {
            s.Box(m, new Vector3(0, .03f, 0), new Vector3(.52f, .06f, .09f), wood);
            s.Box(m, new Vector3(0, .03f, 0), new Vector3(.09f, .06f, .52f), wood);
            s.Box(m, new Vector3(0, .72f, 0), new Vector3(.06f, 1.36f, .06f), wood);
            s.Box(m, new Vector3(0, 1.36f, 0), new Vector3(.5f, .05f, .05f), wood);
            s.Block(m, .78f, new Vector2(.19f, .125f), .94f, new Vector2(.15f, .1f), steel);
            s.Block(m, .94f, new Vector2(.15f, .1f), 1.42f, new Vector2(.2f, .125f), steel);
            s.Box(m, new Vector3(0, .94f, 0), new Vector3(.32f, .04f, .22f), gold);
            s.Box(m, new Vector3(0, 1.18f, .118f), new Vector3(.03f, .42f, .012f), gold);
            for (int side = -1; side <= 1; side += 2)
                s.Lathe(m * At(side * .25f, 1.37f, 0), new[] { .115f, 0, .105f, .05f, .06f, .09f, 0, .1f }, 10, steel);
            s.Lathe(m * At(0, 1.47f, 0), new[] { .085f, 0, .105f, .06f, .105f, .14f, .08f, .21f, .03f, .25f, 0, .255f }, 12, steel);
            s.Lathe(m * At(0, 1.47f, 0), new[] { .107f, .1f, .112f, .105f, .112f, .125f, .107f, .13f }, 12, gold);
            s.Block(m * At(0, 0, -.02f), 1.72f, new Vector2(.016f, .1f), 1.92f, new Vector2(.012f, .03f), plume);
        }

        static void Cask(Shape s, Matrix4x4 m, float k, int wood, int hoop)
        {
            s.Lathe(m, new[] { 0, 0, .24f * k, 0, .3f * k, .22f * k, .31f * k, .42f * k, .3f * k, .62f * k, .24f * k, .84f * k, .2f * k, .84f * k, .2f * k, .8f * k, 0, .8f * k }, 14, wood);
            s.Lathe(m, new[] { .262f * k, .1f * k, .272f * k, .105f * k, .28f * k, .15f * k, .272f * k, .155f * k }, 14, hoop);
            s.Lathe(m, new[] { .272f * k, .68f * k, .28f * k, .685f * k, .27f * k, .73f * k, .262f * k, .735f * k }, 14, hoop);
        }

        static void Crate(Shape s, Matrix4x4 m, Vector3 size, int wood, int edge)
        {
            s.Box(m, new Vector3(0, size.y * .5f, 0), size, wood);
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
                s.Box(m, new Vector3(sx * (size.x * .5f - .02f), size.y * .5f, sz * (size.z * .5f + .004f)), new Vector3(.07f, size.y + .01f, .02f), edge);
            s.Box(m, new Vector3(0, size.y * .5f, size.z * .5f + .004f), new Vector3(size.x, .06f, .02f), new Vector3(0, 0, 28), edge);
        }

        // ---------------------------------------------------------------- particles

        static Material flameLook, smokeLook;

        static void Looks()
        {
            if (flameLook && smokeLook) return;
            string dot = Smithy + "Materials/SoftDot.asset";
            var soft = AssetDatabase.LoadAssetAtPath<Texture2D>(dot);
            if (!soft)
            {
                const int n = 64;
                soft = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n * 2 - 1, dy = (y + .5f) / n * 2 - 1;
                    float a = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * a * a * (3 - 2 * a)));
                }
                soft.SetPixels32(px); soft.Apply(true);
                AssetDatabase.CreateAsset(soft, dot);
            }
            flameLook = Glow("Flame", "Legacy Shaders/Particles/Additive", soft);
            smokeLook = Glow("Smoke", "Legacy Shaders/Particles/Alpha Blended", soft);
        }

        static Material Glow(string name, string shader, Texture2D soft)
        {
            var found = Shader.Find(shader);
            if (!found) found = Shader.Find("Sprites/Default");
            var fresh = new Material(found) { name = name, mainTexture = soft };
            if (fresh.HasProperty("_TintColor")) fresh.SetColor("_TintColor", new Color(.5f, .5f, .5f, .5f));
            return Keep(fresh, Smithy + "Materials/" + name + ".mat");
        }

        // Rises from a small disc. A negative rise lets the particles fall back, as sparks do.
        static ParticleSystem Emit(string name, Transform parent, Vector3 at, Material look, float rate, float life, float speed, float size,
            Color from, Color to, float spread, float radius, float rise, float grow, int cap)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * .6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .6f, size);
            main.startColor = new ParticleSystem.MinMaxGradient(from, to);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.gravityModifier = -rise;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = cap;
            var emission = ps.emission; emission.rateOverTime = rate;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = spread; shape.radius = radius;
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .18f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            var swell = ps.sizeOverLifetime; swell.enabled = true;
            swell.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, grow));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = look; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        static void Fire(Transform parent, Vector3 at, float k)
        {
            Looks();
            Emit("Flames", parent, at, flameLook, 22, .75f, .9f * k, .5f * k, new Color(1f, .5f, .12f, .8f), new Color(1f, .82f, .3f, .8f), 6, .36f * k, .12f, .35f, 40);
            Emit("Sparks", parent, at + Vector3.up * .15f, flameLook, 7, 1.2f, 2.3f * k, .05f, new Color(1f, .7f, .25f), new Color(1f, .92f, .6f), 26, .3f * k, -.35f, .4f, 24);
        }

        static void ForgeFire(Transform root)
        {
            Fire(root, new Vector3(-1.95f, 1f, -1.45f), 1f);
            Emit("Chimney smoke", root, new Vector3(-1.95f, 5.3f, -1.55f), smokeLook, 4, 5.5f, .7f, 1f, new Color(.42f, .4f, .38f, .34f), new Color(.6f, .58f, .55f, .28f), 9, .22f, .03f, 2.8f, 40);
        }

        static void StallSteam(Transform root)
        {
            Looks();
            Emit("Cauldron steam", root, new Vector3(-1.38f, .86f, .15f), flameLook, 5, 2.2f, .35f, .34f, new Color(.25f, .9f, .45f, .32f), new Color(.5f, 1f, .6f, .32f), 10, .2f, .04f, 2.2f, 24);
            Emit("Cauldron bubbles", root, new Vector3(-1.38f, .84f, .15f), flameLook, 6, .7f, .25f, .07f, new Color(.6f, 1f, .7f), new Color(.85f, 1f, .8f), 30, .24f, -.1f, .5f, 12);
        }

        // ---------------------------------------------------------------- smithy

        static void DressForge(Shape s)
        {
            var m = Matrix4x4.identity;
            float D = SmithD;

            // Flames standing in the coals, and a bar left in them to heat.
            var h = At(-1.95f, 0, -1.45f);
            float[] fx = { -.42f, -.12f, .2f, .46f, .05f, -.3f }, fz = { -.1f, .12f, -.2f, .1f, -.34f, .26f }, fk = { 1f, 1.35f, 1.1f, .85f, .9f, .7f };
            for (int i = 0; i < fx.Length; i++)
            {
                var f = h * At(fx[i], .97f, fz[i], i * 53);
                float k = fk[i];
                s.Lathe(f, new[] { 0, 0, .1f * k, .04f * k, .085f * k, .16f * k, .03f * k, .36f * k, 0, .44f * k }, 7, Ember);
                s.Lathe(f, new[] { 0, .02f * k, .055f * k, .05f * k, .04f * k, .15f * k, 0, .27f * k }, 6, Flame);
            }
            s.Box(h, new Vector3(.3f, 1.03f, .5f), new Vector3(.036f, .02f, .8f), new Vector3(-7, 14, 0), Steel);
            s.Box(h, new Vector3(.24f, 1.062f, .24f), new Vector3(.04f, .024f, .3f), new Vector3(-7, 14, 0), Flame);
            // The coal bin and its shovel against the side wall.
            s.Box(m, new Vector3(-2.72f, .33f, -.62f), new Vector3(.46f, .42f, .62f), Dark);
            var rng = new System.Random(733);
            for (int i = 0; i < 14; i++)
            {
                float size = .07f + (float)rng.NextDouble() * .06f;
                s.Box(m, new Vector3(-2.72f + (float)rng.NextDouble() * .34f - .17f, .56f + (float)rng.NextDouble() * .05f, -.62f + (float)rng.NextDouble() * .5f - .25f),
                    new Vector3(size, size * .7f, size), new Vector3(rng.Next(40), rng.Next(180), rng.Next(40)), Iron);
            }
            s.Box(m, new Vector3(-2.42f, .7f, -.38f), new Vector3(.03f, 1.2f, .03f), new Vector3(8, 0, -12), Oak);
            s.Box(m, new Vector3(-2.3f, .16f, -.46f), new Vector3(.2f, .24f, .03f), new Vector3(8, 0, -12), Iron);

            // Crossed swords behind the shield on the back wall.
            for (int side = -1; side <= 1; side += 2)
                Blade(s, Matrix4x4.TRS(new Vector3(-.35f, 1.95f, -D + .325f), Quaternion.Euler(0, 0, side * 42), Vector3.one) * Matrix4x4.Translate(new Vector3(0, -.5f, 0)), 1.1f, Steel, Gold, Leather);
            // Finished blades and an axe on pegs along the side wall, over the bench end.
            s.Box(m, new Vector3(2.885f, 2.22f, -.98f), new Vector3(.03f, .09f, 1.24f), Dark);
            for (int i = 0; i < 3; i++)
                Blade(s, Matrix4x4.TRS(new Vector3(2.86f, 2.12f, -1.42f + i * .34f), Quaternion.Euler(0, 90, 0) * Quaternion.Euler(0, 0, 180), Vector3.one), .78f + (i % 2) * .1f, Steel, i == 1 ? Gold : Iron, Leather);
            var axe = Matrix4x4.TRS(new Vector3(2.86f, 2.16f, -.5f), Quaternion.Euler(0, 90, 0) * Quaternion.Euler(0, 0, 180), Vector3.one);
            s.Box(axe, new Vector3(0, .42f, 0), new Vector3(.035f, .9f, .035f), Oak);
            s.Block(axe * Matrix4x4.TRS(new Vector3(.02f, .72f, 0), Quaternion.Euler(0, 0, -90), Vector3.one), 0, new Vector2(.05f, .012f), .22f, new Vector2(.15f, .004f), Steel);

            // Horseshoes nailed along the tie beam over the two side bays.
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 4; i++)
                {
                    var shoe = At(side * (1.42f + i * .43f), 2.74f, D + .03f);
                    s.Box(shoe, new Vector3(-.045f, -.01f, 0), new Vector3(.024f, .11f, .02f), Iron);
                    s.Box(shoe, new Vector3(.045f, -.01f, 0), new Vector3(.024f, .11f, .02f), Iron);
                    s.Box(shoe, new Vector3(0, .045f, 0), new Vector3(.114f, .026f, .02f), Iron);
                }
            // A finished helm on the counter.
            var helm = At(.34f, 1.08f, D - .08f, -18);
            s.Lathe(helm, new[] { .1f, 0, .12f, .06f, .12f, .13f, .09f, .2f, .035f, .245f, 0, .25f }, 12, Steel);
            s.Lathe(helm, new[] { .122f, .095f, .128f, .1f, .128f, .12f, .122f, .125f }, 12, Gold);
            s.Block(helm * At(0, 0, -.01f), .24f, new Vector2(.012f, .1f), .33f, new Vector2(.01f, .04f), Banner);
            // A suit of plate behind the swords, and a kite of red cloth with the smith's mark by the bows.
            ArmourStand(s, At(-2.15f, .12f, 1.05f, 14), Oak, Steel, Gold, Banner);
            s.Box(m, new Vector3(2.1f, 2.2f, -D + .32f), new Vector3(.7f, .9f, .02f), Banner);
            s.Block(At(2.1f, 0, -D + .32f), 1.5f, new Vector2(.02f, .01f), 1.75f, new Vector2(.35f, .01f), Banner);
            s.Box(m, new Vector3(2.1f, 2.66f, -D + .33f), new Vector3(.8f, .04f, .04f), Gold);
            // The mark: a hammer over an anvil, in gold.
            s.Box(m, new Vector3(2.1f, 2.0f, -D + .335f), new Vector3(.34f, .07f, .012f), Gold);
            s.Block(At(2.1f, 0, -D + .335f), 1.86f, new Vector2(.1f, .006f), 1.965f, new Vector2(.06f, .006f), Gold);
            s.Box(m, new Vector3(2.1f, 2.28f, -D + .335f), new Vector3(.04f, .3f, .012f), new Vector3(0, 0, 35), Gold);
            s.Box(m, new Vector3(2.0f, 2.41f, -D + .335f), new Vector3(.18f, .09f, .012f), new Vector3(0, 0, 35), Gold);
        }

        // ---------------------------------------------------------------- apothecary

        // A great flask: the belt vial's own model again, larger, in the colour of its liquid.
        static void Flagon(Shape s, Matrix4x4 m, int liquid, float k = 1)
        {
            vialSpots.Add(new VialSpot { at = m, liquid = liquid, scale = k * 2.1f });
        }

        static void DressStall(Shape s, float frontZ)
        {
            var m = Matrix4x4.identity;
            float D = StallD;
            // Everything is set out the same on both sides of the middle of the stall.
            // Five great flasks along the top of the back wall.
            int[] top = { Green, Amber, Green, Amber, Green };
            for (int i = 0; i < 5; i++)
                Flagon(s, At(-1.6f + i * .8f, 2.73f, -D + .1f), top[i], 1.3f);
            // Two flasks on cords under the front of the awning, either side of the sign.
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(m, new Vector3(side * 1.45f, 2.5f, frontZ - .12f), new Vector3(.01f, .28f, .01f), Walnut);
                Flagon(s, At(side * 1.45f, 2.02f, frontZ - .12f), side < 0 ? Green : Amber, 1f);
            }
            // A cask at each end of the counter with one great flask on it.
            for (int side = -1; side <= 1; side += 2)
            {
                var cask = At(side * 1.86f, .12f, 1.5f);
                Cask(s, cask, .8f, Wood, Black);
                Flagon(s, cask * At(0, .64f, 0), side < 0 ? Amber : Green, 1.15f);
            }
            // Two stepped displays out under the awning, by its poles: a colour to a step.
            int[] step = { Red, Blue, Green };
            for (int side = -1; side <= 1; side += 2)
            {
                var f = At(side * 1.75f, 0, 2.05f, side * -16);
                for (int i = 0; i < 3; i++)
                {
                    float rise = .3f + i * .24f, z = .14f - i * .17f;
                    s.Box(f, new Vector3(0, rise * .5f, z), new Vector3(.74f, rise, .17f), i % 2 == 0 ? Wood : Walnut);
                    s.Box(f, new Vector3(0, rise + .008f, z), new Vector3(.78f, .016f, .19f), Walnut);
                    for (int j = 0; j < 3; j++)
                        Bottle(s, f * At(-.24f + j * .24f, rise + .016f, z), step[i], .78f);
                }
            }
        }

        // ---------------------------------------------------------------- yard

        const int YOak = 0, YDark = 1, YIron = 2, YStone = 3, YTeal = 4, YCream = 5, YRed = 6, YGlow = 7, YStraw = 8, YLeaf = 9,
            YBloom = 10, YSteel = 11, YLeather = 12, YGold = 13, YSoil = 14, YBark = 15;
        static readonly string[] YardMaterials =
            { "Oak", "Oak", "Iron", "Stone", "Cloth", "StitchedCloth", "Cloth", "Ember", "StitchedCloth", "Leaf", "Flower", "Iron", "Leather", "Gold", "Oak", "Bark" };
        static readonly Color32[] YardTints =
        {
            new Color32(131, 82, 48, 222), new Color32(74, 46, 30, 215), new Color32(44, 46, 49, 215), new Color32(148, 139, 121, 225),
            new Color32(22, 84, 96, 230), new Color32(226, 210, 176, 230), new Color32(162, 40, 36, 230), new Color32(255, 206, 110, 255),
            new Color32(212, 176, 92, 228), new Color32(74, 126, 56, 225), new Color32(232, 126, 168, 235), new Color32(168, 174, 184, 235),
            new Color32(99, 46, 38, 215), new Color32(203, 152, 78, 220), new Color32(58, 40, 28, 212), new Color32(110, 80, 56, 220)
        };

        static void Pole(Shape s, float x, float z)
        {
            var m = At(x, 0, z);
            float road = -Mathf.Sign(x);
            s.Block(m, 0, new Vector2(.2f, .2f), .3f, new Vector2(.12f, .12f), YStone);
            s.Box(m, new Vector3(0, 2.3f, 0), new Vector3(.13f, 4.1f, .13f), YOak);
            s.Lathe(m * At(0, 4.35f, 0), new[] { .07f, 0, .1f, .06f, .05f, .14f, 0, .17f }, 8, YGold);
            // An arm towards the road with a lantern hung from it.
            s.Box(m, new Vector3(road * .32f, 3.05f, 0), new Vector3(.64f, .05f, .05f), YDark);
            s.Box(m, new Vector3(road * .2f, 2.84f, 0), new Vector3(.5f, .04f, .04f), new Vector3(0, 0, road * 42), YDark);
            var lantern = m * At(road * .56f, 2.7f, 0);
            s.Box(lantern, new Vector3(0, .24f, 0), new Vector3(.014f, .2f, .014f), YIron);
            s.Box(lantern, new Vector3(0, 0, 0), new Vector3(.15f, .22f, .15f), YGlow);
            s.Box(lantern, new Vector3(0, .12f, 0), new Vector3(.19f, .025f, .19f), YIron);
            s.Box(lantern, new Vector3(0, -.12f, 0), new Vector3(.17f, .025f, .17f), YIron);
            s.Block(lantern, .13f, new Vector2(.09f, .09f), .21f, new Vector2(.01f, .01f), YIron);
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
                s.Box(lantern, new Vector3(sx * .075f, 0, sz * .075f), new Vector3(.016f, .22f, .016f), YIron);
        }

        // A line of pennants sagging between two pole tops.
        static void Pennants(Shape s, float z, float half, float height, float sag)
        {
            const int n = 15;
            int[] cloth = { YTeal, YCream, YRed };
            for (int i = 0; i < n; i++)
            {
                float t0 = i / (float)n, t1 = (i + 1) / (float)n;
                var a = new Vector2(Mathf.Lerp(-half, half, t0), height - sag * 4 * t0 * (1 - t0));
                var b = new Vector2(Mathf.Lerp(-half, half, t1), height - sag * 4 * t1 * (1 - t1));
                Vector2 mid = (a + b) * .5f;
                s.Box(Matrix4x4.identity, new Vector3(mid.x, mid.y, z), new Vector3((b - a).magnitude + .01f, .018f, .018f),
                    new Vector3(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg), YDark);
                s.Block(At(mid.x, 0, z), mid.y - .4f, new Vector2(.008f, .006f), mid.y - .008f, new Vector2(.17f, .006f), cloth[i % 3]);
            }
        }

        static void Dummy(Shape s, Matrix4x4 m)
        {
            s.Box(m, new Vector3(0, .04f, 0), new Vector3(.8f, .08f, .1f), YDark);
            s.Box(m, new Vector3(0, .04f, 0), new Vector3(.1f, .08f, .8f), YDark);
            s.Box(m, new Vector3(0, .9f, 0), new Vector3(.1f, 1.8f, .1f), YOak);
            s.Box(m, new Vector3(0, 1.36f, 0), new Vector3(1.16f, .07f, .07f), YOak);
            s.Lathe(m * At(0, .78f, 0), new[] { .1f, 0, .2f, .08f, .23f, .34f, .2f, .56f, .1f, .66f, 0, .66f }, 12, YStraw);
            s.Lathe(m * At(0, .78f, 0), new[] { .215f, .2f, .235f, .21f, .235f, .25f, .22f, .26f }, 12, YDark);
            s.Lathe(m * At(0, .78f, 0), new[] { .205f, .48f, .222f, .49f, .222f, .53f, .205f, .54f }, 12, YDark);
            s.Lathe(m * At(0, 1.46f, 0), new[] { .06f, 0, .13f, .06f, .14f, .16f, .1f, .25f, 0, .28f }, 12, YStraw);
            s.Lathe(m * At(0, 1.62f, 0), new[] { .15f, 0, .145f, .07f, .09f, .14f, 0, .155f }, 12, YSteel);
            Shield(s, m * Matrix4x4.TRS(new Vector3(-.5f, 1.2f, .08f), Quaternion.Euler(90, 0, 0), Vector3.one), .34f, YRed, YIron, YGold);
            s.Box(m, new Vector3(.52f, 1.52f, .05f), new Vector3(.05f, .7f, .03f), new Vector3(-14, 0, -16), YOak);
            s.Box(m, new Vector3(.47f, 1.24f, .1f), new Vector3(.2f, .035f, .04f), new Vector3(-14, 0, -16), YDark);
        }

        static void Butt(Shape s, Matrix4x4 m)
        {
            for (int side = -1; side <= 1; side += 2)
                s.Box(m, new Vector3(side * .36f, .78f, .1f), new Vector3(.07f, 1.66f, .07f), new Vector3(-10, 0, side * -11), YOak);
            s.Box(m, new Vector3(0, .78f, -.34f), new Vector3(.07f, 1.7f, .07f), new Vector3(24, 0, 0), YOak);
            s.Box(m, new Vector3(0, .5f, .19f), new Vector3(.9f, .06f, .06f), YDark);
            var face = m * Matrix4x4.TRS(new Vector3(0, 1.08f, .16f), Quaternion.Euler(80, 0, 0), Vector3.one);
            s.Lathe(face, new[] { 0, 0, .6f, 0, .6f, .15f, 0, .15f }, 20, YStraw);
            s.Lathe(face, new[] { .6f, .02f, .615f, .03f, .615f, .12f, .6f, .13f }, 20, YDark);
            float[] ring = { .52f, .4f, .27f, .13f }; int[] paint = { YCream, YRed, YCream, YGold };
            for (int i = 0; i < ring.Length; i++)
                s.Lathe(face, new[] { ring[i], .15f + i * .003f, 0, .15f + i * .003f + .002f }, 20, paint[i]);
            // Two arrows left in it.
            for (int i = 0; i < 2; i++)
            {
                var shaft = face * Matrix4x4.TRS(new Vector3(i == 0 ? .09f : -.22f, .15f, i == 0 ? -.05f : .16f), Quaternion.Euler(i == 0 ? 6 : -9, 0, i == 0 ? -5 : 8), Vector3.one);
                s.Box(shaft, new Vector3(0, .3f, 0), new Vector3(.014f, .6f, .014f), YOak);
                s.Box(shaft, new Vector3(0, .54f, 0), new Vector3(.07f, .12f, .006f), YRed);
                s.Box(shaft, new Vector3(0, .54f, 0), new Vector3(.006f, .12f, .07f), YCream);
            }
        }

        static void Bale(Shape s, Matrix4x4 m)
        {
            s.Box(m, new Vector3(0, .24f, 0), new Vector3(1f, .48f, .52f), YStraw);
            for (int side = -1; side <= 1; side += 2)
                s.Box(m, new Vector3(side * .28f, .24f, 0), new Vector3(.03f, .5f, .54f), YDark);
        }

        static void LogSeat(Shape s, float x, float z, float turn)
        {
            var m = Matrix4x4.TRS(new Vector3(x, .25f, z), Quaternion.Euler(0, turn, 0) * Quaternion.Euler(0, 0, 90), Vector3.one);
            s.Lathe(m, new[] { 0, -.8f, .23f, -.8f, .25f, -.3f, .24f, .4f, .225f, .8f, 0, .8f }, 12, YBark);
            s.Lathe(m, new[] { .19f, .802f, 0, .803f }, 12, YCream);
            s.Lathe(m, new[] { 0, -.803f, .19f, -.802f }, 12, YCream);
        }

        static void DressYard(Transform camp)
        {
            var s = new Shape(YardTints);
            var m = Matrix4x4.identity;

            // Pennants across the road, north and south of the shops.
            foreach (float z in new[] { CampMap.NorthLine, CampMap.SouthLine })
            {
                Pole(s, -CampMap.PoleX, z); Pole(s, CampMap.PoleX, z);
                Pennants(s, z, CampMap.PoleX, 4.3f, .62f);
            }

            // The practice yard: a straw man, a butt to shoot at, and bales behind it.
            Dummy(s, At(CampMap.Dummy.x, 0, CampMap.Dummy.y, 205));
            Butt(s, At(CampMap.Butt.x, 0, CampMap.Butt.y, 212));
            var bales = At(CampMap.Bales.x, 0, CampMap.Bales.y, 24);
            Bale(s, bales * At(-.3f, 0, 0)); Bale(s, bales * At(.35f, 0, .58f, 8)); Bale(s, bales * At(0, .48f, .25f, -14));

            // Outside the smithy: a suit of plate, the day's deliveries, and a cask of spears.
            ArmourStand(s, At(CampMap.Armour.x, 0, CampMap.Armour.y, -100), YOak, YSteel, YGold, YRed);
            var stack = At(CampMap.Crates.x, 0, CampMap.Crates.y, 12);
            Crate(s, stack * At(-.3f, 0, 0), new Vector3(.62f, .5f, .56f), YOak, YDark);
            Crate(s, stack * At(-.25f, .5f, .02f, 20), new Vector3(.5f, .4f, .46f), YOak, YDark);
            Cask(s, stack * At(.42f, 0, .05f), .9f, YOak, YIron);
            var rng = new System.Random(81);
            for (int i = 0; i < 7; i++)
            {
                // Ore in the open crate on top.
                float size = .09f + (float)rng.NextDouble() * .07f;
                s.Box(stack * At(-.25f, .9f, .02f, 20), new Vector3((float)rng.NextDouble() * .3f - .15f, .02f + (float)rng.NextDouble() * .05f, (float)rng.NextDouble() * .26f - .13f),
                    new Vector3(size, size * .8f, size), new Vector3(rng.Next(50), rng.Next(180), rng.Next(50)), i % 3 == 0 ? YSteel : YStone);
            }
            var cask = At(CampMap.Spears.x, 0, CampMap.Spears.y);
            Cask(s, cask, 1f, YOak, YIron);
            for (int i = 0; i < 4; i++)
                Spear(s, cask * Matrix4x4.TRS(new Vector3(Mathf.Cos(i * 1.7f) * .09f, .1f, Mathf.Sin(i * 1.7f) * .09f), Quaternion.Euler(i * 5 - 8, i * 80, 7 - i * 4), Vector3.one), 1.9f + i * .12f, YOak, YSteel);
            Shield(s, cask * Matrix4x4.TRS(new Vector3(-.42f, .4f, -.1f), Quaternion.Euler(0, -75, 0) * Quaternion.Euler(72, 0, 0), Vector3.one), .4f, YTeal, YIron, YGold);

            // Logs to sit on round the fire.
            LogSeat(s, CampMap.LogA.x, CampMap.LogA.y, CampMap.LogTurnA);
            LogSeat(s, CampMap.LogB.x, CampMap.LogB.y, CampMap.LogTurnB);

            var mesh = s.Bake("CampDressing");
            string path = Meshes + "CampDressing.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var dressing = Part("Dressing", camp, mesh, Pick(YardMaterials, s.Used));
            dressing.layer = camp.gameObject.layer;
            foreach (float z in new[] { CampMap.NorthLine, CampMap.SouthLine })
                for (int side = -1; side <= 1; side += 2)
                    Lamp("Pole lantern", dressing.transform, new Vector3(side * (CampMap.PoleX - .56f), 2.7f, z), new Color(1f, .8f, .5f), 1.1f, 5f);
            Lamp("Fire glow", dressing.transform, new Vector3(CampMap.Fire.x, .9f, CampMap.Fire.y), new Color(1f, .56f, .22f), 1.8f, 5.5f);
            Fire(dressing.transform, new Vector3(CampMap.Fire.x, .34f, CampMap.Fire.y), .7f);
            Emit("Fire smoke", dressing.transform, new Vector3(CampMap.Fire.x, 1f, CampMap.Fire.y), smokeLook, 3, 4f, .6f, .6f,
                new Color(.45f, .43f, .4f, .26f), new Color(.6f, .58f, .55f, .2f), 8, .12f, .03f, 2.6f, 24);
            foreach (var t in dressing.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = camp.gameObject.layer;
        }
    }
}
