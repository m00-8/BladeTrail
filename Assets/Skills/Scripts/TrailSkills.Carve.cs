using UnityEngine;

namespace BladeTrail
{
    // The fine work on the archer's skills. What makes them bigger and brighter is cut thin, not piled up:
    // hairlines of light racing out past the rings, the ground scored in a star of thin rays, a star of
    // fine rays across a flare, a crown of thin blades of light thrown up out of a blow, arcs of torn air
    // turning round a shaft and the wake of it drawn on the ground in two thin lines. Each is one piece,
    // sharp at its edges and gone quickly; none of it is a cloud. The piercing shot's are white and of the
    // air (it stays a strong shot, not a spell), the burning skills' are their own fire, more of them and
    // wider from the storm to the ultimate.
    public sealed partial class TrailSkills
    {
        Mesh hairMesh, fineMesh, scoreMesh, starMesh, crownMesh, greatCrownMesh, swirlMesh, veeMesh;
        // Light laid on the ground sits a hand above it: a hunting ground's paving stands a few fingers
        // proud of the earth the archer walks on, and anything lower is lost under it.
        const float Skim = .1f;
        // How long each ray or blade is, round and round: long ones with shorter ones set between them, so
        // the whole reads as cut to a pattern and not as scattered.
        static readonly float[] ScoreCut = { 1f, .42f, .66f, .36f, .84f, .4f, .58f, .34f };
        static readonly float[] StarCut = { 1f, .26f, .5f, .26f };
        static readonly float[] CrownCut = { 1f, .52f, .74f };
        static readonly float[] GreatCrownCut = { 1f, .5f, .72f, .42f, .86f, .56f };

        Mesh Hair { get { return hairMesh ? hairMesh : hairMesh = Annulus("Skill | hairline", .972f, 96); } }
        // The ring a blow sends out: thinner than the warrior's, so it reads as a cut line and not a band.
        Mesh FineRing { get { return fineMesh ? fineMesh : fineMesh = Annulus("Skill | fine ring", .952f, 72); } }
        Mesh ScoreMesh { get { return scoreMesh ? scoreMesh : scoreMesh = Sunburst("Skill | score", 32, .1f, .012f, ScoreCut); } }
        Mesh StarMesh { get { return starMesh ? starMesh : starMesh = Sunburst("Skill | star", 16, .03f, .014f, StarCut); } }
        Mesh CrownMesh { get { return crownMesh ? crownMesh : crownMesh = Blades("Skill | crown", 9, .9f, .075f, CrownCut); } }
        Mesh GreatCrownMesh { get { return greatCrownMesh ? greatCrownMesh : greatCrownMesh = Blades("Skill | great crown", 18, .25f, .02f, GreatCrownCut); } }
        Mesh SwirlMesh { get { return swirlMesh ? swirlMesh : swirlMesh = Arcs("Skill | swirl", 3, 96f, .11f); } }
        Mesh VeeMesh { get { return veeMesh ? veeMesh : veeMesh = Wake2("Skill | wake lines"); } }

        // ---------------------------------------------------------------- meshes

