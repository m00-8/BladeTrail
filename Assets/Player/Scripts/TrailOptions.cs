using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace BladeTrail
{
    // The options panel: a world-space canvas that opens in front of the player on the left menu
    // button (O on a keyboard) and is pressed with a fingertip (XR Poke Interactor on each hand,
    // through the XR UI Input Module and a Tracked Device Graphic Raycaster on the canvas).
    //
    //   Turn            Snap Turn or Continuous Turn
    //   Snap angle      15 to 90 degrees
    //   Turn speed      30 to 240 degrees a second, for Continuous Turn
    //   Vignette        off, light, medium or strong: the view narrows while the player is moved or turned
    //   Status panels   on the wrist and only when something changes, or always in view (TrailHudComfort)
    //   Defaults, restart the game, close
    //
    // What is chosen is kept between runs (PlayerPrefs). Like the rest of the game it builds itself at play.
    public sealed class TrailOptions : MonoBehaviour
    {
        const string Key = "BladeTrail.Option.";
        static readonly Color Sheet = new Color(.05f, .11f, .13f, .94f), Plate = new Color(.12f, .24f, .27f, 1f),
            Lit = new Color(.25f, 1f, .9f, 1f), Ink = new Color(.86f, 1f, .97f, 1f), Dark = new Color(.03f, .1f, .1f, 1f), Warn = new Color(.9f, .42f, .32f, 1f);
        static readonly float[] Shut = { 2f, .72f, .52f, .37f };   // how far the vignette closes, by level
        static readonly string[] ShutName = { "끔", "약", "중", "강" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!FindFirstObjectByType<TrailWalker>()) return;
            new GameObject("Blade Trail • options").AddComponent<TrailOptions>();
        }

        // The settings.
        bool smooth; float snapAngle = 30, turnRate = 90; int vignette = 1;
        // The status panels always in view, as they used to be, instead of on the wrist. Read by TrailHudComfort.
        public static bool HudAlways { get; private set; }
        // How large the status sheet is in the view, against the size it is built at (which reaches past what the lenses show clearly).
        public static float HudSize { get; private set; } = .7f;
        Image hudWristPlate, hudAlwaysPlate; Text hudSizeText;

        TrailXR xr; RigDriver rig; Camera eye; Font font;
        InputAction open;
        Transform panel; Canvas canvas;
        readonly List<XRPokeInteractor> pokes = new List<XRPokeInteractor>();
        Image snapPlate, smoothPlate; Text snapText, rateText, restartText; CanvasGroup snapRow, rateRow;
        readonly Image[] shutPlate = new Image[4];
        Material shade; Transform card; float shutNow = 2f; Vector3 wasAt; float wasYaw; bool wasSet, applied;
        float restartAsked = -9;

        IEnumerator Start()
        {
            Load();
            open = new InputAction("Options", InputActionType.Button, "<XRController>{LeftHand}/menu");
            open.AddBinding("<XRController>{LeftHand}/{MenuButton}");
            open.AddBinding("<XRController>{LeftHand}/start");
            open.AddBinding("<Keyboard>/o");
            open.Enable();
            font = Resources.Load<Font>("TrailHud/TrailHangul");
            // The walker builds the rig in its own Start.
            float until = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < until && !(rig = FindFirstObjectByType<RigDriver>())) yield return null;
            xr = rig as TrailXR;
            Debug.Log("[TrailOptions] Ready. Left menu button or O opens the options.");
        }

        void Load()
        {
            smooth = PlayerPrefs.GetInt(Key + "Smooth", 0) == 1;
            snapAngle = PlayerPrefs.GetFloat(Key + "SnapAngle", 30);
            turnRate = PlayerPrefs.GetFloat(Key + "TurnRate", 90);
            vignette = Mathf.Clamp(PlayerPrefs.GetInt(Key + "Vignette", 1), 0, 3);
            HudAlways = PlayerPrefs.GetInt(Key + "HudAlways", 0) == 1;
            HudSize = Mathf.Clamp(PlayerPrefs.GetFloat(Key + "HudSize", .7f), .5f, 1f);
        }

        void Save()
        {
            PlayerPrefs.SetInt(Key + "Smooth", smooth ? 1 : 0);
            PlayerPrefs.SetFloat(Key + "SnapAngle", snapAngle);
            PlayerPrefs.SetFloat(Key + "TurnRate", turnRate);
            PlayerPrefs.SetInt(Key + "Vignette", vignette);
            PlayerPrefs.SetInt(Key + "HudAlways", HudAlways ? 1 : 0);
            PlayerPrefs.SetFloat(Key + "HudSize", HudSize);
            PlayerPrefs.Save();
        }

        // What was chosen is handed to the rig, and the panel is made to say the same.
        void Apply()
        {
            if (xr && xr.TurnReady)
            {
                if (xr.SmoothTurning != smooth) xr.SetSmoothTurning(smooth);
                xr.SnapAngle = snapAngle; xr.SmoothTurnRate = turnRate;
                applied = true;
            }
            if (!xr) applied = true;
            if (!panel) return;
            snapPlate.color = smooth ? Plate : Lit; smoothPlate.color = smooth ? Lit : Plate;
            snapPlate.GetComponentInChildren<Text>().color = smooth ? Ink : Dark;
            smoothPlate.GetComponentInChildren<Text>().color = smooth ? Dark : Ink;
            snapText.text = Mathf.RoundToInt(snapAngle) + "°";
            rateText.text = Mathf.RoundToInt(turnRate) + "°/초";
            snapRow.alpha = smooth ? .35f : 1; rateRow.alpha = smooth ? 1 : .35f;
            for (int i = 0; i < 4; i++)
            {
                shutPlate[i].color = i == vignette ? Lit : Plate;
                shutPlate[i].GetComponentInChildren<Text>().color = i == vignette ? Dark : Ink;
            }
            hudWristPlate.color = HudAlways ? Plate : Lit; hudAlwaysPlate.color = HudAlways ? Lit : Plate;
            hudWristPlate.GetComponentInChildren<Text>().color = HudAlways ? Ink : Dark;
            hudAlwaysPlate.GetComponentInChildren<Text>().color = HudAlways ? Dark : Ink;
            hudSizeText.text = Mathf.RoundToInt(HudSize * 100) + "%";
        }

        void Set(System.Action change)
        {
            change();
            snapAngle = Mathf.Clamp(snapAngle, 15, 90); turnRate = Mathf.Clamp(turnRate, 30, 240); HudSize = Mathf.Clamp(Mathf.Round(HudSize * 10) / 10f, .5f, 1f);
            Save(); Apply();
            if (rig) { rig.Buzz(true, .25f, .03f); rig.Buzz(false, .25f, .03f); }
        }

        // ---------------------------------------------------------------- the panel

        void Build()
        {
            // Made with its RectTransform: a canvas added to a plain object replaces the Transform it had.
            panel = new GameObject("Options panel", typeof(RectTransform)).transform;
            canvas = panel.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = eye;
            canvas.sortingOrder = 20;
            panel.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
            var sheet = (RectTransform)panel;
            sheet.sizeDelta = new Vector2(560, 800);
            panel.localScale = Vector3.one * .001f;
            Box(sheet, "Sheet", 0, 0, 560, 800, Sheet).raycastTarget = false;
            Words(sheet, "설정", 0, 360, 400, 50, 34, Ink);
            Box(sheet, "Rule", 0, 328, 500, 2, Lit).raycastTarget = false;

            Words(sheet, "턴 방식", -180, 275, 160, 40, 22, Ink, TextAnchor.MiddleLeft);
            snapPlate = Press(sheet, "스냅 턴", 10, 275, 150, 56, () => Set(() => smooth = false));
            smoothPlate = Press(sheet, "연속 턴", 175, 275, 150, 56, () => Set(() => smooth = true));

            snapRow = Row(sheet, "Snap angle", 195);
            Words(snapRow.transform, "스냅 각도", -180, 0, 160, 40, 22, Ink, TextAnchor.MiddleLeft);
            Press(snapRow.transform, "−", -5, 0, 64, 56, () => Set(() => snapAngle -= 15));
            snapText = Words(snapRow.transform, "", 92, 0, 110, 40, 24, Ink);
            Press(snapRow.transform, "+", 190, 0, 64, 56, () => Set(() => snapAngle += 15));

            rateRow = Row(sheet, "Turn speed", 115);
            Words(rateRow.transform, "연속 턴 감도", -180, 0, 170, 40, 22, Ink, TextAnchor.MiddleLeft);
            Press(rateRow.transform, "−", -5, 0, 64, 56, () => Set(() => turnRate -= 15));
            rateText = Words(rateRow.transform, "", 92, 0, 120, 40, 24, Ink);
            Press(rateRow.transform, "+", 190, 0, 64, 56, () => Set(() => turnRate += 15));

            Words(sheet, "시야 좁히기", -180, 35, 170, 40, 22, Ink, TextAnchor.MiddleLeft);
            for (int i = 0; i < 4; i++) { int level = i; shutPlate[i] = Press(sheet, ShutName[i], -22 + i * 74, 35, 66, 56, () => Set(() => vignette = level)); }
            Words(sheet, "이동하거나 회전할 때 시야 가장자리를 가려 멀미를 줄입니다", 0, -12, 500, 30, 15, new Color(.6f, .8f, .78f));

            Words(sheet, "상태창", -180, -75, 170, 40, 22, Ink, TextAnchor.MiddleLeft);
            hudWristPlate = Press(sheet, "손목", 10, -75, 150, 56, () => Set(() => HudAlways = false));
            hudAlwaysPlate = Press(sheet, "항상 표시", 175, -75, 150, 56, () => Set(() => HudAlways = true));
            Words(sheet, "손목: 변화가 있을 때만 잠깐 뜨고, 빈손을 얼굴 쪽으로 들면 전부 보입니다", 0, -122, 520, 30, 15, new Color(.6f, .8f, .78f));

            Words(sheet, "상태창 크기", -180, -180, 170, 40, 22, Ink, TextAnchor.MiddleLeft);
            Press(sheet, "−", -5, -180, 64, 56, () => Set(() => HudSize -= .1f));
            hudSizeText = Words(sheet, "", 92, -180, 110, 40, 24, Ink);
            Press(sheet, "+", 190, -180, 64, 56, () => Set(() => HudSize += .1f));
            Words(sheet, "가장자리가 시야 밖으로 나가 안 보이면 줄이세요", 0, -224, 520, 30, 15, new Color(.6f, .8f, .78f));

            Press(sheet, "기본값으로", -130, -275, 230, 60, () => Set(() => { smooth = false; snapAngle = 30; turnRate = 90; vignette = 1; HudAlways = false; HudSize = .7f; }));
            var again = Press(sheet, "게임 재시작", 130, -275, 230, 60, Restart);
            restartText = again.GetComponentInChildren<Text>();
            Press(sheet, "닫기", 0, -350, 230, 60, () => Show(false));
        }

        static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h);
            return r;
        }

        static Image Box(Transform parent, string name, float x, float y, float w, float h, Color colour)
        {
            var image = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.color = colour;
            return image;
        }

        Text Words(Transform parent, string text, float x, float y, float w, float h, int size, Color colour, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var t = Rect(parent, "Words", x, y, w, h).gameObject.AddComponent<Text>();
            t.text = text; t.font = font ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size; t.color = colour; t.alignment = anchor; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        static CanvasGroup Row(Transform parent, string name, float y)
        {
            return Rect(parent, name, 0, y, 520, 64).gameObject.AddComponent<CanvasGroup>();
        }

        Image Press(Transform parent, string label, float x, float y, float w, float h, UnityEngine.Events.UnityAction act)
        {
            var plate = Box(parent, label, x, y, w, h, Plate);
            var button = plate.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            var tints = button.colors; tints.highlightedColor = new Color(.8f, 1f, .96f); tints.pressedColor = new Color(.55f, .8f, .76f); tints.fadeDuration = .05f;
            button.colors = tints;
            button.onClick.AddListener(act);
            Words(plate.transform, label, 0, 0, w, h, 24, Ink);
            return plate;
        }

        // A fingertip on each hand, for the canvas only: it takes no part in anything else.
        void Fingers()
        {
            var events = FindFirstObjectByType<EventSystem>();
            if (!events) events = new GameObject("EventSystem").AddComponent<EventSystem>();
            var module = events.GetComponent<XRUIInputModule>();
            if (!module) module = events.gameObject.AddComponent<XRUIInputModule>();
            foreach (var other in events.GetComponents<BaseInputModule>()) if (other != module) other.enabled = false;
            if (!xr) return;
            foreach (var hand in xr.GetComponentsInChildren<XRDirectInteractor>(true))
            {
                bool left = hand.handedness == InteractorHandedness.Left;
                var tip = new GameObject(left ? "Left Poke" : "Right Poke");
                tip.SetActive(false);
                tip.transform.SetParent(hand.transform.parent, false);
                var poke = tip.AddComponent<XRPokeInteractor>();
                poke.interactionManager = hand.interactionManager;
                poke.handedness = hand.handedness;
                poke.interactionLayers = 0;
                poke.physicsLayerMask = 0;
                poke.enableUIInteraction = true;
                poke.pokeDepth = .04f; poke.pokeHoverRadius = .02f; poke.pokeInteractionOffset = .005f;
                pokes.Add(poke);
            }
        }

        // The fingertip is out along the way the controller points, where the glove's forefinger ends.
        void PlaceFingers()
        {
            foreach (var poke in pokes)
            {
                if (!poke) continue;
                Quaternion aim = rig ? rig.BowInPalm(poke.handedness == InteractorHandedness.Left) : Quaternion.identity;
                poke.transform.localRotation = aim;
                poke.transform.localPosition = aim * new Vector3(0, 0, .09f);
            }
        }

        void Show(bool on)
        {
            if (on && !panel)
            {
                eye = Camera.main ? Camera.main : FindFirstObjectByType<Camera>();
                if (!eye) return;
                Build(); Fingers();
            }
            if (!panel) return;
            if (on)
            {
                Vector3 flat = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up);
                flat = flat.sqrMagnitude > .01f ? flat.normalized : Vector3.forward;
                // It stays with the rig, so turning to try a setting does not leave it behind.
                panel.SetParent(eye.transform.parent, true);
                panel.SetPositionAndRotation(eye.transform.position + flat * .55f + Vector3.down * .18f, Quaternion.LookRotation(flat) * Quaternion.Euler(12, 0, 0));
                restartAsked = -9; restartText.text = "게임 재시작"; restartText.color = Ink;
                Apply();
            }
            panel.gameObject.SetActive(on);
            foreach (var poke in pokes) if (poke) poke.gameObject.SetActive(on);
            if (rig) { rig.Buzz(true, .3f, .04f); }
        }

        // Asked twice within three seconds, so a stray finger does not throw the run away.
        void Restart()
        {
            if (Time.unscaledTime - restartAsked > 3f)
            {
                restartAsked = Time.unscaledTime; restartText.text = "한 번 더 누르면 재시작"; restartText.color = Warn;
                if (rig) { rig.Buzz(true, .4f, .06f); rig.Buzz(false, .4f, .06f); }
                return;
            }
            Show(false);
            if (rig && rig.OnRestart != null) rig.OnRestart();
        }

        // ---------------------------------------------------------------- the vignette

        void Vignette(float dt)
        {
            if (!eye) eye = Camera.main;
            if (!eye || !xr) return;
            Transform body = xr.transform;
            float yaw = body.eulerAngles.y;
            bool moved = wasSet && ((body.position - wasAt).magnitude / dt > .35f || Mathf.Abs(Mathf.DeltaAngle(wasYaw, yaw)) / dt > 25f);
            wasAt = body.position; wasYaw = yaw; wasSet = true;
            float want = moved && vignette > 0 && !TrailOpening.Running ? Shut[vignette] : 2f;
            // Quick to close, slow to open again.
            shutNow = Mathf.MoveTowards(shutNow, want, dt * (want < shutNow ? 6f : 1.6f));
            if (shutNow >= 1.95f && !card) return;
            if (!card)
            {
                var shader = Resources.Load<Shader>("TrailOptions/Vignette");
                if (!shader) return;
                shade = new Material(shader);
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Comfort vignette";
                Destroy(quad.GetComponent<Collider>());
                card = quad.transform;
                card.SetParent(eye.transform, false);
                card.localPosition = new Vector3(0, 0, .25f);
                var draw = quad.GetComponent<MeshRenderer>();
                draw.sharedMaterial = shade;
                draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; draw.receiveShadows = false;
            }
            bool seen = shutNow < 1.95f;
            if (card.gameObject.activeSelf != seen) card.gameObject.SetActive(seen);
            if (seen) shade.SetFloat("_Open", shutNow);
        }

        void Update()
        {
            if (!rig) return;
            if (!applied) Apply();
            // T on the keyboard changes the turn too; keep in step with it.
            if (xr && applied && xr.SmoothTurning != smooth) { smooth = xr.SmoothTurning; Save(); Apply(); }
            if (open.WasPressedThisFrame() && !TrailOpening.Running) Show(!(panel && panel.gameObject.activeSelf));
            if (panel && panel.gameObject.activeSelf) PlaceFingers();
            Vignette(Mathf.Max(Time.unscaledDeltaTime, 1e-4f));
        }

        void OnDestroy()
        {
            open?.Dispose();
            if (panel) Destroy(panel.gameObject);
            if (card) Destroy(card.gameObject);
            if (shade) Destroy(shade);
        }
    }
}
