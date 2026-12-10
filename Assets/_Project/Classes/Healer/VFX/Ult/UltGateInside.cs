using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail.Healer
{
    // 궁 문 하나의 안쪽 (설계 13장, 12/10 기획 "계속 이어지는 문으로 해줘", "cd 2개씩"). 하늘 판 + 실제 깊이에 선 안쪽 문 9개 + 닫는 판.
    // 그리는 순서: 하늘 판 2010(구멍 표시) → 안쪽 문 2011(표시 자리에만) → 문틀·문짝 2012 → 묶는 사슬 2020 → 닫는 판 2030. 셰이더 설명은 HealerUltGateInside.shader
    // 문짝이 1° 벌어지면 AppearTime에 걸쳐 나타나고, 문이 닫히거나 취소되면 FadeOut으로 옅어진다(점 무늬).
    // 닫는 판이 구멍 맨 앞 깊이를 적으므로, 안쪽이 다 없어진 뒤에만 문틀을 반투명(Fade) 재질로 바꿔야 트레이서리가 안 잘린다 (UltGate.UpdateLook)
    public class UltGateInside : MonoBehaviour
    {
        const float AppearTime = 0.3f;
        public const float CancelTime = 0.2f;
        // 안쪽 문 자리·크기: 그림을 그린 Blender 장면과 같은 식. 바꾸면 그림도 다시 뽑아야 한다
        const int InnerGates = 9;
        const float Unit = 4.4f;
        static readonly Vector3 RefEye = new Vector3(0f, 1.6f, 10f);
        static readonly string[] Names = { "dusk1", "night1", "dusk2", "night2" };   // 분홍 노을, 푸른 밤, 금빛 노을, 보랏빛 밤
        static readonly int FadeId = Shader.PropertyToID("_Fade"), RefId = Shader.PropertyToID("_Ref"), EyeId = Shader.PropertyToID("_Eye"), GateFromWorldId = Shader.PropertyToID("_GateFromWorld");

        static readonly Texture2D[] skies = new Texture2D[4], corridors = new Texture2D[4];
        static Shader skyShader, innerShader, sealShader;

        UltGate gate;
        GameObject parts;
        Mesh hole;
        Material sky, inner, seal;
        float outAt, outFor, outFrom;

        public int Stencil { get; private set; }   // 구멍 표시 값 (묶는 사슬이 문 안쪽 고리를 이 자리에만 그린다)
        public float Fade { get; private set; }
        public bool Shown => Fade > 0f;

        // 힐러가 켜질 때 미리 불러온다: 궁을 시작하는 프레임에 2K 그림 8장을 읽으면 멈춘다
        public static void Preload()
        {
            for (int i = 0; i < 4; i++)
            {
                if (!skies[i]) skies[i] = Resources.Load<Texture2D>("HealerUlt/Inside/" + Names[i] + "_bare");
                if (!corridors[i]) corridors[i] = Resources.Load<Texture2D>("HealerUlt/Inside/" + Names[i] + "_full");
            }
            if (!skyShader) skyShader = Resources.Load<Shader>("HealerUlt/HealerUltGateInside");
            if (!innerShader) innerShader = Resources.Load<Shader>("HealerUlt/HealerUltGateInner");
            if (!sealShader) sealShader = Resources.Load<Shader>("HealerUlt/HealerUltGateSeal");
        }

        // stencil: 구멍 표시 값 (8·16·24·32, 마스크 56. 비트 64는 펜던트 가림막, 128은 손 빛이 쓴다). 문마다 달라야 옆문 구멍으로 새지 않는다. 문틀 그림이 없으면 null
        public static UltGateInside Attach(UltGate gate, int picture, int stencil)
        {
            Preload();
            var art = UltGateArt.Load();
            if (!gate || !art || !art.HasFrame || !skyShader || !innerShader || !sealShader) return null;
            var go = new GameObject("Inside");
            go.transform.SetParent(gate.transform, false);
            var s = go.AddComponent<UltGateInside>();
            s.gate = gate;
            s.Build(art, Mathf.Clamp(picture, 0, 3), stencil);
            gate.Inside = s;
            return s;
        }

        void Build(UltGateArt art, int picture, int stencil)
        {
            float w = gate.HalfWidth;
            Stencil = stencil;
            parts = new GameObject("Parts");
            parts.transform.SetParent(transform, false);
            hole = Hole(w);
            sky = new Material(skyShader) { mainTexture = skies[picture] };
            inner = new Material(innerShader) { mainTexture = corridors[picture] };
            seal = new Material(sealShader);
            sky.SetFloat(RefId, stencil);
            inner.SetFloat(RefId, stencil);
            inner.SetVector(EyeId, RefEye);
            inner.SetMatrix(GateFromWorldId, gate.transform.worldToLocalMatrix);   // 문은 선 뒤로 안 움직인다
            Part("Sky", hole, sky);
            for (int k = 0; k < InnerGates; k++)
            {
                float away = 3.4f * Mathf.Pow(1.52f, k), size = 0.62f * (1f + 0.34f * k), down = 0.45f + 0.12f * k;
                var r = Part("Inner" + k, art.frame, inner);
                r.transform.localPosition = RefEye + new Vector3(0f, -down, -away) * Unit;
                r.transform.localScale = Vector3.one * (size * Unit * art.frameOuter / (0.5f * art.frame.bounds.size.x));
                // 카메라 끝(메인 맵 280m) 밖이라고 통째로 빠지지 않게 경계를 바깥 문까지 늘린다
                var b = r.localBounds;
                b.Encapsulate(r.transform.InverseTransformPoint(gate.transform.position));
                r.localBounds = b;
            }
            Part("Seal", hole, seal);
            parts.SetActive(false);
        }

        MeshRenderer Part(string name, Mesh mesh, Material m)
        {
            var go = new GameObject(name);
            go.layer = gate.gameObject.layer;
            go.transform.SetParent(parts.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        // 구멍 맨 앞 판: 기둥 사이 네모(반폭 1.1w, 높이 3w) + 반타원(높이 1.4w). 더 크면 첨탑 옆으로 하늘이 삐져나온다. 앞면(+Z, 플레이어 쪽)만
        static Mesh Hole(float w)
        {
            float z = -0.02f * w;
            var v = new List<Vector3> { new Vector3(0f, 1.5f * w, z), new Vector3(-1.1f * w, 0f, z), new Vector3(1.1f * w, 0f, z) };
            for (int i = 0; i <= 24; i++)
            {
                float a = Mathf.PI * i / 24f;
                v.Add(new Vector3(1.1f * w * Mathf.Cos(a), 3f * w + 1.4f * w * Mathf.Sin(a), z));
            }
            var t = new List<int>();
            for (int i = 1; i < v.Count; i++) t.AddRange(new[] { 0, i, i + 1 < v.Count ? i + 1 : 1 });
            var m = new Mesh { name = "UltGateHole", vertices = v.ToArray(), triangles = t.ToArray() };
            m.RecalculateBounds();
            return m;
        }

        void LateUpdate()
        {
            if (outFor > 0f) { if (Shown) SetFade(outFrom * (1f - (Time.time - outAt) / outFor)); }
            else if (Fade < 1f && gate.ShownAngle > 1f) SetFade(Fade + Time.deltaTime / AppearTime);
        }

        // 지금 진하기에서 seconds 동안 0으로. 닫히는 중에 취소되면 새 시간으로 다시
        public void FadeOut(float seconds)
        {
            outFrom = Fade;
            outAt = Time.time;
            outFor = Mathf.Max(0.01f, seconds);
        }

        public void SetFade(float alpha)
        {
            Fade = Mathf.Clamp01(alpha);
            if (!parts) return;
            parts.SetActive(Shown);
            sky.SetFloat(FadeId, Fade);
        }

        void OnDestroy()
        {
            if (hole) Destroy(hole);
            foreach (var m in new[] { sky, inner, seal }) if (m) Destroy(m);
        }
    }
}