        // Thin rays flat in XZ about the origin, the longest reaching radius 1, each a sliver widest a
        // fifth of the way out. Bright along its middle, as every strip of light is.
        static Mesh Sunburst(string name, int spikes, float inner, float half, float[] cut)
        {
            var v = new Vector3[spikes * 4]; var uv = new Vector2[v.Length]; var tris = new int[spikes * 6];
            for (int i = 0; i < spikes; i++)
            {
                float a = i * Mathf.PI * 2 / spikes, far = cut[i % cut.Length];
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), across = new Vector3(-d.z, 0, d.x);
                float belly = inner + (far - inner) * .2f, w = half * (.55f + .45f * far);
                int b = i * 4, k = i * 6;
                v[b] = d * inner; v[b + 1] = d * belly + across * w; v[b + 2] = d * far; v[b + 3] = d * belly - across * w;
                uv[b] = new Vector2(0, .5f); uv[b + 1] = new Vector2(.2f, 1); uv[b + 2] = new Vector2(1, .5f); uv[b + 3] = new Vector2(.2f, 0);
                tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 2; tris[k + 3] = b; tris[k + 4] = b + 2; tris[k + 5] = b + 3;
            }
            var mesh = new Mesh { name = name, vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Thin blades standing on a circle of radius 1, the tallest one unit tall, each leaning out from the
        // middle by `lean` of its height and made of two slivers crossed, so it shows from every side.
        static Mesh Blades(string name, int blades, float lean, float half, float[] cut)
        {
            var v = new Vector3[blades * 8]; var uv = new Vector2[v.Length]; var tris = new int[blades * 12];
            for (int i = 0; i < blades; i++)
            {
                float a = i * Mathf.PI * 2 / blades, tall = cut[i % cut.Length];
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), across = new Vector3(-d.z, 0, d.x);
                Vector3 axis = Vector3.up + d * lean, tip = d + axis * tall, belly = d + axis * tall * .26f;
                for (int s = 0; s < 2; s++)
                {
                    Vector3 side = (s == 0 ? across : d) * half * (.6f + .4f * tall);
                    int b = i * 8 + s * 4, k = i * 12 + s * 6;
                    v[b] = d; v[b + 1] = belly + side; v[b + 2] = tip; v[b + 3] = belly - side;
                    uv[b] = new Vector2(0, .5f); uv[b + 1] = new Vector2(.26f, 1); uv[b + 2] = new Vector2(1, .5f); uv[b + 3] = new Vector2(.26f, 0);
                    tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 2; tris[k + 3] = b; tris[k + 4] = b + 2; tris[k + 5] = b + 3;
                }
            }
            var mesh = new Mesh { name = name, vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Arcs of a ring flat in XZ, each thick at its head and drawn out to a point behind, winding out a
        // little as it goes round: the air torn off a shaft and turning round it.
        static Mesh Arcs(string name, int arms, float sweep, float thick)
        {
            const int n = 14;
            var v = new Vector3[arms * (n + 1) * 2]; var uv = new Vector2[v.Length]; var tris = new int[arms * n * 6];
            for (int j = 0; j < arms; j++)
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n, a = (j * 360f / arms + sweep * t) * Mathf.Deg2Rad;
                    float w = thick * .5f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.Pow(t, .6f) * Mathf.PI)), .8f);
                    float mid = .86f + .09f * t;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    int b = (j * (n + 1) + i) * 2;
                    v[b] = d * (mid - w); v[b + 1] = d * (mid + w);
                    uv[b] = new Vector2(t, 0); uv[b + 1] = new Vector2(t, 1);
                    if (i == n) continue;
                    int k = (j * n + i) * 6;
                    tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 3; tris[k + 3] = b; tris[k + 4] = b + 3; tris[k + 5] = b + 2;
                }
            var mesh = new Mesh { name = name, vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Two thin lines flat in XZ from the origin back to (-1, 0, -1) and (1, 0, -1): a wake opening out
        // behind whatever goes along +Z.
        static Mesh Wake2(string name)
        {
            var v = new Vector3[8]; var uv = new Vector2[8]; var tris = new int[12];
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1 : 1;
                Vector3 end = new Vector3(x, 0, -1), belly = end * .3f, across = new Vector3(1, 0, x).normalized * .04f;
                int b = s * 4, k = s * 6;
                v[b] = Vector3.zero; v[b + 1] = belly + across; v[b + 2] = end; v[b + 3] = belly - across;
                uv[b] = new Vector2(0, .5f); uv[b + 1] = new Vector2(.3f, 1); uv[b + 2] = new Vector2(1, .5f); uv[b + 3] = new Vector2(.3f, 0);
                tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 2; tris[k + 3] = b; tris[k + 4] = b + 2; tris[k + 5] = b + 3;
            }
            var mesh = new Mesh { name = name, vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------------------------------------------------------- the pieces

        static Quaternion Onto(Vector3 normal) { return normal.sqrMagnitude < 1e-4f ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up, normal.normalized); }

        // A hairline of light run out over the ground (or the face with this normal) from `from` of its
        // radius: thinner than a shockwave and a little after it, so the ring reads as cut twice.
        Piece Hairline(Vector3 ground, float radius, Color colour, float life, float delay = 0, float from = .1f, Vector3 normal = default)
        {
            Vector3 up = normal.sqrMagnitude < 1e-4f ? Vector3.up : normal.normalized;
            var p = Emit(Hair, ground + up * (Skim + .02f), Onto(normal), Vector3.one * radius * from, Vector3.one * radius, colour, life, delay);
            p.soft = Mathf.Lerp(.8f, 2.2f, Mathf.InverseLerp(6f, 22f, radius)); p.fade = 1.2f;
            return p;
        }

        // The same hairline struck across the way a shaft goes.
        Piece HairBoom(Vector3 at, Vector3 way, float radius, Color colour, float life, float delay = 0, float from = .15f)
        {
            var p = Emit(Hair, at, Quaternion.LookRotation(way) * Quaternion.Euler(90, 0, 0), Vector3.one * radius * from, Vector3.one * radius, colour, life, delay);
            p.soft = .8f; p.fade = 1.2f;
            return p;
        }

        // The ground under a blow scored in a star of thin rays, long ones and short ones in turn, that
        // shoot out from it and burn away.
        Piece Score(Vector3 ground, float radius, Color colour, float life, float delay = 0, Vector3 normal = default)
        {
            Vector3 up = normal.sqrMagnitude < 1e-4f ? Vector3.up : normal.normalized;
            var p = Emit(ScoreMesh, ground + up * (Skim + .01f), Onto(normal) * Quaternion.Euler(0, Random.value * 360f, 0), Vector3.one * radius * .22f, Vector3.one * radius, colour, life, delay);
            p.soft = .9f; p.fade = 1.1f;
            return p;
        }

        // A star of fine rays face on to the eye, its four long ones on the slant, across a flare's own
        // level bar: gone in a tenth of a second.
        Piece Star(Vector3 at, float size, Color colour, float life, float delay = 0)
        {
            var p = Emit(StarMesh, at, ToEye(at) * Quaternion.Euler(0, 45f + Random.Range(-9f, 9f), 0), Vector3.one * size * .3f, Vector3.one * size, colour, life, delay);
            p.soft = .9f; p.fade = 1.3f;
            return p;
        }

        // A crown of thin blades of light thrown up out of a blow, standing on a circle `radius` across the
        // middle and `height` tall, opening out as it rises. The great ones (round the ultimate's blow)
        // are cut thinner for their size and stand all but upright.
        Piece Crown(Vector3 ground, float radius, float height, Color colour, float life, float delay = 0, bool great = false, Vector3 normal = default)
        {
            Vector3 up = normal.sqrMagnitude < 1e-4f ? Vector3.up : normal.normalized;
            var p = Emit(great ? GreatCrownMesh : CrownMesh, ground + up * .04f, Onto(normal) * Quaternion.Euler(0, Random.value * 360f, 0),
                new Vector3(radius * .6f, height * .12f, radius * .6f), new Vector3(radius, height, radius), colour, life, delay);
            p.soft = .9f; p.fade = 1.2f;
            return p;
        }

        // Arcs of torn air turning round a shaft's way as they open out. They are painted, not added, so
        // they still show pale against a bright sky.
        Piece Swirl(Vector3 at, Vector3 way, float from, float to, Color colour, float life, float spin)
        {
            var p = Haze(SwirlMesh, at, Quaternion.LookRotation(way) * Quaternion.Euler(90, Random.value * 360f, 0), Vector3.one * from, Vector3.one * to, colour, life, 0, 0);
            p.spin = new Vector3(0, spin, 0); p.fade = 1.2f; p.soft = .8f;
            return p;
        }

        // The wake of a low shaft drawn on the ground: two thin lines opening out behind it, `wide` to
        // each side and `back` long. Of light (a burning shaft's) or of pale dust (the piercing shot's).
        Piece Vee(Vector3 ground, Vector3 flat, float wide, float back, Color colour, float life, bool light)
        {
            Vector3 from = new Vector3(wide * .25f, 1, back * .25f), to = new Vector3(wide, 1, back);
            Quaternion along = Quaternion.LookRotation(flat);
            var p = light ? Emit(VeeMesh, ground, along, from, to, colour, life) : Haze(VeeMesh, ground, along, from, to, colour, life, 0, 0);
            p.soft = .8f; p.fade = 1.1f;
            return p;
        }

        // Thin lines of air round a shaft's way, `radius` out from it, each drawn out along `way` and
        // thrown on along it: the air it tears through, seen as lines and not as a puff.
        void WindLines(Vector3 at, Vector3 way, int count, float radius, float length, float life, Color colour)
        {
            Vector3 side = Vector3.Cross(Vector3.up, way);
            side = side.sqrMagnitude < 1e-4f ? Vector3.right : side.normalized;
            Vector3 lift = Vector3.Cross(way, side);
            float turn = Random.value * 6.2832f;
            for (int i = 0; i < count; i++)
            {
                float a = turn + i * 6.2832f / count;
                Vector3 off = (side * Mathf.Cos(a) + lift * Mathf.Sin(a)) * radius * Random.Range(.7f, 1.2f);
                var p = Emit(needle, at + off, Quaternion.LookRotation(way), new Vector3(.03f, .03f, length * .2f), new Vector3(.009f, .009f, length), colour, life * Random.Range(.8f, 1f));
                p.velocity = way * length * 2.2f; p.fade = 1.3f;
            }
        }

        // Thin lines of light thrown on along `way` in a narrow cone, `spread` degrees at its edge.
        void Lance(Vector3 at, Vector3 way, int count, float length, float spread, Color colour, float life)
        {
            Quaternion along = Quaternion.LookRotation(way);
            for (int i = 0; i < count; i++)
            {
                float tilt = spread * Mathf.Sqrt((i + .5f) / count);
                Vector3 d = along * (Quaternion.Euler(0, 0, i * 137.5f) * Quaternion.Euler(tilt, 0, 0) * Vector3.forward);
                float len = length * Random.Range(.6f, 1f);
                var p = Emit(needle, at, Quaternion.LookRotation(d), new Vector3(.04f, .04f, len * .15f), new Vector3(.011f, .011f, len), Alpha(colour, .85f), life * Random.Range(.8f, 1f));
                p.velocity = d * len * 1.6f; p.fade = 1.3f;
            }
        }
    }
}
