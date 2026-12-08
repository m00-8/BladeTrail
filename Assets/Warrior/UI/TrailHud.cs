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
        Text toastText, outcome, resultReason, retry;
        RectTransform brief, records;
        Image resultRule;
        readonly Text[] recordValues=new Text[6];
        Font type;
        Material ink;
        int lastHp = -1, lastPotions = -1, lastEnemyHp = -1, lastMax = -1, lastCharge = -1;
        float pulseLeft, fadeLeft, lastAspect = -1, lastFov = -1;
        float introControlsUntil;
        bool controlsPinned, persistentJobControls;
        public void ShowJobControls(bool visible){persistentJobControls=visible;}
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

            brief=Panel(top,"Trial briefing",0,180,594,90,Night);
            Label(brief,"Trial",0,20,554,35,24,Gold).text="입문 시험";
            Label(brief,"Mission",0,-17,562,39,24,Paper).text="슬라임 들판을 지나 수문장을 쓰러뜨리세요.";
            Active(brief,false);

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

            result=Panel(sheet,"Final result",0,0,748,450,Night);
            resultRule=Plate(result,"Rule",0,222,748,5,Gold);
            outcome=Label(result,"Result",0,167,690,66,48,Aqua);
            resultReason=Label(result,"Summary",0,107,690,46,26,Paper);
            records=Rect(result,"Trial record",0,-32,680,196);
            string[] captions={"선택 직업","시험 시간","몬스터 처치","받은 피해","포션 사용","남은 체력"};
            for(int i=0;i<captions.Length;i++)
            {
                float x=i%2==0?-170:170;
                float y=59-(i/2)*59;
                Label(records,captions[i],x-64,y,168,45,23,Paper,TextAnchor.MiddleLeft).text=captions[i];
                recordValues[i]=Label(records,"Value "+i,x+85,y,116,45,28,Gold,TextAnchor.MiddleRight);
                Plate(records,"Divider "+i,x,y-25,298,1,Track);
            }
            retry=Label(result,"Restart",0,-171,680,55,25,Paper);

            pulse = Plate(sheet, "Feedback wash", 0, 0, 6800, 5600, Color.clear);
            curtain = Plate(sheet, "Travel fade", 0, 0, 6800, 5600, Color.clear);
            Active(pulse.rectTransform, false); Active(curtain.rectTransform, false);
            Active(result, false); Active(toast, false); Active(rival, false);
        }

        public void ShowResult(WarriorRun.TrialResult score)
        {
            if(result.gameObject.activeSelf)return;
            Active(top,false);Active(bottom,false);Active(toast,false);
            Active(pulse.rectTransform,false);Active(curtain.rectTransform,false);
            pulseLeft=fadeLeft=0;
            Active(result,true);
            Color accent=score.Passed?Aqua:Blood;
            resultRule.color=score.Passed?Gold:Blood;
            outcome.color=accent;
            string zone=score.LastZone==WarriorRun.Zone.Guardian?"별의 전당":"슬라임 들판";
            outcome.text=score.IsTrial?(score.Passed?"입문 시험 통과":"입문 시험 실패"):"반복 테스트 종료";
            resultReason.text=score.IsTrial?(score.Passed?"관문을 지키던 수문장을 쓰러뜨렸습니다.":zone+"에서 쓰러졌습니다."):zone+" 연습을 마쳤습니다.";
            Active(records,score.IsTrial);
            if(score.IsTrial)
            {
                int seconds=(int)score.Seconds;
                recordValues[0].text=score.Job.Label();
                recordValues[1].text=(seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
                recordValues[2].text=score.Kills+"마리";
                recordValues[3].text=score.DamageTaken.ToString();
                recordValues[4].text=score.PotionsUsed+"회";
                recordValues[5].text=score.Health+" / 100";
            }
            else
            {
                result.sizeDelta=new Vector2(748,258);
                resultRule.rectTransform.anchoredPosition=new Vector2(0,126);
                outcome.rectTransform.anchoredPosition=new Vector2(0,67);
                resultReason.rectTransform.anchoredPosition=Vector2.zero;
                retry.rectTransform.anchoredPosition=new Vector2(0,-79);
            }
            retry.text=stereo?"오른손 B 버튼을 1초간 눌러 캠프로 복귀":"R 키를 눌러 캠프로 복귀";
        }

        public void Show(string chapter, string objective, string controls, int hp, int enemyHp, int enemyMax,
            string enemyName, float charge, int potions, string message, bool showBrief)
        {
            if (!sheet) return;
            Active(top,!InputCaptured);Active(bottom,!InputCaptured);Active(brief,showBrief);
            Active(toast,!InputCaptured && !string.IsNullOrEmpty(message));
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
            hp = Mathf.Clamp(hp, 0, 100);
            if (lastHp != hp)
            {
                lastHp = hp; hpText.text = hp.ToString();
                healthLight.color = hpText.color = hp <= 25 ? Blood : Aqua;
                Bar(healthFill, hp * .01f);
            }
            if (lastPotions != potions)
            {
                lastPotions = potions; itemText.text = stereo ? "포션  × " + potions : "포션 " + potions;
            }
            int percent = Mathf.RoundToInt(Mathf.Clamp01(charge) * 100);
            if (lastCharge != percent)
            {
                lastCharge = percent;
                if (focusFill) Bar(focusFill, percent * .01f);
                focusText.text = !stereo && percent == 0 ? "" : percent >= 100 ? "충전 완료" : "충전 " + percent + "%";
            }
        }

        public void ShowFocus(bool visible)
        {
            Active(focusText.rectTransform,visible);
            if(focusFill)Active((RectTransform)focusFill.parent,visible);
        }
        public void ShowField(SlimeField field,bool finished)
        {
            bool visible=field.repeatTest && ShowDetails && !InputCaptured && !finished;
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
                Active(controlsPanel, !InputCaptured && (persistentJobControls || controlsPinned || Time.unscaledTime < introControlsUntil));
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
