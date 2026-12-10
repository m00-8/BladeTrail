using UnityEditor;
using UnityEngine;
using S = BladeTrail.Foes.Sculpt;

namespace BladeTrail.Editors
{
    // What the two keepers wear and hold, sculpted as dense smooth meshes like the character they are
    // put on: the smith's leather apron, hammer and tongs, the alchemist's hat and ladle.
    // Clothes are shaped round the character as it stands, in its own measure, and hung on a bone.
    public static partial class CampBuilder
    {
        static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
        static readonly Color Hide = new Color(.34f, .2f, .12f), HideWorn = new Color(.52f, .34f, .2f), HideDark = new Color(.2f, .11f, .07f);
        static readonly Color BrassTone = new Color(.86f, .66f, .32f), IronTone = new Color(.2f, .21f, .24f), IronBright = new Color(.55f, .57f, .6f);
        static readonly Color Ash = new Color(.5f, .33f, .19f), AshDark = new Color(.26f, .15f, .09f);

        static Mesh Carve(string name, Vector3 min, Vector3 max, float cell, Vector3 pivot, S.Field solid, S.Paint paint, int materials, string library)
        {
            var mesh = S.Build(name, min, max, cell, pivot, solid, paint, materials, cell * 4);
            AssetDatabase.AddObjectToAsset(mesh, library);
            return mesh;
        }

        static Material[] Finishes(params string[] names)
        {
            var list = new Material[names.Length];
            for (int i = 0; i < names.Length; i++) list[i] = Load(Valley + names[i] + ".mat");
            return list;
        }

        // How far a point is from a sheet wrapped round the body at that height.
        static float Wrap(Vector3 p, float rx, float rz, float thick)
        {
            float k = new Vector2(p.x / rx, (p.z + .02f) / rz).magnitude;
            return Mathf.Abs((k - 1) * Mathf.Min(rx, rz)) - thick;
        }

        static Color Tanned(Vector3 p, float wear)
        {
            float grain = S.Fbm(p * 14f, 3), patch = S.Fbm(p * 4f + P(3, 1, 7), 2);
            return Color.Lerp(Color.Lerp(HideDark, Hide, patch * 1.3f), HideWorn, Mathf.Clamp01(wear + (grain - .55f) * .9f));
        }

        // ---------------------------------------------------------------- smith

        static readonly Vector3 ChestAt = new Vector3(0, 1.24f, 0), PelvisAt = new Vector3(0, .86f, 0);

        static float BibStuds(Vector3 p)
        {
            float d = 9;
            for (int side = -1; side <= 1; side += 2) d = Mathf.Min(d, S.Sphere(p, P(side * .115f, 1.395f, .208f), .014f));
            return d;
        }
        static float Bib(Vector3 p)
        {
            float t = Mathf.Clamp01((p.y - 1.0f) / .43f);
            float wide = Mathf.Lerp(.2f, .135f, t * t);
            float sheet = Wrap(p, .215f, .245f, .009f);
            float cut = S.Box(P(p.x / wide * .16f, p.y, 0), P(0, 1.215f, 0), P(.16f, .215f, 1), .03f);
            float d = Mathf.Max(sheet, Mathf.Max(cut, -p.z));
            // A hem rolled round the edge, and a strap from each corner up round the neck.
            d = S.Smin(d, Mathf.Max(Wrap(p, .215f, .245f, .013f), Mathf.Max(Mathf.Abs(cut + .012f) - .008f, -p.z)), .01f);
            for (int side = -1; side <= 1; side += 2)
                d = S.Smin(d, S.Cap(p, P(side * .115f, 1.4f, .205f), P(side * .075f, 1.535f, .07f), .013f), .012f);
            return Mathf.Min(d, BibStuds(p));
        }

        static float SkirtRound(float y, out float rx, out float rz)
        {
            float t = Mathf.Clamp01((1.07f - y) / .62f);
            rx = Mathf.Lerp(.235f, .3f, t); rz = Mathf.Lerp(.25f, .3f, t);
            return t;
        }
        static float Buckle(Vector3 p)
        {
            float frame = S.Box(p, P(0, 1.03f, .236f), P(.036f, .03f, .012f), .008f);
            return Mathf.Max(frame, -S.Box(p, P(0, 1.03f, .236f), P(.02f, .015f, .03f), .004f));
        }
        static float Skirt(Vector3 p)
        {
            SkirtRound(p.y, out float rx, out float rz);
            float cut = S.Box(P(p.x, p.y, 0), P(0, .76f, 0), P(.36f, .31f, 1), .09f);
            float d = Mathf.Max(Wrap(p, rx, rz, .009f), Mathf.Max(cut, -p.z - .1f));
            // Folds down its length.
            d += Mathf.Sin(Mathf.Atan2(p.x, p.z + .02f) * 9f) * .004f * Mathf.Clamp01((1f - p.y) / .3f);
            // A pocket sewn on the front, and the belt that ties it on.
            float pocket = Mathf.Max(Wrap(p, rx + .008f, rz + .008f, .008f), S.Box(P(p.x, p.y, 0), P(.02f, .78f, 0), P(.085f, .06f, 1), .02f));
            d = S.Smin(d, Mathf.Max(pocket, -p.z), .008f);
            float belt = Mathf.Max(Wrap(p, .243f, .258f, .011f), Mathf.Max(Mathf.Abs(p.y - 1.03f) - .028f, -p.z - .14f));
            d = S.Smin(d, belt, .006f);
            return Mathf.Min(d, Buckle(p));
        }

