using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

namespace BladeTrail.Healer.EditorTools
{
    // 12/7 39차 펜던트 (기획 예시: 은 켈틱 십자가 + 가운데 파란 보석, "그럼 이제 펜던트 작업해봐")
    // 2회 ("로우폴리 뒤진다. 무조건 내가 준 사진느낌으로"): 무늬는 Src/pendant_bake.py가 사진에서 잰 매듭 자리로 굽는다
    //  (T_HealerPendantNormal.png, T_HealerPendantMask.png, Src/pendant_field.bytes). 여기서는
    //  - pendant_field.bytes(높이·외곽 거리)로 판 메시를 만든다: 앞·뒷면 모두 높이대로 솟고 파이고(0.42mm 칸, 뒷면은 앞면 거울,
    //    기획 "앞뒷면 통일하자"), 옆면은 곧은 벽 → 옆에서 봐도 주물처럼 두께 있는 판
    //  - 텍스처 가져오기 설정, 머티리얼 셋(은·보석·가죽끈), 프리팹 PF_HealerPendant
    //  - 12/7 6회 광채 (기획 "광채"): 펜던트 가운데 빛 판 메시(MS_HealerPendantHalo, 5차부터 세로 타원 = 판 셋) + M_HealerPendantHalo + 가림막 M_HealerPendantHaloMask
    //    + 5차 빛살 M_HealerPendantRays (판 메시는 HealerPendantVisual이 실행 때 만든다)
    // 12/9부터 PF_Healer에 연결(WirePendantToPrefab, 메뉴 11): 가슴 자리는 팀 몸통 기준(PendantMount), 광채·홈 빛은 Pendant, 끈은 PendantCord
    // 명령줄: -executeMethod BladeTrail.Healer.EditorTools.HealerPendantDev.CreateAssetsBatch
    public static class HealerPendantDev
    {
        const string Root = "Assets/_Project/Classes/Healer";
        public const string Dir = Root + "/VFX/Pendant";
        const string Shaders = Root + "/VFX/Shaders";
        public const string PrefabPath = Dir + "/PF_HealerPendant.prefab";
        const string FieldPath = Dir + "/Src/pendant_field.bytes";
        const string MeshPath = Dir + "/MS_HealerPendantPlate.asset";
        const string HaloPath = Dir + "/MS_HealerPendantHalo.asset";
        const string NormalPath = Dir + "/T_HealerPendantNormal.png";
        const string MaskPath = Dir + "/T_HealerPendantMask.png";
        const string OldHeightPath = Dir + "/T_HealerPendantHeight.png";
        const int Step = 5;                 // 메시 칸 = 텍셀 5개 (0.42mm. 뒷면도 돋을새김이라 삼각형이 두 배 → 4에서 늘림)
        const float FrontMm = 2.0f, BackMm = -2.0f;   // 테두리 윗면 / 뒷면 (판 가운데 0)

        [System.Serializable]
        class Header
        {
            public float Top, Bottom, Side, RingIn, RingOut, CollarOut, TexX0, TexY0, TexSpan, PX, Z_FIELD, RE;
            public int N, ZQ, DQ;
        }

        [MenuItem("BladeTrail/Healer/7. 펜던트 에셋 만들기 (PF_Healer 연결은 11)")]
        static void FromMenu() => CreateAssets();

        public static void CreateAssetsBatch()
        {
            var pf = CreateAssets();
            EditorApplication.Exit(pf ? 0 : 1);
        }

        // 12/9 진짜 펜던트를 게임에 연결 (기획 "펜던트 테스트 해보고"): PF_Healer의 pendantPrefab 칸에 PF_HealerPendant를 넣는다. 다른 칸은 안 건드린다.
        // 되돌리기: PF_Healer의 Pendant Prefab 칸을 비우면 임시 큐브 십자가로 돌아간다.
        // 테스트 씬(메뉴 3·4)을 만들 때도 불린다. 명령줄: -executeMethod BladeTrail.Healer.EditorTools.HealerPendantDev.WirePendantToPrefab -healerPendantWire
        [MenuItem("BladeTrail/Healer/11. 펜던트를 PF_Healer에 연결")]
        static void WireFromMenu() => WirePendantToPrefab();

