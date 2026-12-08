#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BladeTrail
{
    // The journey uses a world canvas without an EventSystem. Hit-test its PC buttons
    // against that same camera so the headset and XRI action maps stay independent.
    public sealed class DevelopmentPanel : MonoBehaviour
    {
        enum Tool { Immortal, Heal, Potions, Auto, Basic, Splitter, Clear, Reset, Frames, Details, Close }
        readonly RectTransform[] buttons=new RectTransform[11];
        readonly Text[] labels=new Text[11];
        WarriorRun game;
        SlimeField field;
        RigDriver rig;
        TrailHud hud;
        GameObject vial;
        Camera eye;
        RectTransform panel, badge, meter;
        Text player, monsters, status, timing;
        bool open, showFrames, wasRepeat, originalAuto;
        CursorLockMode oldLock;
        bool oldVisible;
        int pressed=-1, frames;
        float sampleTime,nextRefresh;
        internal bool CanChange => field.repeatTest && !game.Finished;

        internal void Setup(WarriorRun run,SlimeField meadow,RigDriver input,GameObject potion,TrailHud ui,Camera camera)
        {
            game=run;field=meadow;rig=input;vial=potion;hud=ui;eye=camera;
            originalAuto=field.spawnEnabled;wasRepeat=field.repeatTest;
            var ink=TrailHud.PanelInk;
            var gold=TrailHud.Heading;
            panel=hud.Panel(hud.Sheet,"Development panel",0,0,710,614,ink);
            hud.Label(panel,"Title",-64,268,530,50,32,gold,TextAnchor.MiddleLeft).text="BLADE TRAIL VR   /   개발 도구";
            Make(Tool.Close,292,267,76,"닫기");
            player=Row("Player tools",195);
            Make(Tool.Immortal,-210,136,198,""); Make(Tool.Heal,0,136,194,"체력 회복"); Make(Tool.Potions,210,136,198,"체력 포션 복원");
            monsters=Row("Population tools",64);
            Make(Tool.Auto,-210,8,198,""); Make(Tool.Basic,0,8,194,"기본형 생성"); Make(Tool.Splitter,210,8,198,"분열형 생성");
            Make(Tool.Clear,-104,-48,198,"전체 제거"); Make(Tool.Reset,104,-48,198,"스폰 초기화");
            Row("Display tools",-112).text="화면 및 성능";
            Make(Tool.Frames,-150,-165,286,""); Make(Tool.Details,150,-165,286,"");
            status=hud.Label(panel,"Tool feedback",0,-248,650,78,23,TrailHud.Heading);
            badge=hud.Panel(hud.Sheet,"Invincibility",-441,82,264,42,ink);
            hud.Label(badge,"God mode",0,0,248,40,24,gold).text="개발 도구  ·  무적 ON";
            meter=hud.Panel(hud.Sheet,"Frame meter",405,-277,330,68,ink);
            timing=hud.Label(meter,"Frame values",0,0,314,65,23,TrailHud.Accent);
            panel.gameObject.SetActive(false);badge.gameObject.SetActive(false);meter.gameObject.SetActive(false);
        }

        Text Row(string name,float y)
        {
            return hud.Label(panel,name,0,y,640,48,27,TrailHud.Heading,TextAnchor.MiddleLeft);
        }

        void Make(Tool tool,float x,float y,float width,string caption)
        {
            int i=(int)tool;
            buttons[i]=hud.Panel(panel,tool.ToString(),x,y,width,46,new Color32(45,76,78,255));
            labels[i]=hud.Label(buttons[i],"Caption",0,0,width-10,44,24,TrailHud.BodyText);
            labels[i].text=caption;
        }

        void SetOpen(bool value)
        {
            if(open==value)return;
            open=value;pressed=-1;rig.CancelInput();
            if(value)
            {
                oldLock=Cursor.lockState;oldVisible=Cursor.visible;
                Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
                status.text=CanChange?"기본형 수에는 분열체가 포함됩니다":"일반 진행 또는 종료 상태 · 상태 변경 잠김";
                Refresh();
            }
            else {Cursor.lockState=oldLock;Cursor.visible=oldVisible;}
            hud.InputCaptured=value;
            panel.gameObject.SetActive(value);
            meter.gameObject.SetActive(!open && showFrames);
            badge.gameObject.SetActive(!open && game.Immortal);
        }

        internal void HideForResult()
        {
            game.Immortal=false;
            SetOpen(false);
            meter.gameObject.SetActive(false);
            badge.gameObject.SetActive(false);
        }

        internal bool HandleInput()
        {
            if(game.Finished)return false;
            if(wasRepeat && !field.repeatTest){game.Immortal=false;field.spawnEnabled=originalAuto;}
            wasRepeat=field.repeatTest;
            badge.gameObject.SetActive(!open && game.Immortal);
            var k=Keyboard.current;
            if(Application.isFocused && k!=null && k.f2Key.wasPressedThisFrame){SetOpen(!open);return true;}
            if(!open)return false;
            if(!Application.isFocused){SetOpen(false);return true;}
            var m=Mouse.current;
            if(m!=null && (m.leftButton.wasPressedThisFrame || m.leftButton.wasReleasedThisFrame))
            {
                int hover=-1;
                for(int i=0;i<buttons.Length;i++)
                    if(RectTransformUtility.RectangleContainsScreenPoint(buttons[i],m.position.ReadValue(),eye)){hover=i;break;}
                if(m.leftButton.wasPressedThisFrame)pressed=hover;
                if(m.leftButton.wasReleasedThisFrame)
                {
                    if(hover>=0 && pressed==hover)Perform((Tool)hover);
                    pressed=-1;
                }
            }
            if(Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+.25f;Refresh();}
            return true;
        }

        void Perform(Tool tool)
        {
            if(tool==Tool.Close){SetOpen(false);return;}
            if(tool==Tool.Details)hud.ShowDetails=!hud.ShowDetails;
            else if(tool==Tool.Frames)
            {
                showFrames=!showFrames;frames=0;sampleTime=0;
                timing.text="프레임 측정 중";meter.gameObject.SetActive(!open && showFrames);
            }
            else if(!CanChange)status.text="상태 변경은 반복 모드에서만 가능합니다";
            else
            {
                switch(tool)
                {
                    case Tool.Immortal: game.Immortal=!game.Immortal;break;
                    case Tool.Heal: game.RefillHealth();break;
                    case Tool.Potions:
                        game.RefillFlasks();
                        if(!vial.activeSelf){vial.SetActive(true);rig.ReturnPotion();}
                        break;
                    case Tool.Auto: field.spawnEnabled=!field.spawnEnabled;break;
                    case Tool.Basic: status.text=field.DebugSpawn(false);break;
                    case Tool.Splitter: status.text=field.DebugSpawn(true);break;
                    case Tool.Clear: if(field.DebugReady){field.DebugClear();status.text="개체와 대기열을 비웠습니다";}else status.text="들판 입장 후 사용하세요";break;
                    case Tool.Reset: if(field.DebugReady){field.DebugReset();status.text="최초 스폰 상태로 초기화했습니다";}else status.text="들판 입장 후 사용하세요";break;
                }
            }
            Refresh();
        }

        void Refresh()
        {
            player.text="체력 "+game.Hp+" / "+game.MaxHp+"    체력 포션 "+game.Flasks+" / "+WarriorRun.FlaskCap+
                "    마력 포션 "+game.ManaFlasks+" / "+WarriorRun.ManaFlaskCap;
            monsters.text="몬스터    기본형 "+field.Count(false)+"/"+field.BasicCap+"   분열형 "+field.Count(true)+"/"+field.SplitCap+"   대기 "+field.PendingFragments;
            labels[(int)Tool.Immortal].text="무적  "+Flag(game.Immortal);
            labels[(int)Tool.Auto].text="자동 생성  "+Flag(field.spawnEnabled);
            labels[(int)Tool.Frames].text="FPS 표시  "+Flag(showFrames);
            labels[(int)Tool.Details].text="상세 테스트 HUD  "+Flag(hud.ShowDetails);
            for(int i=0;i<(int)Tool.Frames;i++)labels[i].color=CanChange?TrailHud.BodyText:Color.gray;
            badge.gameObject.SetActive(!open && game.Immortal);
        }

        static string Flag(bool enabled) => enabled?"ON":"OFF";

        void LateUpdate()
        {
            if(!showFrames)return;
            float dt=Time.unscaledDeltaTime;
            if(dt<=0)return;
            frames++;sampleTime+=dt;
            if(sampleTime<.75f)return;
            timing.text="FPS "+(1f/dt).ToString("F0")+"   평균 "+(frames/sampleTime).ToString("F0")+" FPS\n평균 "+(1000f*sampleTime/frames).ToString("F2")+" ms";
            frames=0;sampleTime=0;
        }

        void OnDisable()
        {
            if(!open)return;
            open=false;
            Cursor.lockState=oldLock;Cursor.visible=oldVisible;
            if(hud)hud.InputCaptured=false;
            if(panel)panel.gameObject.SetActive(false);
        }
    }
}
#endif
