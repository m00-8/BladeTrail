using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.LobbyEditor
{
    // The mage's staff, after the owner's reference art: a gnarled oak staff with an iron ferrule, a bronze
    // knotwork grip set with amethyst chips, glowing gold and cyan runes spiralling up the wood, a leather wrap
    // hung with feathers, a charm, a scroll and a pouch, three strands twisting into root claws that cradle a
    // long crystal with a warm heart, a violet light and arcane wisps.
    // Life size (1.67 m), grip at the origin, long axis +Y. Smooth meshes and
    // textures are generated here (no imported art) and saved under Assets/Lobby/Mage/Staff.
    public static class MageStaffForge
    {
        const string Out = "Assets/Lobby/Mage/Staff/";
        const string TeamBrass = "Assets/BladeTrail/Equipment/Engraved brass.mat";

        public const float Bottom = -.8f, Top = .875f;      // ferrule cap .. crystal point
        const float ForgedCrystal = .72f;

        // Where bolts leave (StaffCaster.tip), in the staff's space; set by the last Build.
        public static Vector3 CrystalPoint { get; private set; } = new Vector3(0, ForgedCrystal, 0);

        // The owner's Meshy model (image to 3D), used when present; otherwise the staff is forged from code below.
        const string ModelDir = "Assets/Lobby/Mage/MeshyStaff/";
        const string Model = ModelDir + "MeshyStaff.fbx";
        const int TargetTriangles = 80000;   // the model has ~570k; a held prop in VR wants far fewer

        // ---------- layout (metres along +Y) ----------
        const float FerruleTop = -.745f, SleeveLow = -.42f, SleeveHigh = -.10f;
        const float RunesLow = -.06f, RunesHigh = .25f, WrapLow = .262f, WrapHigh = .338f;
        const float TwistLow = .33f, TwistHigh = .53f, CoreTop = .5f;
        const float Twist = Mathf.PI * 2f / .3f;             // one turn of the strands every 30 cm

        static Material bark, knot, iron, leather, rune, feather, paper, pouch, brass, bead, amethyst, glass, heartWarm, heartViolet, wisp;

        public static GameObject Build(Transform parent)
        {
            Directory.CreateDirectory(Out);
            WispMaterial();
            var root = AssetDatabase.LoadMainAssetAtPath(Model) ? FromModel(parent) : null;
            if (!root) root = Forged(parent);

            var light = new GameObject("Crystal light").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            light.transform.localPosition = CrystalPoint;
            light.type = LightType.Point; light.range = 1.1f; light.intensity = 1.1f;
            light.color = new Color(.62f, .52f, 1f); light.shadows = LightShadows.None;

            Wisps(root.transform);
            Glow(root.transform);
            AssetDatabase.SaveAssets();
            return root;
        }

        static GameObject Forged(Transform parent)
        {
            Materials();
            CrystalPoint = new Vector3(0, ForgedCrystal, 0);
            var body = new Mesher();
            Ferrule(body);
            Shaft(body);
            Sleeve(body);
            Runes(body);
            Wrap(body);
            Strands(body);
            Claws(body);
            Dangles(body);
            Chips(body);

            var gem = new Mesher();
            Crystal(gem);

            var root = new GameObject("staff");
            root.transform.SetParent(parent, false);
            Part(root.transform, "Visual", body.Save(Out + "Staff.asset", "Staff"), body, ShadowCastingMode.On);
            Part(root.transform, "Crystal", gem.Save(Out + "StaffCrystal.asset", "StaffCrystal"), gem, ShadowCastingMode.Off);
            return root;
        }

        // ---------- the Meshy model ----------

        // Lightens the model with Unity's mesh LOD generator, stands it up (crystal on +Y), scales it to the
        // staff's length with the foot at Bottom and the shaft on the Y axis, and gives it the Meshy maps.
        static GameObject FromModel(Transform parent)
        {
            PrepareImport();
            Mesh source = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Model))
                if (o is Mesh m && (!source || m.vertexCount > source.vertexCount)) source = m;
            if (!source) { Debug.LogWarning("[Mage] No mesh in " + Model + "; forging the staff instead."); return null; }
            if (source.subMeshCount > 1) Debug.LogWarning("[Mage] " + Model + " has " + source.subMeshCount + " submeshes; only the first is used.");

            var mesh = Lighter(source);
            if (!mesh) return null;
            string path = Out + "MeshyStaff.asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved) { EditorUtility.CopySerialized(mesh, saved); UnityEngine.Object.DestroyImmediate(mesh); mesh = saved; EditorUtility.SetDirty(mesh); }
            else AssetDatabase.CreateAsset(mesh, path);

            var root = new GameObject("staff");
            root.transform.SetParent(parent, false);
            var go = new GameObject("Visual");
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MeshyMaterial();
            r.shadowCastingMode = ShadowCastingMode.On;
            return root;
        }

        static Mesh Lighter(Mesh source)
        {
            var work = UnityEngine.Object.Instantiate(source);
            try { MeshLodUtility.GenerateMeshLods(work, 10); }
            catch (Exception e) { Debug.LogWarning("[Mage] Mesh LOD generation failed, using the full model: " + e.Message); }

            int[] tris = null;
            int level = 0, levels = 0;
            using (var data = Mesh.AcquireReadOnlyMeshData(work))
            {
                var md = data[0];
                int[] all;
                if (md.indexFormat == IndexFormat.UInt32) all = md.GetIndexData<int>().ToArray();
                else { var s = md.GetIndexData<ushort>(); all = new int[s.Length]; for (int i = 0; i < all.Length; i++) all[i] = s[i]; }
                var sub = md.GetSubMesh(0);
                levels = Mathf.Max(1, md.lodCount);
                for (int l = 0; l < levels; l++)
                {
                    int start = sub.indexStart, count = sub.indexCount;
                    if (md.lodCount > 0) { var range = md.GetLod(0, l); start = (int)range.indexStart; count = (int)range.indexCount; }
                    if (count < 3 || start < 0 || start + count > all.Length) continue;
                    tris = new int[count];
                    for (int i = 0; i < count; i++) tris[i] = all[start + i] + sub.baseVertex;
                    level = l;
                    if (count / 3 <= TargetTriangles) break;
                }
            }
            if (tris == null) { Debug.LogWarning("[Mage] Could not read the model's triangles."); UnityEngine.Object.DestroyImmediate(work); return null; }

            // Keep only the vertices this level uses.
            var pos = work.vertices; var nrm = work.normals; var tan = work.tangents; var uv = work.uv;
            var remap = new int[pos.Length];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            var p2 = new List<Vector3>(); var n2 = new List<Vector3>(); var t2 = new List<Vector4>(); var u2 = new List<Vector2>();
            for (int i = 0; i < tris.Length; i++)
            {
                int k = tris[i];
                if (k < 0 || k >= pos.Length) { Debug.LogWarning("[Mage] Model index out of range; using the full model."); UnityEngine.Object.DestroyImmediate(work); return null; }
                if (remap[k] < 0)
                {
                    remap[k] = p2.Count;
                    p2.Add(pos[k]);
                    n2.Add(nrm.Length == pos.Length ? nrm[k] : Vector3.up);
                    if (tan.Length == pos.Length) t2.Add(tan[k]);
                    u2.Add(uv.Length == pos.Length ? uv[k] : Vector2.zero);
                }
                tris[i] = remap[k];
            }
            UnityEngine.Object.DestroyImmediate(work);

            Fit(p2, n2, t2);

            var mesh = new Mesh { name = "MeshyStaff" };
            mesh.indexFormat = p2.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(p2); mesh.SetNormals(n2); mesh.SetUVs(0, u2);
            mesh.SetTriangles(tris, 0);
            if (t2.Count == p2.Count) mesh.SetTangents(t2); else mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            Debug.Log("[Mage] Meshy staff: " + source.triangles.Length / 3 + " triangles -> " + tris.Length / 3 + " (LOD " + level + " of " + levels + "), " + p2.Count + " vertices.");
            return mesh;
        }

        // Long axis to +Y with the wide head (crystal and claws) up, length Top - Bottom, foot at Bottom, shaft on the axis.
        static void Fit(List<Vector3> p, List<Vector3> n, List<Vector4> t)
        {
            var b = new Bounds(p[0], Vector3.zero);
            foreach (var q in p) b.Encapsulate(q);
            var size = b.size;
            var axis = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
            var turn = Quaternion.FromToRotation(axis, Vector3.up);
            for (int i = 0; i < p.Count; i++) p[i] = turn * p[i];

            float ymin = float.MaxValue, ymax = float.MinValue;
            foreach (var q in p) { ymin = Mathf.Min(ymin, q.y); ymax = Mathf.Max(ymax, q.y); }
            float h = ymax - ymin;
            if (Spread(p, ymin, ymin + .12f * h) > Spread(p, ymax - .12f * h, ymax))
            {
                var flip = Quaternion.AngleAxis(180, Vector3.right);
                turn = flip * turn;
                for (int i = 0; i < p.Count; i++) p[i] = flip * p[i];
                float lo = -ymax, hi = -ymin; ymin = lo; ymax = hi;
            }
            float scale = (Top - Bottom) / h;
            var foot = Centre(p, ymin + .05f * h, ymin + .35f * h);
            var offset = new Vector3(foot.x, ymin, foot.z);
            for (int i = 0; i < p.Count; i++) p[i] = (p[i] - offset) * scale + new Vector3(0, Bottom, 0);
            for (int i = 0; i < n.Count; i++) n[i] = turn * n[i];
            for (int i = 0; i < t.Count; i++) { var d = turn * (Vector3)t[i]; t[i] = new Vector4(d.x, d.y, d.z, t[i].w); }

            float length = Top - Bottom;
            var head = Centre(p, Top - .17f * length, Top);
            CrystalPoint = new Vector3(head.x, Top - .09f * length, head.z);
        }

        static Vector3 Centre(List<Vector3> p, float y0, float y1)
        {
            var sum = Vector3.zero; int count = 0;
            foreach (var q in p) if (q.y >= y0 && q.y <= y1) { sum += q; count++; }
            return count > 0 ? sum / count : Vector3.zero;
        }

        static float Spread(List<Vector3> p, float y0, float y1)
        {
            var c = Centre(p, y0, y1);
            float sum = 0; int count = 0;
            foreach (var q in p) if (q.y >= y0 && q.y <= y1) { sum += new Vector2(q.x - c.x, q.z - c.z).magnitude; count++; }
            return count > 0 ? sum / count : 0;
        }

        // Read/write for the build, no imported materials or extras; maps tuned for the Standard shader.
        static void PrepareImport()
        {
            var mi = AssetImporter.GetAtPath(Model) as ModelImporter;
            if (mi)
            {
                bool dirty = false;
                if (!mi.isReadable) { mi.isReadable = true; dirty = true; }
                if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; dirty = true; }
                if (mi.importAnimation) { mi.importAnimation = false; dirty = true; }
                if (mi.importCameras) { mi.importCameras = false; dirty = true; }
                if (mi.importLights) { mi.importLights = false; dirty = true; }
                if (dirty) mi.SaveAndReimport();
            }
            Tune(ModelDir + "MeshyStaff_BaseColor.png", false, true);
            Tune(ModelDir + "MeshyStaff_Normal.png", true, false);
            Tune(ModelDir + "MeshyStaff_MetallicSmoothness.png", false, false);
            Tune(ModelDir + "MeshyStaff_Emission.png", false, true);
        }

        static void Tune(string path, bool normal, bool srgb)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) { Debug.LogWarning("[Mage] Missing " + path); return; }
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == 2048) return;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
        }

        // StaffCaster flares the material named MageCrystal*: here the whole emission map (crystal and runes) brightens.
        static Material MeshyMaterial()
        {
            string path = Out + "MageCrystal Meshy staff.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = Shader.Find("Standard");
            Mode(mat, 0);
            mat.color = Color.white;
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(ModelDir + "MeshyStaff_BaseColor.png");
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ModelDir + "MeshyStaff_Normal.png"));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ModelDir + "MeshyStaff_MetallicSmoothness.png"));
            mat.SetFloat("_GlossMapScale", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0);
            mat.EnableKeyword("_METALLICGLOSSMAP");
            mat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ModelDir + "MeshyStaff_Emission.png"));
            mat.SetColor("_EmissionColor", Color.white * 1.6f);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void Part(Transform parent, string name, Mesh mesh, Mesher m, ShadowCastingMode shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = m.Materials();
            r.shadowCastingMode = shadows;
        }

        // ---------- the wood ----------

        static Vector3 Axis(float y) => new Vector3(.006f * Mathf.Sin(y * 3.1f + .4f), y, .004f * Mathf.Cos(y * 2.3f));

        static float Gnarl(float y, float a)
        {
            float b = .55f * Mathf.Sin(a * 3 + y * 11) * Mathf.Sin(y * 7 + 1.3f) + .3f * Mathf.Sin(a * 5 - y * 17 + .7f) + .2f * Mathf.Sin(a * 2 + y * 29);
            // Two knots in the lower wood.
            b += 1.6f * Bump(y, a, -.6f, 1.1f) + 1.2f * Bump(y, a, -.02f, 4.2f);
            float calm = y > RunesLow - .04f && y < RunesHigh + .04f ? .3f : 1f;   // smooth under the rune spiral
            return b * calm;
        }

        static float Bump(float y, float a, float y0, float a0)
        {
            float da = Mathf.DeltaAngle(a * Mathf.Rad2Deg, a0 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            return Mathf.Exp(-(da * da) / .12f - (y - y0) * (y - y0) / .0009f);
        }

        static float ShaftRadius(float y) => y < SleeveHigh ? .021f : Mathf.Lerp(.0215f, .0225f, Mathf.InverseLerp(SleeveHigh, CoreTop, y));

        static void Shaft(Mesher m)
        {
            var path = Samples(FerruleTop - .01f, CoreTop, 90, Axis);
            m.Tube(bark, path, (i, a) => { float y = path[i].y; return ShaftRadius(y) * (1 + .1f * Gnarl(y, a)); }, 16, .35f, 1, false, true);
        }

        static void Ferrule(Mesher m)
        {
            var path = Samples(Bottom, FerruleTop + .004f, 6, Axis);
            m.Tube(iron, path, (i, a) => i == 0 ? .021f : .026f, 16, .1f, 2, true, false);
            m.Tube(iron, Samples(-.757f, -.745f, 3, Axis), (i, a) => .0285f, 16, .1f, 2, true, true);
            m.Tube(iron, Samples(-.796f, -.788f, 2, Axis), (i, a) => .0275f, 16, .1f, 2, true, true);
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI / 2 + .4f;
                m.Gem(iron, Axis(-.772f) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .0262f, .0032f, 1);
            }
        }

        // Bronze knotwork sleeve where the hand closes, between two rings.
        static void Sleeve(Mesher m)
        {
            var path = Samples(SleeveLow, SleeveHigh, 24, Axis);
            m.Tube(knot, path, (i, a) => .0245f, 20, SleeveHigh - SleeveLow, 1, false, false);
            foreach (float y in new[] { SleeveLow, SleeveHigh })
            {
                m.Tube(iron, Samples(y - .009f, y + .009f, 3, Axis), (i, a) => i == 1 ? .0285f : .0268f, 20, .1f, 2, true, true);
            }
        }

        // Two rune spirals: one on the smooth wood above the grip, one in the groove between the strands.
        static void Runes(Mesher m)
        {
            m.Ribbon(rune, Axis, RunesLow, RunesHigh, y => .9f + (y - RunesLow) * (Mathf.PI * 2f * .85f / (RunesHigh - RunesLow)),
                y => ShaftRadius(y) * 1.035f + .0009f, .0085f, 40);
            m.Ribbon(rune, Axis, TwistLow + .02f, TwistHigh - .02f, y => Mathf.PI / 3f + (y - TwistLow) * Twist,
                y => .0232f, .0078f, 36, .5f);
        }

        // Leather wrap: a strap wound round the wood.
        static void Wrap(Mesher m)
        {
            var path = Samples(WrapLow, WrapHigh, 22, Axis);
            m.Tube(leather, path, (i, a) =>
            {
                float y = path[i].y;
                float strap = Mathf.Abs(Mathf.Sin(a * .5f + y * 130f));
                return .0255f + .0022f * strap + .0008f * Mathf.Sin(a * 9 + y * 300);
            }, 20, .06f, 1, true, true);
        }

        // Three strands twist up from the core and part into root claws.
        static void Strands(Mesher m)
        {
            for (int j = 0; j < 3; j++)
            {
                float phase = j * Mathf.PI * 2f / 3f;
                var path = Samples(TwistLow - .03f, TwistHigh + .01f, 40, y =>
                {
                    float a = phase + (y - TwistLow) * Twist;
                    float r = Mathf.Lerp(.006f, .0138f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(TwistLow - .03f, TwistLow + .04f, y)));
                    return Axis(y) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                });
                m.Tube(bark, path, (i, a) => .0118f * (1 + .06f * Mathf.Sin(a * 3 + i * .7f)), 10, .3f, 1, true, false);
            }
        }

        static void Claws(Mesher m)
        {
            var rnd = new System.Random(7);
            // Radial distance and height of a claw, base to tip: out around the crystal, then in, flicked out at the tip.
            var shape = new[] { new Vector2(.014f, .525f), new Vector2(.028f, .575f), new Vector2(.046f, .625f), new Vector2(.053f, .675f),
                                new Vector2(.049f, .725f), new Vector2(.039f, .77f), new Vector2(.045f, .805f) };
            for (int j = 0; j < 3; j++)
            {
                float baseAngle = j * Mathf.PI * 2f / 3f + (TwistHigh - TwistLow) * Twist;
                for (int side = -1; side <= 1; side += 2)
                {
                    float spread = side * (.3f + (float)rnd.NextDouble() * .12f);
                    float tall = .9f + (float)rnd.NextDouble() * .2f, wide = .9f + (float)rnd.NextDouble() * .2f;
                    var ctrl = new Vector3[shape.Length];
                    for (int c = 0; c < shape.Length; c++)
                    {
                        float s = c / (shape.Length - 1f);
                        float a = baseAngle + spread * Mathf.SmoothStep(0, 1, s * 2) + s * .35f;
                        float y = .525f + (shape[c].y - .525f) * tall;
                        ctrl[c] = Axis(y) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * shape[c].x * wide;
                    }
                    var path = CatmullRom(ctrl, 4);
                    int n = path.Length;
                    m.Tube(bark, path, (i, a) => Mathf.Lerp(.0105f, .0016f, Mathf.Pow(i / (n - 1f), .8f)) * (1 + .08f * Mathf.Sin(a * 3 + i)), 8, .25f, 1, false, true);
                }
            }
        }

        // ---------- trinkets ----------

        static void Dangles(Mesher m)
        {
            // Feathers on the left, each on a short cord.
            FeatherAt(m, new Vector3(-.026f, .29f, .006f), new Vector3(-.052f, .245f, .012f), new Vector3(-.085f, .07f, .03f), .042f, -.2f);
            FeatherAt(m, new Vector3(-.024f, .284f, -.01f), new Vector3(-.045f, .235f, -.016f), new Vector3(-.06f, .045f, -.008f), .036f, .25f);

            // Charm cord: a turquoise bead and a brass medallion.
            Cord(m, new Vector3(-.018f, .27f, .02f), new Vector3(-.028f, .2f, .034f), new Vector3(-.03f, .158f, .038f));
            m.Gem(bead, new Vector3(-.03f, .165f, .038f), .0072f, 2);
            var disc = new[] { new Vector3(-.031f, .128f, .036f), new Vector3(-.031f, .128f, .041f) };
            m.Tube(brass, disc, (i, a) => .0125f, 16, .05f, 1, true, true);
            Cord(m, new Vector3(-.03f, .158f, .038f), new Vector3(-.031f, .149f, .039f), new Vector3(-.031f, .141f, .039f));

            // Scroll tucked under the wrap on the right.
            var scroll = new[] { new Vector3(.018f, .312f, -.018f), new Vector3(.088f, .292f, -.026f) };
            m.Tube(paper, scroll, (i, a) => .0115f, 14, .08f, 1, true, true);
            m.Tube(leather, new[] { new Vector3(.05f, .3025f, -.022f), new Vector3(.056f, .301f, -.0225f) }, (i, a) => .0124f, 14, .05f, 1, true, true);

            // Pouch on a cord, with a tie at the neck and two beads.
            Cord(m, new Vector3(.024f, .272f, .012f), new Vector3(.04f, .22f, .02f), new Vector3(.044f, .19f, .024f));
            var pouchPath = Samples(.13f, .19f, 16, y => new Vector3(.046f, y, .025f));
            m.Tube(pouch, pouchPath, (i, a) =>
            {
                float s = i / 15f;
                float body = Mathf.Sin(Mathf.Clamp01(s / .78f) * Mathf.PI * .92f + .12f) * .024f;
                float neck = s > .78f ? Mathf.Lerp(.006f, .011f, (s - .78f) / .22f) : body;
                return Mathf.Max(.0025f, s > .78f ? neck : body) * (1 + .07f * Mathf.Sin(a * 5 + s * 9));
            }, 14, .06f, 1, true, true);
            m.Tube(leather, Samples(.177f, .183f, 2, y => new Vector3(.046f, y, .025f)), (i, a) => .0085f, 12, .05f, 1, true, true);
            m.Gem(heartWarm, new Vector3(.056f, .175f, .03f), .0045f, 1);
            m.Gem(brass, new Vector3(.037f, .17f, .033f), .004f, 1);
        }

        static void Cord(Mesher m, Vector3 a, Vector3 b, Vector3 c)
        {
            m.Tube(leather, CatmullRom(new[] { a, b, c }, 5), (i, x) => .0013f, 5, .05f, 1, false, false);
        }

        static void FeatherAt(Mesher m, Vector3 knotOnWrap, Vector3 quill, Vector3 tip, float width, float bend)
        {
            Cord(m, knotOnWrap, Vector3.Lerp(knotOnWrap, quill, .5f) + new Vector3(0, -.005f, 0), quill);
            var mid = Vector3.Lerp(quill, tip, .5f) + Vector3.Cross(tip - quill, Vector3.forward).normalized * bend * .03f;
            var spine = CatmullRom(new[] { quill, mid, tip }, 8);
            m.Strip(feather, spine, width, Vector3.forward);
        }

        static void Chips(Mesher m)
        {
            foreach (var (y, a) in new[] { (-.47f, 1.6f), (-.075f, 1.5f), (-.26f, 0f), (-.26f, Mathf.PI) })
            {
                float r = y > SleeveLow && y < SleeveHigh ? .0255f : ShaftRadius(y) * (1 + .1f * Gnarl(y, a)) + .001f;
                var at = Axis(y) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                m.Diamond(amethyst, at, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), .0065f, .011f);
            }
        }

        // ---------- crystal ----------

        static void Crystal(Mesher m)
        {
            const int sides = 6;
            var low = new Vector3[sides];
            var high = new Vector3[sides];
            var rnd = new System.Random(3);
            for (int k = 0; k < sides; k++)
            {
                float a = k * Mathf.PI * 2 / sides + .2f;
                float r1 = .041f * (.9f + .22f * (float)rnd.NextDouble()), r2 = .038f * (.88f + .2f * (float)rnd.NextDouble());
                low[k] = new Vector3(Mathf.Cos(a) * r1, .652f + .012f * (float)rnd.NextDouble(), Mathf.Sin(a) * r1);
                high[k] = new Vector3(Mathf.Cos(a + .1f) * r2, .785f + .015f * (float)rnd.NextDouble(), Mathf.Sin(a + .1f) * r2);
            }
            var bottom = new Vector3(.002f, .598f, 0);
            var top = new Vector3(.005f, Top, -.004f);
            var inside = new Vector3(0, ForgedCrystal, 0);
            for (int k = 0; k < sides; k++)
            {
                int l = (k + 1) % sides;
                m.Flat(glass, bottom, low[k], low[l], inside);
                m.Flat(glass, low[k], high[k], high[l], inside);
                m.Flat(glass, low[k], high[l], low[l], inside);
                m.Flat(glass, high[k], top, high[l], inside);
            }
            // A warm heart low in the crystal and a violet glow above it.
            m.Gem(heartWarm, new Vector3(0, .668f, 0), .017f, 2);
            m.Gem(heartViolet, new Vector3(.002f, .74f, 0), .021f, 2, new Vector3(1, 1.9f, 1));
        }

        static void Wisps(Transform root)
        {
            var go = new GameObject("Arcane wisps");
            go.transform.SetParent(root, false);
            go.transform.localPosition = CrystalPoint;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.005f, .03f);
            main.startSize = new ParticleSystem.MinMaxCurve(.006f, .016f);
            var colours = new Gradient();
            colours.SetKeys(
                new[] { new GradientColorKey(new Color(.45f, .7f, 1f), 0), new GradientColorKey(new Color(.7f, .45f, 1f), .35f),
                        new GradientColorKey(new Color(1f, .6f, .35f), .7f), new GradientColorKey(new Color(.4f, .95f, 1f), 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            main.startColor = new ParticleSystem.MinMaxGradient(colours) { mode = ParticleSystemGradientMode.RandomColor };
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 60;
            var emission = ps.emission;
            emission.rateOverTime = 16;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .075f;
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(.02f, .07f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            velocity.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var alpha = new Gradient();
            alpha.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                          new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(.8f, .7f), new GradientAlphaKey(0, 1) });
            fade.color = new ParticleSystem.MinMaxGradient(alpha);
            Renderer(go, ParticleSystemRenderMode.Billboard);
        }

        // A few large, faint particles: a soft halo round the crystal.
        static void Glow(Transform root)
        {
            var go = new GameObject("Crystal glow");
            go.transform.SetParent(root, false);
            go.transform.localPosition = CrystalPoint;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0f);
            main.startSize = new ParticleSystem.MinMaxCurve(.17f, .24f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.55f, .45f, 1f, .22f), new Color(.45f, .65f, 1f, .18f));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 8;
            var emission = ps.emission;
            emission.rateOverTime = 5;
            var shape = ps.shape;
            shape.enabled = false;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var alpha = new Gradient();
            alpha.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                          new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .5f), new GradientAlphaKey(0, 1) });
            fade.color = new ParticleSystem.MinMaxGradient(alpha);
            Renderer(go, ParticleSystemRenderMode.Billboard);
        }

        static void Renderer(GameObject go, ParticleSystemRenderMode mode)
        {
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            r.sharedMaterial = wisp;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // ---------- materials ----------

        static void Materials()
        {
            var barkTex = BarkTextures(out var barkNormal);
            var knotTex = KnotTextures(out var knotNormal);
            bark = Mat("Staff bark", Color.white, .2f, 0, barkTex, barkNormal, 1.3f);
            knot = Mat("Staff knotwork", Color.white, .55f, .8f, knotTex, knotNormal, 1.1f);
            iron = Mat("Staff iron", Color.white, .42f, .75f, Tex("StaffIron", 128, 128, false, (u, v) =>
            {
                float n = Fbm(u, v, 6, 6, 4, 11), rust = Fbm(u, v, 4, 4, 3, 12);
                var c = Color.Lerp(new Color(.26f, .25f, .24f), new Color(.42f, .41f, .39f), n);
                return Color.Lerp(c, new Color(.36f, .22f, .13f), Mathf.SmoothStep(.6f, .75f, rust));
            }));
            var leatherTex = Tex("StaffLeather", 256, 256, false, (u, v) =>
            {
                float n = Fbm(u, v, 8, 8, 5, 21), crease = 1 - Mathf.Abs(Fbm(u, v, 5, 5, 3, 22) * 2 - 1);
                var c = new Color(.33f, .19f, .1f) * (.78f + .4f * n);
                c *= 1 - .35f * Mathf.SmoothStep(.85f, .97f, crease);
                c.a = 1;
                return c;
            });
            leather = Mat("Staff leather", Color.white, .3f, 0, leatherTex);
            pouch = Mat("Staff pouch", new Color(.62f, .56f, .5f), .24f, 0, leatherTex);
            paper = Mat("Staff scroll", Color.white, .1f, 0, Tex("StaffParchment", 128, 128, false, (u, v) =>
            {
                float n = Fbm(u, v, 4, 4, 4, 31), edge = Mathf.Min(v, 1 - v);
                var c = new Color(.86f, .77f, .57f) * (.84f + .25f * n);
                c *= Mathf.Lerp(.62f, 1f, Mathf.SmoothStep(0, .12f, edge));
                c.a = 1;
                return c;
            }));
            rune = Mat("Staff runes", Color.white, .3f, 0, RuneTexture(), null, 1, 1);
            rune.EnableKeyword("_EMISSION");
            rune.SetTexture("_EmissionMap", rune.mainTexture);
            rune.SetColor("_EmissionColor", Color.white * 2.2f);
            rune.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            feather = Mat("Staff feather", Color.white, .12f, 0, FeatherTexture(), null, 1, 1);
            brass = AssetDatabase.LoadAssetAtPath<Material>(TeamBrass) ?? Mat("Staff brass", new Color(.75f, .55f, .25f), .6f, .85f, null);
            bead = Mat("Staff turquoise", new Color(.16f, .72f, .72f), .85f, 0, null);
            amethyst = Glowing(Mat("Staff amethyst", new Color(.68f, .5f, 1f), .92f, .1f, null), new Color(.2f, .09f, .38f));
            glass = Mat("Staff crystal glass", new Color(.62f, .7f, 1f, .4f), .96f, 0, null, null, 1, 3);
            Glowing(glass, new Color(.1f, .12f, .38f));
            // StaffCaster flares the first material named MageCrystal*: the warm heart.
            heartWarm = Glowing(Mat("MageCrystal Heart", new Color(1f, .86f, .62f), .8f, 0, null), new Color(1.5f, .78f, .36f));
            heartViolet = Glowing(Mat("Staff crystal violet", new Color(.74f, .56f, 1f), .8f, 0, null), new Color(.6f, .38f, 1.3f));
        }

        static void WispMaterial()
        {
            string wispPath = Out + "Staff wisp.mat";
            wisp = AssetDatabase.LoadAssetAtPath<Material>(wispPath);
            var additive = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Particles/Standard Unlit");
            if (!wisp) { wisp = new Material(additive); AssetDatabase.CreateAsset(wisp, wispPath); }
            wisp.shader = additive;
            wisp.mainTexture = Tex("StaffWispDot", 64, 64, false, (u, v) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(.5f, .5f)) * 2;
                float a = Mathf.Pow(Mathf.Clamp01(1 - d), 2.2f);
                return new Color(1, 1, 1, a);
            }, alpha: true, clamp: true);
            if (wisp.HasProperty("_TintColor")) wisp.SetColor("_TintColor", new Color(.5f, .5f, .5f, .5f));
            EditorUtility.SetDirty(wisp);
        }

        static Material Mat(string name, Color color, float gloss, float metal, Texture2D albedo, Texture2D normal = null, float bump = 1, int mode = 0)
        {
            string path = Out + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = Shader.Find("Standard");
            mat.color = color;
            mat.mainTexture = albedo;
            mat.SetFloat("_Glossiness", gloss);
            mat.SetFloat("_Metallic", metal);
            if (normal)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", bump);
                mat.EnableKeyword("_NORMALMAP");
            }
            else { mat.SetTexture("_BumpMap", null); mat.DisableKeyword("_NORMALMAP"); }
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
            Mode(mat, mode);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material Glowing(Material mat, Color emission)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // The Standard shader's rendering modes, set the way its inspector sets them: 0 opaque, 1 cutout, 3 transparent.
        static void Mode(Material m, int mode)
        {
            m.SetFloat("_Mode", mode);
            m.DisableKeyword("_ALPHATEST_ON"); m.DisableKeyword("_ALPHABLEND_ON"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            switch (mode)
            {
                case 1:
                    m.SetOverrideTag("RenderType", "TransparentCutout");
                    m.SetInt("_SrcBlend", (int)BlendMode.One); m.SetInt("_DstBlend", (int)BlendMode.Zero); m.SetInt("_ZWrite", 1);
                    m.SetFloat("_Cutoff", .5f);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.renderQueue = (int)RenderQueue.AlphaTest;
                    break;
                case 3:
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetInt("_SrcBlend", (int)BlendMode.One); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite", 0);
                    m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                    m.renderQueue = (int)RenderQueue.Transparent;
                    break;
                default:
                    m.SetOverrideTag("RenderType", "");
                    m.SetInt("_SrcBlend", (int)BlendMode.One); m.SetInt("_DstBlend", (int)BlendMode.Zero); m.SetInt("_ZWrite", 1);
                    m.renderQueue = -1;
                    break;
            }
        }

        // ---------- textures ----------

        static Texture2D BarkTextures(out Texture2D normal)
        {
            const int w = 512, h = 512;
            var height = new float[w * h];
            var albedo = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w, v = y / (float)h;
                    // fBm clusters round .5, so stretch it before use.
                    float grain = Mathf.Clamp01((Fbm(u, v, 28, 3, 5, 1) - .5f) * 2.6f + .5f);      // long fibres along the staff
                    float blotch = Mathf.Clamp01((Fbm(u, v, 4, 2, 3, 3) - .5f) * 2.2f + .5f);
                    // Furrows: thin bands where a second noise crosses its middle value.
                    float crack = 1 - Mathf.SmoothStep(0, .022f, Mathf.Abs(Fbm(u, v, 14, 2, 4, 2) - .5f));
                    float hgt = grain * .65f + blotch * .35f - .6f * crack;
                    height[y * w + x] = hgt;
                    var c = Color.Lerp(new Color(.2f, .125f, .075f), new Color(.5f, .35f, .22f), Mathf.Clamp01(grain * .7f + blotch * .3f));
                    c = Color.Lerp(c, new Color(.07f, .045f, .03f), crack * .85f);
                    c.a = 1;
                    albedo[y * w + x] = c;
                }
            normal = Normal("StaffBarkNormal", height, w, h, 5f);
            return Save("StaffBark", albedo, w, h, false, false, false);
        }

        // Bronze interlace: two strands weaving over and under, three repeats round the sleeve.
        static Texture2D KnotTextures(out Texture2D normal)
        {
            const int w = 256, h = 512;
            var height = new float[w * h];
            var albedo = new Color[w * h];
            const float half = .13f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w * 3f, v = y / (float)h * 3f;
                    float cu = u - Mathf.Floor(u), cv = v - Mathf.Floor(v);
                    float s1 = .5f + .32f * Mathf.Sin(cv * Mathf.PI * 2), s2 = .5f - .32f * Mathf.Sin(cv * Mathf.PI * 2);
                    float d1 = Mathf.Abs(cu - s1), d2 = Mathf.Abs(cu - s2);
                    bool firstOver = Mathf.Repeat(cv + .25f, 1) < .5f;
                    float h1 = d1 < half ? Mathf.Sqrt(1 - (d1 / half) * (d1 / half)) : 0;
                    float h2 = d2 < half ? Mathf.Sqrt(1 - (d2 / half) * (d2 / half)) : 0;
                    // The strand underneath dips where the other crosses it.
                    if (firstOver) h2 *= h1 > 0 ? .25f : 1; else h1 *= h2 > 0 ? .25f : 1;
                    float strand = Mathf.Max(h1, h2);
                    // Edge borders of each cell column.
                    float border = Mathf.Min(cu, 1 - cu) < .035f ? .55f : 0;
                    float hgt = Mathf.Max(strand, border) + .05f * Fbm(x / (float)w, y / (float)h, 16, 32, 3, 5);
                    height[y * w + x] = hgt;
                    var c = Color.Lerp(new Color(.1f, .075f, .05f), new Color(.62f, .47f, .25f), Mathf.Clamp01(hgt * 1.1f));
                    c.a = 1;
                    albedo[y * w + x] = c;
                }
            normal = Normal("StaffKnotNormal", height, w, h, 7f);
            return Save("StaffKnot", albedo, w, h, false, false, false);
        }

        // A strip of runes along U, one 64 px square glyph per cell: four gold, four cyan, repeated.
        static Texture2D RuneTexture()
        {
            const int cell = 64, glyphs = 16, w = cell * glyphs, h = cell;
            var px = new Color[w * h];
            var gold = new Color(1f, .74f, .3f);
            var cyan = new Color(.38f, .95f, 1f);
            var rnd = new System.Random(5);
            for (int g = 0; g < glyphs; g++)
            {
                var colour = (g / 4) % 2 == 0 ? gold : cyan;
                var strokes = new List<(Vector2, Vector2)>();
                Func<int, int, Vector2> P = (cx, cy) => new Vector2(14 + cx * 18, 10 + cy * 14.6f);
                // Futhark-like: a full stem with diagonal twigs leaving it (never a dot or a letter-like box).
                int stem = rnd.Next(3);
                strokes.Add((P(stem, 0), P(stem, 3)));
                int twigs = 1 + rnd.Next(3);
                for (int s = 0; s < twigs; s++)
                {
                    int row = rnd.Next(4);
                    int dx = stem == 0 ? 1 : stem == 2 ? -1 : (rnd.Next(2) == 0 ? -1 : 1);
                    int dy = row == 0 ? 1 : row == 3 ? -1 : (rnd.Next(2) == 0 ? -1 : 1);
                    var end = P(stem + dx, row + dy);
                    strokes.Add((P(stem, row), end));
                    if (rnd.Next(3) == 0 && row + 2 * dy >= 0 && row + 2 * dy <= 3) strokes.Add((end, P(stem, row + 2 * dy)));   // a closed bow, like ᚱ or ᛒ
                }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < cell; x++)
                    {
                        var p = new Vector2(x + .5f, y + .5f);
                        float d = float.MaxValue;
                        foreach (var (a, b) in strokes) d = Mathf.Min(d, Segment(p, a, b));
                        float alpha = Mathf.Clamp01((3.4f - d) / 1.6f + .5f);
                        var c = colour; c.a = alpha;
                        px[y * w + g * cell + x] = c;
                    }
            }
            return Save("StaffRunes", px, w, h, false, true, false);
        }

        static Texture2D FeatherTexture()
        {
            const int w = 128, h = 512;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (w - 1f), v = y / (h - 1f);
                    float off = Mathf.Abs(u - .5f);
                    float vane = v < .12f ? 0 : .46f * Mathf.Pow(Mathf.Sin(Mathf.Clamp01((v - .12f) / .9f) * Mathf.PI), .55f);
                    if (u < .5f) vane *= .78f;
                    vane *= 1 - .14f * Fbm(v, u < .5f ? 0 : .5f, 24, 1, 3, 41);
                    bool shaft = off < .014f && v < .97f;
                    bool inside = off < vane;
                    var c = Color.Lerp(new Color(.64f, .6f, .54f), new Color(.17f, .15f, .14f), Mathf.SmoothStep(.25f, .95f, v));
                    c *= .85f + .15f * Mathf.Sin(v * 19f);                                // soft bars
                    float barb = Mathf.Repeat(v * 60f + off * 9f, 1f);
                    if (barb < .16f) c *= .72f;
                    if (shaft) c = new Color(.86f, .82f, .74f);
                    c.a = shaft || inside ? 1 : 0;
                    px[y * w + x] = c;
                }
            return Save("StaffFeather", px, w, h, false, true, true);
        }

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0 : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        static Texture2D Tex(string name, int w, int h, bool linear, Func<float, float, Color> f, bool alpha = false, bool clamp = false)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = f(x / (float)w, y / (float)h);
            return Save(name, px, w, h, linear, alpha, clamp);
        }

        static Texture2D Normal(string name, float[] height, int w, int h, float strength)
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float l = height[y * w + (x + w - 1) % w], r = height[y * w + (x + 1) % w];
                    float d = height[((y + h - 1) % h) * w + x], u = height[((y + 1) % h) * w + x];
                    var n = new Vector3((l - r) * strength, (d - u) * strength, 1).normalized;
                    px[y * w + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
            var tex = Save(name, px, w, h, true, false, false, true);
            return tex;
        }

        static Texture2D Save(string name, Color[] px, int w, int h, bool linear, bool alpha, bool clamp, bool normalMap = false)
        {
            string path = Out + name + ".png";
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !linear;
            importer.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = alpha;
            importer.mipmapEnabled = true;
            importer.mipMapsPreserveCoverage = alpha;
            importer.alphaTestReferenceValue = .5f;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Value noise that repeats every (px, py) cells over u, v in [0, 1): seamless round the staff and along it.
        static float Fbm(float u, float v, int px, int py, int octaves, int seed)
        {
            float sum = 0, amp = .5f, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                int f = 1 << o;
                sum += amp * Noise(u * px * f, v * py * f, px * f, py * f, seed + o * 17);
                norm += amp; amp *= .5f;
            }
            return sum / norm;
        }

        static float Noise(float x, float y, int px, int py, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(x0, y0, px, py, seed), b = Hash(x0 + 1, y0, px, py, seed);
            float c = Hash(x0, y0 + 1, px, py, seed), d = Hash(x0 + 1, y0 + 1, px, py, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Hash(int x, int y, int px, int py, int seed)
        {
            x = ((x % px) + px) % px; y = ((y % py) + py) % py;
            unchecked
            {
                uint hsh = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                hsh = (hsh ^ (hsh >> 13)) * 1274126177u;
                hsh ^= hsh >> 16;
                return (hsh & 0xffffff) / 16777215f;
            }
        }

        // ---------- paths ----------

        static Vector3[] Samples(float y0, float y1, int count, Func<float, Vector3> at)
        {
            var p = new Vector3[count];
            for (int i = 0; i < count; i++) p[i] = at(Mathf.Lerp(y0, y1, i / (count - 1f)));
            return p;
        }

        static Vector3[] CatmullRom(Vector3[] ctrl, int per)
        {
            var list = new List<Vector3>();
            for (int i = 0; i < ctrl.Length - 1; i++)
            {
                Vector3 p0 = ctrl[Mathf.Max(0, i - 1)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(ctrl.Length - 1, i + 2)];
                for (int s = 0; s < per; s++)
                {
                    float t = s / (float)per, t2 = t * t, t3 = t2 * t;
                    list.Add(.5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3));
                }
            }
            list.Add(ctrl[ctrl.Length - 1]);
            return list.ToArray();
        }

        // ---------- mesh builder: smooth tubes, ribbons and strips, plus flat facets ----------

        sealed class Mesher
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly Dictionary<Material, List<int>> subs = new Dictionary<Material, List<int>>();
            readonly List<Material> order = new List<Material>();

            List<int> Sub(Material m)
            {
                if (!subs.TryGetValue(m, out var list)) { list = new List<int>(); subs[m] = list; order.Add(m); }
                return list;
            }

            int Vertex(Vector3 p, Vector3 normal, Vector2 t) { v.Add(p); n.Add(normal); uv.Add(t); return v.Count - 1; }

            // Unity's front face is the side cross(b - a, c - a) points to: wind each triangle to face `outward`.
            void Tri(List<int> list, int a, int b, int c, Vector3 outward)
            {
                if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), outward) < 0) { var t = b; b = c; c = t; }
                list.Add(a); list.Add(b); list.Add(c);
            }

            // A tube along `path` with radius r(ring, angle); parallel-transport frames, normals from the surface.
            public void Tube(Material m, Vector3[] path, Func<int, float, float> r, int sides, float vTile, float uRepeat, bool capStart, bool capEnd)
            {
                int count = path.Length;
                var tangents = new Vector3[count];
                for (int i = 0; i < count; i++) tangents[i] = (path[Mathf.Min(count - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;
                var normal = Vector3.Cross(tangents[0], Mathf.Abs(tangents[0].y) > .9f ? Vector3.right : Vector3.up).normalized;
                if (Mathf.Abs(tangents[0].y) > .9f) normal = Vector3.Cross(Vector3.forward, tangents[0]).normalized;
                var ring = new Vector3[count, sides];
                var along = new float[count];
                for (int i = 0; i < count; i++)
                {
                    if (i > 0)
                    {
                        normal = Vector3.ProjectOnPlane(normal, tangents[i]).normalized;
                        along[i] = along[i - 1] + Vector3.Distance(path[i], path[i - 1]);
                    }
                    var binormal = Vector3.Cross(tangents[i], normal);
                    for (int k = 0; k < sides; k++)
                    {
                        float a = k * Mathf.PI * 2 / sides;
                        // Angle measured in world XZ for vertical tubes, so gnarl and rune phases agree with Axis().
                        var dir = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
                        float world = Mathf.Atan2(dir.z, dir.x);
                        ring[i, k] = path[i] + dir * r(i, world);
                    }
                }
                var list = Sub(m);
                int start = v.Count;
                for (int i = 0; i < count; i++)
                    for (int k = 0; k <= sides; k++)
                    {
                        int kk = k % sides;
                        var du = ring[i, (kk + 1) % sides] - ring[i, (kk + sides - 1) % sides];
                        var dv = ring[Mathf.Min(count - 1, i + 1), kk] - ring[Mathf.Max(0, i - 1), kk];
                        var nn = Vector3.Cross(dv, du).normalized;
                        if (Vector3.Dot(nn, ring[i, kk] - path[i]) < 0) nn = -nn;
                        Vertex(ring[i, kk], nn, new Vector2(k / (float)sides * uRepeat, along[i] / vTile));
                    }
                for (int i = 0; i < count - 1; i++)
                    for (int k = 0; k < sides; k++)
                    {
                        int a = start + i * (sides + 1) + k, b = a + sides + 1;
                        var outward = n[a] + n[b + 1];
                        Tri(list, a, b, b + 1, outward);
                        Tri(list, a, b + 1, a + 1, outward);
                    }
                if (capStart) Cap(list, ring, 0, sides, path[0], -tangents[0]);
                if (capEnd) Cap(list, ring, count - 1, sides, path[count - 1], tangents[count - 1]);
            }

            void Cap(List<int> list, Vector3[,] ring, int i, int sides, Vector3 centre, Vector3 outward)
            {
                int c = Vertex(centre, outward, new Vector2(.5f, .5f));
                int first = v.Count;
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Mathf.PI * 2 / sides;
                    Vertex(ring[i, k], outward, new Vector2(.5f + .5f * Mathf.Cos(a), .5f + .5f * Mathf.Sin(a)));
                }
                for (int k = 0; k < sides; k++) Tri(list, c, first + k, first + (k + 1) % sides, outward);
            }

            // A band wound round the axis: angle(y) and radius(y), `halfWidth` in metres across, glyphs along U.
            public void Ribbon(Material m, Func<float, Vector3> axis, float y0, float y1, Func<float, float> angle, Func<float, float> radius,
                               float halfWidth, int rings, float uOffset = 0)
            {
                const int across = 4;
                var list = Sub(m);
                int start = v.Count;
                float along = 0;
                Vector3 last = Vector3.zero;
                for (int i = 0; i < rings; i++)
                {
                    float y = Mathf.Lerp(y0, y1, i / (rings - 1f));
                    float a = angle(y), rr = radius(y);
                    var centre = axis(y);
                    var mid = centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rr;
                    if (i > 0) along += Vector3.Distance(mid, last);
                    last = mid;
                    float span = halfWidth / rr;   // angle subtended by half the band
                    for (int j = 0; j <= across; j++)
                    {
                        float s = j / (float)across;
                        float aa = a + Mathf.Lerp(-span, span, s);
                        var dir = new Vector3(Mathf.Cos(aa), 0, Mathf.Sin(aa));
                        // A glyph is square: one texture (16 glyphs) spans 16 band widths.
                        Vertex(centre + dir * rr, dir, new Vector2(uOffset + along / (16 * 2 * halfWidth), s));
                    }
                }
                for (int i = 0; i < rings - 1; i++)
                    for (int j = 0; j < across; j++)
                    {
                        int a = start + i * (across + 1) + j, b = a + across + 1;
                        var outward = n[a];
                        Tri(list, a, b, b + 1, outward);
                        Tri(list, a, b + 1, a + 1, outward);
                    }
            }

            // A two-sided strip along a spine (a feather): U across, V along; the texture's alpha cuts its shape.
            public void Strip(Material m, Vector3[] spine, float width, Vector3 facing)
            {
                var list = Sub(m);
                for (int side = 0; side < 2; side++)
                {
                    int start = v.Count;
                    float sign = side == 0 ? 1 : -1;
                    for (int i = 0; i < spine.Length; i++)
                    {
                        var t = (spine[Mathf.Min(spine.Length - 1, i + 1)] - spine[Mathf.Max(0, i - 1)]).normalized;
                        var across = Vector3.Cross(t, facing).normalized;
                        var normal = Vector3.Cross(across, t).normalized * sign;
                        float s = i / (spine.Length - 1f);
                        Vertex(spine[i] - across * width * .5f + normal * .0004f, normal, new Vector2(0, s));
                        Vertex(spine[i] + across * width * .5f + normal * .0004f, normal, new Vector2(1, s));
                    }
                    for (int i = 0; i < spine.Length - 1; i++)
                    {
                        int a = start + i * 2;
                        var outward = n[a];
                        Tri(list, a, a + 2, a + 3, outward);
                        Tri(list, a, a + 3, a + 1, outward);
                    }
                }
            }

            // Flat-shaded facet facing away from `inside`.
            public void Flat(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(normal, (a + b + c) / 3 - inside) < 0) normal = -normal;
                var list = Sub(m);
                int i0 = Vertex(a, normal, new Vector2(0, 0)), i1 = Vertex(b, normal, new Vector2(1, 0)), i2 = Vertex(c, normal, new Vector2(.5f, 1));
                Tri(list, i0, i1, i2, normal);
            }

            // Pointed gem chip: a stretched octahedron set into the surface, pointing along the staff.
            public void Diamond(Material m, Vector3 at, Vector3 outward, float wide, float tall)
            {
                var side = Vector3.Cross(Vector3.up, outward).normalized;
                Vector3 top = at + Vector3.up * tall, bottom = at - Vector3.up * tall, front = at + outward * wide * .8f;
                Vector3 left = at - side * wide, right = at + side * wide, back = at - outward * wide * .3f;
                foreach (var tip in new[] { top, bottom })
                {
                    Flat(m, tip, left, front, at);
                    Flat(m, tip, front, right, at);
                    Flat(m, tip, right, back, at);
                    Flat(m, tip, back, left, at);
                }
            }

            // Smooth icosphere, optionally stretched.
            public void Gem(Material m, Vector3 centre, float radius, int subdivisions, Vector3? stretch = null)
            {
                var scale = stretch ?? Vector3.one;
                float p = (1 + Mathf.Sqrt(5)) / 2;
                var pts = new List<Vector3>
                {
                    new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                    new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                    new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
                };
                var faces = new List<int[]>
                {
                    new[]{0,11,5}, new[]{0,5,1}, new[]{0,1,7}, new[]{0,7,10}, new[]{0,10,11}, new[]{1,5,9}, new[]{5,11,4}, new[]{11,10,2}, new[]{10,7,6}, new[]{7,1,8},
                    new[]{3,9,4}, new[]{3,4,2}, new[]{3,2,6}, new[]{3,6,8}, new[]{3,8,9}, new[]{4,9,5}, new[]{2,4,11}, new[]{6,2,10}, new[]{8,6,7}, new[]{9,8,1},
                };
                for (int s = 0; s < subdivisions; s++)
                {
                    var next = new List<int[]>();
                    var cache = new Dictionary<long, int>();
                    Func<int, int, int> mid = (a, b) =>
                    {
                        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                        if (cache.TryGetValue(key, out int idx)) return idx;
                        pts.Add((pts[a] + pts[b]) * .5f);
                        return cache[key] = pts.Count - 1;
                    };
                    foreach (var f in faces)
                    {
                        int a = mid(f[0], f[1]), b = mid(f[1], f[2]), c = mid(f[2], f[0]);
                        next.Add(new[] { f[0], a, c }); next.Add(new[] { f[1], b, a }); next.Add(new[] { f[2], c, b }); next.Add(new[] { a, b, c });
                    }
                    faces = next;
                }
                var list = Sub(m);
                int start = v.Count;
                foreach (var q in pts)
                {
                    var unit = q.normalized;
                    var pos = Vector3.Scale(unit, scale) * radius;
                    var normal = new Vector3(unit.x / scale.x, unit.y / scale.y, unit.z / scale.z).normalized;
                    Vertex(centre + pos, normal, new Vector2(Mathf.Atan2(unit.z, unit.x) / (2 * Mathf.PI) + .5f, unit.y * .5f + .5f));
                }
                foreach (var f in faces) Tri(list, start + f[0], start + f[1], start + f[2], v[start + f[0]] - centre);
            }

            public Material[] Materials() => order.ToArray();

            public Mesh Save(string path, string name)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool fresh = !mesh;
                if (fresh) mesh = new Mesh();
                mesh.Clear();
                mesh.name = name;
                mesh.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
                mesh.subMeshCount = order.Count;
                for (int i = 0; i < order.Count; i++) mesh.SetTriangles(subs[order[i]], i);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                if (fresh) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
                return mesh;
            }
        }
    }
}