        public static void WirePendantToPrefab()
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            bool ok = false, changed = false;
            var root = pf ? PrefabUtility.LoadPrefabContents(HealerOrbLookDev.HealerPrefabPath) : null;
            try
            {
                var hc = root ? root.GetComponentInChildren<HealerController>(true) : null;
                if (hc)
                {
                    if (hc.pendantPrefab != pf)
                    {
                        hc.pendantPrefab = pf;
                        PrefabUtility.SaveAsPrefabAsset(root, HealerOrbLookDev.HealerPrefabPath);
                        changed = true;
                    }
                    ok = true;
                }
            }
            finally
            {
                if (root) PrefabUtility.UnloadPrefabContents(root);
            }
            if (changed) AssetDatabase.SaveAssets();
            Debug.Log(ok ? $"[Healer] 펜던트를 PF_Healer에 연결: {(changed ? "넣음" : "이미 들어 있음")}"
                         : "[Healer] 펜던트 연결 실패: PF_HealerPendant 또는 PF_Healer(HealerController)가 없다");
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-healerPendantWire") >= 0) EditorApplication.Exit(ok ? 0 : 1);
        }

        public static GameObject CreateAssets()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (!ReadField(out var hd, out var zm, out var du)) return null;
            var plate = BuildPlate(hd, zm, du, out string stats);
            Debug.Log($"[Healer] 펜던트 판 메시 {sw.ElapsedMilliseconds}ms: {stats}");
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (existing)
            {
                existing.Clear();
                EditorUtility.CopySerialized(plate, existing);
                existing.name = "MS_HealerPendantPlate";
                Object.DestroyImmediate(plate);
                plate = existing;
                EditorUtility.SetDirty(plate);
            }
            else
            {
                plate.name = "MS_HealerPendantPlate";
                AssetDatabase.CreateAsset(plate, MeshPath);
            }

            var halo = SaveMesh(BuildHalo(out string haloStats), HaloPath, "MS_HealerPendantHalo");
            Debug.Log($"[Healer] 펜던트 광채 메시: {haloStats}");

            if (AssetDatabase.LoadAssetAtPath<Object>(OldHeightPath)) AssetDatabase.DeleteAsset(OldHeightPath);   // 1회 높이 텍스처 (안 씀)

            AssetDatabase.ImportAsset(NormalPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(MaskPath, ImportAssetOptions.ForceUpdate);
            var ni = (TextureImporter)AssetImporter.GetAtPath(NormalPath);
            ni.textureType = TextureImporterType.NormalMap;
            ni.wrapMode = TextureWrapMode.Clamp;
            ni.maxTextureSize = hd.N;
            ni.textureCompression = TextureImporterCompression.CompressedHQ;
            ni.SaveAndReimport();
            var mi = (TextureImporter)AssetImporter.GetAtPath(MaskPath);
            mi.textureType = TextureImporterType.Default;
            mi.sRGBTexture = false;
            mi.alphaSource = TextureImporterAlphaSource.FromInput;
            mi.alphaIsTransparency = false;
            mi.wrapMode = TextureWrapMode.Clamp;
            mi.maxTextureSize = hd.N;
            mi.textureCompression = TextureImporterCompression.CompressedHQ;
            mi.SaveAndReimport();
            var nTex = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
            var mTex = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath);

