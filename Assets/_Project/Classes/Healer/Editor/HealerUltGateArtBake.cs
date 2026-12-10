using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeTrail.Healer.EditorTools
{
    // 12/10 천상의 문 A안 (기획 "a로 해"): Tripo 문틀·문짝을 Blender에서 Unity 축으로 정리한 파일(VFX/Ult/Models/HeavenGate)을
    // 가져오기 설정(재질 안 만듦, 노멀맵, 금속도 맵 sRGB 끔) → Standard 재질 두 개(이 프로젝트는 내장 렌더 파이프라인) → UltGateArt.asset(문틀·문짝·사슬 붙는 길)에 넣는다.
    // batch: -executeMethod BladeTrail.Healer.EditorTools.HealerUltGateArtBake.Bake. 이 폴더와 UltGateArt.asset·M_UltChain.mat 말고는 안 건드린다
    public static class HealerUltGateArtBake
    {
        const string Dir = "Assets/_Project/Classes/Healer/VFX/Ult/Models/HeavenGate";
        const string ArtPath = "Assets/_Project/Classes/Healer/VFX/Ult/Resources/HealerUlt/UltGateArt.asset";

        [System.Serializable]
        class Anchors
        {
            public float outer, spring, gapTop;
            public Vector3[] leafL, leafR;   // 12/10 사슬 14개가 붙는 문양 자리 (문짝 메시 로컬)
        }

        [MenuItem("BladeTrail/Healer/궁 문(천상의 문) 그림 다시 굽기")]
        public static void Bake()
        {
            int code = 0;
            try { BakeInner(); }
            catch (System.Exception e) { Debug.LogError("[GateBake] 실패: " + e); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void BakeInner()
        {
            AssetDatabase.Refresh();
            foreach (var n in new[] { "HeavenGateFrame", "HeavenGateLeafL", "HeavenGateLeafR" })
            {
                var mi = (ModelImporter)AssetImporter.GetAtPath($"{Dir}/{n}.fbx");
                if (!mi) throw new FileNotFoundException($"{Dir}/{n}.fbx");
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.importAnimation = false;
                mi.animationType = ModelImporterAnimationType.None;
                mi.importCameras = false;
                mi.importLights = false;
                mi.importBlendShapes = false;
                mi.isReadable = false;
                mi.importNormals = ModelImporterNormals.Import;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.SaveAndReimport();
            }
            foreach (var p in new[] { "Frame", "Leaf" })
            {
                Tex($"{Dir}/HeavenGate{p}_BaseColor.png", false, true);
                Tex($"{Dir}/HeavenGate{p}_Normal.png", true, false);
                Tex($"{Dir}/HeavenGate{p}_MetallicSmoothness.png", false, false);
            }
            var frameMat = Mat("M_HeavenGateFrame", "Frame");
            var leafMat = Mat("M_HeavenGateLeaf", "Leaf");
            var frameFade = FadeMat("M_HeavenGateFrameFade", "Frame");
            var leafFade = FadeMat("M_HeavenGateLeafFade", "Leaf");
            ChainMat();
            var a = JsonUtility.FromJson<Anchors>(File.ReadAllText($"{Dir}/HeavenGateAnchors.json"));

            var art = AssetDatabase.LoadAssetAtPath<UltGateArt>(ArtPath);
            if (!art) throw new FileNotFoundException(ArtPath);
            art.frame = MeshOf("HeavenGateFrame");
            art.leftLeaf = MeshOf("HeavenGateLeafL");
            art.rightLeaf = MeshOf("HeavenGateLeafR");
            art.leafMaterials = new[] { leafMat };
            art.frameMaterials = new[] { frameMat };
            art.leafFadeMaterials = new[] { leafFade };
            art.frameFadeMaterials = new[] { frameFade };
            art.frameOuter = a.outer;
            art.leftLeafOrnaments = a.leafL ?? new Vector3[0];
            art.rightLeafOrnaments = a.leafR ?? new Vector3[0];
            art.frameSpring = a.spring;
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssetIfDirty(art);

            // 축 확인용 (Blender 쪽 가정: 문틀 몸통 z < 0, 왼쪽 문짝 x ≥ 0, 오른쪽 문짝 x ≤ 0, 바닥 y 0)
            foreach (var m in new[] { art.frame, art.leftLeaf, art.rightLeaf })
                Debug.Log($"[GateBake] {m.name}: bounds min {m.bounds.min.ToString("F4")} max {m.bounds.max.ToString("F4")} verts {m.vertexCount} tris {m.triangles.Length / 3}");
            Debug.Log($"[GateBake] 끝: 문틀 반폭비 {a.outer:0.0000}, 트레이서리 높이비 {a.spring:0.0000}, 문양 자리 왼쪽 {art.leftLeafOrnaments.Length}·오른쪽 {art.rightLeafOrnaments.Length}");
        }

        // 사슬 재질 파일: 인스턴싱을 켠 재질이 Resources에 있어야 빌드가 사슬 셰이더의 인스턴싱 변형을 남긴다 (UltChainMesh.NewMaterial이 복사해 씀)
        static void ChainMat()
        {
            const string path = "Assets/_Project/Classes/Healer/VFX/Ult/Resources/" + UltChainMesh.MaterialPath + ".mat";
            var sh = Shader.Find(UltChainMesh.ShaderName);
            if (!sh) throw new System.Exception("사슬 셰이더 없음: " + UltChainMesh.ShaderName);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = sh;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            Debug.Log($"[GateBake] 사슬 재질: {path} 인스턴싱 {m.enableInstancing}");
        }

        static Mesh MeshOf(string fbx)
        {
            var m = AssetDatabase.LoadAllAssetsAtPath($"{Dir}/{fbx}.fbx").OfType<Mesh>().FirstOrDefault();
            if (!m) throw new FileNotFoundException($"{fbx}.fbx 안에 메시 없음");
            return m;
        }

        static void Tex(string path, bool normal, bool srgb)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (!ti) throw new FileNotFoundException(path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = srgb;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
        }

        // 12/10 기획 "사라질때는 그냥 흐릿하게 페이드 아웃": 같은 맵의 Standard Fade 판 (런타임에 키워드만 켜면 빌드에서 반투명 변형이 빠져서 에셋으로 둔다)
        static Material FadeMat(string name, string part)
        {
            var m = Mat(name, part);
            m.SetFloat("_Mode", 2f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            return m;
        }

        static Material Mat(string name, string part)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("Standard");
            if (!sh) throw new System.Exception("Standard 셰이더 없음");
            if (!m)
            {
                m = new Material(sh) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = sh;
            m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/HeavenGate{part}_BaseColor.png"));
            m.SetColor("_Color", Color.white);
            m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/HeavenGate{part}_Normal.png"));
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/HeavenGate{part}_MetallicSmoothness.png"));
            m.EnableKeyword("_METALLICGLOSSMAP");
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_GlossMapScale", 0.85f);   // 금속도 맵 알파(= 1 − 거칠기) × 0.85
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.renderQueue = 2012;   // 문 안쪽(2010·2011)을 그린 뒤 (UltGateInside). 흐려지는 재질은 FadeMat이 3000으로
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            return m;
        }
    }
}
