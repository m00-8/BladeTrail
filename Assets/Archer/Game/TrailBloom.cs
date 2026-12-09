using UnityEngine;

namespace BladeTrail
{
    // A soft bloom over the desktop archer's view, so the skills' light glows out past its edges. The
    // built-in pipeline has no bloom of its own, so this is one: the bright part of the picture is cut
    // out, blurred down a chain of halving textures and laid back over it (Resources/TrailFX/Bloom).
    // The HUD is drawn after it by a camera of its own, so the writing stays sharp. Desktop only: a
    // headset's view is never touched, and the warrior's view is left as it was.
    [RequireComponent(typeof(Camera))]
    public sealed class TrailBloom : MonoBehaviour
    {
        // Where the glow starts (the brightest of r, g and b), how softly it comes in below that, and
        // how strongly it is laid back over.
        // The camera draws in HDR, so stacked light goes past 1 while lit ground stays under it: the
        // glow starts at white and only what is brighter than that blooms.
        [Range(0, 2)] public float Threshold = 1f;
        [Range(0, 1)] public float Knee = .2f;
        [Range(0, 2)] public float Intensity = .8f;
        // The most one pixel gives, and how hard the glow eases off when much of the view is bright.
        [Range(1, 4)] public float Cap = 1.8f;
        [Range(0, 8)] public float Calm = 4f;
        // The HUD's root under the eye; moved onto a layer the eye leaves out and the HUD camera draws.
        public Transform Hud;
        const int Levels = 6, HudLayer = 30;
        static readonly int CurveId = Shader.PropertyToID("_Curve"), IntensityId = Shader.PropertyToID("_Intensity"), SourceId = Shader.PropertyToID("_Source");
        static readonly int CapId = Shader.PropertyToID("_Cap"), CalmId = Shader.PropertyToID("_Calm"), LowId = Shader.PropertyToID("_Low");
        readonly RenderTexture[] chain = new RenderTexture[Levels];
        Material blur; Camera eye, hudEye; float relayer;

        void OnEnable()
        {
            eye = GetComponent<Camera>();
            if (!blur)
            {
                var shader = Resources.Load<Shader>("TrailFX/Bloom");
                if (shader && shader.isSupported) blur = new Material(shader) { name = "Trail • bloom", hideFlags = HideFlags.HideAndDontSave };
            }
            if (!hudEye)
            {
                var g = new GameObject("Eyes • HUD");
                g.transform.SetParent(transform, false);
                hudEye = g.AddComponent<Camera>();
                hudEye.clearFlags = CameraClearFlags.Depth;
                hudEye.cullingMask = 1 << HudLayer;
                hudEye.allowHDR = false;
            }
            hudEye.enabled = true;
            eye.cullingMask &= ~(1 << HudLayer);
            relayer = 0;
        }

        void OnDisable()
        {
            if (eye) eye.cullingMask |= 1 << HudLayer;
            if (hudEye) hudEye.enabled = false;
        }

        void OnDestroy()
        {
            if (blur) Destroy(blur);
            if (hudEye) Destroy(hudEye.gameObject);
        }

        void LateUpdate()
        {
            if (!eye || !hudEye) return;
            hudEye.fieldOfView = eye.fieldOfView; hudEye.nearClipPlane = eye.nearClipPlane; hudEye.farClipPlane = eye.farClipPlane;
            hudEye.rect = eye.rect; hudEye.depth = eye.depth + 1; hudEye.allowMSAA = eye.allowMSAA;
            // Anything the HUD makes later starts on the default layer, so it is moved over now and then.
            if (Hud && Time.unscaledTime >= relayer)
            {
                relayer = Time.unscaledTime + .5f;
                foreach (var t in Hud.GetComponentsInChildren<Transform>(true)) if (t.gameObject.layer != HudLayer) t.gameObject.layer = HudLayer;
            }
        }

        void OnRenderImage(RenderTexture source, RenderTexture target)
        {
            if (!blur || Intensity <= 0) { Graphics.Blit(source, target); return; }
            float knee = Mathf.Max(Threshold * Knee, 1e-4f);
            blur.SetVector(CurveId, new Vector4(Threshold, Threshold - knee, knee * 2, .25f / knee));
            blur.SetFloat(IntensityId, Intensity); blur.SetFloat(CapId, Cap); blur.SetFloat(CalmId, Calm);
            int w = source.width / 2, h = source.height / 2, made = 1;
            var format = source.format;
            var at = chain[0] = RenderTexture.GetTemporary(w, h, 0, format);
            Graphics.Blit(source, at, blur, 0);
            for (; made < Levels; made++)
            {
                w /= 2; h /= 2;
                if (w < 2 || h < 2) break;
                chain[made] = RenderTexture.GetTemporary(w, h, 0, format);
                Graphics.Blit(at, chain[made], blur, 1);
                at = chain[made];
            }
            // The smallest level is left as it is: it tells how much of the view is bright.
            blur.SetTexture(LowId, chain[made - 1]);
            // Back up the chain, each level laid onto the one above it.
            for (int i = made - 2; i >= 0; i--) { Graphics.Blit(at, chain[i], blur, 2); at = chain[i]; }
            blur.SetTexture(SourceId, source);
            Graphics.Blit(at, target, blur, 3);
            for (int i = 0; i < made; i++) { RenderTexture.ReleaseTemporary(chain[i]); chain[i] = null; }
        }
    }
}
