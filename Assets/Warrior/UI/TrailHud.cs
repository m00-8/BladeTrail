using UnityEngine;
using UnityEngine.UI;

namespace BladeTrail
{
    // World-space canvas at a fixed binocular reading distance. No raycaster, no EventSystem.
    public sealed class TrailHud : MonoBehaviour
    {
        const float Distance = 1.62f, Width = 1180f, Height = 780f;
        static readonly Color Ink = new Color32(13, 33, 44, 227);
        static readonly Color Night = new Color32(12, 28, 39, 245);
        static readonly Color Gold = new Color32(244, 199, 135, 255);
        static readonly Color Aqua = new Color32(101, 236, 212, 255);
        static readonly Color Paper = new Color32(254, 249, 228, 255);
        static readonly Color Track = new Color32(62, 83, 90, 255);
        static readonly Color Blood = new Color32(255, 128, 101, 255);

        Camera view;
        bool stereo;
        RectTransform sheet, top, bottom, result, toast, rival, guide, controlsPanel;
        RectTransform healthFill, foeFill, focusFill;
        Image pulse, curtain, healthLight, foeLight;
        Text placeText, hpText, goalText, foeText, foeHpText, focusText, itemText, helpText;
        Text toastText, outcome, timeText, retry;
        Font type;
        Material ink;
        int lastHp = -1, lastPotions = -1, lastEnemyHp = -1, lastMax = -1, lastCharge = -1;
        int elapsedSeconds = -1;
        bool hasOutcome, won;
        float pulseLeft, fadeLeft, lastAspect = -1, lastFov = -1;
        float introControlsUntil;
        bool controlsPinned;
        Color pulseColor;

        RectTransform fieldPanel;
        Text population, fieldStatus;
        string lastFieldStatus;
        int cachedBasic=-1,cachedSplit=-1,cachedQueue=-1,cachedBasicLimit=-1,cachedSplitLimit=-1;
        internal bool ShowDetails=true;
        internal bool InputCaptured;
        internal Transform Sheet => sheet;
        internal static Color PanelInk => Night;
        internal static Color Accent => Aqua;
        internal static Color Heading => Gold;
        internal static Color BodyText => Paper;