            var sBody = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerPendant.shader");
            var sGem = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerPendantGem.shader");
            var sCord = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerPendantCord.shader");
            var sHalo = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerPendantHalo.shader");
            var sHaloMask = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerPendantHaloMask.shader");
            var sRays = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "/HealerPendantRays.shader");
            if (!sBody || !sGem || !sCord || !sHalo || !sHaloMask || !sRays || !nTex || !mTex)
            {
                Debug.LogError($"[Healer] 펜던트: 셰이더·텍스처가 다 있지 않다 (몸통 {(bool)sBody}, 보석 {(bool)sGem}, 끈 {(bool)sCord}, 광채 {(bool)sHalo}, 광채 가림막 {(bool)sHaloMask}, 빛살 {(bool)sRays}, 노멀 {(bool)nTex}, 마스크 {(bool)mTex})");
                return null;
            }
            var body = Mat("M_HealerPendant", sBody);
            body.SetTexture("_MaskTex", mTex);
            body.SetTexture("_BumpMap", nTex);
            var gem = Mat("M_HealerPendantGem", sGem);
            var cord = Mat("M_HealerPendantCord", sCord);
            var haloMat = Mat("M_HealerPendantHalo", sHalo);
            var haloMask = Mat("M_HealerPendantHaloMask", sHaloMask);
            var raysMat = Mat("M_HealerPendantRays", sRays);
            EditorUtility.SetDirty(body); EditorUtility.SetDirty(gem); EditorUtility.SetDirty(cord); EditorUtility.SetDirty(haloMat); EditorUtility.SetDirty(haloMask); EditorUtility.SetDirty(raysMat);
            AssetDatabase.SaveAssets();

            var go = new GameObject("PF_HealerPendant");
            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.08f;   // 임시 십자가와 같다 (두 손으로 잡기 쉽게 모델보다 크게, 잡기·소켓·빛 흡수 판정이 그대로)
            var vis = new GameObject("Visual");
            vis.transform.SetParent(go.transform, false);
            var v = vis.AddComponent<HealerPendantVisual>();
            v.plateMesh = plate;
            v.bodyMaterial = body;
            v.gemMaterial = gem;
            v.cordMaterial = cord;
            v.haloMesh = halo;
            v.haloMaterial = haloMat;
            v.haloMaskMaterial = haloMask;
            v.raysMaterial = raysMat;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Healer] 펜던트 시안 에셋 {(prefab ? PrefabPath : "실패")} (연결 안 함)");
            return prefab;
        }

        // 있으면 그 에셋에 덮어쓴다 (프리팹·머티리얼이 가리키는 참조가 안 끊기게)
        static Mesh SaveMesh(Mesh m, string path, string name)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!existing)
            {
                m.name = name;
                AssetDatabase.CreateAsset(m, path);
                return m;
            }
            existing.Clear();
            EditorUtility.CopySerialized(m, existing);
            existing.name = name;
            Object.DestroyImmediate(m);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // ───────────── 광채 빛 판 ─────────────
        // 6회 4차 (기획 "candC에 그 빛을 조금 단순화 시켜줘. 그냥 단순하게 원형에 빛으로"): 펜던트 가운데(끈 고리까지 넣은 세로 가운데)에 화면을 보는 둥근 빛 한 장
        //  그 전 2~3차는 판 안쪽 0.7cm 격자 25점 + 끈 고리 + 십자가 축을 따라 큰 판 8장이라 빛이 십자가 모양을 따라갔다
        // 5차: 기획에서 세로 타원을 골랐다 → 같은 반지름 판 셋을 세로로 겹친 타원(HealerPendantVisual.HaloOval)
        static Mesh BuildHalo(out string stats)
        {
            var o = HealerPendantVisual.HaloOval;
            var m = HealerPendantVisual.BuildDiscMesh(o, "MS_HealerPendantHalo");
            stats = $"세로 타원 = 판 {o.Length}장, 가운데 y {o[0].y:F2} ~ {o[o.Length - 1].y:F2}cm, 반지름 {o[0].z:F1}cm";
            return m;
        }

        static Material Mat(string name, Shader shader)
        {
            string path = $"{Dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            // 값은 셰이더 기본값이 기준 (셰이더를 고치면 머티리얼도 따라가게). 텍스처는 부르는 쪽이 다시 넣는다
            var fresh = new Material(shader);
            mat.CopyPropertiesFromMaterial(fresh);
            Object.DestroyImmediate(fresh);
            return mat;
        }

        // ───────────── 높이·외곽 거리 읽기 ─────────────
        static bool ReadField(out Header hd, out float[] zm, out float[] du)
        {
            hd = null; zm = du = null;
            if (!File.Exists(FieldPath)) { Debug.LogError($"[Healer] 펜던트: {FieldPath} 없음 (Src/pendant_bake.py로 굽기)"); return false; }
            using var fs = File.OpenRead(FieldPath);
            using var gz = new GZipStream(fs, CompressionMode.Decompress);
            using var ms = new MemoryStream();
            gz.CopyTo(ms);
            byte[] b = ms.ToArray();
            int hl = System.BitConverter.ToInt32(b, 0);
            hd = JsonUtility.FromJson<Header>(System.Text.Encoding.UTF8.GetString(b, 4, hl));
            const float tol = 1e-4f;
            bool ok = Mathf.Abs(hd.Top - HealerPendantVisual.Top) < tol && Mathf.Abs(hd.Bottom - HealerPendantVisual.Bottom) < tol
                   && Mathf.Abs(hd.Side - HealerPendantVisual.Side) < tol && Mathf.Abs(hd.RingIn - HealerPendantVisual.RingIn) < tol
                   && Mathf.Abs(hd.RingOut - HealerPendantVisual.RingOut) < tol && Mathf.Abs(hd.TexX0 - HealerPendantVisual.TexX0) < tol
                   && Mathf.Abs(hd.TexY0 - HealerPendantVisual.TexY0) < tol && Mathf.Abs(hd.TexSpan - HealerPendantVisual.TexSpan) < tol
                   && Mathf.Abs(hd.CollarOut - HealerPendantVisual.CollarOut) < tol;
            int n = hd.N, nn = n * n;
            if (!ok || n < 64 || b.Length != 4 + hl + nn * 4)
            {
                Debug.LogError($"[Healer] 펜던트: 굽기 치수가 HealerPendantVisual과 다르다 (치수 일치 {ok}, N {n}, 길이 {b.Length} / {4 + hl + nn * 4})");
                return false;
            }
            zm = new float[nn]; du = new float[nn];
            int o = 4 + hl;
            for (int i = 0; i < nn; i++) zm[i] = System.BitConverter.ToInt16(b, o + i * 2) / (float)hd.ZQ;
            o += nn * 2;
            for (int i = 0; i < nn; i++) du[i] = System.BitConverter.ToInt16(b, o + i * 2) / (float)hd.DQ;
            return true;
        }

        // ───────────── 판 메시 ─────────────
        // 외곽 거리(du, mm, 안 +)가 0인 선을 칸마다 찾아(마칭 스퀘어) 안쪽만 앞·뒷면을 깔고, 경계 선분마다 옆 벽을 세운다
        // 앞면: z = 2mm + 높이(살짝 흐리게). 노멀은 판판(0,0,1)로 두고 무늬·둥근 모서리 음영은 노멀 텍스처가 그린다
        // 뒷면 (12/7 기획 "앞뒷면 통일하자"): 앞면을 z로 뒤집은 똑같은 돋을새김. 같은 텍스처 자리를 쓰고, 탄젠트 w = -1이라
        //  뒤집힌 면에서도 노멀 텍스처가 바깥(-z) 기준으로 맞게 읽힌다 (앞면 높이 h → 뒷면 z = -(2 + h), 바깥 노멀 (-hx, -hy, -1))
        // 벽: 앞·뒷면 끝(±(2 - RE)mm) 사이 곧은 면
        static Mesh BuildPlate(Header hd, float[] zmRaw, float[] du, out string stats)
        {
            int n = hd.N;
            float re = hd.RE;
            var zm = Blur(Blur(zmRaw, n), n);                // 칸보다 잘게 흔들리는 높이는 노멀 텍스처 몫
            int g = n / Step;                                // 표본 수 (한 축)
            System.Func<int, int, int> T = (i, j) => (j * Step + Step / 2) * n + i * Step + Step / 2;   // 표본 → 텍셀
            System.Func<int, float> PosX = i => hd.TexX0 + (i * Step + Step / 2 + 0.5f) / n * hd.TexSpan;
            System.Func<int, float> PosY = j => hd.TexY0 + (j * Step + Step / 2 + 0.5f) / n * hd.TexSpan;
            System.Func<int, int, float> D = (i, j) => (i < 0 || j < 0 || i >= g || j >= g) ? -1f : du[T(i, j)];

            var b = new HealerPendantVisual.Builder();
            var corner = new Dictionary<long, int>[] { new Dictionary<long, int>(), new Dictionary<long, int>() };
            var edgeFace = new Dictionary<long, int>[] { new Dictionary<long, int>(), new Dictionary<long, int>() };
            var wallF = new Dictionary<long, int>();
            var wallB = new Dictionary<long, int>();
            Vector4[] tan = { new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, -1f) };
            Vector3[] nrm = { Vector3.forward, Vector3.back };
            float[] sz = { 1f, -1f };
            Vector2 plain = HealerPendantVisual.PlainUV;
            float fz0 = FrontMm * 0.1f;
            int nFace = 0, nWall = 0;

            // 외곽 거리의 기울기 → 바깥쪽 방향 (cm 평면)
            Vector2 Outward(float x, float y)
            {
                float fi = (x - hd.TexX0) / hd.TexSpan * n - 0.5f, fj = (y - hd.TexY0) / hd.TexSpan * n - 0.5f;
                int i = Mathf.Clamp(Mathf.RoundToInt(fi), 2, n - 3), j = Mathf.Clamp(Mathf.RoundToInt(fj), 2, n - 3);
                float gx = du[j * n + i + 2] - du[j * n + i - 2], gy = du[(j + 2) * n + i] - du[(j - 2) * n + i];
                var v = -new Vector2(gx, gy);
                return v.sqrMagnitude < 1e-12f ? Vector2.right : v.normalized;
            }
            int Corner(int side, int i, int j)
            {
                long k = (long)j * g + i;
                if (corner[side].TryGetValue(k, out int id)) return id;
                float x = PosX(i), y = PosY(j);
                id = b.Vert(new Vector3(x, y, sz[side] * (fz0 + zm[T(i, j)] * 0.1f)), nrm[side], HealerPendantVisual.FaceUV(x, y), tan[side]);
                corner[side][k] = id; return id;
            }
            // 경계 점 (칸 변 위): 변 번호 = 표본 (i,j)에서 오른쪽(0)·위쪽(1)
            Vector2 EdgePos(int i, int j, int dir)
            {
                int i2 = dir == 0 ? i + 1 : i, j2 = dir == 0 ? j : j + 1;
                float da = D(i, j), db = D(i2, j2);
                float f = Mathf.Clamp01(da / (da - db));
                return new Vector2(Mathf.Lerp(PosX(i), PosX(i2), f), Mathf.Lerp(PosY(j), PosY(j2), f));
            }
            long EKey(int i, int j, int dir) => ((long)j * g + i) * 2 + dir;
            float edgeZ = fz0 - re * 0.1f;   // 4분원 아래 끝 (앞 +, 뒤 -)
            int FaceEdge(int side, int i, int j, int dir)
            {
                long k = EKey(i, j, dir);
                if (edgeFace[side].TryGetValue(k, out int id)) return id;
                var p = EdgePos(i, j, dir);
                id = b.Vert(new Vector3(p.x, p.y, sz[side] * edgeZ), nrm[side], HealerPendantVisual.FaceUV(p.x, p.y), tan[side]);
                edgeFace[side][k] = id; return id;
            }
            int WallVert(Dictionary<long, int> map, int i, int j, int dir, float z)
            {
                long k = EKey(i, j, dir);
                if (map.TryGetValue(k, out int id)) return id;
                var p = EdgePos(i, j, dir);
                var o = Outward(p.x, p.y);
                id = b.Vert(new Vector3(p.x, p.y, z), new Vector3(o.x, o.y, 0f), plain, tan[0]);
                map[k] = id; return id;
            }

            var poly = new List<(int ci, int cj, int ei, int ej, int ed)>(8);   // 모서리면 ed = -1, 경계 점이면 변 키
            for (int j = 0; j < g - 1; j++)
                for (int i = 0; i < g - 1; i++)
                {
                    float d0 = D(i, j), d1 = D(i + 1, j), d2 = D(i + 1, j + 1), d3 = D(i, j + 1);
                    bool in0 = d0 > 0f, in1 = d1 > 0f, in2 = d2 > 0f, in3 = d3 > 0f;
                    if (!in0 && !in1 && !in2 && !in3) continue;
                    // 칸 다각형: 모서리 c0(i,j) c1(i+1,j) c2(i+1,j+1) c3(i,j+1) 반시계, 변 e0(아래) e1(오른) e2(위) e3(왼)
                    poly.Clear();
                    int[] ci = { i, i + 1, i + 1, i }, cj = { j, j, j + 1, j + 1 };
                    bool[] cin = { in0, in1, in2, in3 };
                    for (int k = 0; k < 4; k++)
                    {
                        if (cin[k]) poly.Add((ci[k], cj[k], 0, 0, -1));
                        int k2 = (k + 1) & 3;
                        if (cin[k] != cin[k2])
                        {
                            // 변 키: e0 = (i,j,0), e1 = (i+1,j,1), e2 = (i,j+1,0), e3 = (i,j,1)
                            var e = k == 0 ? (i, j, 0) : k == 1 ? (i + 1, j, 1) : k == 2 ? (i, j + 1, 0) : (i, j, 1);
                            poly.Add((0, 0, e.Item1, e.Item2, e.Item3));
                        }
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        int V(int t) => poly[t].ed < 0 ? Corner(side, poly[t].ci, poly[t].cj) : FaceEdge(side, poly[t].ei, poly[t].ej, poly[t].ed);
                        int v0 = V(0);
                        for (int t = 1; t + 1 < poly.Count; t++) { b.Tri(v0, V(t), V(t + 1), nrm[side]); nFace++; }
                    }
                    // 벽: 다각형에서 경계 점 둘이 이어지는 자리 (나가는 점 → 들어오는 점)
                    int m = poly.Count;
                    for (int t = 0; t < m; t++)
                    {
                        int u = (t + 1) % m;
                        if (poly[t].ed < 0 || poly[u].ed < 0) continue;
                        var ea = poly[t]; var eb = poly[u];
                        int fa = WallVert(wallF, ea.ei, ea.ej, ea.ed, edgeZ), fb = WallVert(wallF, eb.ei, eb.ej, eb.ed, edgeZ);
                        int ba = WallVert(wallB, ea.ei, ea.ej, ea.ed, -edgeZ), bb = WallVert(wallB, eb.ei, eb.ej, eb.ed, -edgeZ);
                        Vector3 want = b.n[fa] + b.n[fb];
                        b.Tri(fa, fb, bb, want); b.Tri(fa, bb, ba, want);
                        nWall += 2;
                    }
                }
            var mesh = b.Make("MS_HealerPendantPlate");
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetTriangles(b.tri, 0);
            mesh.RecalculateBounds();
            var bb3 = mesh.bounds;
            stats = $"점 {b.v.Count}, 삼각형 {b.tri.Count / 3} (앞·뒤 {nFace}·벽 {nWall}), 칸 {hd.TexSpan / g * 10f:F2}mm, 크기 {bb3.size.x * 100f:F2}×{bb3.size.y * 100f:F2}×{bb3.size.z * 100f:F2}cm, 가운데 {bb3.center * 100f}";
            return mesh;
        }

        // 1-4-6-4-1 가로·세로 한 번
        static float[] Blur(float[] a, int n)
        {
            var t = new float[a.Length]; var o = new float[a.Length];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float s = 0f;
                    for (int k = -2; k <= 2; k++) s += a[j * n + Mathf.Clamp(i + k, 0, n - 1)] * W5[k + 2];
                    t[j * n + i] = s;
                }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float s = 0f;
                    for (int k = -2; k <= 2; k++) s += t[Mathf.Clamp(j + k, 0, n - 1) * n + i] * W5[k + 2];
                    o[j * n + i] = s;
                }
            return o;
        }
        static readonly float[] W5 = { 1f / 16f, 4f / 16f, 6f / 16f, 4f / 16f, 1f / 16f };
    }
}
