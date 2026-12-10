using UnityEngine;

namespace BladeTrail.Healer
{
    // 궁 문·열쇠 구멍 판 메시 (Task 8). xy 평면 사각형 한 장, 양면은 셰이더(HealerUltGate, Cull Off)가 그린다.
    // uv: (x0, y0) 모서리 = (0, 0), (x1, y1) = (1, 1). x1 < x0이면 u가 x 반대로 간다(왼쪽 문짝을 오른쪽과 같은 uv로).
    public static class UltGateMesh
    {
        public const string ShaderName = "BladeTrail/Healer/UltGate";

        /// <param name="padDown">경계 상자를 아래로 늘릴 깊이(m). 셰이더가 그림을 _Drop만큼(솟는 동안 음수) 옮겨 그려서, 안 늘리면 솟는 동안 화면 밖 판정으로 잘린다</param>
        public static Mesh Panel(string name, float x0, float x1, float y0, float y1, float padDown)
        {
            var m = new Mesh { name = name };
            m.vertices = new[] { new Vector3(x0, y0, 0f), new Vector3(x1, y0, 0f), new Vector3(x1, y1, 0f), new Vector3(x0, y1, 0f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals();
            var b = m.bounds;
            if (padDown > 0f) b.Encapsulate(b.min + Vector3.down * padDown);
            m.bounds = b;
            return m;
        }

        /// <summary>판 하나를 parent 아래에 붙인다. 판 크기(_Size)·십자 켬은 판마다 MaterialPropertyBlock으로</summary>
        public static MeshRenderer Attach(string name, Transform parent, Mesh mesh, Material mat, Vector2 size, bool cross)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            var mpb = new MaterialPropertyBlock();
            mpb.SetVector("_Size", new Vector4(Mathf.Abs(size.x), Mathf.Abs(size.y), 0f, 0f));
            mpb.SetFloat("_CrossOn", cross ? 1f : 0f);
            r.SetPropertyBlock(mpb);
            return r;
        }

        public static Material NewMaterial(string name)
        {
            var sh = Shader.Find(ShaderName);
            return sh ? new Material(sh) { name = name } : null;
        }
    }
}