        public void Build(Camera cam, bool vr)
        {
            if (sheet != null || cam == null) return;
            view = cam; stereo = vr;
            type = Resources.Load<Font>("TrailHud/TrailHangul");
            if (type == null) type = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Shader shader = Resources.Load<Shader>("TrailHud/TrailOverlay");
            if (shader != null) ink = new Material(shader) { name = "Trail HUD • overlay" };
            sheet = Rect(cam.transform, "Trail • journey", 0, 0, Width, Height);
            sheet.localPosition = new Vector3(0, 0, Distance);
            Canvas canvas = sheet.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvas.sortingOrder = 32000;
            canvas.scaleFactor = 1f;
            Fit();

            top = Rect(sheet, "Journey status", 0, 0, Width, Height);
            float statusY = stereo ? 326 : 347;
            float statusHeight = stereo ? 78 : 54;
            var player = Panel(top, "You", -441, statusY, 264, statusHeight, Ink);
            Plate(player, "Spine", -130, 0, 4, statusHeight, Gold);
            placeText = Label(player, "Region", -28, 9, 176, 40, 23, Paper, TextAnchor.MiddleLeft);
            hpText = Label(player, "Health value", 88, 9, 60, 38, 21, Aqua, TextAnchor.MiddleRight);
            healthFill = Meter(player, "Health", 0, -18, 232, 7, Aqua, out healthLight);
            float goalWidth = stereo ? 596 : 478;
            guide = Panel(top, "Objective", 0, statusY, goalWidth, statusHeight, Ink);
            Plate(guide, "Compass", 0, statusHeight * .5f - 3, 78, 2, Gold);
            goalText = Label(guide, "Goal", 0, 0, goalWidth - 32, statusHeight - 9, 24, Paper);

            rival = Panel(top, "Opponent", 441, statusY, 264, statusHeight, Ink);
            Plate(rival, "Spine", 130, 0, 4, statusHeight, Blood);
            foeText = Label(rival, "Name", -31, 9, 169, 38, 22, Paper, TextAnchor.MiddleLeft);
            foeHpText = Label(rival, "Opponent HP", 81, 9, 70, 38, 20, Gold, TextAnchor.MiddleRight);
            foeFill = Meter(rival, "Vitality", 0, -18, 232, 7, Blood, out foeLight);

            bottom = Rect(sheet, "Controls", 0, 0, Width, Height);
            if (stereo)
            {
                controlsPanel = Panel(bottom, "Guide", -139, -330, 868, 72, Ink);
                helpText = Label(controlsPanel, "Input", 0, 0, 840, 65, 21, Paper);
                var supplies = Panel(bottom, "Supplies", 440, -330, 266, 72, Ink);
                focusText = Label(supplies, "Focus", -54, 9, 126, 34, 20, Aqua, TextAnchor.MiddleLeft);
                itemText = Label(supplies, "Potion", 69, 9, 96, 34, 20, Gold, TextAnchor.MiddleRight);
                focusFill = Meter(supplies, "Energy", 0, -17, 234, 6, Aqua, out _);
            }
            else
            {
                controlsPanel = Panel(bottom, "Guide", -248, -352, 650, 42, Ink);
                helpText = Label(controlsPanel, "Input", 0, 0, 622, 38, 21, Paper);
                introControlsUntil = Time.unscaledTime + 7f;
                var supplies = Panel(bottom, "Supplies", -441, 300, 264, 32, Ink);
                itemText = Label(supplies, "Potion", -77, 0, 90, 30, 19, Gold);
                focusText = Label(supplies, "Focus", 8, 0, 80, 30, 18, Aqua);
                Label(supplies, "Help key", 80, 0, 93, 30, 18, Paper).text = "F1 도움말";
            }

            fieldPanel=Panel(top,"Repeat field",-441,190,264,157,Ink);
            Plate(fieldPanel,"Edge",-130,0,4,157,Aqua);
            Label(fieldPanel,"Mode",0,57,242,32,24,Gold,TextAnchor.MiddleLeft).text="반복 테스트 모드";
            population=Label(fieldPanel,"Population",0,15,242,58,22,Paper,TextAnchor.MiddleLeft);
            fieldStatus=Label(fieldPanel,"Field status",0,-48,242,53,20,Aqua,TextAnchor.MiddleLeft);
            Active(fieldPanel,false);

            toast = Panel(sheet, "Feedback", 0, stereo ? -203 : 256, 540, 66, Night);
            Plate(toast, "Mark", -267, 0, 5, 66, Gold);
            toastText = Label(toast, "Message", 0, 0, 510, 60, 23, Paper);

            result = Panel(sheet, "Final result", 0, 0, 710, 280, Night);
            Plate(result, "Upper rule", 0, 138, 710, 4, Gold);
            Plate(result, "Divider", 0, -54, 610, 1, Track);
            Label(result, "Seal", 0, 98, 604, 40, 19, Gold).text = "B L A D E   T R A I L   /   V R";
            outcome = Label(result, "Result", 0, 43, 654, 79, 44, Paper);
            timeText = Label(result, "Duration", 0, -18, 617, 44, 23, Paper);
            retry = Label(result, "Restart", 0, -95, 650, 68, 22, Paper);

            pulse = Plate(sheet, "Feedback wash", 0, 0, 6800, 5600, Color.clear);
            curtain = Plate(sheet, "Travel fade", 0, 0, 6800, 5600, Color.clear);
            Active(pulse.rectTransform, false); Active(curtain.rectTransform, false);
            Active(result, false); Active(toast, false); Active(rival, false);
        }

