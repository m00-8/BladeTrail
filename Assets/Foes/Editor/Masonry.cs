using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Foes
{
    // Cut stone and wrought shapes, built face by face with hard edges, where the sculpting in Sculpt.cs
    // gives soft ones. Colour goes into the vertices as the valley's materials want it (alpha is how open
    // to the sky a point is), and the uv are metres across each face, so a tile keeps its size whatever
    // the shape of the block. Faces come in two lots: stone, and what is alight.
    public sealed class Masonry
    {
        readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Color32> tints = new List<Color32>();
        readonly List<Vector2> spread = new List<Vector2>();
        readonly List<int>[] faces = { new List<int>(), new List<int>() };

        // Where the next pieces are put.
        public Matrix4x4 At = Matrix4x4.identity;
        // Stone darkens towards the ground over this height.
        public float Shade = 1.4f;
        public int Count => points.Count;

        Color32 Tone(Color colour, Vector3 p, int lot)
        {
            float open = lot == 1 ? 1 : Mathf.Lerp(.5f, 1, Mathf.Clamp01(p.y / Shade));
            return new Color(colour.r, colour.g, colour.b, open);
        }

        static Vector2 Flat(Vector3 p, Vector3 n)
        {
            float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z);
            return y >= x && y >= z ? new Vector2(p.x, p.z) : x >= z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
        }

        int Point(Vector3 p, Vector3 n, Color colour, int lot, Vector2 uv)
        {
            points.Add(p); normals.Add(n); tints.Add(Tone(colour, p, lot)); spread.Add(uv);
            return points.Count - 1;
        }

        // A flat face. It is turned to look away from `inside`, a point within the solid it belongs to.
        public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Color colour, int lot = 0)
        {
            a = At.MultiplyPoint3x4(a); b = At.MultiplyPoint3x4(b); c = At.MultiplyPoint3x4(c); d = At.MultiplyPoint3x4(d);
            inside = At.MultiplyPoint3x4(inside);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            n.Normalize();
            if (Vector3.Dot(n, (a + b + c + d) * .25f - inside) < 0) { n = -n; var swap = b; b = d; d = swap; }
            int i = Point(a, n, colour, lot, Flat(a, n)); Point(b, n, colour, lot, Flat(b, n)); Point(c, n, colour, lot, Flat(c, n)); Point(d, n, colour, lot, Flat(d, n));
            var list = faces[lot];
            list.Add(i); list.Add(i + 1); list.Add(i + 2); list.Add(i); list.Add(i + 2); list.Add(i + 3);
        }

        public void Corner(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Color colour, int lot = 0)
        {
            a = At.MultiplyPoint3x4(a); b = At.MultiplyPoint3x4(b); c = At.MultiplyPoint3x4(c); inside = At.MultiplyPoint3x4(inside);
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(n, (a + b + c) / 3 - inside) < 0) { n = -n; var swap = b; b = c; c = swap; }
            int i = Point(a, n, colour, lot, Flat(a, n)); Point(b, n, colour, lot, Flat(b, n)); Point(c, n, colour, lot, Flat(c, n));
            faces[lot].Add(i); faces[lot].Add(i + 1); faces[lot].Add(i + 2);
        }

        // A block from its eight corners: four below, the four above them in the same order.
        public void Block(Vector3[] below, Vector3[] above, Color colour, int lot = 0)
        {
            Vector3 middle = Vector3.zero;
            for (int i = 0; i < 4; i++) middle += below[i] + above[i];
            middle /= 8;
            Face(below[0], below[1], below[2], below[3], middle, colour, lot);
            Face(above[0], above[1], above[2], above[3], middle, colour, lot);
            for (int i = 0; i < 4; i++) Face(below[i], below[(i + 1) % 4], above[(i + 1) % 4], above[i], middle, colour, lot);
        }

        public void Box(Vector3 centre, Vector3 half, Color colour, int lot = 0)
        {
            var below = new Vector3[4]; var above = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float x = i == 0 || i == 3 ? -half.x : half.x, z = i < 2 ? -half.z : half.z;
                below[i] = centre + new Vector3(x, -half.y, z); above[i] = centre + new Vector3(x, half.y, z);
            }
            Block(below, above, colour, lot);
        }

        // A drum with flat sides that may narrow: radius `low` at its foot, `high` at its head.
        public void Drum(Vector3 foot, float low, float high, float tall, int sides, Color colour, float turn = 0, int lot = 0)
        {
            Vector3 middle = foot + Vector3.up * (tall * .5f), head = foot + Vector3.up * tall;
            for (int i = 0; i < sides; i++)
            {
                float a = turn + i * Mathf.PI * 2 / sides, b = turn + (i + 1) * Mathf.PI * 2 / sides;
                Vector3 wa = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), wb = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                if (high > 1e-4f) Face(foot + wa * low, foot + wb * low, head + wb * high, head + wa * high, middle, colour, lot);
                else Corner(foot + wa * low, foot + wb * low, head, middle, colour, lot);
                if (high > 1e-4f) Corner(head + wa * high, head + wb * high, head, middle, colour, lot);
                Corner(foot + wa * low, foot + wb * low, foot, middle, colour, lot);
            }
        }

        // A spike from a round foot to a point, whichever way it leans.
        public void Spike(Vector3 foot, Vector3 tip, float radius, int sides, Color colour, int lot = 0)
        {
            Vector3 along = (tip - foot).normalized, side = Vector3.Cross(along, Mathf.Abs(along.y) < .9f ? Vector3.up : Vector3.right).normalized, other = Vector3.Cross(along, side);
            Vector3 middle = Vector3.Lerp(foot, tip, .3f);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides, b = (i + 1) * Mathf.PI * 2 / sides;
                Vector3 pa = foot + (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * radius, pb = foot + (side * Mathf.Cos(b) + other * Mathf.Sin(b)) * radius;
                Corner(pa, pb, tip, middle, colour, lot);
                Corner(pa, pb, foot, middle, colour, lot);
            }
        }

        // A crystal: a point below, a belt, a longer point above.
        public void Gem(Vector3 centre, float radius, float below, float above, int sides, Color colour, int lot = 1, float turn = 0)
        {
            for (int i = 0; i < sides; i++)
            {
                float a = turn + i * Mathf.PI * 2 / sides, b = turn + (i + 1) * Mathf.PI * 2 / sides;
                Vector3 pa = centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius, pb = centre + new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)) * radius;
                Corner(pa, pb, centre + Vector3.up * above, centre, colour, lot);
                Corner(pa, pb, centre - Vector3.up * below, centre, colour, lot);
            }
        }

        // A round limb swept along a path, smooth all the way: a horn, a claw, a chain's bar. radius and
        // colour are asked for along it, from 0 at the first point to 1 at the last.
        public void Limb(IList<Vector3> path, System.Func<float, float> radius, System.Func<float, Color> colour, int sides = 8, int lot = 0, float flatten = 1)
        {
            int rings = path.Count, first = points.Count;
            Vector3 along = (path[1] - path[0]).normalized;
            Vector3 side = Vector3.Cross(Mathf.Abs(along.y) < .9f ? Vector3.up : Vector3.forward, along).normalized;
            float run = 0;
            for (int r = 0; r < rings; r++)
            {
                Vector3 next = r == rings - 1 ? path[r] - path[r - 1] : r == 0 ? path[1] - path[0] : path[r + 1] - path[r - 1];
                next.Normalize();
                // The frame is carried along the bend, so the limb does not twist.
                side = (side - next * Vector3.Dot(side, next)).normalized;
                Vector3 other = Vector3.Cross(next, side);
                float t = r / (float)(rings - 1), size = radius(t);
                if (r > 0) run += (path[r] - path[r - 1]).magnitude;
                Color tone = colour(t);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * Mathf.PI * 2 / sides;
                    Vector3 off = side * Mathf.Cos(a) + other * (Mathf.Sin(a) * flatten);
                    Vector3 p = At.MultiplyPoint3x4(path[r] + off * size);
                    Vector3 n = At.MultiplyVector(side * Mathf.Cos(a) + other * (Mathf.Sin(a) / flatten)).normalized;
                    Point(p, n, tone, lot, new Vector2(s / (float)sides * Mathf.Max(.6f, size * 6.28f), run));
                }
            }
            bool turned = At.determinant < 0;
            for (int r = 0; r < rings - 1; r++)
                for (int s = 0; s < sides; s++)
                {
                    int a = first + r * (sides + 1) + s, b = a + 1, c = a + sides + 1, d = c + 1;
                    if (!turned) { faces[lot].Add(a); faces[lot].Add(b); faces[lot].Add(d); faces[lot].Add(a); faces[lot].Add(d); faces[lot].Add(c); }
                    else { faces[lot].Add(a); faces[lot].Add(d); faces[lot].Add(b); faces[lot].Add(a); faces[lot].Add(c); faces[lot].Add(d); }
                }
        }

        // A stroke of light laid on a surface that faces `facing`.
        public void Stroke(Vector3 a, Vector3 b, Vector3 facing, float width, Color colour, int lot = 1)
        {
            Vector3 across = Vector3.Cross(facing, b - a).normalized * (width * .5f);
            Face(a - across, a + across, b + across, b - across, (a + b) * .5f - facing, colour, lot);
        }

        // Part of a ring of light lying flat, angles in degrees.
        public void Ring(Vector3 centre, float radius, float width, float from, float to, Color colour, int lot = 1)
        {
            int cuts = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(to - from) / 6f));
            for (int i = 0; i < cuts; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)cuts) * Mathf.Deg2Rad, b = Mathf.Lerp(from, to, (i + 1) / (float)cuts) * Mathf.Deg2Rad;
                Vector3 wa = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), wb = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                Face(centre + wa * (radius - width * .5f), centre + wa * (radius + width * .5f), centre + wb * (radius + width * .5f), centre + wb * (radius - width * .5f), centre + (wa + wb) * (radius * .5f) + Vector3.down, colour, lot);
            }
        }

        // A letter of no alphabet: a stem and a few strokes off it, the same for the same seed.
        public void Rune(Vector3 centre, Vector3 right, Vector3 up, float size, int seed, float width, Color colour, int lot = 1)
        {
            Vector3 facing = Vector3.Cross(right, up).normalized;
            System.Func<int, int, Vector3> at = (x, y) => centre + right * ((x - 1) * size * .32f) + up * ((y - 1.5f) * size * .33f);
            int stem = Mathf.FloorToInt(Sculpt.Hash(seed, 1, 5) * 3);
            Stroke(at(stem, 0), at(stem, 3), facing, width, colour, lot);
            int strokes = 2 + Mathf.FloorToInt(Sculpt.Hash(seed, 2, 5) * 2.99f);
            for (int k = 0; k < strokes; k++)
            {
                int y0 = Mathf.FloorToInt(Sculpt.Hash(seed, 3 + k, 9) * 3.99f), x1 = Mathf.FloorToInt(Sculpt.Hash(seed, 7 + k, 3) * 2.99f);
                int y1 = Mathf.Clamp(y0 + (Sculpt.Hash(seed, 11 + k, 2) < .5f ? -1 : 1), 0, 3);
                if (x1 == stem) x1 = (stem + 1 + k) % 3;
                Stroke(at(stem, y0), at(x1, y1), facing, width, colour, lot);
            }
        }

        public bool Glows => faces[1].Count > 0;

        public Mesh Bake(string name)
        {
            var mesh = new Mesh { name = name };
            if (points.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(tints); mesh.SetUVs(0, spread);
            bool stone = faces[0].Count > 0, light = faces[1].Count > 0;
            mesh.subMeshCount = stone && light ? 2 : 1;
            if (stone) mesh.SetTriangles(faces[0], 0);
            if (light) mesh.SetTriangles(faces[1], stone ? 1 : 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