        // The hammer, held by the top of its haft: an ash haft bound where it is gripped and a faced iron head.
        static float HammerHead(Vector3 p)
        {
            float d = S.Box(p, P(0, -.41f, 0), P(.04f, .046f, .092f), .012f);
            for (int side = -1; side <= 1; side += 2) d = S.Smin(d, S.Box(p, P(0, -.41f, side * .1f), P(.046f, .052f, .013f), .008f), .012f);
            return d;
        }
        static float HammerHaft(Vector3 p)
        {
            float d = S.Cap(p, P(0, .075f, 0), P(0, -.44f, 0), .0175f, .02f);
            d = S.Smin(d, S.Sphere(p, P(0, .08f, 0), .024f), .02f);
            // Cord wound round the grip.
            if (p.y < .05f && p.y > -.1f) d -= Mathf.Abs(Mathf.Sin(p.y * 260f)) * .0028f;
            return d;
        }

        // The tongs, held by their reins, with a bar from the fire in the jaws.
        static float TongIron(Vector3 p)
        {
            float d = 9;
            for (int side = -1; side <= 1; side += 2)
            {
                d = Mathf.Min(d, S.Cap(p, P(side * .022f, .06f, 0), P(side * .006f, -.3f, 0), .0085f, .0095f));
                d = S.Smin(d, S.Cap(p, P(side * .006f, -.3f, 0), P(-side * .017f, -.345f, 0), .0105f), .008f);
                d = S.Smin(d, S.Cap(p, P(-side * .017f, -.345f, 0), P(-side * .011f, -.44f, 0), .0095f, .0075f), .008f);
            }
            return S.Smin(d, S.Cap(p, P(0, -.318f, -.014f), P(0, -.318f, .014f), .013f), .006f);
        }
        static float TongBar(Vector3 p) => S.Box(p, P(0, -.57f, 0), P(.0105f, .19f, .017f), .004f);

        static void SmithGarb(CampKeeper smith, string library)
        {
            S.Paint leather = (Vector3 p, Vector3 n, out int m) =>
            {
                bool metal = Mathf.Min(BibStuds(p), Buckle(p)) < .003f;
                m = metal ? 1 : 0;
                if (metal) return BrassTone;
                bool belt = Mathf.Abs(p.y - 1.03f) < .03f && p.y < 1.07f;
                return belt ? Color.Lerp(HideDark, Hide, S.Fbm(p * 20f, 2)) : Tanned(p, Mathf.Clamp01((.62f - p.y) * 2f) * .35f);
            };
            smith.bib = Carve("SmithBib", P(-.26f, .96f, -.02f), P(.26f, 1.58f, .3f), .006f, ChestAt, Bib, leather, 2, library);
            smith.skirt = Carve("SmithSkirt", P(-.36f, .42f, -.14f), P(.36f, 1.1f, .34f), .007f, PelvisAt, Skirt, leather, 2, library);
            smith.garbMaterials = Finishes("Leather", "Gold");

            smith.tool = Carve("SmithHammer", P(-.07f, -.5f, -.14f), P(.07f, .13f, .14f), .0035f, Vector3.zero,
                p => Mathf.Min(HammerHead(p), HammerHaft(p)),
                (Vector3 p, Vector3 n, out int m) =>
                {
                    if (HammerHead(p) < HammerHaft(p))
                    {
                        m = 1;
                        // The faces are worn bright.
                        return Color.Lerp(IronTone, IronBright, Mathf.Clamp01((Mathf.Abs(p.z) - .095f) * 60f) + (S.Fbm(p * 60f, 2) - .5f) * .25f);
                    }
                    m = 0;
                    return p.y < .05f && p.y > -.1f ? Color.Lerp(HideDark, Hide, S.Fbm(p * 40f, 2)) : Color.Lerp(AshDark, Ash, S.Fbm(P(p.x * 60f, p.y * 6f, p.z * 60f), 3));
                }, 2, library);
            smith.toolMaterials = Finishes("Oak", "Iron");

            smith.grip = Carve("SmithTongs", P(-.05f, -.78f, -.04f), P(.05f, .09f, .04f), .003f, Vector3.zero,
                p => Mathf.Min(TongIron(p), TongBar(p)),
                (Vector3 p, Vector3 n, out int m) =>
                {
                    if (TongBar(p) < TongIron(p))
                    {
                        m = 1;
                        // Dull red in the jaws, white at the end that was deepest in the coals.
                        float heat = Mathf.Clamp01((-.42f - p.y) / .3f);
                        return Color.Lerp(new Color(.75f, .16f, .05f), new Color(1f, .9f, .5f), heat);
                    }
                    m = 0;
                    return Color.Lerp(IronTone, IronBright, (S.Fbm(p * 50f, 2) - .4f) * .5f);
                }, 2, library);
            smith.gripMaterials = Finishes("Iron", "Ember");
            // The hood is the smith's own; no cap sits on it.
            smith.hat = null; smith.hatMaterials = null;
            smith.tint = new Color(.96f, .86f, .78f);
        }

