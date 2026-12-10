using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    public sealed class ThroneEncounter : MonoBehaviour
    {
        public enum Act { Watch, Guards, Seal, Descent, Duel, Dying, Cleared }
        public enum Rite { Crescent, ShadowRush, Dominion, Shades, Brand, Transfer, Judgement, Oath }
        static readonly string[] Names={"진홍의 파동","그림자 돌진","기사단의 위압","심연의 분신","붉은 낙인","암흑 전이","왕좌의 심판","최후의 맹세"};
        static readonly int[][] Orders={new[]{0,1,2},new[]{3,4,5,0,3,2,4,1,5},new[]{6,7,4,3,7,5,6,1,2}};
        public Act Stage {get;private set;}
        public Rite Pattern {get;private set;}
        public int Phase {get;private set;}
        public string Prompt {get;private set;}="";
        public GuardianTarget King {get;private set;}
        public readonly GuardianTarget[] Guards=new GuardianTarget[2];
        public Action<int,GuardianTarget,bool> PlayerHit;
        public Action<string,float> Announce;
        public Func<bool> Evading;
        public float AttackAge=>clock;
        public bool Casting=>Stage==Act.Duel && cast;
        sealed class Watchman
        {
            public CourtKnight actor;public GuardianTarget target;
            public float wait,time,duration,dying,stagger;
            public Vector3 recoil;
            public int step,action;
            public Vector3 from,to;
            public Transform bar,fill;
        }
        readonly Watchman[] watch={new Watchman(),new Watchman()};
        readonly CourtKnight[] shades=new CourtKnight[2];
        CourtKnight king;
        IgrisCourt court;
        CourtSigils marks;
        RoyalEffects effects;
        CourtSound soundscape;
        WarriorRun run;
        Transform eye,gateL,gateR;
        Vector3 lockAt,from,to,safe,forward,lastFeet;
        float clock,wait,slot,attackLength,stepDistance,stagger;
        Vector3 remainingPush;
        int order,beat,guardCount;
        bool cast,hidden,stopped;
        Material bars;
        public Vector3 Sanctuary=>safe;
        public Vector3 KingPosition=>king.transform.position;
        public static Vector3 Hall(float x,float y,float nave)=>HuntMap.Hall(x,y,nave);
        static Vector3 Seat=>Hall(0,2.58f,111.35f);
        static Vector3 Flat(Vector3 v){v.y=0;return v;}
        public void Build(WarriorRun session,IgrisCourt palace,Transform camera,Transform left,Transform right)
        {
            run=session;court=palace;eye=camera;gateL=left;gateR=right;
            var data=Resources.Load<CourtCompany>("IgrisCourt/Company");
            for(int i=0;i<4;i++){
                int side=i%2==0?-1:1;float nave=i<2?94:109;
                var statue=new GameObject("Knight of the old court");statue.transform.SetParent(court.transform,false);
                statue.transform.SetPositionAndRotation(Hall(side*10.4f,.72f,nave),Quaternion.Euler(0,side*48,0));
                statue.transform.localScale=Vector3.one*2.48f;statue.AddComponent<MeshFilter>().sharedMesh=data.effigy;
                statue.AddComponent<MeshRenderer>().sharedMaterial=data.livery;ValleyWalk.AddCircle(statue.transform.position.x,statue.transform.position.z,1.1f);
            }
            king=data.Spawn(true,transform);king.transform.localScale=Vector3.one*1.33f;
            king.transform.position=Seat;king.Seat=1;court.ContactShadow(king.transform);
            King=king.gameObject.AddComponent<GuardianTarget>();King.Bind(run);
            effects=gameObject.AddComponent<RoyalEffects>();effects.Build();court.DressBraziers(effects);king.gameObject.AddComponent<CourtBladeWake>().Build(king,effects.Material);
            marks=gameObject.AddComponent<CourtSigils>();marks.Build();marks.Hit=(damage,owner,shape)=>{
                var attacker=owner==0?King:Guards[owner-1];
                bool parryable=owner==0?Pattern==Rite.Oath && shape==CourtShape.RiftLane:shape==CourtShape.Disc;
                PlayerHit?.Invoke(damage,attacker,parryable);
            };
            soundscape=gameObject.AddComponent<CourtSound>();soundscape.Build();marks.Sound=soundscape.Strike;
            bars=new Material(Resources.Load<Shader>("IgrisCourt/Sigil"));
            for(int i=0;i<2;i++){
                var w=watch[i];w.actor=data.Spawn(false,transform);w.actor.name=i==0?"West throne guard":"East throne guard";
                w.actor.transform.position=Hall(i==0?-3.6f:3.6f,.06f,i==0?98:101);w.actor.transform.localScale=Vector3.one*1.09f;
                court.ContactShadow(w.actor.transform);
                w.target=Guards[i]=w.actor.gameObject.AddComponent<GuardianTarget>();w.target.BindGuard(run);
                w.target.Wounded+=GuardHit;w.wait=.8f+i*1.15f;w.step=i*2;
                w.bar=new GameObject("Guard health").transform;w.bar.SetParent(w.actor.transform,false);w.bar.localPosition=Vector3.up*2.20f;
                Plate(w.bar,1.05f,.09f,new Color(.09f,.06f,.09f));w.fill=Plate(w.bar,1,.055f,new Color(.9f,.45f,.34f));w.bar.gameObject.SetActive(false);
                shades[i]=data.Spawn(true,transform);shades[i].Phantom();shades[i].gameObject.AddComponent<CourtBladeWake>().Build(shades[i],effects.Material);shades[i].gameObject.SetActive(false);
            }
            court.LightFires(1);
        }
        Transform Plate(Transform parent,float width,float height,Color color){
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube);Destroy(g.GetComponent<Collider>());
            var r=g.GetComponent<MeshRenderer>();r.sharedMaterial=bars;var mp=new MaterialPropertyBlock();mp.SetColor("_Color",color);r.SetPropertyBlock(mp);
            g.transform.SetParent(parent,false);g.transform.localScale=new Vector3(width,height,.015f);
            g.transform.localPosition=Vector3.forward*(height<.08f?-.015f:0);return g.transform;
        }
        public bool Owns(GuardianTarget t)=>t && t.Vulnerable && (t==King || t==Guards[0] || t==Guards[1]);
        public void Collect(List<ICombatTarget> dst){foreach(var g in Guards)if(Owns(g))dst.Add(g);if(Owns(King))dst.Add(King);}
        public GuardianTarget Aim(Vector3 p,Vector3 facing,float range){
            GuardianTarget best=null;float closest=range+.45f;
            for(int i=0;i<3;i++){
                var t=i<2?Guards[i]:King;if(!Owns(t))continue;var d=Flat(t.transform.position-p);float len=d.magnitude;
                if(len<=closest && (len<.55f || Vector3.Dot(facing,d.normalized)>.34f)){best=t;closest=len;}
            }
            return best;
        }
        public void Step(float dt,Vector3 feet)
        {
            effects.Tick(dt);
            if(run.Finished){if(!stopped && Stage!=Act.Cleared){stopped=true;marks.Clear();effects.Clear();soundscape.Silence();HideShades();}return;}
            bool inside=HuntMap.Nave(feet)>=86;
            soundscape.Ambient(inside && Stage!=Act.Seal && Stage!=Act.Dying);
            if(inside){stepDistance+=Mathf.Min(.35f,Flat(feet-lastFeet).magnitude);if(stepDistance>1.45f){soundscape.Foot(feet);stepDistance=0;}}
            lastFeet=feet;
            if(king.Seat>.01f && inside){var gaze=king.transform.InverseTransformPoint(feet);
                king.WatchYaw=Mathf.MoveTowards(king.WatchYaw,Mathf.Clamp(Mathf.Atan2(gaze.x,gaze.z)*Mathf.Rad2Deg,-36,36),dt*22);}
            if(run.Area!=WarriorRun.Zone.Guardian)return;
            if(Stage==Act.Watch){Stage=Act.Guards;Prompt="왕좌의 근위병을 쓰러뜨리세요";foreach(var w in watch)w.bar.gameObject.SetActive(true);}
            if(run.Concealed && !hidden){
                marks.Clear();effects.Clear();HideShades();
                foreach(var w in watch)if(w.target.Health>0){w.action=0;w.wait=1;w.actor.Play(0);}
                if(Stage==Act.Duel){cast=false;king.Fade=0;wait=.9f;king.Play(0);}
            }
            hidden=run.Concealed;
            for(int i=0;i<2;i++)StepGuard(i,dt,feet,inside && !hidden);
            switch(Stage){
            case Act.Guards:slot=Mathf.Max(0,slot-dt);break;
            case Act.Seal:
                clock+=dt;Gate(1-Mathf.Clamp01(clock/.8f));
                if(clock>=2.2f){Stage=Act.Descent;clock=0;soundscape.Cue(15,Seat);effects.Passage(Seat);}
                break;
            case Act.Descent:
                clock+=dt;float rise=Mathf.SmoothStep(0,1,clock/1.8f);
                king.Seat=1-rise;
                float u=Mathf.SmoothStep(0,1,(clock-1.8f)/4.8f);
                var p=Vector3.Lerp(Seat,Hall(0,.08f,103.5f),u);
                p.y=Mathf.Lerp(2.58f,1.38f,rise)-1.30f*Mathf.Clamp01((111.35f-HuntMap.Nave(p))/3.35f);
                king.transform.position=p;court.LightFires(Mathf.Clamp01((clock-2.4f)/3.3f));court.Atmosphere(rise,0);
                if(clock>=6.7f){Stage=Act.Duel;run.AwakenIgris();SetPhase(1);Announce?.Invoke("핏빛의 기사 이그리트",3.4f);}
                break;
            case Act.Duel:
                if(King.Health<=0){BeginDeath();break;}
                int phase=King.Health<=WarriorRun.IgrisHealth*.35f?3:King.Health<=WarriorRun.IgrisHealth*.70f?2:1;
                if(phase!=Phase)SetPhase(phase);
                if(stagger>0){
                    var shift=remainingPush*(1-Mathf.Exp(-7*dt));remainingPush-=shift;king.transform.position=Floor(KingPosition+shift);
                    stagger=Mathf.Max(0,stagger-dt);if(stagger==0)king.Play(0);
                }else if(inside && !hidden)Duel(dt,feet);
                break;
            case Act.Dying:
                clock+=dt;king.Kneel=Mathf.SmoothStep(0,1,clock/1.4f);king.Glow=Mathf.Max(0,1-clock/2);king.Fade=Mathf.Clamp01((clock-1.05f)/.8f);
                if(clock>=1.8f && king.gameObject.activeSelf){court.Ash(king.transform.position);king.gameObject.SetActive(false);}
                if(clock>=3.5f){Stage=Act.Cleared;court.Aftermath();Gate(1);ValleyWalk.CourtSealed=false;run.EndCourt();}
                break;
            }
            marks.Advance(dt,feet,!inside || hidden || (Evading?.Invoke()??false));
        }
        void Gate(float open){
            gateL.localRotation=Quaternion.Euler(0,180-95*open,0);gateR.localRotation=Quaternion.Euler(0,180+95*open,0);
        }
        void GuardHit(GuardianTarget t)
        {
            var i=t==Guards[0]?0:1;var w=watch[i];
            w.fill.localScale=new Vector3((float)t.Health/t.Maximum,.055f,.015f);
            w.fill.localPosition=new Vector3((w.fill.localScale.x-1)*.5f,0,-.015f);
            if(t.Health>0){soundscape.Cue(14,w.actor.transform.position);if(w.action==0){w.actor.Play(6,.32f);w.wait=Mathf.Max(w.wait,.32f);}return;}
            marks.Clear(i+1);w.action=0;w.dying=.001f;w.actor.Play(7,1.55f);w.bar.gameObject.SetActive(false);
            if(++guardCount==1){king.Glow=1;Announce?.Invoke("왕좌에서 붉은 눈이 당신을 바라봅니다",2);}
            else if(Stage==Act.Guards){Stage=Act.Seal;clock=0;marks.Clear();effects.Clear();court.LightFires(0);soundscape.Silence();soundscape.Cue(16,Hall(0,2,82));ValleyWalk.CourtSealed=true;Prompt="성문이 닫혔습니다";}
        }
        void StepGuard(int i,float dt,Vector3 feet,bool active)
        {
            var w=watch[i];if(w.dying>0){w.dying+=dt;if(w.dying>1.65f)w.actor.gameObject.SetActive(false);return;}
            if(Stage!=Act.Guards)return;
            if(w.stagger>0){
                var shift=w.recoil*(1-Mathf.Exp(-7*dt));w.recoil-=shift;
                w.actor.transform.position=GuardPosition(i,w.actor.transform.position+shift);
                w.stagger-=dt;if(w.stagger<=0)w.actor.Play(0);return;
            }
            var tr=w.actor.transform;var diff=Flat(feet-tr.position);w.bar.rotation=Quaternion.LookRotation(w.bar.position-eye.position);
            if(!active)return;
            if(w.action!=0){
                w.time+=dt;
                if(w.action==4)tr.position=GuardPosition(i,Vector3.Lerp(w.from,w.to,Mathf.SmoothStep(0,1,(w.time/w.duration-.48f)/.24f)));
                if(w.time>=w.duration){w.action=0;w.wait=i==0?1.55f:1.95f;w.actor.Play(0);}
                return;
            }
            Face(tr,diff,dt);
            if(w.actor.Motion==6 && w.actor.TimeInMotion>=.32f)w.actor.Play(0);
            var side=Vector3.Cross(Vector3.up,diff.normalized)*(i==0?1:-1);
            var goal=feet-diff.normalized*2.45f+side*.92f;
            var next=Vector3.MoveTowards(tr.position,Floor(goal),dt*(i==0?2.15f:1.87f));
            tr.position=GuardPosition(i,next);w.wait-=dt;
            int action=2+w.step%4;
            if(w.wait>0 || slot>0 || diff.magnitude>(action==4?8:3.85f))return;
            w.step++;w.action=action;w.time=0;w.duration=action==5?3.22f:action==4?2.1f:2.32f;
            slot=w.duration*(action==5?.85f:.74f)+.24f;w.actor.Play(action,w.duration);
            Vector3 dir=diff.normalized;w.from=tr.position;w.to=Floor(feet-dir*.75f);int cue=action-2;
            var shape=action==4?CourtShape.Lane:action==3?CourtShape.Sector:CourtShape.Disc;
            var at=action==4 || action==3?w.from:Floor(w.from+dir*1.7f);
            float size=action==4?.85f:action==3?3.65f:1.75f;
            Strike(shape,at,dir,size,Vector3.Distance(w.from,w.to)+.8f,0,w.duration*TrailArt.ImpactAt(CourtCompany.Actions[action]),.19f,action==5?8:12,cue,0,i+1);
            if(action==5)Strike(shape,at,dir,size,0,.78f,w.duration*.61f-.78f,.2f,8,cue,0,i+1);
            soundscape.Cue(cue,w.from);
        }
        Vector3 GuardPosition(int index,Vector3 point){
            var other=watch[1-index];if(other.target.Health<=0)return Floor(point);
            var away=Flat(point-other.actor.transform.position);
            if(away.sqrMagnitude<2.56f){var dir=away.sqrMagnitude>.001f?away.normalized:(index==0?Vector3.left:Vector3.right);
                point=other.actor.transform.position+dir*1.6f;}
            return Floor(point);
        }
        public static Vector3 Floor(Vector3 p){p.x=Mathf.Clamp(p.x,-8.45f,8.45f);p.z=HuntMap.HallTurn-Mathf.Clamp(HuntMap.Nave(p),88.8f,108.4f);p.y=.09f;return p;}
        static void Face(Transform tr,Vector3 direction,float dt){if(direction.sqrMagnitude>.01f)tr.rotation=Quaternion.RotateTowards(tr.rotation,Quaternion.LookRotation(direction),dt*285);}
        void SetPhase(int phase)
        {
            Phase=phase;order=0;beat=0;cast=false;king.Fade=0;wait=phase==1?1.65f:1.05f;marks.Clear();effects.Clear();HideShades();king.Play(0);
            court.Aura(king.transform,phase==3);king.Fury=phase==3?1:0;king.Glow=.55f+.2f*phase;
            effects.Ascend(KingPosition,phase);court.SetRuin(phase);court.Atmosphere(1,(phase-1)*.42f);soundscape.Score(phase);
            Prompt=phase==1?"핏빛의 기사 이그리트":phase==2?"심연의 기사단":"붉은 달의 맹세";
            if(phase>1)Announce?.Invoke(Prompt,2.2f);
        }
        void Duel(float dt,Vector3 feet)
        {
            if(!cast){
                var diff=Flat(feet-KingPosition);Face(king.transform,diff,dt);
                if(diff.magnitude>3.95f)king.transform.position=Vector3.MoveTowards(KingPosition,Floor(feet-diff.normalized*3.6f),dt*(Phase==3?3.1f:2.0f));
                wait-=dt;if(wait>0)return;
                var deck=Orders[Phase-1];Pattern=(Rite)deck[order++%deck.Length];cast=true;clock=0;beat=0;
                lockAt=Floor(feet);from=KingPosition;forward=Flat(lockAt-from).normalized;if(forward.sqrMagnitude<.1f)forward=king.Forward;
                attackLength=3;Prompt=Names[(int)Pattern];soundscape.Cue(4+(int)Pattern,from);
                BeginRite();
            }else{
                clock+=dt;
                if(Pattern==Rite.Brand && beat<4 && clock>=beat*.60f){beat++;Strike(CourtShape.Disc,feet,forward,1.58f,0,0,1.12f,.28f,16,8);}
                if(Pattern==Rite.ShadowRush || Pattern==Rite.Oath)king.transform.position=Vector3.Lerp(from,to,Mathf.SmoothStep(0,1,(clock-1.04f)/.46f));
                if(Pattern==Rite.Transfer)king.Fade=clock<.75f?Mathf.Clamp01(clock/.64f):Mathf.Clamp01(1-(clock-.75f)/.48f);
                if(Pattern==Rite.Transfer && beat==0 && clock>=.75f){king.transform.position=to;Face(king.transform,Flat(lockAt-to),1);beat=1;}
                if(Pattern==Rite.Shades && clock>1.35f)for(int i=0;i<2;i++){var clone=shades[i];clone.transform.position=Vector3.MoveTowards(clone.transform.position,lockAt,dt*(i==0?2.4f:1.9f));}
                if(clock>=attackLength){court.Judgement(false);cast=false;wait=Phase==3?.75f:1.25f;king.Play(0);HideShades();Prompt="이그리트의 빈틈";}
            }
        }
        void BeginRite()
        {
            int cue=4+(int)Pattern;
            switch(Pattern){
            case Rite.Crescent:
                king.Play(3,2.15f,1);Strike(CourtShape.Crescent,from,forward,2.6f,0,0,1.12f,2.3f,22,cue,6);attackLength=3.5f;break;
            case Rite.ShadowRush:
                king.Play(4,1.8f,2);to=Floor(lockAt+forward*1.45f);Lane(from,to,1.06f,0,1.04f,23,cue);
                Echo(0,from,forward,4);Echo(1,Vector3.Lerp(from,to,.5f),forward,4);court.Tremor(false);break;
            case Rite.Dominion:
                king.Play(2,2.45f,3);Strike(CourtShape.Ring,from,forward,1.25f,12,0,1.24f,2.36f,19,cue);attackLength=3.64f;break;
            case Rite.Shades:
                king.Play(5,3.5f,4);
                for(int i=0;i<2;i++){var pos=Floor(lockAt+new Vector3(i==0?-4.8f:4.8f,0,-2.7f));var dir=Flat(lockAt-pos).normalized;Echo(i,pos,dir,4);Lane(pos,Floor(lockAt+dir*1.6f),.87f,i*.85f,1.18f,17,cue);}
                Strike(CourtShape.Sector,from,forward,4.2f,0,1.55f,1.05f,.28f,17,cue);attackLength=3.5f;break;
            case Rite.Brand:king.Play(2,3.3f,5);attackLength=3.8f;break;
            case Rite.Transfer:
                king.Play(3,2.45f,6);to=Floor(lockAt+new Vector3(lockAt.x>0?-3.1f:3.1f,0,-1.4f));court.Smoke(from);court.Smoke(to);effects.Passage(from);
                Strike(CourtShape.Disc,to,forward,3.75f,0,0,1.75f,.3f,24,cue);break;
            case Rite.Judgement:
                king.Play(2,4,7);safe=Floor(lockAt+new Vector3(lockAt.x>0?-3.2f:3.2f,0,0));
                marks.Sanctuary=safe;Strike(CourtShape.RoyalSeal,Hall(0,.16f,99),Vector3.forward,11.7f,0,0,2.9f,.65f,0,cue);
                Strike(CourtShape.Sanctuary,safe,forward,2.35f,0,0,2.9f,.65f,48,cue);court.Judgement(true);
                Prompt="왕좌의 심판 · 청록색 인장 안으로";attackLength=4.1f;break;
            case Rite.Oath:
                king.Play(5,3.6f,8);to=Floor(lockAt+forward*.85f);Lane(from,to,1.05f,0,1.04f,17,cue);
                Strike(CourtShape.Ring,to,forward,.9f,6,.95f,.84f,1.2f,17,cue);
                Strike(CourtShape.Crescent,to,forward,2.1f,0,1.85f,.94f,1.6f,17,cue,5.4f);attackLength=4.45f;break;
            }
        }
        void Echo(int i,Vector3 pos,Vector3 dir,int motion){var e=shades[i];e.gameObject.SetActive(true);e.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(dir));e.transform.localScale=king.transform.localScale;e.Play(motion,2.45f);}
        void HideShades(){foreach(var s in shades)if(s)s.gameObject.SetActive(false);court.Judgement(false);}
        void Lane(Vector3 a,Vector3 b,float width,float delay,float tell,int damage,int cue){
            Strike(CourtShape.RiftLane,a,Flat(b-a).normalized,width,Mathf.Max(1,Vector3.Distance(a,b)),delay,tell,.34f,damage,cue);
        }
        void Strike(CourtShape shape,Vector3 at,Vector3 dir,float size,float reach,float delay,float tell,float duration,int damage,int cue,float speed=0,int owner=0)
            {
            marks.Cast(shape,at,dir,size,reach,delay,tell,duration,damage,cue,speed,owner);
            effects.Spell(shape,at,dir,size,reach,delay,tell,duration,cue,speed,safe);
        }
        public void Deflect(GuardianTarget attacker,Vector3 push){
            if(attacker==King){BreakStance(push);return;}
            int i=attacker==Guards[0]?0:1;var w=watch[i];
            marks.Clear(i+1);w.action=0;w.stagger=2.2f;w.recoil=Flat(push);w.wait=.55f;w.actor.Play(6,.32f);
        }
        public void BreakStance(Vector3 push){
            if(Stage!=Act.Duel || !King.Vulnerable)return;
            marks.Clear();effects.Clear();HideShades();cast=false;king.Fade=0;king.Play(0);stagger=WarriorRun.BrokenFor;
            remainingPush=Flat(push);wait=.55f;Prompt="이그리트의 자세 붕괴";
        }
        void BeginDeath(){Stage=Act.Dying;clock=0;cast=false;marks.Clear();effects.Clear();HideShades();soundscape.Silence();court.Aura(king.transform,false);soundscape.Cue(12,KingPosition);effects.Passage(KingPosition,true);king.Play(0);Prompt="핏빛의 기사가 무릎을 꿇습니다";}
        void OnDestroy(){if(bars)Destroy(bars);}
    }
}

