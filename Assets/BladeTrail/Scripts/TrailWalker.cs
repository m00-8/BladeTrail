using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using Zone=BladeTrail.WarriorRun.Zone;
using Pattern=BladeTrail.WarriorRun.Pattern;
using Result=BladeTrail.WarriorRun.Outcome;

namespace BladeTrail
{
    // The original MountainPass component keeps both serialized door references.
    [DefaultExecutionOrder(90)]
    public sealed class TrailWalker : MonoBehaviour
    {
        public Transform leftGate, rightGate;
        Camera eye; Transform head,left,right,belt,stage;
        GameObject relic,potion,handL,handR,boss,oldBoss,scout;
        public CampSword sword;
        public SlimeField field;
        float swordReach => swordsman?swordsman.reach:3.1f;
        FieldSlime targetSlime;
        Transform[] stops;
        RigDriver rig; TrailDesktop desk; TrailHud hud; TrailEffects fx;
        JobHost jobs;
        GuardianTarget guardian;
        SwordsmanModule swordsman => jobs ? jobs.Active as SwordsmanModule : null;
        bool guarded => jobs && jobs.Active is IJobDefense defense && defense.Guarding && game.HasImpact;
        float charge => swordsman?swordsman.Charge:0;
        float lastStrike => swordsman?swordsman.LastStrike:-9;
        bool BossInReach => game.Area==Zone.Guardian && head.position.z>=87 && (Feet-idleBoss).sqrMagnitude<=26;
        readonly WarriorRun game=new WarriorRun();
        bool resultCleaned,vr,potionInHand,gripL,gripR,restarting,animationSignal;
        float recentDash=-9,drinkAt,slowEnd,startedAt,notifyUntil;
        float baseline=1.62f,clockHold;
        int lastStop=-2; string message=""; Vector3 idleBoss,previousHead,lockedPosition,laneForward;
        int fieldNoticeFrame=-1;
        static readonly Vector3 Meadow=new Vector3(0,0,40), Threshold=new Vector3(0,0,82);
        Vector3 Feet=>new Vector3(head.position.x,0,head.position.z);
        Vector3 Target=>game.InField && targetSlime ? targetSlime.transform.position : idleBoss;
        bool InRange=>game.InField ? targetSlime && targetSlime.Alive && (Feet-targetSlime.transform.position).sqrMagnitude<=swordReach*swordReach :
            game.Area==Zone.Guardian && head.position.z>=87 && (Feet-idleBoss).sqrMagnitude<=26;
        bool Looking=>Vector3.Dot(Facing*Vector3.forward,(Target-Feet).normalized)>.24f || (Target-Feet).sqrMagnitude<.28f;
        static readonly string[] Motions={"Idle","Leap","Overhead","Sweep","Rush","Double"};
        float Now=>Time.unscaledTime;
        Transform Palm=>rig.LeftHeld?left:right;
        float Height=>head.position.y-transform.position.y;
        Quaternion Facing
        {
            get {var v=Vector3.ProjectOnPlane(head.forward,Vector3.up);return v.sqrMagnitude<.0001f?transform.rotation:Quaternion.LookRotation(v);}
        }
        void Start()
        {
            GetComponent<CharacterController>().enabled=false;
            eye=GetComponentInChildren<Camera>();head=eye.transform;
            // OpenXR can initialize its loader before the headset supplies a first pose.
            vr=XRSettings.isDeviceActive || XRGeneralSettings.Instance?.Manager?.activeLoader != null ||
                (Application.platform==RuntimePlatform.Android && XRSettings.enabled);
            stage=TrailEffects.Root("Blade Trail • encounter",null);
            ValleyWalk.Clear();ValleyLayout.Register();
            stage.gameObject.AddComponent<TrailWorld>().Build();
            fx=stage.gameObject.AddComponent<TrailEffects>();fx.Build(eye);
            stage.gameObject.AddComponent<ValleyAir>().Build(head,GameObject.Find("Mill wheel").transform,GameObject.Find("Astrarium").transform);
            hud=stage.gameObject.AddComponent<TrailHud>();hud.Build(eye,vr);
            left=TrailEffects.Root("Left palm",transform);right=TrailEffects.Root("Right palm",transform);
            belt=TrailEffects.Root("Potion belt",stage);
            stops=new Transform[3];
            Vector3[] coords={new Vector3(0,0,37),new Vector3(0,0,74),new Vector3(0,0,94)};
            for(int i=0;i<3;i++){stops[i]=TrailEffects.Root("Arrival "+(i+1),stage);stops[i].position=coords[i];}
            handL=TrailArt.Create("Hand_L",left);handR=TrailArt.Create("Hand_R",right);
            if(handL)handL.transform.localPosition=new Vector3(0,0,-.075f);
            if(handR)handR.transform.localPosition=new Vector3(0,0,-.075f);
            scout=TrailArt.Create("Adventurer",stage);
            if(scout)scout.transform.SetPositionAndRotation(new Vector3(-1.26f,0,2.7f),Quaternion.Euler(0,149,0));
            oldBoss=GameObject.Find("Guardian of the pass");
            boss=TrailArt.Create("Gatekeeper",stage);
            if(!boss)boss=oldBoss;else if(oldBoss)oldBoss.SetActive(false);
            idleBoss=new Vector3(0,.04f,104);
            boss.transform.SetPositionAndRotation(idleBoss,Quaternion.Euler(0,180,0));
            boss.SetActive(false);
            relic=sword?sword.gameObject:null;
            if(sword)sword.RegisterRack();
            potion=fx.CreatePotion();
            field.PlayerHit+=OnSlimeHit;
            field.StageChanged+=OnFieldStage;
            field.SlimeKilled+=game.CountSlimeDeath;
            if(vr)rig=gameObject.AddComponent<TrailXR>();
            else {desk=gameObject.AddComponent<TrailDesktop>();rig=desk;}
            rig.OnDash=Dash;rig.OnRestart=Restart;
            jobs=GetComponent<JobHost>();
            guardian=boss.AddComponent<GuardianTarget>();guardian.Bind(game);
            var services=new JobContext {
                Mode=()=>field.repeatTest?JobMode.Repeat:JobMode.Story,
                ConcealmentChanged=SetConcealed,
                HandRenderers=()=>GetHandRenderers(),
                Aim=AimTarget, NearbyFragment=t=>t is FieldSlime v && v.Kind==SlimeKind.Fragment?FindSecondFragment(v):null,
                Notify=(text,seconds)=>{if(Time.frameCount!=fieldNoticeFrame)Note(text,seconds);},
                Sound=key=>fx.Sound(key), Haptic=(gain,time)=>rig.Buzz(rig.LeftHeld,gain,time),
                Effect=(key,point)=>{fx.Spark(point);fx.At(key,point);hud.Flash(false);}
            };
            jobs.Initialize(game,rig,services,()=>game.Area==Zone.Camp && Feet.z<17,
                t=>!game.Finished && (ReferenceEquals(t,guardian) ? game.Area==Zone.Guardian : game.InField && t is FieldSlime v && field.Owns(v)));
            jobs.Equipped+=EquipmentOn; jobs.Released+=EquipmentOff;
            field.PopulationReset+=InvalidateFieldActions;
            rig.Setup(eye,left,right,relic,potion,belt,stops);rig.SetDestination(-1);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(desk) tools=gameObject.AddComponent<DevelopmentPanel>();
            if(tools)tools.Setup(game,field,rig,potion,hud,eye);
#endif
            TrailArt.Impact+=OnAnimation;
            startedAt=Now;previousHead=head.position;
            UpdateHud();
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        DevelopmentPanel tools;
#endif
        void OnDestroy()
        {
            if(field)field.PopulationReset-=InvalidateFieldActions;
            if(jobs){jobs.Equipped-=EquipmentOn;jobs.Released-=EquipmentOff;jobs.Shutdown();}
            TrailArt.Impact-=OnAnimation;
            if(field){field.PlayerHit-=OnSlimeHit;field.StageChanged-=OnFieldStage;field.SlimeKilled-=game.CountSlimeDeath;}
            if(slowEnd>0)Time.timeScale=1f;
        }
        Renderer[] GetHandRenderers()
        {
            var renderers=new System.Collections.Generic.List<Renderer>();
            if(handL)handL.GetComponentsInChildren(true,renderers);
            if(handR)renderers.AddRange(handR.GetComponentsInChildren<Renderer>(true));
            return renderers.ToArray();
        }
        void SetConcealed(bool value)
        {
            game.SetConcealed(value);
            if(field)field.SetPlayerHidden(value);
            animationSignal=false;
            if(value && game.Area==Zone.Guardian)
            {
                TrailArt.Play(boss,"Idle");
                DrawGuide();
            }
        }
        void InvalidateFieldActions(){if(jobs)jobs.Cancel();}
        void Restart()
        {
            if(restarting)return;
            restarting=true;
            if(rig && rig.Held)rig.ReturnRelic();else rig?.CancelInput();
            Time.timeScale=1f;
            SceneManager.LoadScene(gameObject.scene.name);
        }
        void Note(string text,float seconds=1.1f){message=text;notifyUntil=Now+seconds;}
        void Dash(int sign)
        {
            if(!game.Fighting || Now-recentDash<.62f || restarting)return;
            Vector3 here=head.position;
            var next=ValleyWalk.Move(here,Facing*Vector3.right*(sign*2f));
            if((next-here).sqrMagnitude<.16f)return;
            transform.position+=next-here;
            recentDash=Now;fx.Sound("Dash");hud.Fade();
        }
        void Arrival()
        {
            // The same location checks apply after a shortcut, walking, or room-scale movement.
            if(game.Area==Zone.Gate)
            {
                game.OpenDoor(Time.deltaTime);
                float angle=Mathf.SmoothStep(0,95,game.DoorProgress);
                leftGate.localRotation=Quaternion.Euler(0,-angle,0);
                rightGate.localRotation=Quaternion.Euler(0,angle,0);
                ValleyWalk.DoorOpen=game.DoorReady;
            }
            int next=rig.Held && (jobs.Ready || field.repeatTest)?game.Next:-1;
            if(lastStop!=next){lastStop=next;rig.SetDestination(next);}
            if(next<0 || !ValleyWalk.AtStop(next,Feet.x,Feet.z) || !game.Travel(next,field.repeatTest))return;
            rig.SetDestination(-1);lastStop=-1;
            baseline=Mathf.Clamp(Height,.75f,2.35f);
            rig.CancelInput();animationSignal=false;
            if(next==0)
            {
                field.Begin(head);
                fx.Sound("Teleport");
                if(vr)Note("슬라임 들판  ·  "+(jobs.Active?jobs.Active.Hint:"장비 입력을 확인하세요"));
            }
            else if(next==1)
            {
                boss.SetActive(true);TrailArt.Play(boss,"Idle");
                fx.At("Open",Threshold+Vector3.up*2);
                if(vr)Note("봉인 해제  ·  성문이 열립니다",2.2f);
            }
            else
            {
                fx.Sound("Teleport");
                if(vr)Note("별의 전당  ·  수문장이 깨어납니다",1.7f);
            }
        }
        void Pursuit()
        {
            // The guardian never leaves the nave. It approaches between animation cycles.
            if(game.Concealed || game.Area!=Zone.Guardian || Feet.z<87 || game.Attack!=Pattern.None)return;
            var stop=Feet-idleBoss;stop.y=0;
            if(stop.sqrMagnitude>10.24f)
            {
                Vector3 desired=Feet-stop.normalized*3.2f;
                desired.x=Mathf.Clamp(desired.x,-11.5f,11.5f);
                desired.z=Mathf.Clamp(desired.z,90f,113f);
                desired.y=.04f;
                idleBoss=Vector3.MoveTowards(idleBoss,desired,Time.deltaTime*3.35f);
            }
        }
        ICombatTarget AimTarget(float reach)
        {
            if(game.InField)return field.Aim(Feet,Facing*Vector3.forward,reach);
            if(game.Area!=Zone.Guardian || head.position.z<87 || !Looking)return null;
            // The sword prototype used a separate 5.1 m guardian engagement radius.
            float range=swordsman?Mathf.Sqrt(26f):reach;
            return (Feet-idleBoss).sqrMagnitude<=range*range?guardian:null;
        }
        void EquipmentOn(JobEquipment item,bool first)
        {
            if(first)fx.Sound("Select");
            Note(first?item.job.Label()+" 선택 완료":item.displayName+" 재장착",1);
        }
        void EquipmentOff(JobEquipment item)
        {
            if(game.Finished)item.ReturnToSlot();else item.Released(head.position);
            if(!game.Finished)Note(item.displayName+" · 다시 장착하세요");
        }
        void Hands()
        {
            foreach(var item in jobs.equipment)if(item)
                item.Rest(eye,jobs.Selected==item.job,rig.HeldItem==item,rig.HoverItem==item);
            if(potion.activeSelf && rig.PotionHeld && Now>=drinkAt)
            {
                var mouth=head.position+Facing*new Vector3(0,-.10f,.09f);
                if(Vector3.Distance(potion.transform.position,mouth)<.17f)
                {
                    if(game.Heal()){fx.Sound("Potion");Note("달빛 포션  ·  체력 회복");hud.Flash(false);}
                    else Note(game.Chosen?"체력이 가득 찼습니다":"장비를 먼저 선택하세요");
                    drinkAt=Now+.6f;rig.ReturnPotion();
                    if(game.Flasks==0)potion.SetActive(false);
                }
            }
            if(potionInHand && !rig.PotionHeld && potion.activeSelf && Now>=drinkAt)rig.ReturnPotion();
            potionInHand=rig.PotionHeld;
            bool l=(rig.Held&&rig.LeftHeld)||(rig.PotionHeld&&Vector3.Distance(left.position,potion.transform.position)<.17f);
            bool r=(rig.Held&&!rig.LeftHeld)||(rig.PotionHeld&&Vector3.Distance(right.position,potion.transform.position)<.17f);
            if(l!=gripL){gripL=l;TrailArt.Play(handL,l?"Grip":"Open");}
            if(r!=gripR){gripR=r;TrailArt.Play(handR,r?"Grip":"Open");}
        }
        void Update()
        {
            if(restarting||!rig)return;
            if(field.repeatTest)game.EnterPractice();
            if(slowEnd>0 && Now>=slowEnd){slowEnd=0;Time.timeScale=1;}
            bool capture=false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(tools)capture=tools.HandleInput();
#endif
            if(desk && !capture)desk.Read(game.Area==Zone.Camp,game.Finished,game.Flasks>0);
            if(restarting)return;
            if(!game.Finished)
            {
                if(Vector3.Distance(head.position,previousHead)>3f && Now-startedAt>.5f)hud.Fade();
                previousHead=head.position;
                Hands();Arrival();Pursuit();
                targetSlime=game.InField ? field.Aim(Feet,Facing*Vector3.forward,swordReach) : null;
                if(!capture)jobs.Tick(JobFrame.Sample(rig,head,left,right));
                if(game.Area==Zone.Guardian && (BossInReach || game.Attack!=Pattern.None)) Battle();
                if(game.InField || game.Area==Zone.Camp) ValleyWalk.SetEncounter(0,0,0);
                else if(game.Area==Zone.Guardian)
                    ValleyWalk.SetEncounter(idleBoss.x,idleBoss.z,.92f);
                else ValleyWalk.SetEncounter(0,0,0);
                DrawActors();DrawGuide();
            }
            if(game.Finished)
            {
                if(field.Running)field.End();
                ValleyWalk.Finished=true;
                if(!resultCleaned)
                {
                    resultCleaned=true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if(tools)tools.HideForResult();
#endif
                    if(rig.Held)rig.ReturnRelic();else rig.CancelInput();
                    rig.ReturnPotion();
                    if(game.Area==Zone.Won){boss.SetActive(false);fx.Sound("Win");}
                }
                fx.HideAll();rig.SetDestination(-1);Time.timeScale=1;slowEnd=0;
            }
            UpdateHud();
        }
        void OnAnimation(string key)
        {
            if(game.Concealed || !game.HasImpact || game.Area!=Zone.Guardian || key!=Motions[(int)game.Attack])return;
            // A delayed animation event from the first strike must never resolve the second one.
            if(game.Clock>=Due()-.12f) animationSignal=true;
        }
        float Due()=>game.Attack==Pattern.Leap?1.06f:game.Duration*TrailArt.ImpactAt(Motions[(int)game.Attack],game.Strikes);
        void Battle()
        {
            var before=game.Attack;
            game.Tick(Mathf.Min(.09f,Time.deltaTime));
            if(before!=game.Attack)
            {
                animationSignal=false;swordsman?.ResetTrace();
                if(game.Attack!=Pattern.None)
                {
                    lockedPosition=Feet;
                    laneForward=Vector3.ProjectOnPlane(lockedPosition-idleBoss,Vector3.up).normalized;
                    if(laneForward.sqrMagnitude<.01f)laneForward=Vector3.back;
                    if(!game.InField){TrailArt.Play(boss,Motions[(int)game.Attack],game.Duration);fx.At("Warning",idleBoss);}
                    else fx.At("Jump",Meadow+Vector3.up*.6f);
                }
                else if(!game.InField)TrailArt.Play(boss,"Idle");
            }
            var face=Facing;
            var defense=jobs.Active as IJobDefense;
            if(game.HasImpact && (animationSignal||game.Clock>=Due()+(game.InField?0:.065f)))
            {
                animationSignal=false;
                bool perfect=defense?.Perfect==true;
                float offLane=Mathf.Abs(Vector3.Dot(Feet-lockedPosition,Vector3.Cross(Vector3.up,laneForward)));
                bool dodged=!InRange || Now-recentDash<.54f || (game.Attack==Pattern.Rush&&offLane>1.02f);
                bool deflect=InRange && Looking && guarded && (game.Strikes==0 || defense.GuardStarted>=clockHold);
                var result=game.Impact(deflect,perfect,Height<baseline-.21f,dodged,InRange);
                (jobs.Active as IJobImpactListener)?.OnPlayerImpact(result,game.Hp);
                clockHold=Now;
                if(result==Result.Perfect||result==Result.Parry)
                {
                    bool best=result==Result.Perfect;
                    Note(best?"완벽 패링  ·  시간 감속":"패링 성공",.75f);
                    fx.Sound(best?"Perfect":"Guard");rig.Buzz(rig.LeftHeld,.8f,.14f);hud.Flash(false);
                    fx.Spark(head.position+face*new Vector3(0,-.06f,.87f));
                    if(best){Time.timeScale=.36f;slowEnd=Now+.42f;}
                    if(game.Attack==Pattern.None)TrailArt.Play(boss,"Idle");
                }
                if(result==Result.Hurt || result==Result.Death)
                {
                    fx.Sound(result==Result.Death?"Lose":"Hurt");hud.Flash(true);Note("피격  ·  체력을 확인하세요",.65f);
                    rig.Buzz(rig.LeftHeld,.34f,.11f);
                }
                if(result==Result.Evade)Note("회피 성공",.68f);
                if(game.Attack==Pattern.Double && game.HasImpact)fx.Sound("Warning",.55f);
            }
        }
        FieldSlime FindSecondFragment(FieldSlime victim)
        {
            foreach(var actor in field.Pool)
                if(actor!=victim && actor.Alive && actor.Kind==SlimeKind.Fragment &&
                    (actor.transform.position-victim.transform.position).sqrMagnitude<=9f) return actor;
            return null;
        }

        void OnFieldStage(Zone zone)
        {
            bool wasInField=game.InField;
            game.SetFieldStage(zone);
            if(wasInField && !game.InField)rig.CancelInput();
            // The hit that advances the field also emits a job toast in this frame.
            if(zone==Zone.Twins || zone==Zone.Road)fieldNoticeFrame=Time.frameCount;
            if(zone==Zone.Twins){fx.Sound("Pop");Note("작은 슬라임 둘로 분열했습니다");}
            if(zone==Zone.Road){fx.Sound("Pop");Note("들판 정리 완료  ·  북쪽 성문으로 가세요",1.95f);}
        }

        void OnSlimeHit(FieldSlime attacker)
        {
            if(game.Concealed || !game.InField || !attacker.Alive || Now-recentDash<.54f)return;
            var result=game.ReceiveSlimeHit();
            (jobs.Active as IJobImpactListener)?.OnPlayerImpact(result,game.Hp);
            if(result==Result.None)return;
            fx.Sound(result==Result.Death?"Lose":"Hurt");hud.Flash(true);
            rig.Buzz(rig.LeftHeld,.34f,.11f);
            if(result==Result.Death)field.End();
        }

        void DrawActors()
        {
            if(game.Area==Zone.Guardian)
            {
                float rush=game.Attack==Pattern.Rush?Mathf.Pow(Mathf.Sin(Mathf.PI*.5f*Mathf.Clamp01(game.Clock/(game.Duration*.7f))),5)*Mathf.Clamp01((game.Duration-game.Clock)/.56f):0;
                boss.transform.position=Vector3.Lerp(idleBoss,lockedPosition-laneForward*.95f+Vector3.up*.04f,rush);
                var forward=Vector3.ProjectOnPlane(head.position-boss.transform.position,Vector3.up);
                if(!game.Concealed && forward.sqrMagnitude>.001f)boss.transform.rotation=Quaternion.LookRotation(forward);
            }
        }
        void DrawGuide()
        {
            if(game.Concealed || !InRange)
            {
                fx.Guide.gameObject.SetActive(false);fx.Point.gameObject.SetActive(false);
                fx.Warning.gameObject.SetActive(false);fx.Floor.gameObject.SetActive(false);return;
            }
            var a=game.Attack;
            var f=Facing;
            bool show=swordsman && Looking && game.Exposed && rig.Held&&!guarded && Now-lastStrike>=.48f;
            bool guardingLine=swordsman && game.HasImpact && (a==Pattern.Double||a==Pattern.Overhead) && rig.Held;
            fx.Guide.gameObject.SetActive(show);fx.Point.gameObject.SetActive(show||guardingLine);
            if(guardingLine)
            {
                Vector3 local=Quaternion.Inverse(f)*(Palm.position-head.position);
                fx.Point.position=head.position+f*new Vector3(Mathf.Clamp(local.x,-.43f,.43f),Mathf.Clamp(local.y,-.54f,.22f),1f);
                fx.Point.GetComponent<Renderer>().sharedMaterial=guarded?fx.Mint:fx.Gold;
            }
            if(show){
                fx.Point.GetComponent<Renderer>().sharedMaterial=fx.Gold;
                fx.Guide.SetPositionAndRotation(head.position+f*new Vector3(0,-.24f,.86f),f);
                fx.Seal(swordsman.TraceIndex);
                Vector3 local=Quaternion.Inverse(f)*(Palm.position-head.position);
                fx.Point.position=head.position+f*new Vector3(Mathf.Clamp(local.x,-.36f,.36f),Mathf.Clamp(local.y,-.52f,.12f),.845f);
            }
            bool line=game.HasImpact && (a==Pattern.Double||a==Pattern.Overhead||a==Pattern.Sweep);
            fx.Warning.gameObject.SetActive(line);fx.Floor.gameObject.SetActive(a==Pattern.Rush&&game.HasImpact);
            if(line)
            {
                bool wide=a==Pattern.Sweep;
                Vector3 at=head.position+f*Vector3.forward*1.03f;
                at.y=wide?transform.position.y+baseline-.1f:head.position.y-.07f;
                fx.Warning.SetPositionAndRotation(at,f);
                float weight=Mathf.Clamp01(1-(Due()-game.Clock)/1.15f);
                fx.Warning.localScale=new Vector3(wide?2.4f:1.16f-weight*.65f,wide?9f:1f+weight*.66f,1);
            }
            if(fx.Floor.gameObject.activeSelf)
            {
                Vector3 end=lockedPosition+laneForward*1.6f;
                Vector3 centre=(end+idleBoss)*.5f;centre.y=.048f;
                fx.Floor.SetPositionAndRotation(centre,Quaternion.LookRotation(laneForward));
                fx.Floor.localScale=new Vector3(1.28f,1,Vector3.Distance(end,idleBoss));
            }
        }
        string Bearing(Vector3 target)
        {
            Vector3 diff=target-Feet;diff.y=0;
            Vector3 local=Quaternion.Inverse(Facing)*diff;
            float degrees=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
            string way=Mathf.Abs(degrees)>140?"뒤쪽":degrees>24?"오른쪽":degrees< -24?"왼쪽":"정면";
            return way+" "+Mathf.RoundToInt(diff.magnitude)+" m";
        }
        void UpdateHud()
        {
            if(game.Result!=null){hud.ShowResult(game.Result);return;}
            string chapter=Feet.z>86?"별의 전당":Feet.z>70?"북쪽 성문":Feet.z<17?"길잡이 캠프":
                (Feet-new Vector3(-19,0,43)).sqrMagnitude<80?"서쪽 성소":(Feet-new Vector3(19,0,43)).sqrMagnitude<88?"동쪽 물레방아":"슬라임 들판";
            bool live=game.InField && targetSlime && targetSlime.Alive;
            string enemy=live?(targetSlime.Kind==SlimeKind.Splitter?"분열 슬라임":targetSlime.Kind==SlimeKind.Fragment?"분열체":"기본 슬라임"):
                game.Area==Zone.Guardian?(game.Life<=72?"분노한 수문장":"수문장"):"";
            var hints=jobs.Active as IJobHudHints;
            string help=hints?.Controls(vr) ?? (vr?"장착한 손의 트리거 · 왼쪽 허리 포션":"좌클릭 장비 사용 · H 포션");
            string attack=hints?.AttackPrompt(vr) ?? (jobs.Active?jobs.Active.Hint:"장비를 확인하세요");
            string goal=attack;
            if(!rig.Held)
            {
                goal=jobs.SelectedEquipment?jobs.SelectedEquipment.displayName+" · 다시 장착하세요":"진열대에서 장비를 선택하세요";
                help=vr?"왼쪽 스틱 이동   ·   X 캠프 이동   ·   오른쪽 스틱 회전":"WASD 이동   ·   휠 드래그 시점   ·   F 잡기   ·   Tab 북쪽";
            }
            else if(game.Area==Zone.Gate && !game.DoorReady)
            {
                goal=vr?"성문이 열리고 있습니다":"봉인 해제  ·  성문이 열립니다";
                help="문 너머 별의 전당에 수문장이 있습니다";
            }
            else if(game.Next>=0)
            {
                goal=game.Next==0?"슬라임 들판으로 이동  ·  "+Bearing(Meadow):game.Next==1?"북쪽 성문으로 이동  ·  "+Bearing(Threshold):"별의 전당 입장  ·  "+Bearing(stops[2].position);
                help=vr?"왼쪽 스틱 이동   ·   오른손 A 다음 지점   ·   오른쪽 스틱 회전":"WASD 이동   ·   Ctrl 빠르게   ·   휠 드래그 시점   ·   T 다음 지점";
            }
            else if(game.InField && !field.repeatTest)
            {
                if(game.Area==Zone.Twins)goal="남은 분열체 처치  ·  "+(field.Count(false)+field.PendingFragments)+"마리";
                else goal=game.Area==Zone.Small?"기본 슬라임 처치":"분열 슬라임 처치";
            }
            else if(game.Fighting && (game.InField && swordsman && (!InRange || !Looking) || game.Area==Zone.Guardian && Feet.z<87))
            {
                goal=game.InField?"들판에서 슬라임을 바라보세요":Feet.z<87?"전당으로 복귀  ·  "+Bearing(stops[2].position):"수문장  ·  "+Bearing(idleBoss);
                help=vr?"왼쪽 스틱 이동   ·   오른쪽 스틱 회전":"WASD 이동   ·   Q / E 회전   ·   휠 드래그 시점";
            }
            else if(game.Area==Zone.Guardian)
            {
                if(game.Exposed)goal="수문장의 빈틈  ·  "+attack;
                else if(game.HasImpact)
                {
                    if(game.Attack==Pattern.Sweep)goal=vr?"굵은 띠  ·  숙이거나 옆으로 대시":"굵은 띠  ·  C 숙이기 또는 Space 대시";
                    else if(game.Attack==Pattern.Rush)goal=vr?"바닥 직선  ·  Y와 왼쪽 스틱으로 대시":"바닥 직선  ·  A 또는 D와 Space로 대시";
                    else goal=game.Strikes==1?"두 번째 공격에 대비하세요":game.Attack==Pattern.Double?"수문장이 두 번 연속 공격합니다":"수문장이 내려칩니다";
                    help=hints?.DefensePrompt(vr) ?? help;
                }
                else goal="수문장 처치  ·  다음 공격에 대비하세요";
            }
            if(field.repeatTest && game.InField && !game.Finished)
            {
                help=vr?"기본형 수에는 분열체가 포함됩니다   ·   성문 진행 비활성화":
                    "기본형 수에는 분열체가 포함됩니다   ·   R 재시작";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if(desk)help="F2 개발 도구   ·   기본형 수에는 분열체가 포함됩니다";
#endif
            }
            if(!field.repeatTest && game.Area!=Zone.Camp && !game.TrialStarted)chapter+=" · 연습";
            if(jobs.Selected!=JobId.None)chapter+=" · "+jobs.Selected.Label();
            if(!game.Finished && rig.Held && !jobs.Ready)
            {
                goal=rig.Held?(jobs.Active?jobs.Active.Hint:jobs.Selected.Label()+" · 모듈 미등록"):"장비를 다시 장착하세요";
                help=game.Area==Zone.Camp?"캠프에서 다른 장비를 선택할 수 있습니다":"장착한 장비의 입력을 시험하세요";
            }
            if(!rig.Held && rig.HoverItem)goal=(vr?"그립":"F 키")+"로 "+rig.HoverItem.displayName+" 잡기";
            if(jobs.Active is RogueModule rogue)help=rogue.Controls(vr);
            hud.ShowJobControls(jobs.Active is RogueModule);
            hud.ShowFocus(swordsman);
            hud.ShowField(field,false);
            if(field.Running && field.SpawnIssue!=null)goal=field.SpawnIssue;
            hud.Show(chapter,goal,help,game.Hp,live?targetSlime.Health:game.Life,live?targetSlime.Maximum:game.Maximum,enemy,charge,game.Flasks,
                Now<notifyUntil?message:"",game.Area==Zone.Camp && !game.Chosen && !field.repeatTest);
        }
    }
}
