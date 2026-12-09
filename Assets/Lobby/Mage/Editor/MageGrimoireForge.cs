using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.LobbyEditor
{
    // The owner's Meshy spellbook (image to 3D) as the mage's grimoire (Lobby.Mage.Grimoire). The model is one
    // open book; this lightens it, turns it into the grimoire's frame and cuts it on the spine into the two halves
    // the grimoire turns to open and close the book. Saved as Resources/LobbyMage/Grimoire.prefab, which the
    // grimoire uses instead of its box book; made automatically when it is missing and the model is in
    // Assets/Lobby/Mage/MeshyGrimoire. The model (145 MB) is only needed to build: it is not kept in the project
    // (GitHub refuses files over 100 MB), so copy it back there to build again.
    //
    // The grimoire's frame: the spine along +Y, the pages facing +Z (the reader), the halves to -X and +X, the back
    // of the covers at z = -Cover (it lies on the palm). "Left half" and "Right half" turn on Y about their origin,
    // here on the spine at the level of the pages, so closed, the pages of the two halves meet.
    // Meshy filled the back of the book with blurred pages: faces turned away from the reader take leather instead.
    [InitializeOnLoad]
    public static class MageGrimoireForge
    {
        const string ModelDir = "Assets/Lobby/Mage/MeshyGrimoire/";
        const string Model = ModelDir + "MeshyGrimoire.fbx";
        const string Out = "Assets/Lobby/Mage/Grimoire/";
        public const string PrefabPath = "Assets/Lobby/Mage/Resources/LobbyMage/Grimoire.prefab";
        const int TargetTriangles = 110000;    // the model has ~2.4M; held close to the eyes, but VR wants far fewer
        const float Crease = 60f;              // smooth normals across faces closer than this; the page edges stay sharp
        // Raised when the build changes: the editor builds again on its next load if the model is in the project.
        const int Version = 2;
        const string VersionKey = "BladeTrail.MageGrimoireForge.Version";
        const float Width = .30f;              // open, edge to edge with the clasps (the box book: .33)
        const float CoverBack = -.007f;        // Grimoire.Cover: the palm is at the root's z = -Cover
        const float RunesSize = .1f, RunesRoll = 15f;
        static readonly Color Leather = new Color(.24f, .1f, .3f);   // Grimoire.leather

        static MageGrimoireForge()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(Model)) return;
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) || EditorPrefs.GetInt(VersionKey) != Version) Build();
            };
        }

        [MenuItem("Tools/Blade Trail/Mage/Build Grimoire From Meshy")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Mage] Stop Play mode first."); return; }
            if (!(AssetImporter.GetAtPath(Model) is ModelImporter mi))
            {
                Debug.LogWarning("[Mage] " + Model + " is missing: copy the Meshy spellbook FBX there to build the grimoire.");
                return;
            }
            if (!mi.isReadable || mi.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                mi.isReadable = true;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.SaveAndReimport();
            }
            Mesh source = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Model))
                if (o is Mesh m && (!source || m.vertexCount > source.vertexCount)) source = m;
            if (!source) { Debug.LogWarning("[Mage] No mesh in " + Model + "."); return; }

            if (!Lighter(source, out var p, out var n, out var t, out var uv, out var tris, out string lod)) return;
            Frame(p, n, t, out float pageLevel, out float runesX, out float runesZ, out float runesY);
            SmoothNormals(p, n, tris);
            t.Clear();   // made again for the new normals (Half)

            // Cut on the spine; the faces turned away from the reader on the back of the book take the leather.
            float back = CoverBack + (pageLevel - CoverBack) * .5f;
            var parts = new[] { new[] { new List<int>(), new List<int>() }, new[] { new List<int>(), new List<int>() } };
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                int side = p[a].x + p[b].x + p[c].x < 0 ? 0 : 1;
                bool leather = n[a].z + n[b].z + n[c].z < -1.5f && (p[a].z + p[b].z + p[c].z) / 3 < back;
                var list = parts[side][leather ? 1 : 0];
                list.Add(a); list.Add(b); list.Add(c);
            }

            Directory.CreateDirectory(Out);
            Tune(Out + "Grimoire_BaseColor.png", false, true);
            Tune(Out + "Grimoire_Normal.png", true, false);
            Tune(Out + "Grimoire_MetallicSmoothness.png", false, false);
            var materials = new[] { PagesMaterial(), LeatherMaterial() };
            var pivot = new Vector3(0, 0, pageLevel);
            var left = Save(Half(parts[0], p, n, t, uv, pivot, "Grimoire left half"), Out + "Grimoire left half.asset");
            var right = Save(Half(parts[1], p, n, t, uv, pivot, "Grimoire right half"), Out + "Grimoire right half.asset");

            var root = new GameObject("Grimoire");
            Place(root.transform, "Left half", -1, left, materials, pivot, runesX, runesY, runesZ);
            Place(root.transform, "Right half", 1, right, materials, pivot, runesX, runesY, runesZ);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            EditorPrefs.SetInt(VersionKey, Version);
            Debug.Log("[Mage] Grimoire from the Meshy spellbook: " + source.triangles.Length / 3 + " triangles -> " + tris.Length / 3 +
                      " (" + lod + "); left " + left.triangles.Length / 3 + ", right " + right.triangles.Length / 3 +
                      " (leather " + (parts[0][1].Count + parts[1][1].Count) / 3 + "); pages at z " + pageLevel.ToString("0.000") +
                      ". Saved " + PrefabPath + ".");
        }

        // ---------- the model ----------

        // Unity's mesh LOD generator, keeping the first level at or under TargetTriangles.
        static bool Lighter(Mesh source, out List<Vector3> p, out List<Vector3> n, out List<Vector4> t, out List<Vector2> u,
            out int[] tris, out string lod)
        {
            p = new List<Vector3>(); n = new List<Vector3>(); t = new List<Vector4>(); u = new List<Vector2>();
            tris = null; lod = "";
            var work = UnityEngine.Object.Instantiate(source);
            try { MeshLodUtility.GenerateMeshLods(work, 10); }
            catch (Exception e) { Debug.LogWarning("[Mage] Mesh LOD generation failed, using the full model: " + e.Message); }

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
            if (tris == null) { Debug.LogWarning("[Mage] Could not read the model's triangles."); UnityEngine.Object.DestroyImmediate(work); return false; }

            // Keep only the vertices this level uses.
            var pos = work.vertices; var nrm = work.normals; var tan = work.tangents; var uv = work.uv;
            var remap = new int[pos.Length];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            for (int i = 0; i < tris.Length; i++)
            {
                int k = tris[i];
                if (k < 0 || k >= pos.Length) { Debug.LogWarning("[Mage] Model index out of range."); UnityEngine.Object.DestroyImmediate(work); return false; }
                if (remap[k] < 0)
                {
                    remap[k] = p.Count;
                    p.Add(pos[k]);
                    n.Add(nrm.Length == pos.Length ? nrm[k] : Vector3.up);
                    if (tan.Length == pos.Length) t.Add(tan[k]);
                    u.Add(uv.Length == pos.Length ? uv[k] : Vector2.zero);
                }
                tris[i] = remap[k];
            }
            UnityEngine.Object.DestroyImmediate(work);
            lod = "LOD " + level + " of " + levels + ", " + p.Count + " vertices";
            return true;
        }

        // Into the grimoire's frame. The book's thinnest axis is through the covers and the longest across the open
        // book. The pages are on the side hollowed along the spine (the gutter; the back is flat) and the page tops
        // at the end away from the bookmark ribbons, which hang narrow past the bottom edge.
        static void Frame(List<Vector3> p, List<Vector3> n, List<Vector4> t, out float pageLevel, out float runesX, out float runesZ, out float runesY)
        {
            var b = BoundsOf(p);
            var size = b.size;
            int thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            int a1 = (thin + 1) % 3, a2 = (thin + 2) % 3;
            int across = size[a1] >= size[a2] ? a1 : a2, spine = across == a1 ? a2 : a1;
            var c = b.center;
            float hw = size[across] / 2, hs = size[spine] / 2;

            float Recess(float sign)
            {
                var near = new List<float>(); var mid = new List<float>();
                foreach (var q in p)
                {
                    float x = Mathf.Abs(q[across] - c[across]) / hw, h = sign * (q[thin] - c[thin]);
                    if (x < .03f) near.Add(h); else if (x > .3f && x < .5f) mid.Add(h);
                }
                return Quantile(mid, .98f) - Quantile(near, .98f);
            }
            float pageSign = Recess(1) >= Recess(-1) ? 1 : -1;

            float Spread(float sign)
            {
                var xs = new List<float>();
                foreach (var q in p) if (sign * (q[spine] - c[spine]) > hs * .94f) xs.Add(q[across]);
                if (xs.Count < 2) return 0;
                float mean = 0; foreach (var x in xs) mean += x; mean /= xs.Count;
                float v = 0; foreach (var x in xs) v += (x - mean) * (x - mean);
                return Mathf.Sqrt(v / xs.Count);
            }
            float topSign = Spread(1) >= Spread(-1) ? 1 : -1;

            var forward = Vector3.zero; forward[thin] = pageSign;
            var up = Vector3.zero; up[spine] = topSign;
            var turn = Quaternion.Inverse(Quaternion.LookRotation(forward, up));
            float scale = Width / size[across];
            for (int i = 0; i < p.Count; i++) p[i] = turn * (p[i] - c) * scale;
            for (int i = 0; i < n.Count; i++) n[i] = turn * n[i];
            for (int i = 0; i < t.Count; i++) { var d = turn * (Vector3)t[i]; t[i] = new Vector4(d.x, d.y, d.z, t[i].w); }

            // The page block (inside the clasps and the ribbons) centred on the spine's middle; the back on the palm.
            float half = Width / 2;
            var ys = new List<float>(); float zmin = float.MaxValue;
            foreach (var q in p)
            {
                zmin = Mathf.Min(zmin, q.z);
                float x = Mathf.Abs(q.x) / half;
                if (x > .2f && x < .6f) ys.Add(q.y);
            }
            var shift = new Vector3(0, -(Quantile(ys, .005f) + Quantile(ys, .995f)) / 2, CoverBack - zmin);
            for (int i = 0; i < p.Count; i++) p[i] += shift;

            float height = Quantile(ys, .995f) - Quantile(ys, .005f);
            var level = new List<float>(); var centre = new List<float>();
            runesX = .48f * half;
            foreach (var q in p)
            {
                float x = Mathf.Abs(q.x) / half;
                if (x > .2f && x < .6f && Mathf.Abs(q.y) < .3f * height / 2) level.Add(q.z);
                if (Mathf.Abs(Mathf.Abs(q.x) - runesX) < .015f && Mathf.Abs(q.y) < .015f) centre.Add(q.z);
            }
            pageLevel = Quantile(level, .98f);
            runesZ = (centre.Count > 0 ? Quantile(centre, .98f) : pageLevel) + .0015f;
            runesY = 0;
        }

        // The model's own normals follow its finest bumps (the embossed writing, under a millimetre); on the far
        // fewer triangles left after lightening they shade as crumpled paper. Instead: the area-weighted normals of
        // the faces at each point (split vertices on UV seams share it) that turn less than Crease from the faces of
        // the vertex itself, so the pages are smooth and the edges of pages and covers stay sharp.
        static void SmoothNormals(List<Vector3> p, List<Vector3> n, int[] tris)
        {
            int faces = tris.Length / 3;
            var face = new Vector3[faces];
            double agree = 0;
            for (int f = 0; f < faces; f++)
            {
                int a = tris[3 * f], b = tris[3 * f + 1], c = tris[3 * f + 2];
                face[f] = Vector3.Cross(p[b] - p[a], p[c] - p[a]);   // its length is twice the area
                agree += Vector3.Dot(face[f], n[a] + n[b] + n[c]);
            }
            if (agree < 0) for (int f = 0; f < faces; f++) face[f] = -face[f];   // wound the other way

            var own = new List<int>[p.Count];
            var atPoint = new Dictionary<Vector3Int, List<int>>();
            for (int f = 0; f < faces; f++)
                for (int k = 0; k < 3; k++)
                {
                    int v = tris[3 * f + k];
                    (own[v] ??= new List<int>()).Add(f);
                    var key = Vector3Int.RoundToInt(p[v] * 1e5f);
                    if (!atPoint.TryGetValue(key, out var list)) atPoint[key] = list = new List<int>();
                    list.Add(f);
                }
            float cos = Mathf.Cos(Crease * Mathf.Deg2Rad);
            for (int v = 0; v < p.Count; v++)
            {
                if (own[v] == null) continue;
                var mine = Vector3.zero;
                foreach (int f in own[v]) mine += face[f];
                mine.Normalize();
                var sum = Vector3.zero;
                foreach (int f in atPoint[Vector3Int.RoundToInt(p[v] * 1e5f)])
                    if (Vector3.Dot(face[f].normalized, mine) > cos) sum += face[f];
                if (sum.sqrMagnitude > 1e-20f) n[v] = sum.normalized;
            }
        }

        static Bounds BoundsOf(List<Vector3> p)
        {
            var b = new Bounds(p[0], Vector3.zero);
            foreach (var q in p) b.Encapsulate(q);
            return b;
        }

        static float Quantile(List<float> v, float q)
        {
            if (v.Count == 0) return 0;
            var s = new List<float>(v);
            s.Sort();
            return s[Mathf.Clamp(Mathf.RoundToInt(q * (s.Count - 1)), 0, s.Count - 1)];
        }

        // One half's mesh, around its pivot on the spine: submesh 0 the Meshy pages, 1 the leather back.
        static Mesh Half(List<int>[] sub, List<Vector3> p, List<Vector3> n, List<Vector4> t, List<Vector2> u, Vector3 pivot, string name)
        {
            var remap = new Dictionary<int, int>();
            var p2 = new List<Vector3>(); var n2 = new List<Vector3>(); var t2 = new List<Vector4>(); var u2 = new List<Vector2>();
            var idx = new[] { new List<int>(), new List<int>() };
            for (int s = 0; s < 2; s++)
                foreach (int k in sub[s])
                {
                    if (!remap.TryGetValue(k, out int j))
                    {
                        j = p2.Count; remap[k] = j;
                        p2.Add(p[k] - pivot); n2.Add(n[k]); u2.Add(u[k]);
                        if (t.Count == p.Count) t2.Add(t[k]);
                    }
                    idx[s].Add(j);
                }
            var mesh = new Mesh { name = name };
            mesh.indexFormat = p2.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(p2); mesh.SetNormals(n2); mesh.SetUVs(0, u2);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(idx[0], 0);
            mesh.SetTriangles(idx[1], 1);
            if (t2.Count == p2.Count) mesh.SetTangents(t2); else mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh Save(Mesh mesh, string path)
        {
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!saved) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, saved);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(saved);
            return saved;
        }

        // A half on its pivot, with the spot where the grimoire lays its glowing circle of runes on the page.
        static void Place(Transform root, string name, int side, Mesh mesh, Material[] materials, Vector3 pivot, float runesX, float runesY, float runesZ)
        {
            var half = new GameObject(name).transform;
            half.SetParent(root, false);
            half.localPosition = pivot;
            var look = new GameObject("Look");
            look.transform.SetParent(half, false);
            look.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = look.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = ShadowCastingMode.Off;
            var spot = new GameObject("Runes spot").transform;
            spot.SetParent(half, false);
            spot.localPosition = new Vector3(side * runesX, runesY, runesZ - pivot.z);
            spot.localRotation = Quaternion.Euler(0, 0, side * RunesRoll);
            spot.localScale = Vector3.one * RunesSize;
        }

        // ---------- materials ----------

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

        static Material Mat(string name)
        {
            string path = Out + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = Shader.Find("Standard");
            return mat;
        }

        static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Out + name);

        static Material PagesMaterial()
        {
            var mat = Mat("Grimoire pages");
            mat.color = Color.white;
            mat.mainTexture = Tex("Grimoire_BaseColor.png");
            mat.SetTexture("_BumpMap", Tex("Grimoire_Normal.png"));
            mat.SetFloat("_BumpScale", .35f);   // Meshy's map at full strength wrinkles the pages
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", Tex("Grimoire_MetallicSmoothness.png"));
            mat.SetFloat("_GlossMapScale", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0);
            mat.EnableKeyword("_METALLICGLOSSMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material LeatherMaterial()
        {
            var mat = Mat("Grimoire leather");
            mat.color = Leather;
            mat.mainTexture = null;
            mat.SetFloat("_Glossiness", .35f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetTexture("_BumpMap", Tex("Grimoire_Normal.png"));
            mat.SetFloat("_BumpScale", .6f);
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
