using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BladeTrail.Healer.EditorTools
{
    // 12/8 가드 빛 방패 시안 (기획 "B에 십자 문양을 펜던트 4개를 머리가 맞대는 모양으로 만들어. 그리고 모양은 방패처럼 보이기")
    //  - 텍스처는 VFX/Barrier/Src/barrier_bake.py가 펜던트 무늬 원본(Pendant/Src/pendant_field.bytes)으로 굽는다 (후보 A 기사 방패 / B 둥근 / C 아래 둥근)
    //  - 여기서는 후보마다 굽은 판 메시(윤곽 + 번짐 자리만 남긴 1.5cm 칸) · 머티리얼 · 프리팹 PF_HealerBarrier_* 를 만든다
    //  - 원점 = 문양 가운데(두 손날 닿는 자리), +Z = 막 앞(머리 반대쪽). 너비 60cm 기준, 크기는 프리팹 배율로
    // 아직 시안이라 PF_Healer의 barrierPrefab에 연결하지 않는다
    // 명령줄: -executeMethod BladeTrail.Healer.EditorTools.HealerBarrierDev.CreateAssetsBatch
    public static class HealerBarrierDev
    {
        const string Root = "Assets/_Project/Classes/Healer";
        public const string Dir = Root + "/VFX/Barrier";
        const string ShaderPath = Root + "/VFX/Shaders/HealerBarrier.shader";
        const string JsonPath = Dir + "/Src/barrier_tex.json";
        const float CellCm = 1.5f;      // 메시 칸
        // 윤곽 바깥 이만큼까지 남긴다. 처음 -4.5(바깥 번짐 1.8cm × 2.5) → 12/8 4회 광채 -7.8 → 4회 셋째 판 "일렁임을 더 키워"로 거리 범위 ±8 → ±12cm,
        // 광채(셰이더 _AuraReach 8.8 × 1.02 + 출렁임 1.5 = 10.5cm) + 칸 검사 여유(대각선 반 1.06cm)로 -11.7. 거리 텍스처가 -12에서 잘려서
        // -12 가까이 낮추면(양자화 0.1cm) 116cm 네모 전체가 남는다
        const float KeepCm = -11.7f;
        const float BulgeM = 0.05f;     // 가운데가 테두리보다 앞(+Z)으로 나온 정도
        // 12/8 기획에서 A 기사 방패 60cm를 고름("60으로 하고", 같이 제안한 14cm 올림엔 다른 말 없음): 문양 가운데가 주먹·손 빛에 안 가리게 방패를 손날 자리보다 위로.
        // 판정 자리(PinkyGuard가 놓는 원점)는 그대로고 Shield 자식만 올린다
        const float LiftM = 0.14f;

        // (이름, 굽음: 0 원기둥(좌우로 굽음) / 1 공(둥근 방패), 굽음 반지름 cm)
        public static readonly (string name, int kind, float half)[] Cands =
        {
            ("A_heater", 0, 30f), ("B_round", 1, 32f), ("C_escut", 0, 30f),
            // 12/8 2회 장식 시안 (기획 "60으로 하고 십자만 있으니까 좀 심심하네. 빈곳에 채울 무늬 생각해줘. 아니면 안쪽 테두리에 뭘 하던가"): A 윤곽 + 텍스처 A 채널 장식
            ("A_heater_knot", 0, 30f), ("A_heater_triq", 0, 30f), ("A_heater_rays", 0, 30f), ("A_heater_knottriq", 0, 30f),
            // 12/8 3회 (기획 "3번 가로로 조금 늘리고 하고싶은데" = 레퍼런스 ③ 켈틱 십자 장식 방패): 위 뾰족 연 방패, 폭 60 · 높이 92 / 82, 징 + 안쪽 줄 + 문양 위아래 매듭
            ("D_kite65", 0, 30f), ("D_kite73", 0, 30f)
        };

        [System.Serializable]
        class Header { public float SPAN, SD_RANGE; public int N; }

        [MenuItem("BladeTrail/Healer/8. 빛 방패 시안 에셋 만들기 (연결 안 함)")]
        static void FromMenu() => CreateAssets();

        public static void CreateAssetsBatch()
        {
            bool ok = CreateAssets();
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static string PrefabPath(string name) => $"{Dir}/PF_HealerBarrier_{name}.prefab";

        public static bool CreateAssets()
        {
            if (!File.Exists(JsonPath)) { Debug.LogError($"[Healer] 빛 방패: {JsonPath} 없음 (Src/barrier_bake.py로 굽기)"); return false; }
            var hd = JsonUtility.FromJson<Header>(File.ReadAllText(JsonPath));
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (!shader) { Debug.LogError("[Healer] 빛 방패: 셰이더 없음 " + ShaderPath); return false; }
            bool all = true;
            foreach (var c in Cands)
            {
                string texPath = $"{Dir}/T_HealerBarrier_{c.name}.png";
                if (!File.Exists(texPath)) { Debug.LogError("[Healer] 빛 방패: 텍스처 없음 " + texPath); all = false; continue; }
                AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
                var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;                    // 데이터(거리) 텍스처
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.maxTextureSize = hd.N;
                ti.textureCompression = TextureImporterCompression.Uncompressed;   // 시안: 거리 채널이 압축에 밀리지 않게 (Quest용은 나중에 정함)
                ti.SaveAndReimport();
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

                var mesh = BuildMesh(texPath, hd, c.kind, c.half, out string stats);
                mesh = SaveMesh(mesh, $"{Dir}/MS_HealerBarrier_{c.name}.asset", $"MS_HealerBarrier_{c.name}");

                var mat = Mat($"M_HealerBarrier_{c.name}", shader);
                mat.SetTexture("_MainTex", tex);
                mat.SetFloat("_SdRangeCm", hd.SD_RANGE);   // 12/8 4회: 셰이더 기본값 말고 굽기 값으로 (B 채널 거리 범위)
                EditorUtility.SetDirty(mat);

                var go = new GameObject($"PF_HealerBarrier_{c.name}");
                var vis = go.AddComponent<HealerBarrierVisual>();
                var sh = new GameObject("Shield");
                sh.transform.SetParent(go.transform, false);
                sh.transform.localPosition = new Vector3(0f, LiftM, 0f);
                sh.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = sh.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                vis.shieldRenderer = mr;
                var pf = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath(c.name));
                Object.DestroyImmediate(go);
                Debug.Log($"[Healer] 빛 방패 {c.name}: {stats}, 프리팹 {(pf ? "저장" : "실패")}");
                if (!pf) all = false;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Healer] 빛 방패 시안 에셋 {(all ? "다 만듦" : "일부 실패")} (연결 안 함)");
            return all;
        }

        // 윤곽 + 번짐 자리만 남긴 굽은 판. 텍스처 B(부호 거리)를 PNG에서 바로 읽는다
        static Mesh BuildMesh(string texPath, Header hd, int kind, float halfCm, out string stats)
        {
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            src.LoadImage(File.ReadAllBytes(texPath));   // 행 0 = 아래 (v 위로)
            var px = src.GetPixels32();
            int tw = src.width, th = src.height;
            Object.DestroyImmediate(src);
            float span = hd.SPAN;
            float SdAt(float xcm, float ycm)
            {
                int i = Mathf.Clamp(Mathf.FloorToInt((xcm / span + 0.5f) * tw), 0, tw - 1);
                int j = Mathf.Clamp(Mathf.FloorToInt((ycm / span + 0.5f) * th), 0, th - 1);
                return (px[j * tw + i].b / 255f - 0.5f) * hd.SD_RANGE;
            }
            int n = Mathf.RoundToInt(span / CellCm);
            float step = span / n;
            var vid = new int[(n + 1) * (n + 1)];
            for (int k = 0; k < vid.Length; k++) vid[k] = -1;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            int V(int i, int j)
            {
                int k = j * (n + 1) + i;
                if (vid[k] >= 0) return vid[k];
                float x = -span / 2 + i * step, y = -span / 2 + j * step;   // cm
                float q = kind == 1 ? (x * x + y * y) / (halfCm * halfCm) : (x * x) / (halfCm * halfCm);
                verts.Add(new Vector3(x * 0.01f, y * 0.01f, BulgeM * (1f - q)));
                uvs.Add(new Vector2(x / span + 0.5f, y / span + 0.5f));
                return vid[k] = verts.Count - 1;
            }
            int cells = 0;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float x0 = -span / 2 + i * step, y0 = -span / 2 + j * step;
                    float m = Mathf.Max(Mathf.Max(SdAt(x0, y0), SdAt(x0 + step, y0)), Mathf.Max(SdAt(x0, y0 + step), SdAt(x0 + step, y0 + step)));
                    m = Mathf.Max(m, SdAt(x0 + step / 2, y0 + step / 2));
                    if (m < KeepCm) continue;
                    int a = V(i, j), b = V(i + 1, j), c = V(i + 1, j + 1), d = V(i, j + 1);
                    // 머리 쪽(-Z)에서 보면 시계 방향 = 유니티 앞면이 쓰는 사람 쪽. 양면 셰이더라 방향은 기운 면 빛(abs)에 영향 없음
                    tris.Add(a); tris.Add(d); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    cells++;
                }
            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var bs = mesh.bounds.size * 100f;
            stats = $"칸 {cells}, 정점 {verts.Count}, 삼각형 {tris.Count / 3}, 크기 {bs.x:F0}×{bs.y:F0}×{bs.z:F1}cm";
            return mesh;
        }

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
            // 값은 셰이더 기본값이 기준 (셰이더를 고치면 머티리얼도 따라가게)
            var fresh = new Material(shader);
            mat.CopyPropertiesFromMaterial(fresh);
            Object.DestroyImmediate(fresh);
            return mat;
        }
    }
}
