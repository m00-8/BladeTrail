using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Zone=BladeTrail.WarriorRun.Zone;
using Pattern=BladeTrail.WarriorRun.Pattern;
using Result=BladeTrail.WarriorRun.Outcome;

namespace BladeTrail
{
    // The original MountainPass component keeps both serialized door references.
    [DefaultExecutionOrder(90)]
    public sealed partial class TrailWalker : MonoBehaviour
    {
        public Transform leftGate, rightGate;
        Camera eye; Transform head,left,right,belt,stage;
        GameObject relic,potion,manaVial,handL,handR,boss,oldBoss,scout;
        Transform belt2; bool manaInHand; TrailBody body; TrailRanger ranger; TrailGrasp grasp,graspR;
        [Tooltip("아래를 보면 궁수의 몸(가슴·벨트·다리·부츠)이 보입니다. 끄면 손과 포션만 남습니다.")] public bool rangerBody=true;
        public CampSword sword;
        [Header("VR 손과 장비 자세")] public XRHandCalibration xrHands=new XRHandCalibration();
        public SlimeField field;
        float swordReach => swordsman?swordsman.reach:3.1f;
        FieldSlime targetSlime;
        Transform[] stops;
        RigDriver rig; TrailDesktop desk; TrailHud hud; TrailEffects fx;
        JobHost jobs;
        IgrisCourt igrisCourt;
        GuardianTarget guardian;
        SwordsmanModule swordsman => jobs ? jobs.Active as SwordsmanModule : null;
        bool guarded => jobs && jobs.Active is IJobDefense defense && defense.Guarding && game.HasImpact;
        float charge => Archer?bowCharge:swordsman?swordsman.Charge:0;
        float lastStrike => swordsman?swordsman.LastStrike:-9;
        bool BossInReach => game.Area==Zone.Guardian && Nave>=87 && (Feet-idleBoss).sqrMagnitude<=26;
        readonly WarriorRun game=new WarriorRun();
        bool resultCleaned,vr,potionInHand,gripL,gripR,restarting,animationSignal;
        float recentDash=-9,drinkAt,slowEnd,startedAt,notifyUntil;
        float baseline=1.62f,clockHold;
        int lastStop=-2; string message=""; Vector3 idleBoss,previousHead,lockedPosition,laneForward;
        int fieldNoticeFrame=-1;
        static readonly Vector3 Meadow=HuntMap.Door(HuntMap.ToMeadow,HuntMap.Meadow), Threshold=HuntMap.Hall(0,0,82);
        // How far along the pilgrim road the player is, in the hall's own numbers: 87 is inside the nave.
        float Nave=>HuntMap.Nave(head.position);
        Vector3 Feet=>new Vector3(head.position.x,0,head.position.z);
        Vector3 Target=>game.InField && targetSlime ? targetSlime.transform.position : idleBoss;
        bool InRange=>game.InField ? targetSlime && targetSlime.Alive && Gap(targetSlime)<=swordReach :
            BossInReach;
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
            vr=HeadsetPresent();
            stage=TrailEffects.Root("Blade Trail • encounter",null);
            ValleyWalk.Clear();ValleyLayout.Register();CampMap.Register();
            stage.gameObject.AddComponent<TrailWorld>().Build();
            igrisCourt=stage.gameObject.AddComponent<IgrisCourt>();igrisCourt.Build();
            fx=stage.gameObject.AddComponent<TrailEffects>();fx.Build(eye);
            stage.gameObject.AddComponent<ValleyAir>().Build(head,GameObject.Find("Mill wheel").transform,GameObject.Find("Astrarium").transform);
            hud=stage.gameObject.AddComponent<TrailHud>();hud.Build(eye,vr);
            left=TrailEffects.Root("Left palm",transform);right=TrailEffects.Root("Right palm",transform);
            belt=TrailEffects.Root("Potion belt",stage);
            stops=new Transform[3];
            // T goes to the door of the slime meadow, then to the front of the gate, then into the hall.
            Vector3[] coords={Meadow,HuntMap.Hall(0,0,74),HuntMap.Hall(0,0,94)};
            for(int i=0;i<coords.Length;i++)
            {
                stops[i]=TrailEffects.Root("Arrival "+(i+1),stage);
                stops[i].position=coords[i];
                stops[i].rotation=i==0?Quaternion.LookRotation(HuntMap.Meadow-Meadow):Quaternion.Euler(0,180,0);
            }
            handL=TrailArt.Create("Hand_L",left);handR=TrailArt.Create("Hand_R",right);
            if(handL){handL.transform.localPosition=new Vector3(0,0,-.075f);grasp=handL.AddComponent<TrailGrasp>();}
            if(handR){handR.transform.localPosition=new Vector3(0,0,-.075f);graspR=handR.AddComponent<TrailGrasp>();}
            scout=TrailArt.Create("Adventurer",stage);
            if(scout)scout.transform.SetPositionAndRotation(new Vector3(-1.26f,0,2.7f),Quaternion.Euler(0,149,0));
            oldBoss=GameObject.Find("Guardian of the pass");
            boss=TrailArt.Create("Gatekeeper",stage);
            if(!boss)boss=oldBoss;else if(oldBoss)oldBoss.SetActive(false);
            idleBoss=HuntMap.Hall(0,.04f,104);
            boss.transform.SetPositionAndRotation(idleBoss,Quaternion.identity);
            boss.SetActive(false);
            relic=sword?sword.gameObject:null;
            if(sword)sword.RegisterRack();
            PrepareArchery();
            PrepareForge();
            PrepareSkills();
            // Red heals and rides on the left hip; blue restores mana and rides on the right.
            potion=fx.CreatePotion("Moonwater • potion",true);
            manaVial=fx.CreatePotion("Starwater • potion");
            belt2=TrailEffects.Root("Mana belt",stage);
            field.SlimeKilled+=game.CountSlimeDeath;
            PrepareHunt();
            field.PlayerHit+=OnSlimeHit;
            field.StageChanged+=OnFieldStage;
            // The ranger's own body under the eyes: chest, belt with the flasks at the hips, legs and boots.
            // In the headset it is sized to the player and carries the flasks in its belt cups.
            if(rangerBody)ranger=TrailRanger.Create(stage,transform,head,left,right,vr);
            if(vr){var xr=gameObject.AddComponent<TrailXR>();xr.handCalibration=xrHands;rig=xr;}
            else {desk=gameObject.AddComponent<TrailDesktop>();rig=desk;}
            // The whole figure under the camera is optional: its chest hides the belt from a look down.
            rig.Body=body;
            if(vr)rig.Ranger=ranger;
            rig.OnDash=Dash;rig.OnRestart=Restart;
            jobs=GetComponent<JobHost>();
            guardian=boss.AddComponent<GuardianTarget>();guardian.Bind(game);
            var services=new JobContext {
                Mode=()=>field.repeatTest?JobMode.Repeat:JobMode.Story,
                ConcealmentChanged=SetConcealed,
                HandRenderers=()=>GetHandRenderers(),
                WornTorso=ranger, CollectEnemies=CollectEnemies, Aim=AimTarget,
                AimForStatus=range=>game.InField?Aim(Feet,Facing*Vector3.forward,range,true):AimTarget(range), CollectFront=CollectFrontTargets,
                NearbyFragment=t=>t is FieldSlime v && v.Kind==SlimeKind.Fragment?FindSecondFragment(v):null,
                Notify=(text,seconds)=>{if(Time.frameCount!=fieldNoticeFrame)Note(text,seconds);},
                Sound=key=>fx.Sound(key), Haptic=(gain,time)=>rig.Buzz(rig.LeftHeld,gain,time),
                Effect=(key,point)=>{fx.Spark(point);fx.At(key,point);hud.Flash(false);}
            };
            jobs.Initialize(game,rig,services,()=>RigDriver.InCamp(Feet) && (game.Area==Zone.Camp || game.InField),
                t=>!game.Finished && (ReferenceEquals(t,guardian) ? game.Area==Zone.Guardian : game.InField && t is FieldSlime v && OwnsFoe(v)));
            jobs.Equipped+=EquipmentOn; jobs.Released+=EquipmentOff;
            field.PopulationReset+=InvalidateFieldActions;
            jobs.Combat.ScaleDirect=game.Forged;
            jobs.Combat.DamageApplied=ShowJobDamage;
            rig.InputCancelled+=ClearWeaponInput;
            rig.Setup(eye,left,right,relic,bow?bow.gameObject:null,potion,belt,stops);rig.SetDestination(-1);
            rig.SetupMana(manaVial,belt2);
            PrepareQuiver();
            OfferWares();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(desk) tools=gameObject.AddComponent<DevelopmentPanel>();
            if(tools)tools.Setup(game,field,rig,potion,hud,eye);
#endif
            TrailArt.Impact+=OnAnimation;
            startedAt=Now;previousHead=head.position;
            UpdateHud();
        }
        // Over a PC link the display reports active a few frames after the scene starts,
        // so a loaded display subsystem counts as a headset as well.
        static readonly System.Collections.Generic.List<XRDisplaySubsystem> displays=new System.Collections.Generic.List<XRDisplaySubsystem>();
        static bool HeadsetPresent()
        {
            if(XRSettings.isDeviceActive || (Application.platform==RuntimePlatform.Android && XRSettings.enabled))return true;
            SubsystemManager.GetSubsystems(displays);
            return displays.Count>0;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        DevelopmentPanel tools;
#endif
        void OnDestroy()
        {
            if(rig)rig.InputCancelled-=ClearWeaponInput;
            if(archery)archery.Landed-=OnArrow;
            ShutdownHunt();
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
            SetHuntConcealed(value);
            animationSignal=false;
            if(value && game.Area==Zone.Guardian)
            {
                TrailArt.Play(boss,"Idle");
                DrawGuide();
            }
        }
        void InvalidateFieldActions(){if(rig)rig.CancelInput();else if(jobs)jobs.Cancel();}
        void Restart()
        {
            if(restarting)return;
            restarting=true;
            if(rig && rig.Held)rig.ReturnRelic();else rig?.CancelInput();
            Time.timeScale=1f;
            SceneManager.LoadScene(gameObject.scene.name);
        }
        void Note(string text,float seconds=1.1f){message=text;notifyUntil=Now+seconds;}
        void Dash(Vector2 stick)
        {
            if(Archer){Hop(stick);return;}
            int sign=stick.x<-.1f?-1:1;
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
                // The hinges were turned round with the gate.
                leftGate.localRotation=Quaternion.Euler(0,180-angle,0);
                rightGate.localRotation=Quaternion.Euler(0,180+angle,0);
                ValleyWalk.DoorOpen=game.DoorReady;
            }
            int next=(rig.Held && (jobs.Ready || field.repeatTest)) || HealerPlaying?game.Next:-1;
            // The gate road stays shut to anyone without both star shards. See TrailWalker.Keys.cs.
            if(next==1 && !KeysReady)next=-1;
            if(lastStop!=next){lastStop=next;rig.SetDestination(next);}
            if(next<0 || !ValleyWalk.AtStop(next,Feet.x,Feet.z))return;
            if(next==1 && !KeysOffer())return;
            if(!game.Travel(next,field.repeatTest))return;
            rig.SetDestination(-1);lastStop=-1;
            baseline=Mathf.Clamp(Height,.75f,2.35f);
            rig.CancelInput();animationSignal=false;
            if(next==0)
            {
                field.Begin(head);
                fx.Sound("Teleport");
                Note("사냥터 개방  ·  북서 슬라임 / 북쪽 골렘 / 북동 서큐버스",2.4f);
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
            // The guardian never leaves the nave. It approaches between animation cycles, but not while
            // it is still sliding from a throw.
            if(game.Concealed || game.Area!=Zone.Guardian || Nave<87 || game.Attack!=Pattern.None || Now<bossShovedUntil)return;
            var stop=Feet-idleBoss;stop.y=0;
            if(stop.sqrMagnitude>10.24f)
            {
                Vector3 desired=Feet-stop.normalized*3.2f;
                desired.x=Mathf.Clamp(desired.x,-11.5f,11.5f);
                desired.z=HuntMap.HallTurn-Mathf.Clamp(HuntMap.Nave(desired),90f,113f);
                desired.y=.04f;
                idleBoss=Vector3.MoveTowards(idleBoss,desired,Time.deltaTime*3.35f);
            }
        }
        // All pending actions share the same cancellation boundary as JobHost.
        void ClearWeaponInput()
        {
            owed=-1;
            rig.SkillRequest=-1;
            bowCharge=0;
            Slacken();
            if(archery)archery.Clear();
            if(skills)skills.Clear();
        }
        ICombatTarget AimTarget(float reach)
        {
            if(game.InField)return Aim(Feet,Facing*Vector3.forward,reach);
            if(game.Area!=Zone.Guardian || Nave<87 || !Looking)return null;
            // The sword prototype used a separate 5.1 m guardian engagement radius.
            float range=swordsman?Mathf.Sqrt(26f):reach;
            return (Feet-idleBoss).sqrMagnitude<=range*range?guardian:null;
        }
        void CollectEnemies(System.Collections.Generic.List<ICombatTarget> targets)
        {
            if(game.InField){foreach(var foe in foes)if(foe && foe.Alive)targets.Add(foe);}
            else if(game.Area==Zone.Guardian && guardian!=null && guardian.Health>0)targets.Add(guardian);
        }
        void CollectFrontTargets(float reach,System.Collections.Generic.List<ICombatTarget> targets)
        {
            if(!game.InField)
            {
                var target=AimTarget(reach);
                if(target!=null)targets.Add(target);
                return;
            }
            Vector3 forward=Facing*Vector3.forward;
            foreach(var foe in foes)
            {
                if(!foe || !foe.Alive || Gap(foe)>reach)continue;
                Vector3 delta=foe.transform.position-Feet;delta.y=0;
                if(delta.sqrMagnitude<.01f || Vector3.Dot(forward,delta.normalized)>=.5f)targets.Add(foe);
            }
        }
        void EquipmentOn(JobEquipment item,bool first)
        {
            if(body)body.Quiver=Archer;
            if(ranger)ranger.Quiver=Archer;
            rig.Pace=(Archer?1.25f:1f)*(Now<swiftUntil?1+WarriorRun.ElixirHaste/100f:1f);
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
            foreach(var item in jobs.equipment)
            {
                if(!item)continue;
                if(!rig.Held && jobs.SelectedEquipment==item && !RigDriver.InCamp(Feet))
                {
                    item.Highlight(false);
                    var slung=item.transform;
                    Vector3 at=head.position;Quaternion f=Facing;float size=1;
                    if(vr && ranger){var frame=ranger.Frame();at=frame.position;f=frame.rotation;size=frame.localScale.y;}
                    if(Archer)slung.SetPositionAndRotation(at+f*(TrailRanger.SlungBow*size),f*TrailRanger.SlungBowTurn);
                    else if(vr && item.job==JobId.Swordsman && TrailScabbard.Instance)slung.SetPositionAndRotation(TrailScabbard.Instance.SwordAt,TrailScabbard.Instance.SwordTurn);
                    else slung.SetPositionAndRotation(at+f*(new Vector3(.17f,-.22f,-.25f)*size),f*Quaternion.Euler(0,0,158));
                }
                else item.Rest(eye,jobs.SelectedEquipment==item,rig.HeldItem==item,rig.HoverItem==item);
            }
            var mouth=head.position+Facing*new Vector3(0,-.10f,.09f);
            if(potion.activeSelf && rig.PotionHeld && Now>=drinkAt && Vector3.Distance(potion.transform.position,mouth)<.17f)
            {
                if(game.Heal()){fx.Sound("Potion");Note("체력 포션  ·  체력 회복");hud.Flash(false);}
                else Note(game.Chosen?"체력이 가득 찼습니다":"장비를 먼저 선택하세요");
                drinkAt=Now+.6f;rig.ReturnPotion();
            }
            if(manaVial.activeSelf && rig.ManaHeld && Now>=drinkAt && Vector3.Distance(manaVial.transform.position,mouth)<.17f)
            {
                if(game.DrinkMana()){fx.Sound("Potion");Note("마력 포션  ·  마력 +"+WarriorRun.ManaPerFlask);hud.Flash(false);}
                else Note(game.Chosen?"마력이 가득 찼습니다":"장비를 먼저 선택하세요");
                drinkAt=Now+.6f;rig.ReturnMana();
            }
            if(potionInHand && !rig.PotionHeld && potion.activeSelf && Now>=drinkAt)rig.ReturnPotion();
            potionInHand=rig.PotionHeld;
            if(manaInHand && !rig.ManaHeld && manaVial.activeSelf && Now>=drinkAt)rig.ReturnMana();
            manaInHand=rig.ManaHeld;
            // A flask hangs on the belt only while at least one of its kind is carried.
            bool red=game.Flasks>0,blue=game.ManaFlasks>0 && game.SelectedJob!=JobId.Swordsman;
            if(potion.activeSelf!=red && !rig.PotionHeld){potion.SetActive(red);if(red)rig.ReturnPotion();}
            if(manaVial.activeSelf!=blue && !rig.ManaHeld){manaVial.SetActive(blue);if(blue)rig.ReturnMana();}
            PoseHands();
        }
        // Until a job is taken there is no figure under the eyes, only the hands: the opening is nobody's yet.
        bool figureShown=true;
        void Figure()
        {
            rig.Barehanded=HealerPlaying;
            bool show=game.Chosen && !TrailOpening.Running;
            if(show==figureShown)return;
            figureShown=show;
            if(ranger)foreach(var part in ranger.GetComponentsInChildren<Renderer>(true))part.enabled=show;
            if(body)foreach(var part in body.GetComponentsInChildren<Renderer>(true))part.enabled=show;
        }
        void PoseHands()
        {
            Figure();
            // A hand whose bow is with the smith holds nothing.
            bool empty=rig.Bow && BowAway;
            bool l=rig.WeaponInHand(true)&&!empty||ShieldHeld(true)||rig.ArrowHand==0||(rig.PotionHeld&&Vector3.Distance(left.position,potion.transform.position)<.17f)||(rig.ManaHeld&&Vector3.Distance(left.position,manaVial.transform.position)<.17f)||(rig.Pulling&&!rig.LeftHeld);
            // Drawing the string on the desktop, the right hand does not make a fist: its fingers hook
            // round the string at the nock over the open hand (TrailGrasp.Hook).
            bool hook=desk && rig.Held && rig.Bow && rig.LeftHeld && desk.OnString;
            bool r=!hook && (rig.WeaponInHand(false)&&!empty||ShieldHeld(false)||rig.ArrowHand==1||(rig.PotionHeld&&Vector3.Distance(right.position,potion.transform.position)<.17f)||(rig.ManaHeld&&Vector3.Distance(right.position,manaVial.transform.position)<.17f)||(rig.Pulling&&rig.LeftHeld));
            if(l!=gripL){gripL=l;TrailArt.Play(handL,l?"Grip":"Open");}
            // Both desktop and tracked hands can hold the bow.
            bool bowHand=rig.Held&&rig.Bow&&!empty&&(vr || !rig.PotionHeld&&!rig.ManaHeld);
            if(grasp){grasp.Held=l;grasp.Tight=bowHand&&rig.LeftHeld;}
            if(graspR){graspR.Held=r;graspR.Tight=bowHand&&!rig.LeftHeld;graspR.Hook=hook;}
            if(vr)
            {
                if(grasp)grasp.TrackedPose(xrHands,true,rig.BowInPalm(true));
                if(graspR)graspR.TrackedPose(xrHands,false,rig.BowInPalm(false));
                // Round the sword the fist lies along the hilt. See TrailWalker.Gloves.cs.
                // A dagger is held in the fist as the rogue's grips were fitted: upright on the handle.
                if(rig.WearsDaggers)for(int side=0;side<2;side++)
                {
                    var fist=side==0?handL:handR;
                    if(!fist || !rig.WeaponInHand(side==0))continue;
                    Quaternion flat=xrHands.Glove(side==0);
                    fist.transform.SetLocalPositionAndRotation(flat*new Vector3(0,0,-.075f),flat);
                }
                if(rig.Held && rig.HeldItem && rig.HeldItem.job==JobId.Swordsman)
                {
                    var fist=rig.LeftHeld?handL:handR;
                    if(fist){GloveRest(rig.LeftHeld?-1:1,out Vector3 fistAt,out Quaternion fistTurn);fist.transform.SetLocalPositionAndRotation(fistAt,fistTurn);}
                }
            }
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
            // The archer stands to draw a skill: until it is let go only the aim can turn, no walking,
            // dashing or teleporting.
            rig.Rooted=Now<charmUntil || (Archer && owed>=0);
            // The leap moves first, so the desktop pose and the belt are set where it lands.
            HopStep();RecoilStep();ArcherMood();
            if(body)body.Air=hopLeft>0?hopLift/HopLift:0;
            if(desk && !capture)desk.Read(RigDriver.InCamp(Feet),game.Finished,game.Flasks>0,game.ManaFlasks>0);
            if(restarting)return;
            if(!game.Finished)
            {
                if(Vector3.Distance(head.position,previousHead)>3f && Now-startedAt>.5f)hud.Fade();
                previousHead=head.position;
                Hands();ShieldStep();
                if(!capture)Trade();else Elixirs();
                Arrival();Pursuit();Hunt();KeysStep();
                float sight=Archer?bowSight:jobs.Active is RogueModule rogue?rogue.reach:swordReach;
                targetSlime=game.InField ? Aim(Feet,Facing*Vector3.forward,sight) : null;
                if(!capture)SwordsmanSenses();
                if(!capture)jobs.Tick(JobFrame.Sample(rig,head,left,right));
                if(game.Area==Zone.Guardian && (BossInReach || Archer && Nave>=87 || game.Attack!=Pattern.None)) Battle();
                if(!game.Finished && !capture && Archer)Archery();
                QuiverStep();
                if(!game.Finished && !capture)Skills();
                if(game.InField || game.Area==Zone.Camp) ValleyWalk.SetEncounter(0,0,0);
                else if(game.Area==Zone.Guardian)
                    ValleyWalk.SetEncounter(idleBoss.x,idleBoss.z,.92f);
                else ValleyWalk.SetEncounter(0,0,0);
                DrawActors();DrawGuide();
            }
            if(game.Finished)
            {
                if(field.Running)field.End();
                EndHunt();
                ValleyWalk.Finished=true;
                if(!resultCleaned)
                {
                    resultCleaned=true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if(tools)tools.HideForResult();
#endif
                    if(rig.Held)rig.ReturnRelic();else rig.CancelInput();
                    rig.ReturnPotion();rig.ReturnMana();
                    if(game.Area==Zone.Won){boss.SetActive(false);fx.Sound("Win");}
                }
                PoseHands();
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
                bool reach=InRange || (Archer && game.Attack==Pattern.Rush && Nave>=87);
                bool dodged=!reach || Now-recentDash<(Archer?.6f:.54f) || (game.Attack==Pattern.Rush&&offLane>1.02f);
                bool deflect=InRange && Looking && guarded && (game.Strikes==0 || defense.GuardStarted>=clockHold);
                var result=game.Impact(deflect,perfect,Height<baseline-.21f,dodged,reach);
                (jobs.Active as IJobImpactListener)?.OnPlayerImpact(result,game.Hp);
                clockHold=Now;
                if(result==Result.Perfect||result==Result.Parry)
                {
                    bool best=result==Result.Perfect;
                    Note(best?"완벽 패링  ·  시간 감속":"패링 성공",.75f);
                    fx.Sound(best?"Perfect":"Guard");rig.Buzz(rig.LeftHeld,.8f,.14f);if(shieldGuard)
                    {
                        // Parried on the shield the guardian reels: back a step, stars over its head.
                        rig.Buzz(ShieldLeft,1f,.18f);OpenCounter();
                        if(boss){Vector3 back=Vector3.ProjectOnPlane(boss.transform.position-head.position,Vector3.up).normalized;ShoveGuardian(back*4f);Dazed(boss.transform,2.2f,3.1f,.55f);}
                    }hud.Flash(false);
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
            foreach(var actor in foes)
                if(actor!=victim && actor.Alive && actor.Kind==SlimeKind.Fragment &&
                    (actor.transform.position-victim.transform.position).sqrMagnitude<=9f) return actor;
            return null;
        }

        void OnFieldStage(Zone zone)
        {
            bool wasInField=game.InField;
            game.SetFieldStage(zone);
            if(wasInField && (zone==Zone.Road || !game.InField))rig.CancelInput();
            // The hit that advances the field also emits a job toast in this frame.
            if(zone==Zone.Twins || zone==Zone.Road)fieldNoticeFrame=Time.frameCount;
            if(zone==Zone.Twins){fx.Sound("Pop");Note("작은 슬라임 둘로 분열했습니다");}
            if(zone==Zone.Road){fx.Sound("Pop");if(!KeysNeeded)Note("들판 정리 완료  ·  남쪽 성문으로 가세요",1.95f);}
        }

        void OnSlimeHit(FieldSlime attacker)
        {
            if(game.Concealed || !game.InField || !attacker.Alive || Now-recentDash<.54f || HealerBlocks(attacker))return;
            if((jobs.Active as IJobWard)?.Wards(attacker)==true)return;
            if(ShieldStops(attacker))return;
            var result=game.ReceiveSlimeHit(attacker.Kind==SlimeKind.Golem?22:6);
            (jobs.Active as IJobImpactListener)?.OnPlayerImpact(result,game.Hp);
            if(result==Result.None)return;
            fx.Sound(result==Result.Death?"Lose":"Hurt");hud.Flash(true);
            rig.Buzz(rig.LeftHeld,.34f,.11f);
            if(result==Result.Death){field.End();EndHunt();}
            else if(attacker.Kind==SlimeKind.Golem)Note("골렘이 팔을 들면 옆으로 피하세요",.9f);
        }

        void DrawActors()
        {
            if(game.Area==Zone.Guardian)
            {
                GuardianSlide();
                float rush=game.Attack==Pattern.Rush?Mathf.Pow(Mathf.Sin(Mathf.PI*.5f*Mathf.Clamp01(game.Clock/(game.Duration*.7f))),5)*Mathf.Clamp01((game.Duration-game.Clock)/.56f):0;
                boss.transform.position=Vector3.Lerp(idleBoss,lockedPosition-laneForward*.95f+Vector3.up*.04f,rush);
                var forward=Vector3.ProjectOnPlane(head.position-boss.transform.position,Vector3.up);
                if(!game.Concealed && forward.sqrMagnitude>.001f)boss.transform.rotation=Quaternion.LookRotation(forward);
            }
        }
        void DrawGuide()
        {
            if(game.Concealed || (!InRange && !(Archer && game.Area==Zone.Guardian && game.Attack==Pattern.Rush)))
            {
                fx.Guide.gameObject.SetActive(false);fx.Point.gameObject.SetActive(false);
                fx.Warning.gameObject.SetActive(false);fx.Floor.gameObject.SetActive(false);return;
            }
            var a=game.Attack;
            var f=Facing;
            bool show=swordsman && Looking && game.Exposed && rig.Held&&!guarded && Now-lastStrike>=.48f;
            bool guardingLine=swordsman && game.HasImpact && (a==Pattern.Double||a==Pattern.Overhead) && rig.Held;
            // In the headset the swordsman cuts by swinging: no seals to follow.
            if(BladeDraws)show=false;
            fx.Guide.gameObject.SetActive(show);fx.Point.gameObject.SetActive(show||guardingLine);
            if(guardingLine)
            {
                Vector3 local=Quaternion.Inverse(f)*(Palm.position-head.position);
                fx.Point.position=head.position+f*new Vector3(Mathf.Clamp(local.x,-.43f,.43f),Mathf.Clamp(local.y,-.54f,.22f),1f);
                fx.Point.GetComponent<Renderer>().sharedMaterial=guarded?fx.Mint:fx.Gold;
            }
            if(show){
                fx.Point.GetComponent<Renderer>().sharedMaterial=fx.Gold;
                // In the headset the seals hang further off, and larger by as much, so they fill the same of the view.
                float off=BladeDraws?SealFar/SealPlane:1;
                fx.Guide.SetPositionAndRotation(head.position+f*(new Vector3(0,-.24f,.86f)*off),f);fx.Guide.localScale=Vector3.one*off;
                fx.Seal(swordsman.TraceIndex);
                Vector3 local=Quaternion.Inverse(f)*(Palm.position-head.position);
                // In the headset the marker rides on the point of the sword, and that is what draws the stroke.
                if(BladeDraws)fx.Point.position=BladeMark;
                else fx.Point.position=head.position+f*new Vector3(Mathf.Clamp(local.x,-.36f,.36f),Mathf.Clamp(local.y,-.52f,.12f),.845f);
            }
            fx.Point.localScale=Vector3.one*(show&&BladeDraws?.05f:.022f);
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
            string chapter=HuntMap.InQuarry(Feet)?"골렘 채석장":HuntMap.InHollow(Feet)?"매혹의 골짜기":
                HuntMap.InMeadow(Feet)?"슬라임 들판":
                Nave>86?"별의 전당":Nave>70?"남쪽 성문":HuntMap.OnGateRoad(Feet)?"남쪽 순례길":Feet.z<17?"길잡이 캠프":
                (Feet-new Vector3(-19,0,43)).sqrMagnitude<80?"서쪽 성소":(Feet-new Vector3(19,0,43)).sqrMagnitude<88?"동쪽 물레방아":"세 갈래 길";
            var barFoe=BarFoe;
            bool live=game.InField && barFoe && barFoe.Alive;
            string enemy=live?(barFoe.Kind==SlimeKind.Golem?"바위 골렘":barFoe.Kind==SlimeKind.Succubus?(barFoe.Boss?(court.Raged?"분노한 서큐버스 여왕":"서큐버스 여왕"):"서큐버스"):
                barFoe.Kind==SlimeKind.Splitter?"분열 슬라임":barFoe.Kind==SlimeKind.Fragment?"분열체":"기본 슬라임"):
                game.Area==Zone.Guardian?(game.Life<=72?"분노한 수문장":"수문장"):"";
            var hints=jobs.Active as IJobHudHints;
            string help=hints?.Controls(vr) ?? (vr?"장착한 손의 트리거 · 왼쪽 허리 포션":"좌클릭 장비 사용 · H 포션");
            string attack=hints?.AttackPrompt(vr) ?? (jobs.Active?jobs.Active.Hint:"장비를 확인하세요");
            // The archer takes every arrow from the quiver on the back before it goes on the string.
            if(Archer && rig.Held && rig.Bow)
            {
                if(vr)help=!rig.LeftHeld?"왼손을 어깨 뒤로 뻗어 화살 꺼내기   ·   손잡이를 쥐면 왼손으로 옮겨 잡기":"반대 손을 어깨 뒤로 뻗어 화살 꺼내기   ·   시위에 걸고 당겨 놓기   ·   A 도약";
                if(game.Arrows==0 && !game.Unlimited)attack="화살이 없습니다  ·  대장간에서 사세요";
                else if(vr)attack=rig.ArrowHand<0 && !rig.Pulling?"어깨 뒤 화살통에서 화살을 꺼내세요":"시위에 걸고 끝까지 당겨 조준하고 놓으세요";
            }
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
                goal=game.Next==0?"슬라임 들판으로 이동  ·  "+Bearing(Meadow):game.Next==1?"남쪽 성문으로 이동  ·  "+Bearing(Threshold):"별의 전당 입장  ·  "+Bearing(stops[2].position);
                help=vr?"왼쪽 스틱 이동   ·   왼손 Y 다음 지점   ·   오른쪽 스틱 회전":"WASD 이동   ·   Ctrl 빠르게   ·   휠 드래그 시점   ·   T 다음 지점";
            }
            else if(game.InField && HuntMap.InQuarry(Feet))goal="골렘의 내려찍기를 피하세요";
            else if(game.InField && HuntMap.InHollow(Feet))goal=SealLack()!=null?"잠든 봉인  ·  정화의 활이 있어야 깨어납니다":"바닥의 오망성을 밟아 여왕을 불러내세요";
            else if(game.InField && !HuntMap.InMeadow(Feet))goal="슬라임 들판  ·  "+Bearing(Meadow);
            else if(game.InField && !field.repeatTest)
            {
                if(game.Area==Zone.Twins)goal="남은 분열체 처치  ·  "+(field.Count(false)+field.PendingFragments)+"마리";
                else goal=game.Area==Zone.Small?"기본 슬라임 처치":"분열 슬라임 처치";
            }
            else if(game.Fighting && (game.InField && swordsman && (!InRange || !Looking) || game.Area==Zone.Guardian && Nave<87))
            {
                goal=game.InField?"들판에서 슬라임을 바라보세요":Nave<87?"전당으로 복귀  ·  "+Bearing(stops[2].position):"수문장  ·  "+Bearing(idleBoss);
                help=vr?"왼쪽 스틱 이동   ·   오른쪽 스틱 회전":"WASD 이동   ·   Q / E 회전   ·   휠 드래그 시점";
            }
            else if(game.Area==Zone.Guardian)
            {
                if(game.Exposed)goal="수문장의 빈틈  ·  "+attack;
                else if(game.HasImpact)
                {
                    if(game.Attack==Pattern.Sweep)goal=vr?"굵은 띠  ·  숙이거나 옆으로 대시":"굵은 띠  ·  C 숙이기 또는 Space 대시";
                    else if(game.Attack==Pattern.Rush)goal=vr?"바닥 직선  ·  오른손 A와 왼쪽 스틱으로 대시":"바닥 직선  ·  A 또는 D와 Space로 대시";
                    else goal=game.Strikes==1?"두 번째 공격에 대비하세요":game.Attack==Pattern.Double?"수문장이 두 번 연속 공격합니다":"수문장이 내려칩니다";
                    help=hints?.DefensePrompt(vr) ?? help;
                }
                else goal="수문장 처치  ·  다음 공격에 대비하세요";
            }
            // The queen's court says what it wants of the player for as long as they are in it.
            if(rig.Held && game.Next<0 && CourtGoal.Length>0)goal=CourtGoal;
            else if(game.InField && KeysNeeded && !KeysReady && KeyGoal.Length>0)goal=KeyGoal;
            if(field.repeatTest && game.InField && !game.Finished)
            {
                help=vr?(KeysNeeded?"마석 2개 → 대장장이 강화 → 보스 서큐버스 여왕   ·   성문 너머는 히든 보스":"기본형 수에는 분열체가 포함됩니다   ·   성문 진행 비활성화"):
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
            if(jobs.Active is RogueModule rogue)help=rogue.AttackPrompt(vr);
            if(Archer && rig.Held && rig.Pulling)goal=focused?"집중 사격 준비 완료":draw>=WarriorRun.MinimumDraw?"놓아서 발사":"시위를 더 당기세요";
            if(!rig.Held && jobs.SelectedEquipment && !RigDriver.InCamp(Feet))
                help=vr?(jobs.Selected==JobId.Swordsman?"왼쪽 허리 칼집에서 그립으로 다시 잡기":"어깨 뒤에서 그립으로 다시 잡기"):"F / G 키로 다시 장착";
            hud.ShowJobControls(jobs.Active is RogueModule);
            if(HealerPlaying && !rig.Held)goal="힐러 · "+(game.Next>=0?"표시된 곳으로 이동하세요":"빛손으로 싸우세요");
            if(offerGoal!=null){goal=offerGoal;help=offerHelp;}
            if(vr && !XRSettings.isDeviceActive)goal="헤드셋을 착용하면 VR이 시작됩니다";
            hud.ShowFocus(swordsman || Archer);
            int developerHint=-1;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(!vr)developerHint=game.Unlimited?1:0;
#endif
            hud.ShowChoice(!game.Chosen && !game.Finished,bow,developerHint);
            hud.ShowOffer(offerGoal!=null && offerTitle!=null && !game.Finished,offerTitle,offerCost,offerBody,offerHow,offerCan);
            hud.ShowPurse(game.Gold,game.Mana,!game.Finished,game.Cores,game.Gems,Archer?game.Arrows:-1,game.Jelly);
            hud.ShowBuffs(MightLeft,SwiftLeft,WarriorRun.ElixirSeconds);
            hud.ShowMap(mapShown && game.Chosen && !game.Finished,Feet,Facing.eulerAngles.y,game.Scrolls);
            hud.MaxHp=game.MaxHp;hud.ManaPotions=game.ManaFlasks;
            hud.ShowLevel(game.Level,game.Xp,game.XpNeed,game.Chosen && !game.Finished);
            ShowSkills();
            hud.ShowField(field,false);
            if(field.Running && field.SpawnIssue!=null)goal=field.SpawnIssue;
            // Every job opens the options the same way.
            if(!game.Finished && !string.IsNullOrEmpty(help) && !help.Contains("설정"))help+=vr?"   ·   왼손 메뉴 버튼 설정":"   ·   O 설정";
            hud.Show(chapter,goal,help,game.Hp,live?barFoe.Health:game.Life,live?barFoe.Maximum:game.Maximum,enemy,charge,game.Flasks,
                Now<notifyUntil?message:"",game.Area==Zone.Camp && !game.Chosen && !field.repeatTest);
        }
    }
}