        // All labels and bars are changed only on transitions. Calling Show every frame is safe.
        public void Show(string chapter, string objective, string controls, int hp, int enemyHp, int enemyMax,
            string enemyName, float charge, int potions, string message, bool finished, bool victory, float elapsed)
        {
            if (!sheet) return;
            Active(result, finished);
            Active(top, !finished); Active(bottom, !finished);
            Active(toast, !finished && !string.IsNullOrEmpty(message));
            if (finished)
            {
                if (!hasOutcome || won != victory)
                {
                    outcome.text = victory ? "수문장을 쓰러뜨렸습니다" : "여정이 멈췄습니다";
                    outcome.color = victory ? Aqua : Blood;
                    won = victory;
                }
                hasOutcome = true;
                int seconds = Mathf.Max(0, Mathf.FloorToInt(elapsed));
                if (elapsedSeconds != seconds)
                {
                    elapsedSeconds = seconds;
                    timeText.text = "플레이 시간    " + (seconds / 60).ToString("00") + " : " + (seconds % 60).ToString("00");
                }
                Set(retry, controls);
                return;
            }
            hasOutcome = false;
            Set(placeText, chapter); Set(goalText, objective); Set(helpText, controls);
            Set(toastText, message);
            Active(guide, !string.IsNullOrEmpty(objective));
            bool hostile = enemyMax > 0 && !string.IsNullOrEmpty(enemyName);
            Active(rival, hostile);
            if (hostile)
            {
                Set(foeText, enemyName);
                if (lastEnemyHp != enemyHp || lastMax != enemyMax)
                {
                    lastEnemyHp = enemyHp; lastMax = enemyMax;
                    float value = Mathf.Clamp01((float)enemyHp / enemyMax);
                    Bar(foeFill, value); foeHpText.text = Mathf.Max(0, enemyHp).ToString();
                    foeLight.color = value <= .5f ? Blood : Gold;
                }
            }
            hp = Mathf.Clamp(hp, 0, MaxHp);
            if (lastHp != hp || lastMaxHp != MaxHp)
            {
                lastHp = hp; lastMaxHp = MaxHp; hpText.text = hp.ToString();
                healthLight.color = hpText.color = hp * 4 <= MaxHp ? Blood : Aqua;
                Bar(healthFill, (float)hp / MaxHp);
            }
            if (lastPotions != potions * 16 + ManaPotions)
            {
                lastPotions = potions * 16 + ManaPotions; itemText.text = "체력 " + potions + " · 마력 " + ManaPotions;
            }
            int percent = Mathf.RoundToInt(Mathf.Clamp01(charge) * 100);
            if (lastCharge != percent)
            {
                lastCharge = percent;
                if (focusFill) Bar(focusFill, percent * .01f);
                focusText.text = !stereo && percent == 0 ? "" : percent >= 100 ? "충전 완료" : "충전 " + percent + "%";
            }
        }

        public int MaxHp = 100, ManaPotions;
        int lastMaxHp = -1;

        // Level and experience, under the purse.
        RectTransform rank, rankFill; Text rankText; int lastLevel = -1, lastXp = -1;
        public void ShowLevel(int level, int xp, int need, bool visible)
        {
            if (!sheet) return;
            if (!rank)
            {
                if (!visible) return;
                float height = stereo ? 38 : 32;
                rank = Panel(top, "Level", 441, (stereo ? 262 : 300) - height - 4, 264, height, Ink);
                Plate(rank, "Spine", 130, 0, 4, height, Aqua);
                rankText = Label(rank, "Level", -6, 4, 232, 26, 19, Paper, TextAnchor.MiddleRight);
                rankFill = Meter(rank, "Experience", 0, -height * .5f + 5, 232, 4, Aqua, out _);
            }
            Active(rank, visible);
            if (!visible || (lastLevel == level && lastXp == xp)) return;
            lastLevel = level; lastXp = xp;
            rankText.text = need > 0 ? "Lv." + level + "     경험치 " + xp + " / " + need : "Lv." + level + "     최고 레벨";
            Bar(rankFill, need > 0 ? (float)xp / need : 1);
        }

        // The purse, under the opponent plate.
        RectTransform purse; Text purseText; int lastGold = -1, lastMana = -1;
        public void ShowPurse(int gold, int mana, bool visible)
        {
            if (!sheet) return;
            if (!purse)
            {
                if (!visible) return;
                purse = Panel(top, "Purse", 441, stereo ? 262 : 300, 264, stereo ? 38 : 32, Ink);
                Plate(purse, "Spine", 130, 0, 4, stereo ? 38 : 32, Gold);
                purseText = Label(purse, "Gold", -6, 0, 232, 30, 20, Gold, TextAnchor.MiddleRight);
            }
            Active(purse, visible);
            if (lastGold != gold || lastMana != mana)
            {
                lastGold = gold; lastMana = mana;
                purseText.text = "마력 " + mana + " / " + WarriorRun.ManaCap + "     골드 " + gold + " G";
            }
        }

        // The three skills along the bottom: the key, the name, and the cost or the seconds left.
        RectTransform skillBar; readonly Text[] skillText = new Text[WarriorRun.SkillCount];
        static readonly Color Spent = new Color(.62f, .66f, .68f, .9f);
        public void ShowSkills(bool visible, string[] names, string[] keys, float[] waits, int mana)
        {
            if (!sheet) return;
            if (!skillBar)
            {
                if (!visible) return;
                float slot = stereo ? 268 : 166, height = stereo ? 40 : 42;
                skillBar = Panel(bottom, "Skills", stereo ? 0 : 330, stereo ? -268 : -352, slot * 3 + 12, height, Ink);
                for (int i = 0; i < skillText.Length; i++)
                    skillText[i] = Label(skillBar, "Skill " + (i + 1), (i - 1) * slot, 0, slot - 8, height - 4, stereo ? 20 : 18, Aqua);
            }
            Active(skillBar, visible);
            if (!visible) return;
            for (int i = 0; i < skillText.Length; i++)
            {
                int cost = WarriorRun.SkillCost(i);
                bool resting = waits[i] > 0, ready = !resting && mana >= cost;
                Set(skillText[i], "[" + keys[i] + "] " + names[i] + (resting ? "  " + waits[i].ToString("0.0") + "초" : "  마력 " + cost));
                Color tint = ready ? (i == 2 ? Gold : Aqua) : Spent;
                if (skillText[i].color != tint) skillText[i].color = tint;
            }
        }

