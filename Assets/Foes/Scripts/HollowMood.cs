using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // The charmed hollow keeps its own weather. As the player walks up its road the daylight is drawn
    // down: the sun dims to a violet dusk, the air thickens to the colour of wine and a veil closes over
    // the sky. Walking back out gives the day back exactly as it was. It also keeps the hollow's own things
    // moving: the crystal heart turns over its shrine, the seal in the floor breathes, the seal in the
    // gate turns.
    public sealed class HollowMood : MonoBehaviour
    {
        // Violet from above and from the dimmed sun, so the red of the hollow's own lights is the only warm thing in it.
        static readonly Color Sky = new Color(.3f, .25f, .44f), Horizon = new Color(.27f, .16f, .3f), Earth = new Color(.13f, .07f, .12f);
        static readonly Color Air = new Color(.15f, .06f, .12f), Dusk = new Color(.78f, .62f, 1f);
        const float Thick = .017f, Dim = .62f;
        static readonly int Amount = Shader.PropertyToID("_Amount"), Glow = Shader.PropertyToID("_Glow");

        Transform eye; Light sun;
        float weight; bool held;
        Color skyWas, horizonWas, earthWas, airWas, sunWas; float thickWas, powerWas;
        Transform veil; Material veilLook; Mesh dome;
        Transform heart, gateSeal; Vector3 heartRest; Quaternion sealRest;
        Renderer floorSeal; MaterialPropertyBlock breath; float sealGlow, turned;
        // What the queen's court (HollowBoss) does to the shrine: how far the heart has risen out of its
        // claws, how fast it turns, whether it is there at all, and how hard the seal in the floor burns.
        [System.NonSerialized] public float HeartRise, HeartSpin = 1, SealPower = 1;
        [System.NonSerialized] public bool HeartShown = true;

        public void Begin(Transform viewer)
        {
            eye = viewer;
            var found = GameObject.Find("Heart crystal");
            if (found) { heart = found.transform; heartRest = heart.localPosition; }
            found = GameObject.Find("Gate seal");
            if (found) { gateSeal = found.transform; sealRest = gateSeal.localRotation; }
            found = GameObject.Find("Floor seal");
            if (found && found.TryGetComponent(out floorSeal)) { breath = new MaterialPropertyBlock(); sealGlow = floorSeal.sharedMaterial.GetFloat(Glow); }
            var shader = Resources.Load<Shader>("TrailFoes/HollowVeil");
            if (!shader || !shader.isSupported) return;
            veilLook = new Material(shader) { name = "Hollow veil" };
            veilLook.SetColor("_Low", Air);
            dome = Dome();
            veil = new GameObject("Hollow veil").transform;
            veil.SetParent(transform, false);
            veil.gameObject.AddComponent<MeshFilter>().sharedMesh = dome;
            var drawn = veil.gameObject.AddComponent<MeshRenderer>();
            drawn.sharedMaterial = veilLook; drawn.shadowCastingMode = ShadowCastingMode.Off; drawn.receiveShadows = false;
            drawn.lightProbeUsage = LightProbeUsage.Off; drawn.reflectionProbeUsage = ReflectionProbeUsage.Off;
            veil.gameObject.SetActive(false);
        }

        // A ball of radius one, seen from within.
        static Mesh Dome()
        {
            const int round = 24, rise = 12;
            var v = new Vector3[(round + 1) * (rise + 1)]; var t = new int[round * rise * 6];
            for (int y = 0; y <= rise; y++)
                for (int x = 0; x <= round; x++)
                {
                    float up = Mathf.PI * y / rise - Mathf.PI * .5f, about = Mathf.PI * 2 * x / round;
                    v[y * (round + 1) + x] = new Vector3(Mathf.Cos(up) * Mathf.Cos(about), Mathf.Sin(up), Mathf.Cos(up) * Mathf.Sin(about));
                }
            for (int y = 0, k = 0; y < rise; y++)
                for (int x = 0; x < round; x++, k += 6)
                {
                    int a = y * (round + 1) + x, b = a + 1, c = a + round + 1, d = c + 1;
                    t[k] = a; t[k + 1] = c; t[k + 2] = b; t[k + 3] = b; t[k + 4] = c; t[k + 5] = d;
                }
            var mesh = new Mesh { name = "Hollow veil", vertices = v, triangles = t };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2);
            return mesh;
        }

        static float Edge(float from, float to, float v) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, v));

        // How far into the hollow's own air a point is: nothing in the valley, all of it from a third of
        // the way up the road and anywhere in the hollow.
        static float Depth(Vector3 p)
        {
            var road = HuntMap.Roads[HuntMap.ToHollow];
            float fromGround = new Vector2(p.x - HuntMap.Hollow.x, p.z - HuntMap.Hollow.z).magnitude;
            float inHollow = 1 - Edge(HuntMap.Radius + 4, HuntMap.Radius + 16, fromGround);
            Vector3 along = (road.to - road.from).normalized;
            float gone = Vector3.Dot(p - road.from, along), off = HuntMap.FromRoad(road, p.x, p.z);
            float onRoad = Edge(-3, 30, gone) * (1 - Edge(road.half + 2, road.half + 9, off));
            return Mathf.Max(inHollow, onRoad);
        }

        void Hold()
        {
            if (!sun) sun = RenderSettings.sun;
            skyWas = RenderSettings.ambientSkyColor; horizonWas = RenderSettings.ambientEquatorColor; earthWas = RenderSettings.ambientGroundColor;
            airWas = RenderSettings.fogColor; thickWas = RenderSettings.fogDensity;
            if (sun) { sunWas = sun.color; powerWas = sun.intensity; }
            held = true;
        }

        void Paint(float w)
        {
            RenderSettings.ambientSkyColor = Color.Lerp(skyWas, Sky, w);
            RenderSettings.ambientEquatorColor = Color.Lerp(horizonWas, Horizon, w);
            RenderSettings.ambientGroundColor = Color.Lerp(earthWas, Earth, w);
            RenderSettings.fogColor = Color.Lerp(airWas, Air, w);
            RenderSettings.fogDensity = Mathf.Lerp(thickWas, Thick, w);
            if (sun) { sun.color = Color.Lerp(sunWas, Dusk, w); sun.intensity = Mathf.Lerp(powerWas, powerWas * Dim, w); }
            if (veil)
            {
                bool shown = w > .004f;
                if (veil.gameObject.activeSelf != shown) veil.gameObject.SetActive(shown);
                veilLook.SetFloat(Amount, w);
            }
        }

        void Release()
        {
            if (!held) return;
            Paint(0); held = false; weight = 0;
        }

        void LateUpdate()
        {
            float now = Time.time;
            if (heart)
            {
                if (heart.gameObject.activeSelf != HeartShown) heart.gameObject.SetActive(HeartShown);
                turned = Mathf.Repeat(turned + Time.deltaTime * 24 * HeartSpin, 360);
                heart.localPosition = heartRest + Vector3.up * (Mathf.Sin(now * .9f) * .12f + HeartRise);
                heart.localRotation = Quaternion.Euler(0, turned, 0);
            }
            if (gateSeal) gateSeal.localRotation = sealRest * Quaternion.Euler(0, now * 9, 0);
            if (floorSeal)
            {
                breath.SetFloat(Glow, sealGlow * SealPower * (.74f + .26f * Mathf.Sin(now * (1.15f + .9f * Mathf.Max(0, SealPower - 1)))));
                floorSeal.SetPropertyBlock(breath);
            }
            if (!eye) return;
            Vector3 p = eye.position;
            // The hall far to the south sets its own light; nothing of the hollow's is carried there.
            float want = HuntMap.OnGateRoad(p) ? 0 : Depth(p);
            if (want <= 0 && weight < .003f) { Release(); return; }
            if (!held) Hold();
            weight = Mathf.Lerp(weight, want, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 2.2f));
            if (HuntMap.OnGateRoad(p)) { Release(); return; }
            Paint(weight);
            if (veil)
            {
                var view = Camera.main;
                veil.position = p;
                veil.localScale = Vector3.one * Mathf.Min(232f, (view ? view.farClipPlane : 280f) * .83f);
            }
        }

        void OnDisable() { Release(); if (veil) veil.gameObject.SetActive(false); }

        void OnDestroy()
        {
            if (veilLook) Destroy(veilLook);
            if (dome) Destroy(dome);
        }
    }
}
