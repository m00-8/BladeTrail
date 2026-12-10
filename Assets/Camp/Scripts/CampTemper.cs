using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // A weapon given to the smith to be made into a better one. The customer's own weapon is put out of
    // sight and a copy of it goes through the work in its place: it leaves the hand for the smith's tongs,
    // is carried to the anvil and beaten, and with the blows it takes on the look of the ware that was
    // paid for, part by part, glowing hotter each time (TrailFX/Temper). Then it comes back, cooling as it
    // comes, and the weapon in the hand is shown again, now wearing all of that look.
    // What a blow shows is cut thin, as the archer's skills are: a star of fine rays where the hammer
    // lands and, on the last blow, a hairline ring thrown out over the anvil. The sparks are the anvil's own.
    [DisallowMultipleComponent]
    public sealed class CampTemper : MonoBehaviour
    {
        public enum Stage { Waiting, Handing, Working, Returning }
        public Stage State { get; private set; }
        public int Blow { get; private set; }
        public int Blows { get; private set; }
        // A blow has landed: which, of how many, and where.
        public event System.Action<int, int, Vector3> Struck;
        // The weapon is in the hand again, as the ware it was made into.
        public event System.Action Returned;

        CampForge forge; CampKeeper smith; CampForge.Ware ware; GameObject weapon; Transform visual, piece;
        float since, heat, heatFrom, flight;
        Vector3 fromAt; Quaternion fromTurn = Quaternion.identity;
        bool cool;

        // The look goes on in this order, spread over the blows so that the last of it lands with the last.
        static readonly CampForge.Fit[] Steps =
            { CampForge.Fit.Limbs, CampForge.Fit.Riser, CampForge.Fit.LimbFittings, CampForge.Fit.RiserFittings | CampForge.Fit.Cord };
        int stepped;

        const float HandTime = .5f, ReturnTime = .6f, TooFar = 9f;
        static readonly int HeatId = Shader.PropertyToID("_Heat"), BurnId = Shader.PropertyToID("_Burn"), CoreId = Shader.PropertyToID("_Core");
        static readonly Color Ember = new Color(1f, .43f, .1f), Glow = new Color(1f, .9f, .7f), Moon = new Color(.78f, .96f, 1f);

        Shader hotShader;
        readonly Dictionary<Material, Material> hot = new Dictionary<Material, Material>();
        readonly Dictionary<Renderer, float> flash = new Dictionary<Renderer, float>();
        readonly List<Renderer> skins = new List<Renderer>();
        MaterialPropertyBlock block;

        Light lamp; float pulse, lampNear = 1;
        Mesh starMesh, ringMesh; Material shine;
        Transform star, star2, ring; MaterialPropertyBlock shineBlock; float starAt = -9, starSize, starTurn, ringAt = -9;
        static readonly int ColourId = Shader.PropertyToID("_Color");
        static readonly float[] StarCut = { 1f, .34f, .62f, .3f, .82f, .36f };

        // The smith is asked to work `visual`, the seen part of `weapon`, into `ware`. Null when the smith
        // cannot take it just now.
        public static CampTemper Begin(CampForge forge, CampKeeper smith, CampForge.Ware ware, GameObject weapon, Transform visual, int blows)
        {
            if (!forge || !smith || ware == null || !ware.node || !weapon || !visual || !smith.Commission(blows)) return null;
            var work = forge.gameObject.AddComponent<CampTemper>();
            work.forge = forge; work.smith = smith; work.ware = ware; work.weapon = weapon; work.visual = visual; work.Blows = blows;
            work.cool = ware.tier >= WarriorRun.PurifierTier;
            forge.Promise(ware);
            smith.Struck += work.OnBlow;
            return work;
        }

        void Awake()
        {
            block = new MaterialPropertyBlock(); shineBlock = new MaterialPropertyBlock();
            hotShader = Resources.Load<Shader>("TrailFX/Temper");
            if (hotShader && !hotShader.isSupported) hotShader = null;
        }

        void OnDestroy()
        {
            if (smith) smith.Struck -= OnBlow;
            // Cut short (the scene is going): the weapon is at least seen again.
            if (visual && !visual.gameObject.activeSelf) visual.gameObject.SetActive(true);
            if (piece) Destroy(piece.gameObject);
            foreach (var m in hot.Values) if (m) Destroy(m);
            if (lamp) Destroy(lamp.gameObject);
            foreach (var t in new[] { star, star2, ring }) if (t) Destroy(t.gameObject);
            if (starMesh) Destroy(starMesh); if (ringMesh) Destroy(ringMesh); if (shine) Destroy(shine);
        }

        // ---------------------------------------------------------------- the piece

        // The copy that is worked, standing exactly where the weapon is, and the weapon put out of sight.
        void Take()
        {
            piece = Instantiate(visual.gameObject).transform;
            piece.name = "Work on the anvil";
            piece.SetParent(null, false);
            piece.SetPositionAndRotation(visual.position, visual.rotation);
            piece.localScale = visual.lossyScale;
            visual.gameObject.SetActive(false);
            Heat();
            fromAt = piece.position; fromTurn = piece.rotation;
        }

        // Every skin of the piece is one that can glow; new parts are found and start white hot.
        void Heat(float start = 0)
        {
            if (!hotShader || !piece) return;
            foreach (var r in piece.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var plain = mats[i];
                    if (!plain || plain.shader == hotShader) continue;
                    Material m;
                    if (!hot.TryGetValue(plain, out m))
                    {
                        m = new Material(hotShader) { name = plain.name + " (hot)" };
                        if (plain.HasProperty("_Color")) m.color = plain.color;
                        if (plain.HasProperty("_MainTex")) { m.mainTexture = plain.mainTexture; m.mainTextureScale = plain.mainTextureScale; m.mainTextureOffset = plain.mainTextureOffset; }
                        if (plain.HasProperty("_BumpMap") && plain.GetTexture("_BumpMap"))
                        {
                            m.SetTexture("_BumpMap", plain.GetTexture("_BumpMap"));
                            if (plain.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", plain.GetFloat("_BumpScale"));
                        }
                        if (plain.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", plain.GetFloat("_Glossiness"));
                        if (plain.HasProperty("_Metallic")) m.SetFloat("_Metallic", plain.GetFloat("_Metallic"));
                        if (plain.HasProperty("_EmissionColor") && plain.IsKeywordEnabled("_EMISSION")) m.SetColor("_EmissionColor", plain.GetColor("_EmissionColor"));
                        hot[plain] = m;
                    }
                    mats[i] = m; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
                if (!skins.Contains(r)) { skins.Add(r); if (start > 0) flash[r] = start; }
                else if (changed && start > 0) flash[r] = start;
            }
        }

        void Glowing(float dt)
        {
            if (!hotShader || !piece) return;
            Color burn = Ember, core = cool && Blow >= Blows ? Moon : Glow;
            for (int i = skins.Count - 1; i >= 0; i--)
            {
                var r = skins[i];
                if (!r) { skins.RemoveAt(i); continue; }
                float f;
                if (flash.TryGetValue(r, out f)) { f = Mathf.Max(0, f - dt * 2.6f); if (f <= 0) flash.Remove(r); else flash[r] = f; }
                block.Clear();
                block.SetFloat(HeatId, Mathf.Max(heat, f)); block.SetColor(BurnId, burn); block.SetColor(CoreId, core);
                r.SetPropertyBlock(block);
            }
        }

        // ---------------------------------------------------------------- the blows

        void OnBlow(int blow, int of, Vector3 where)
        {
            if (State != Stage.Working || !piece) return;
            Blow = blow; Blows = of;
            bool last = blow >= of;
            // As much of the new look as this blow has earned.
            int due = last ? Steps.Length : blow * Steps.Length / of;
            float fresh = last ? 2.2f : 1.7f;
            while (stepped < due)
            {
                var step = Steps[stepped++];
                CampForge.Dress(ware.node, piece, step);
                Heat(fresh);
                // The wood itself flares where it has changed.
                foreach (var r in skins)
                    if (r && r.name != CampForge.Fitting && ((step & CampForge.Fit.Limbs) != 0 && r.name.EndsWith("Limb") || (step & CampForge.Fit.Riser) != 0 && !r.name.EndsWith("Limb")))
                        flash[r] = fresh;
            }
            // Hotter with every blow, and white for a moment on the last.
            heat = last ? 2.1f : Mathf.Max(heat, .32f + .68f * blow / of);
            // The last blow lights the forge more than the others, but it does not white the room out.
            pulse = last ? 1.35f : 1f;
            Shine(where, last);
            if (Struck != null) Struck(blow, of, where);
        }

        // ---------------------------------------------------------------- light

        void Shine(Vector3 where, bool last)
        {
            var eye = Camera.main;
            // What is thrown out by a blow is kept small for anyone standing right at the anvil.
            float near = eye ? Mathf.Clamp01((Vector3.Distance(eye.transform.position, where) - .8f) / 1.4f) : 1;
            if (!lamp)
            {
                lamp = new GameObject("Anvil flash").AddComponent<Light>();
                lamp.type = LightType.Point; lamp.shadows = LightShadows.None; lamp.range = 5.5f; lamp.intensity = 0;
            }
            lamp.transform.position = where + Vector3.up * .28f; lampNear = Mathf.Lerp(.5f, 1, near);
            if (!shine)
            {
                var shader = Resources.Load<Shader>("TrailFX/SkillGlow");
                if (!shader) shader = Resources.Load<Shader>("TrailFX/Sigil");
                if (!shader) return;
                shine = new Material(shader) { name = "Anvil • shine" };
                if (shine.HasProperty("_Soft")) shine.SetFloat("_Soft", 1.3f);
                starMesh = Rays("Anvil • star", 12, .05f, .016f, StarCut);
                ringMesh = Hairline("Anvil • ring", .965f, 72);
                star = Piece("Anvil star", starMesh); star2 = Piece("Anvil star, crossed", starMesh); ring = Piece("Anvil ring", ringMesh);
            }
            starAt = Time.time; starSize = (last ? 1.05f : .42f) * Mathf.Lerp(.35f, 1, near);
            star.position = star2.position = where;
            star.gameObject.SetActive(true); star2.gameObject.SetActive(last);
            starTurn = Random.value * 360f;
            if (last) { ringAt = Time.time; ring.position = where + Vector3.up * .02f; ring.rotation = Quaternion.Euler(90, 0, 0); ring.gameObject.SetActive(true); }
        }

        Transform Piece(string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = shine; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            go.SetActive(false);
            return go.transform;
        }

        void Shining(float dt)
        {
            pulse = Mathf.Max(0, pulse - dt * (pulse > 1 ? 2.2f : 5f));
            if (lamp)
            {
                bool onAnvil = State == Stage.Working && piece;
                Color tone = cool && Blow >= Blows ? Color.Lerp(Glow, Moon, .7f) : Color.Lerp(Ember, Glow, Mathf.Clamp01(pulse));
                lamp.color = tone;
                lamp.intensity = (onAnvil ? .5f * Mathf.Clamp01(heat) : 0) + 3.2f * pulse * lampNear;
            }
            var eye = Camera.main;
            float t = Time.time - starAt;
            if (star && star.gameObject.activeSelf)
            {
                float life = starSize > .6f ? .5f : .26f, k = t / life;
                if (k >= 1) { star.gameObject.SetActive(false); star2.gameObject.SetActive(false); }
                else
                {
                    // Out fast and gone: the rays reach their length in the first third and thin away.
                    float size = starSize * (1 - Mathf.Pow(1 - Mathf.Clamp01(k * 3f), 2f)) * (1 + .25f * k);
                    Color c = cool && Blow >= Blows ? Moon : Glow; c.a = (1 - k) * (1 - k);
                    foreach (var s in new[] { star, star2 })
                    {
                        if (!s.gameObject.activeSelf) continue;
                        // Flat to the eye, the second star turned between the rays of the first.
                        if (eye) s.rotation = Quaternion.LookRotation(eye.transform.position - s.position) * Quaternion.Euler(0, 0, starTurn + (s == star2 ? 15f : 0));
                        s.localScale = Vector3.one * size * (s == star2 ? .62f : 1);
                        shineBlock.Clear(); shineBlock.SetColor(ColourId, c);
                        s.GetComponent<Renderer>().SetPropertyBlock(shineBlock);
                    }
                }
            }
            if (ring && ring.gameObject.activeSelf)
            {
                float k = (Time.time - ringAt) / .55f;
                if (k >= 1) ring.gameObject.SetActive(false);
                else
                {
                    float size = Mathf.Lerp(.15f, 1.25f, 1 - (1 - k) * (1 - k));
                    ring.localScale = new Vector3(size, size, 1);
                    Color c = cool ? Moon : Glow; c.a = (1 - k) * .9f;
                    shineBlock.Clear(); shineBlock.SetColor(ColourId, c);
                    ring.GetComponent<Renderer>().SetPropertyBlock(shineBlock);
                }
            }
        }

        // Thin rays flat in XY about the origin, the longest reaching radius 1, each a sliver widest a
        // fifth of the way out; v runs across a ray, so it is bright along its middle.
        static Mesh Rays(string name, int count, float inner, float half, float[] cut)
        {
            var v = new Vector3[count * 4]; var uv = new Vector2[v.Length]; var tris = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2 / count, far = cut[i % cut.Length];
                Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0), across = new Vector3(-d.y, d.x, 0);
                float belly = inner + (far - inner) * .2f, w = half * (.55f + .45f * far);
                int b = i * 4, k = i * 6;
                v[b] = d * inner; v[b + 1] = d * belly + across * w; v[b + 2] = d * far; v[b + 3] = d * belly - across * w;
                uv[b] = new Vector2(0, .5f); uv[b + 1] = new Vector2(.2f, 1); uv[b + 2] = new Vector2(1, .5f); uv[b + 3] = new Vector2(.2f, 0);
                tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 2; tris[k + 3] = b; tris[k + 4] = b + 2; tris[k + 5] = b + 3;
            }
            var mesh = new Mesh { name = name, vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // A ring of radius 1 flat in XY, as thin as the gap between `inner` and 1; v runs across it.
        static Mesh Hairline(string name, float inner, int sides)
        {
            var v = new Vector3[(sides + 1) * 2]; var uv = new Vector2[v.Length]; var tris = new int[sides * 6];
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                v[i * 2] = d * inner; v[i * 2 + 1] = d;
                uv[i * 2] = new Vector2((float)i / sides, 0); uv[i * 2 + 1] = new Vector2((float)i / sides, 1);
            }
            for (int i = 0; i < sides; i++)
            {
                int b = i * 2, k = i * 6;
                tris[k] = b; tris[k + 1] = b + 1; tris[k + 2] = b + 2; tris[k + 3] = b + 1; tris[k + 4] = b + 3; tris[k + 5] = b + 2;
            }
            var mesh = new Mesh { name = name, vertices = v, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------------------------------------------------------- the way there and back

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!smith || !visual || !weapon) { Destroy(this); return; }
            switch (State)
            {
                case Stage.Waiting:
                    if (!smith.Offering) break;
                    Take();
                    State = Stage.Handing; since = 0;
                    break;
                case Stage.Handing:
                {
                    since += dt;
                    float k = Mathf.Clamp01(since / HandTime), ease = Mathf.SmoothStep(0, 1, k);
                    Vector3 to; Quaternion lying;
                    smith.Jaws(out to, out lying);
                    piece.SetPositionAndRotation(Vector3.Lerp(fromAt, to, ease) + Vector3.up * (Mathf.Sin(Mathf.PI * ease) * .2f), Quaternion.Slerp(fromTurn, lying, ease));
                    if (k < 1) break;
                    smith.Hand(piece);
                    State = Stage.Working;
                    break;
                }
                case Stage.Working:
                    // It cools a little between blows, and slowly once the work is done.
                    heat = Blow >= Blows ? Mathf.MoveTowards(heat, .3f, dt * (heat > 1 ? 2.4f : .28f)) : Mathf.Max(0, heat - dt * .07f);
                    if (!smith.Finished || !smith.Offering) break;
                    piece = smith.Collect();
                    if (!piece) { Destroy(this); return; }
                    fromAt = piece.position; fromTurn = piece.rotation;
                    flight = Vector3.Distance(fromAt, visual.position) > TooFar ? 0 : ReturnTime; heatFrom = heat;
                    State = Stage.Returning; since = 0;
                    break;
                case Stage.Returning:
                {
                    since += dt;
                    float k = flight > 0 ? Mathf.Clamp01(since / flight) : 1, ease = Mathf.SmoothStep(0, 1, k);
                    // It has cooled by the time it is in the hand: nothing glows under the eyes.
                    heat = heatFrom * (1 - ease);
                    piece.SetPositionAndRotation(Vector3.Lerp(fromAt, visual.position, ease) + Vector3.up * (Mathf.Sin(Mathf.PI * ease) * .2f), Quaternion.Slerp(fromTurn, visual.rotation, ease));
                    if (k < 1) break;
                    forge.Sell(ware, weapon);
                    visual.gameObject.SetActive(true);
                    Destroy(piece.gameObject); piece = null;
                    var done = Returned;
                    Destroy(this);
                    if (done != null) done();
                    return;
                }
            }
            Glowing(dt);
            Shining(dt);
        }
    }
}