        // The class choice shown while the hands are still empty.
        RectTransform choice;
        public void ShowChoice(bool visible,bool archerAvailable)
        {
            if (!sheet) return;
            if (!choice)
            {
                if (!visible) return;
                choice = Panel(sheet, "Class choice", 0, stereo ? 150 : 40, 610, stereo ? 250 : 300, Night);
                float top = stereo ? 125 : 150;
                Plate(choice, "Upper rule", 0, top - 2, 610, 4, Gold);
                Label(choice, "Title", 0, top - 38, 560, 46, 32, Gold).text = "직업을 선택하세요";
                Card(-148, "검사", "WARRIOR", "한손검  ·  궤적 베기와 패링",
                    stereo ? "왼쪽에 뜬 검을 그립(중지 버튼)으로 잡기" : "1 키", Aqua);
                if (archerAvailable)
                    Card(148, "궁수", "ARCHER", "활  ·  원거리 사격과 도약 대시",
                        stereo ? "오른쪽에 뜬 활을 그립(중지 버튼)으로 잡기" : "2 키", Gold);
            }
            Active(choice, visible);
        }
        // What a ware is, what it costs and what it does, shown beside it while it is looked at or touched.
        RectTransform offer; Text offerName, offerCost, offerBody, offerHow;
        public void ShowOffer(bool visible, string name = null, string cost = null, string body = null, string how = null, bool can = true)
        {
            if (!sheet) return;
            if (!offer)
            {
                if (!visible) return;
                offer = Panel(sheet, "Offer", 330, stereo ? 40 : -10, 400, 256, Night);
                Plate(offer, "Upper rule", 0, 126, 400, 4, Gold);
                offerName = Label(offer, "Name", 0, 92, 372, 44, 30, Gold);
                offerCost = Label(offer, "Cost", 0, 54, 372, 34, 25, Aqua);
                Plate(offer, "Rule", 0, 32, 340, 2, Track);
                offerBody = Label(offer, "Body", 0, -26, 372, 108, 21, Paper);
                offerHow = Label(offer, "How", 0, -100, 372, 34, 21, Aqua);
            }
            Active(offer, visible);
            if (!visible) return;
            Set(offerName, name); Set(offerCost, cost); Set(offerBody, body); Set(offerHow, how);
            offerHow.color = can ? Aqua : Blood;
        }
        void Card(float x, string name, string title, string trait, string how, Color tint)
        {
            float y = stereo ? -32 : -40;
            var card = Panel(choice, name, x, y, 282, 168, Ink);
            Plate(card, "Edge", 0, 82, 282, 4, tint);
            Label(card, "Name", 0, 46, 266, 50, 38, Paper).text = name;
            Label(card, "Title", 0, 10, 266, 28, 18, tint).text = title;
            Label(card, "Trait", 0, -24, 266, 32, 21, Paper).text = trait;
            Label(card, "How", 0, -60, 266, 32, 21, tint).text = how;
        }

        public void ShowField(SlimeField field,bool finished)
        {
            bool visible=field.repeatTest && ShowDetails && !finished;
            Active(fieldPanel,visible);
            if(!visible)return;
            int a=field.Count(false), b=field.Count(true), q=field.PendingFragments;
            if(a!=cachedBasic || b!=cachedSplit || q!=cachedQueue || cachedBasicLimit!=field.BasicCap || cachedSplitLimit!=field.SplitCap)
            {
                cachedBasic=a;cachedSplit=b;cachedQueue=q;cachedBasicLimit=field.BasicCap;cachedSplitLimit=field.SplitCap;
                population.text="기본형 "+a+"/"+field.BasicCap+"    분열형 "+b+"/"+field.SplitCap+"\n분열 대기  "+q;
            }
            string status=field.Running?"들판 반복 전투 중\n성문 진행 비활성화":"들판 입장 대기\n성문 진행 비활성화";
            if(lastFieldStatus!=status){lastFieldStatus=status;fieldStatus.text=status;}
        }

        public void Flash(bool hurt)
        {
            if (!pulse) return;
            pulseColor = hurt ? Blood : Aqua;
            pulseColor.a = hurt ? .17f : .075f;
            pulseLeft = .22f;
            Active(pulse.rectTransform, true); pulse.color = pulseColor;
        }