        // ---------------------------------------------------------------- alchemist

        // The crown of the hat leans back and comes to a bent point.
        static Vector3 CrownAt(float t)
        {
            return P(0, .5f * t * (1 - .18f * t * t), -.34f * t * t);
        }
        static float CrownWide(float t) => .178f * Mathf.Pow(1 - t, .85f) + .008f;
        static float HatCrown(Vector3 p)
        {
            float d = 9;
            const int n = 14;
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n, b = (i + 1) / (float)n;
                d = S.Smin(d, S.Cap(p, CrownAt(a), CrownAt(b), CrownWide(a), CrownWide(b)), .02f);
            }
            // Creases where the cloth has slumped.
            d += Mathf.Sin(p.y * 38f + Mathf.Atan2(p.x, p.z) * 2f) * .004f * Mathf.Clamp01(p.y * 4f);
            return Mathf.Max(d, -p.y);
        }
        static float HatBrim(Vector3 p)
        {
            float r = new Vector2(p.x, p.z).magnitude, a = Mathf.Atan2(p.x, p.z);
            float wave = Mathf.Sin(a * 2f + .6f) * .03f * Mathf.Clamp01((r - .16f) / .18f) - Mathf.Max(0, r - .18f) * .16f;
            float d = Mathf.Max(Mathf.Abs(p.y - .012f - wave) - .009f, r - .36f);
            return d - .004f;
        }
        static float HatBand(Vector3 p)
        {
            float r = new Vector2(p.x, p.z + .34f * (p.y / .5f) * (p.y / .5f)).magnitude;
            return Mathf.Max(Mathf.Abs(r - CrownWide(p.y / .5f) - .004f) - .006f, Mathf.Abs(p.y - .062f) - .028f);
        }
        static float HatBuckle(Vector3 p)
        {
            float frame = S.Box(p, P(0, .062f, .172f), P(.032f, .036f, .01f), .007f);
            return Mathf.Max(frame, -S.Box(p, P(0, .062f, .172f), P(.017f, .02f, .03f), .004f));
        }

        static float LadleBowl(Vector3 p)
        {
            Vector3 c = P(0, -.6f, .03f);
            return Mathf.Max(Mathf.Abs(S.Sphere(p, c, .05f)) - .0045f, p.y - c.y - .012f);
        }
        static float LadleHaft(Vector3 p)
        {
            float d = S.Cap(p, P(0, .06f, 0), P(0, -.52f, 0), .0125f, .0095f);
            d = S.Smin(d, S.Cap(p, P(0, -.52f, 0), P(0, -.575f, .0f), .0095f, .008f), .01f);
            return S.Smin(d, S.Sphere(p, P(0, .065f, 0), .018f), .015f);
        }

        static void AlchemistGarb(CampKeeper keeper, string library)
        {
            Color teal = new Color(.1f, .36f, .42f), tealDark = new Color(.05f, .2f, .25f), band = new Color(.16f, .1f, .2f);
            keeper.hat = Carve("AlchemistHat", P(-.4f, -.1f, -.56f), P(.4f, .6f, .4f), .0075f, Vector3.zero,
                p => Mathf.Min(Mathf.Min(S.Smin(HatCrown(p), HatBrim(p), .03f), HatBand(p)), HatBuckle(p)),
                (Vector3 p, Vector3 n, out int m) =>
                {
                    float cloth = S.Smin(HatCrown(p), HatBrim(p), .03f);
                    if (HatBuckle(p) < Mathf.Min(cloth, HatBand(p)) + .001f) { m = 1; return BrassTone; }
                    m = 0;
                    if (HatBand(p) < cloth + .001f) return Color.Lerp(band, band * 1.5f, S.Fbm(p * 30f, 2));
                    return Color.Lerp(tealDark, teal, S.Fbm(p * 9f, 3) * 1.2f + n.y * .15f);
                }, 2, library);
            keeper.hatMaterials = Finishes("Cloth", "Gold");

            keeper.tool = Carve("Ladle", P(-.07f, -.68f, -.04f), P(.07f, .1f, .1f), .0035f, Vector3.zero,
                p => Mathf.Min(LadleBowl(p), LadleHaft(p)),
                (Vector3 p, Vector3 n, out int m) =>
                {
                    if (LadleBowl(p) < LadleHaft(p)) { m = 1; return Color.Lerp(BrassTone * .8f, BrassTone, S.Fbm(p * 50f, 2)); }
                    m = 0;
                    return Color.Lerp(AshDark, Ash, S.Fbm(P(p.x * 60f, p.y * 6f, p.z * 60f), 3));
                }, 2, library);
            keeper.toolMaterials = Finishes("Oak", "Gold");
        }
    }
}
