using UnityEngine;
using UnityEngine.UI;

namespace BladeTrail
{
    internal sealed class RogueHud
    {
        internal const float Height=83f;
        static readonly Color Ink=new Color32(22,22,35,238), Pearl=new Color32(243,225,255,255),
            Jade=new Color32(119,249,185,255), Brass=new Color32(232,191,144,255), Ash=new Color32(135,139,151,255);
        static readonly string[] Art={"Crosscut","ConcealIcon","Double"};
        static readonly string[] Names={"X자 검기","은신","그림자 분신"};
        readonly RectTransform panel,hitFill;
        readonly Text hits,poison;
        readonly Text[] detail=new Text[3];
        Text stealthTitle;
        string stealthControl;
        int lastSpeed=-1;
        readonly Image[] pips=new Image[3];
        readonly RawImage[] faces=new RawImage[3];
        readonly int[] lastCd={-99,-99,-99}, lastDuration={-1,-1,-1};
        readonly bool[] affordable=new bool[3];
        string lastBlade;
        int lastHits=-1,lastRequired=-1,lastStacks=-1,lastDecay=-1;
        readonly Font font;
        readonly Material overlay;
        public RogueHud(Transform parent,Font font,Material material,Vector2 position,float width,bool vr,float scale=1)
        {
            this.font=font;overlay=material;
            panel=Rect(parent,"그림자 단검",position.x,position.y,width,Height);
            panel.localScale=Vector3.one*scale;
            Plate(panel,Ink);float left=-width*.5f;
            float barWidth=width*.17f;
            hits=Label(panel,"적중",left+width*.12f,25,width*.21f,24,17,Pearl);
            var track=Rect(panel,"적중 진행",left+width*.33f,25,barWidth,5);Plate(track,new Color32(75,62,87,255));
            hitFill=Rect(track,"적중량",0,0,barWidth,5);hitFill.pivot=new Vector2(0,.5f);hitFill.anchorMin=hitFill.anchorMax=new Vector2(0,.5f);
            Plate(hitFill,Pearl);
            for(int i=0;i<3;i++){
                var r=Rect(panel,"맹독 "+(i+1),left+width*.49f+i*14,25,8,8);
                r.localRotation=Quaternion.Euler(0,0,45);pips[i]=Plate(r,Ash);
            }
            poison=Label(panel,"독 지속시간",left+width*.78f,25,width*.38f,24,17,Jade);
            Plate(Rect(panel,"경계",0,10,width-16,1),new Color32(109,90,115,255));
            float slot=width/3;
            for(int i=0;i<3;i++)
            {
                float x=left+slot*i;
                var r=Rect(panel,Names[i],x+23,-4,27,27);
                var image=r.gameObject.AddComponent<RawImage>();image.raycastTarget=false;image.maskable=false;
                image.texture=Resources.Load<Texture2D>("ShadowAssassin/"+Art[i]);if(overlay)image.material=overlay;
                faces[i]=image;
                float textX=x+slot*.5f+20;
                var title=Label(panel,Names[i],textX,-4,slot-48,23,18,Pearl);
                title.text=(vr?SkillControls.StickLabels:SkillControls.DesktopLabels)[i]+"  "+Names[i];
                if(i==1){stealthTitle=title;stealthControl=title.text;}
                detail[i]=Label(panel,"시간",x+slot*.5f,-29,slot-8,21,16,Brass);
            }
        }
        public void Show(bool active){if(panel.gameObject.activeSelf!=active)panel.gameObject.SetActive(active);}
        public void Draw(RogueModule rogue,WarriorRun run)
        {
            var s=rogue.ReadHud();
            int speed=Mathf.RoundToInt(rogue.speedBonus*100);
            if(lastSpeed!=speed){
                lastSpeed=speed;stealthTitle.text=stealthControl+" · 이속 +"+speed+"%";
            }
            if(lastHits!=s.hits || lastRequired!=rogue.hitsRequired)
            {
                lastHits=s.hits;lastRequired=rogue.hitsRequired;
                hits.text="적중  "+s.hits+"/"+lastRequired;
                hitFill.localScale=new Vector3(s.hits/(float)Mathf.Max(1,lastRequired),1,1);
            }
            if(lastStacks!=s.stacks || lastDecay!=s.decay || lastBlade!=rogue.BladeLabel)
            {
                lastStacks=s.stacks;lastDecay=s.decay;
                lastBlade=rogue.BladeLabel;
                poison.text=lastBlade+"  ·  맹독 "+s.stacks+"/3"+(s.stacks>0?"   "+s.decay+"초":"");
                for(int i=0;i<3;i++)pips[i].color=i<s.stacks?Jade:new Color32(90,85,100,255);
            }
            for(int i=0;i<3;i++)
            {
                int cd=Mathf.CeilToInt(run.SkillWait(i)), duration=i==1?s.stealth:i==2?s.echo:0;
                bool can=run.Mana>=WarriorRun.SkillCost(i);
                if(cd==lastCd[i] && duration==lastDuration[i] && affordable[i]==can)continue;
                lastCd[i]=cd;lastDuration[i]=duration;affordable[i]=can;
                detail[i].text=duration>0?"유지 "+duration+"초   재사용 "+cd+"초":cd>0?"재사용 "+cd+"초":"마력 "+WarriorRun.SkillCost(i)+(i==1?"  ·  "+Mathf.CeilToInt(rogue.stealthDuration)+"초":"");
                detail[i].color=duration>0?Jade:cd==0 && can?Brass:Ash;
                faces[i].color=duration>0 || cd==0 && can?Color.white:Ash;
            }
        }
        static RectTransform Rect(Transform parent,string name,float x,float y,float w,float h)
        {
            var r=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;r.SetParent(parent,false);
            r.sizeDelta=new Vector2(w,h);r.anchoredPosition=new Vector2(x,y);return r;
        }
        Image Plate(RectTransform r,Color c)
        {
            var i=r.gameObject.AddComponent<Image>();i.color=c;i.maskable=false;i.raycastTarget=false;if(overlay)i.material=overlay;return i;
        }
        Text Label(Transform parent,string name,float x,float y,float w,float h,int size,Color c)
        {
            var t=Rect(parent,name,x,y,w,h).gameObject.AddComponent<Text>();t.font=font;t.fontSize=size;t.color=c;
            t.alignment=TextAnchor.MiddleCenter;t.resizeTextForBestFit=true;t.resizeTextMinSize=13;t.resizeTextMaxSize=size;
            t.maskable=false;t.raycastTarget=false;t.supportRichText=false;if(overlay)t.material=overlay;return t;
        }
    }
}