        public void Fade()
        {
            if (!curtain) return;
            fadeLeft = .24f;
            Active(curtain.rectTransform, true); curtain.color = new Color(.026f, .055f, .077f, 1);
        }

        void LateUpdate()
        {
            if (!sheet || !view) return;
            if (!stereo)
            {
                Fit();
                var keyboard = UnityEngine.InputSystem.Keyboard.current;
                if (!InputCaptured && keyboard != null && keyboard.f1Key.wasPressedThisFrame)
                {
                    controlsPinned = !controlsPanel.gameObject.activeSelf;
                    introControlsUntil = 0;
                }
                Active(controlsPanel, controlsPinned || Time.unscaledTime < introControlsUntil);
            }
            if (pulseLeft > 0)
            {
                pulseLeft = Mathf.Max(0, pulseLeft - Time.unscaledDeltaTime);
                Color c = pulseColor; c.a *= pulseLeft / .22f; pulse.color = c;
                if (pulseLeft <= 0) Active(pulse.rectTransform, false);
            }
            if (fadeLeft > 0)
            {
                fadeLeft = Mathf.Max(0, fadeLeft - Time.unscaledDeltaTime);
                curtain.color = new Color(.026f, .055f, .077f, Mathf.SmoothStep(0, 1, fadeLeft / .24f));
                if (fadeLeft <= 0) Active(curtain.rectTransform, false);
            }
        }

        void Fit()
        {
            if (stereo)
            {
                sheet.localScale = Vector3.one * (2f * Distance * Mathf.Tan(31.5f * Mathf.Deg2Rad) / Width);
                return;
            }
            if (Mathf.Approximately(view.aspect, lastAspect) && Mathf.Approximately(view.fieldOfView, lastFov)) return;
            lastAspect = view.aspect; lastFov = view.fieldOfView;
            float visibleHeight = 2f * Distance * Mathf.Tan(lastFov * .5f * Mathf.Deg2Rad);
            float scale = Mathf.Min(visibleHeight / Height, visibleHeight * lastAspect / Width);
            sheet.localScale = Vector3.one * scale;
        }

        static RectTransform Rect(Transform parent, string title, float x, float y, float width, float height)
        {
            var r = (RectTransform)new GameObject(title, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.sizeDelta = new Vector2(width, height); r.anchoredPosition = new Vector2(x, y);
            return r;
        }
        Image Plate(Transform parent, string title, float x, float y, float width, float height, Color tint)
        {
            Image image = Rect(parent, title, x, y, width, height).gameObject.AddComponent<Image>();
            image.raycastTarget = false; image.maskable = false; image.color = tint;
            if (ink != null) image.material = ink;
            return image;
        }
        internal RectTransform Panel(Transform parent, string title, float x, float y, float width, float height, Color tint)
        {
            return Plate(parent, title, x, y, width, height, tint).rectTransform;
        }
        internal Text Label(Transform parent, string name, float x, float y, float width, float height,
            int size, Color tint, TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            Text t = Rect(parent, name, x, y, width, height).gameObject.AddComponent<Text>();
            t.font = type; t.fontSize = size; t.color = tint;
            t.resizeTextForBestFit = true; t.resizeTextMinSize = Mathf.Max(14, size - 7); t.resizeTextMaxSize = size;
            t.supportRichText = false; t.alignment = alignment;
            t.raycastTarget = false; t.maskable = false; t.lineSpacing = 1f;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            if (ink != null) t.material = ink;
            return t;
        }
        RectTransform Meter(Transform parent, string title, float x, float y, float width, float height,
            Color tint, out Image fill)
        {
            RectTransform back = Panel(parent, title + " track", x, y, width, height, Track);
            fill = Plate(back, title + " fill", 0, 0, width, height, tint);
            var r = fill.rectTransform;
            r.pivot = new Vector2(0, .5f); r.anchorMin = r.anchorMax = new Vector2(0, .5f);
            r.anchoredPosition = Vector2.zero;
            return r;
        }
        static void Bar(RectTransform r, float value) { r.localScale = new Vector3(Mathf.Clamp01(value), 1, 1); }
        static void Set(Text t, string val) { val = val ?? string.Empty; if (t.text != val) t.text = val; }
        static void Active(RectTransform r, bool value) { if (r.gameObject.activeSelf != value) r.gameObject.SetActive(value); }
        void OnDestroy()
        {
            if (sheet) Destroy(sheet.gameObject);
            if (ink) Destroy(ink);
        }
    }
}
