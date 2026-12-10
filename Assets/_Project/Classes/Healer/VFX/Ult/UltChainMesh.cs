using UnityEngine;

namespace BladeTrail.Healer
{
    // 사슬 고리 한 개 메시 (Task 9).
    //   크기: 길이 1(긴 축 = +Z), 폭 0.6, 철사 반지름 0.1.
    //   안쪽 길이 0.6 = 다음 고리까지 간격(Pitch). 안쪽 폭 0.2는 다음 고리 철사 굵기와 같아서 맞물린다.
    //   고리 판은 YZ 평면이다. UltChains가 고리마다 길 방향(Z) 둘레로 90°씩 번갈아 돌린다.
    //   삼각형은 16×5×2 = 160개.
    // 12/9 기획 "별로면 바로 에셋 찾아와서": 고리 메시는 여기 한 군데에서만 만든다. 에셋으로 바꿀 때 Link()만 바꾸면 된다.
    public static class UltChainMesh
    {
        public const string ShaderName = "BladeTrail/Healer/UltChain";
        public const float Pitch = 0.6f, HalfWidth = 0.3f, Wire = 0.1f;
        const float Rc = 0.2f, Hz = 0.2f;   // 가운데 선: 반원 반지름, 곧은 부분 반 길이
        const int Around = 16, Tube = 5;

        public static Mesh Link()
        {
            var verts = new Vector3[Around * Tube];
            var norms = new Vector3[Around * Tube];
            var tris = new int[Around * Tube * 6];
            float total = 4f * Hz + 2f * Mathf.PI * Rc;
            for (int i = 0; i < Around; i++)
            {
                Center(total * i / Around, out var p, out var t);
                var inPlane = Vector3.Cross(Vector3.right, t).normalized;   // 판 안에서 선에 수직
                for (int j = 0; j < Tube; j++)
                {
                    float b = j * Mathf.PI * 2f / Tube;
                    var n = Vector3.right * Mathf.Cos(b) + inPlane * Mathf.Sin(b);
                    verts[i * Tube + j] = p + n * Wire;
                    norms[i * Tube + j] = n;
                }
            }
            int k = 0;
            for (int i = 0; i < Around; i++)
            {
                int i1 = (i + 1) % Around;
                for (int j = 0; j < Tube; j++)
                {
                    int j1 = (j + 1) % Tube;
                    int a = i * Tube + j, b = i1 * Tube + j, c = i1 * Tube + j1, d = i * Tube + j1;
                    tris[k++] = a; tris[k++] = b; tris[k++] = c;   // cross(b-a, c-a) = 바깥 (Unity 앞면)
                    tris[k++] = a; tris[k++] = c; tris[k++] = d;
                }
            }
            var m = new Mesh { name = "UltChainLink (runtime)" };
            m.vertices = verts;
            m.normals = norms;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        // 가운데 선(YZ 평면의 경기장 모양): 길이 s 자리의 점과 진행 방향
        static void Center(float s, out Vector3 p, out Vector3 t)
        {
            float arc = Mathf.PI * Rc;
            if (s < 2f * Hz) { p = new Vector3(0f, Rc, -Hz + s); t = Vector3.forward; return; }
            s -= 2f * Hz;
            if (s < arc)
            {
                float f = s / Rc;
                p = new Vector3(0f, Rc * Mathf.Cos(f), Hz + Rc * Mathf.Sin(f));
                t = new Vector3(0f, -Mathf.Sin(f), Mathf.Cos(f));
                return;
            }
            s -= arc;
            if (s < 2f * Hz) { p = new Vector3(0f, -Rc, Hz - s); t = Vector3.back; return; }
            s -= 2f * Hz;
            float g = Mathf.PI + Mathf.Min(s, arc) / Rc;
            p = new Vector3(0f, Rc * Mathf.Cos(g), -Hz + Rc * Mathf.Sin(g));
            t = new Vector3(0f, -Mathf.Sin(g), Mathf.Cos(g));
        }

        // 사슬 재질 (인스턴싱 켬): 재질 파일(HealerUltGateArtBake가 만듦)을 복사해 쓴다.
        // 코드로만 만들면 빌드에서 이 셰이더의 인스턴싱 변형이 빠져(프로젝트 설정 Strip Unused) 사슬이 안 그려진다 — 파일을 지우지 말 것.
        // 파일이 없으면 셰이더로, 셰이더도 없으면 Standard 금색으로 대신한다
        public const string MaterialPath = "HealerUlt/M_UltChain";
        public static Material NewMaterial()
        {
            var asset = Resources.Load<Material>(MaterialPath);
            if (asset && asset.shader && asset.shader.isSupported) return new Material(asset) { name = "M_UltChain (runtime)", enableInstancing = true };
            var sh = Shader.Find(ShaderName);
            if (!sh || !sh.isSupported) sh = Shader.Find("Standard");
            if (!sh) return null;
            var m = new Material(sh) { name = "M_UltChain (runtime)", enableInstancing = true };
            if (sh.name == "Standard")
            {
                m.color = new Color(1f, 0.78f, 0.36f);
                m.SetFloat("_Metallic", 0.8f);
                m.SetFloat("_Glossiness", 0.7f);
            }
            return m;
        }
    }
}
