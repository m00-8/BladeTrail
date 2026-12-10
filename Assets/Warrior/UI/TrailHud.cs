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
        RectTransform healthFill, foeFill, focusFill, royalPanel, royalFill;
        Text royalHp;
        int royalLast=-1;
        bool royalLayout;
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
            Label(brief,"Mission",0,-17,562,39,24,Paper).text="슬라임 들판을 지나 왕좌의 이그리트를 쓰러뜨리세요.";
            Active(brief,false);

            rival = Panel(top, "Opponent", 441, statusY, 264, statusHeight, Ink);
            Plate(rival, "Spine", 130, 0, 4, statusHeight, Blood);
            foeText = Label(rival, "Name", -31, 9, 169, 38, 22, Paper, TextAnchor.MiddleLeft);
            foeHpText = Label(rival, "Opponent HP", 81, 9, 70, 38, 20, Gold, TextAnchor.MiddleRight);
            foeFill = Meter(rival, "Vitality", 0, -18, 232, 7, Blood, out foeLight);

            royalPanel=Panel(top,"핏빛의 기사 이그리트",0,statusY,504,62,new Color32(32,20,31,235));
            Label(royalPanel,"Name",-53,9,342,34,23,Gold,TextAnchor.MiddleLeft).text="핏빛의 기사 이그리트";
            royalHp=Label(royalPanel,"Royal health",150,9,138,32,19,Paper,TextAnchor.MiddleRight);
            royalFill=Meter(royalPanel,"Blood oath",0,-15,464,8,new Color32(207,64,78,255),out _);
            foreach(float threshold in new[]{.35f,.7f})Plate(royalPanel,"Phase boundary",-232+464*threshold,-15,2,13,Gold);
            Active(royalPanel,false);

            bottom = Rect(sheet, "Controls", 0, 0, Width, Height);
            if (stereo)
            {
                controlsPanel = Panel(bottom, "Guide", -139, -330, 868, 72, Ink);
                helpText = Label(controlsPanel, "Input", 0, 0, 840, 65, 21, Paper);
                var supplies = Panel(bottom, "Supplies", 440, -330, 266, 72, Ink);
                focusText = Label(supplies, "Focus", -71, 9, 92, 34, 20, Aqua, TextAnchor.MiddleLeft);
                itemText = Label(supplies, "Potion", 49, 9, 136, 34, 20, Gold, TextAnchor.MiddleRight);
                focusFill = Meter(supplies, "Energy", 0, -17, 234, 6, Aqua, out _);
            }
            else
            {
                controlsPanel = Panel(bottom, "Guide", -248, -352, 650, 42, Ink);
                helpText = Label(controlsPanel, "Input", 0, 0, 622, 38, 21, Paper);
                introControlsUntil = Time.unscaledTime + 7f;
                var supplies = Panel(bottom, "Supplies", -441, 300, 264, 32, Ink);
                itemText = Label(supplies, "Potion", -63, 0, 124, 30, 19, Gold);
                focusText = Label(supplies, "Focus", 42, 0, 82, 30, 18, Aqua);
                Label(supplies, "Help key", 106, 0, 38, 30, 18, Paper).text = "F1";
            }

            fieldPanel=Panel(top,"Repeat field",-441,190,264,157,Ink);
            Plate(fieldPanel,"Edge",-130,0,4,157,Aqua);
            Label(fieldPanel,"Mode",0,57,242,32,24,Gold,TextAnchor.MiddleLeft).text="반복 테스트 모드";
            population=Label(fieldPanel,"Population",0,15,242,58,22,Paper,TextAnchor.MiddleLeft);
            fieldStatus=Label(fieldPanel,"Field status",0,-48,242,53,20,Aqua,TextAnchor.MiddleLeft);
            Active(fieldPanel,false);

            toast = Panel(sheet, "Feedback", 0, stereo ? VrToastY : 256, 540, 66, Night);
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
            Vector3 at=view.transform.position;
            string zone=score.LastZone==WarriorRun.Zone.Guardian?"별의 전당":
                HuntMap.InQuarry(at)?"골렘 채석장":HuntMap.InHollow(at)?"매혹의 골짜기":
                HuntMap.InMeadow(at)?"슬라임 들판":HuntMap.OnGateRoad(at)?"남쪽 순례길":"세 갈래 길";
            outcome.text=score.IsTrial?(score.Passed?"입문 시험 통과":"입문 시험 실패"):"반복 테스트 종료";
            resultReason.text=score.IsTrial?(score.Passed?"흑요석 왕좌의 이그리트를 쓰러뜨렸습니다.":zone+"에서 쓰러졌습니다."):zone+" 연습을 마쳤습니다.";
            Active(records,score.IsTrial);
            if(score.IsTrial)
            {
                int seconds=(int)score.Seconds;
                recordValues[0].text=score.Job.Label();
                recordValues[1].text=(seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
                recordValues[2].text=score.Kills+"마리";
                recordValues[3].text=score.DamageTaken.ToString();
                recordValues[4].text=score.PotionsUsed+"회";
                recordValues[5].text=score.Health+" / "+score.MaxHealth;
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
            Set(placeText, chapter); Set(goalText, objective); Set(helpText, controls);
            Set(toastText, message);
            bool hostile = enemyMax > 0 && !string.IsNullOrEmpty(enemyName);
            bool royal=hostile && enemyName=="핏빛의 기사 이그리트";
            if(royalLayout!=royal){
                royalLayout=royal;
                guide.anchoredPosition=new Vector2(0,royal?(stereo?247:279):(stereo?326:347));
                toast.anchoredPosition=new Vector2(0,royal?(stereo?159:200):(stereo?VrToastY:256));
            }
            Active(guide,!string.IsNullOrEmpty(objective) && (!royal || objective!=enemyName));
            Active(toast,!InputCaptured && !string.IsNullOrEmpty(message) && (!royal || (message!=objective && message!=enemyName)));
            Active(royalPanel,royal);
            if(royal && royalLast!=enemyHp){royalLast=enemyHp;Bar(royalFill,(float)enemyHp/enemyMax);royalHp.text=enemyHp+" / "+enemyMax;}
            Active(rival, hostile && !royal);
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

        public void ShowFocus(bool visible)
        {
            Active(focusText.rectTransform,visible);
            if(focusFill)Active((RectTransform)focusFill.parent,visible);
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
        RectTransform purse; Text purseText; int lastGold = -1, lastMana = -1, lastLoot = -1;
        // arrows: what is left in the archer's quiver, or -1 for no quiver.
        public void ShowPurse(int gold, int mana, bool visible, int cores = 0, int gems = 0, int arrows = -1, int jelly = 0)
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
            if (lastGold != gold || lastMana != mana || lastLoot != cores * 1000 + gems)
            {
                lastGold = gold; lastMana = mana; lastLoot = cores * 1000 + gems;
                purseText.text = "마력 " + mana + " / " + WarriorRun.ManaCap + "     골드 " + gold + " G";
            }
            // The quiver under the level, then what the golems and the succubi left, once there is any.
            bool archer = visible && arrows >= 0;
            if (archer && !quiver)
            {
                quiver = Panel(top, "Quiver", 441, BuffTop, 264, 28, Ink);
                Plate(quiver, "Spine", 130, 0, 4, 28, Gold);
                quiverText = Label(quiver, "Arrows", -6, 0, 232, 26, 18, Paper, TextAnchor.MiddleRight);
            }
            if (quiver)
            {
                Active(quiver, archer);
                if (archer && lastArrows != arrows)
                {
                    lastArrows = arrows;
                    quiverText.text = "화살 " + arrows + " / " + WarriorRun.QuiverCap;
                    quiverText.color = arrows == 0 ? Blood : arrows <= 10 ? Gold : Paper;
                }
            }
            bool loot = visible && cores + gems + jelly > 0;
            if (!sack)
            {
                if (!loot) return;
                sack = Panel(top, "Loot", 441, BuffTop, 264, 28, Ink);
                Plate(sack, "Spine", 130, 0, 4, 28, Gold);
                sackText = Label(sack, "Loot", -6, 0, 232, 26, 18, Paper, TextAnchor.MiddleRight);
            }
            Active(sack, loot);
            sack.anchoredPosition = new Vector2(441, BuffTop - (QuiverShown ? 32 : 0));
            if (!loot) return;
            // With jelly in the bag only what is carried is named, so the line still fits.
            if (jelly == 0) { Set(sackText, "골렘 핵 " + cores + "     매혹의 수정 " + gems); return; }
            string held = "슬라임 젤리 " + jelly;
            if (cores > 0) held += "   골렘 핵 " + cores;
            if (gems > 0) held += "   매혹의 수정 " + gems;
            Set(sackText, held);
        }
        RectTransform sack, quiver; Text sackText, quiverText; int lastArrows = -1;
        bool QuiverShown => quiver && quiver.gameObject.activeSelf;
        // The middle of the first row under the level plate.
        float BuffTop => (stereo ? 262 : 300) - (stereo ? 38 : 32) * 2 - 6;

        // The elixirs at work, under the level: what each does and how long it has left.
        readonly RectTransform[] buff = new RectTransform[2], buffFill = new RectTransform[2];
        readonly Text[] buffText = new Text[2];
        public void ShowBuffs(float might, float swift, float whole)
        {
            if (!sheet) return;
            int row = 0;
            float y = BuffTop - 1 - (sack && sack.gameObject.activeSelf ? 32 : 0) - (QuiverShown ? 32 : 0);
            for (int i = 0; i < 2; i++)
            {
                float left = i == 0 ? might : swift;
                if (left <= 0) continue;
                if (!buff[row])
                {
                    buff[row] = Panel(top, "Elixir " + row, 441, 0, 264, 30, Ink);
                    Plate(buff[row], "Spine", 130, 0, 4, 30, Aqua);
                    buffText[row] = Label(buff[row], "Elixir", -6, 4, 232, 22, 18, Paper, TextAnchor.MiddleRight);
                    buffFill[row] = Meter(buff[row], "Left", 0, -11, 232, 3, Aqua, out _);
                }
                buff[row].anchoredPosition = new Vector2(441, y - row * 34);
                int s = Mathf.CeilToInt(left);
                Set(buffText[row], (i == 0 ? "힘의 영약   공격력 +" + WarriorRun.ElixirBoost + "%" : "신속의 영약   이동 +" + WarriorRun.ElixirHaste + "%") + "     " + s / 60 + ":" + (s % 60).ToString("00"));
                buffText[row].color = left < 15 ? Blood : i == 0 ? Gold : Aqua;
                Bar(buffFill[row], whole > 0 ? left / whole : 0);
                Active(buff[row], true);
                row++;
            }
            for (; row < 2; row++) if (buff[row]) Active(buff[row], false);
        }

        // A small map of the land, north up: the camp, the three grounds, the hall, and where one stands.
        RectTransform map, you; Text mapNote; int lastScrolls = -1;
        const float MapScale = .8f, MapMiddle = 25f;
        static Vector2 OnMap(float x, float z) { return new Vector2(x * MapScale, (z - MapMiddle) * MapScale + 12); }
        void MapRoad(Vector3 a, Vector3 b)
        {
            Vector2 p = OnMap(a.x, a.z), q = OnMap(b.x, b.z);
            var line = Panel(map, "Road", (p.x + q.x) * .5f, (p.y + q.y) * .5f, (q - p).magnitude, 3, new Color32(124, 142, 140, 255));
            line.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(q.y - p.y, q.x - p.x) * Mathf.Rad2Deg);
        }
        void MapPlace(string name, Vector3 at, float size, Color tint, bool diamond, float labelY)
        {
            Vector2 p = OnMap(at.x, at.z);
            var mark = Panel(map, name, p.x, p.y, size, size, tint);
            if (diamond) mark.localRotation = Quaternion.Euler(0, 0, 45);
            Label(map, name + " name", p.x, p.y + labelY, 70, 20, 15, Paper).text = name;
        }
        public void ShowMap(bool visible, Vector3 at, float yaw, int scrolls)
        {
            if (!sheet) return;
            if (!map)
            {
                if (!visible) return;
                map = Panel(top, "Map", -470, stereo ? -104 : -188, 206, 270, Ink);
                Plate(map, "Spine", -101, 0, 4, 270, Gold);
                MapRoad(new Vector3(0, 0, -8), new Vector3(0, 0, 73));
                foreach (var road in HuntMap.Roads) MapRoad(road.from, road.to);
                MapPlace("초보", HuntMap.Meadow, 24, new Color32(136, 214, 124, 255), true, -26);
                MapPlace("중수", HuntMap.Quarry, 24, Gold, true, -26);
                MapPlace("고수", HuntMap.Hollow, 24, new Color32(236, 132, 204, 255), true, -26);
                MapPlace("보스", HuntMap.Hall(0, 0, 100), 20, Blood, false, 22);
                MapPlace("캠프", new Vector3(0, 0, 5), 9, Paper, false, 0);
                map.Find("캠프 name").GetComponent<RectTransform>().anchoredPosition += new Vector2(34, 0);
                you = Panel(map, "You", 0, 0, 4, 15, Aqua);
                var tip = Panel(you, "Tip", 0, 7, 8, 8, Aqua);
                tip.localRotation = Quaternion.Euler(0, 0, 45);
                Label(map, "North", 84, 118, 30, 20, 15, Gold).text = "N";
                mapNote = Label(map, "Scrolls", 2, -121, 190, 22, 16, Aqua);
            }
            Active(map, visible);
            if (!visible) return;
            you.anchoredPosition = OnMap(at.x, at.z);
            you.localRotation = Quaternion.Euler(0, 0, -yaw);
            if (lastScrolls != scrolls)
            {
                lastScrolls = scrolls;
                mapNote.text = stereo ? (scrolls > 0 ? "귀환 주문서 " + scrolls + "장  ·  왼쪽 스틱 누르기" : "귀환 주문서 없음")
                    : scrolls > 0 ? "주문서 " + scrolls + "장  V  ·  지도 M" : "주문서 없음  ·  지도 M";
                mapNote.color = scrolls > 0 ? Aqua : Track;
            }
        }

        // The three skills along the bottom: the key, the name, and the cost or the seconds left.
        RectTransform skillBar, developerTag; readonly Text[] skillText = new Text[WarriorRun.SkillCount];
        RogueHud rogueHud;
        const float VrRogueSkillY=-245f, VrToastY=-203f;
        internal void ShowRogueSkills(RogueModule rogue,WarriorRun run,bool visible)
        {
            if(stereo)
            {
                // Leave a gutter above the poison row and below it for the input guide.
                float y=visible?VrRogueSkillY+(RogueHud.Height+toast.rect.height)*.5f+8f:VrToastY;
                if(toast.anchoredPosition.y!=y)toast.anchoredPosition=new Vector2(0,y);
            }
            if(visible && rogueHud==null)
                rogueHud=new RogueHud(bottom,type,ink,new Vector2(stereo?0:332,stereo?VrRogueSkillY:-332),stereo?714:500,stereo);
            rogueHud?.Show(visible);
            if(visible)rogueHud.Draw(rogue,run);
        }
        static readonly Color Spent = new Color(.62f, .66f, .68f, .9f);
        // In the developer's run a tag over the bar says so, and the skills show as free.
        public void ShowSkills(bool visible, string[] names, string[] keys, float[] waits, int mana, bool unlimited = false)
        {
            if (!sheet) return;
            if (!skillBar)
            {
                if (!visible) return;
                int n = skillText.Length;
                float slot = stereo ? 236 : 160, height = stereo ? 40 : 42, wide = slot * n + 12;
                skillBar = Panel(bottom, "Skills", stereo ? 0 : 300, stereo ? -268 : -352, wide, height, Ink);
                for (int i = 0; i < n; i++)
                    skillText[i] = Label(skillBar, "Skill " + (i + 1), (i - (n - 1) * .5f) * slot, 0, slot - 8, height - 4, stereo ? 19 : 17, Aqua);
                developerTag = Panel(skillBar, "Developer", 0, height * .5f + 19, wide, 32, Night);
                Plate(developerTag, "Mark", -wide * .5f + 2, 0, 4, 32, Gold);
                Label(developerTag, "Caption", 0, 0, wide - 12, 30, 18, Gold).text = "개발자 모드  ·  마력·화살 무한  ·  쿨타임 없음";
            }
            Active(skillBar, visible);
            Active(developerTag, visible && unlimited);
            if (!visible) return;
            for (int i = 0; i < skillText.Length; i++)
            {
                int cost = WarriorRun.SkillCost(i);
                bool resting = !unlimited && waits[i] > 0, ready = unlimited || !resting && mana >= cost;
                Set(skillText[i], "[" + keys[i] + "] " + names[i] + (unlimited ? "  무한" : resting ? "  " + waits[i].ToString("0.0") + "초" : "  마력 " + cost));
                // The ultimate stands out in the colour of a wound while it can be used.
                Color tint = ready ? (i == WarriorRun.Ultimate ? Blood : i == 2 ? Gold : Aqua) : Spent;
                if (skillText[i].color != tint) skillText[i].color = tint;
            }
        }

        // Keep the rack and its hover highlights in view while the player approaches.
        // `developer` is -1 with no developer's run to offer, otherwise whether it is on.
        RectTransform choice, developerHint;
        Text choiceText, developerText;
        public void ShowChoice(bool visible,bool archerAvailable,int developer=-1)
        {
            if (!sheet) return;
            if (!choice)
            {
                if (!visible) return;
                choice = Panel(top, "Class choice", 0, stereo ? -116 : -203, 578, 82, Night);
                choiceText = Label(choice, "Jobs", 0, 17, 558, 38, 23, Gold);
                Label(choice, "Equip", 0, -17, 558, 34, 21, Paper).text = stereo
                    ? "진열대의 장비에 손을 대고 그립을 누르세요"
                    : "진열대에 다가가 장비를 조준하고 F(오른손) 또는 G(왼손)를 누르세요";
            }
            if(visible) Set(choiceText, archerAvailable
                ? "검사 · 한손검      궁수 · 활      도적 · 그림자 단검"
                : "검사 · 한손검      도적 · 그림자 단검");
            Active(choice, visible && !(offer && offer.gameObject.activeSelf));
            if (developer >= 0 && !developerHint)
            {
                if (!visible) return;
                // Under the cards, outside the panel: the choice itself has no room left.
                developerHint = Panel(choice.parent, "Developer choice", 0, choice.anchoredPosition.y - choice.sizeDelta.y * .5f - 24, 610, 38, Night);
                developerText = Label(developerHint, "Caption", 0, 0, 590, 34, 20, Paper);
            }
            if (!developerHint) return;
            Active(developerHint, visible && developer >= 0);
            if (developer < 0) return;
            Set(developerText, developer > 0 ? "개발자 모드 ON  ·  마력·화살 무한, 쿨타임 없음  ·  7 키로 끄기" : "7 키  ·  개발자 모드 (마력·화살 무한, 쿨타임 없음)");
            Color tint = developer > 0 ? Gold : Paper;
            if (developerText.color != tint) developerText.color = tint;
        }
        // What a ware is, what it costs and what it does, shown beside it while it is looked at or touched.
        RectTransform offer; Text offerName, offerCost, offerBody, offerHow;
        public void ShowOffer(bool visible, string name = null, string cost = null, string body = null, string how = null, bool can = true)
        {
            if (!sheet) return;
            if (!offer)
            {
                if (!visible) return;
                offer = Panel(top, "Offer", 365, -30, 400, 256, Night);
                Plate(offer, "Upper rule", 0, 126, 400, 4, Gold);
                offerName = Label(offer, "Name", 0, 92, 372, 44, 30, Gold);
                offerCost = Label(offer, "Cost", 0, 54, 372, 34, 25, Aqua);
                Plate(offer, "Rule", 0, 32, 340, 2, Track);
                offerBody = Label(offer, "Body", 0, -26, 372, 108, 21, Paper);
                offerHow = Label(offer, "How", 0, -100, 372, 34, 21, Aqua);
            }
            Active(offer, visible);
            if (!visible) return;
            if (choice) Active(choice,false);
            Set(offerName, name); Set(offerCost, cost); Set(offerBody, body); Set(offerHow, how);
            offerHow.color = can ? Aqua : Blood;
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
