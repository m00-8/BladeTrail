using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Zone=BladeTrail.WarriorRun.Zone;
using Pattern=BladeTrail.WarriorRun.Pattern;
using Result=BladeTrail.WarriorRun.Outcome;
using Role=BladeTrail.WarriorRun.Role;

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
        public SlimeField field;
        [Min(.3f)] public float swordReach = 3.1f;
        FieldSlime targetSlime;
        Transform[] stops;
        RigDriver rig; TrailDesktop desk; TrailHud hud; TrailEffects fx;
        readonly TraceJudge trace=new TraceJudge();
        readonly WarriorRun game=new WarriorRun();
        bool vr,potionInHand,gripL,gripR,guarded,lastGuard,restarting,animationSignal;
        float charge,lastGuardStart=-9,recentDash=-9,drinkAt,slowEnd,startedAt,endTime,notifyUntil;
        float baseline=1.62f,align,clockHold,lastStrike=-9;
        int lastStop=-2; string message=""; Vector3 idleBoss,previousHead,lockedPosition,laneForward;
        static readonly Vector3 Meadow=HuntMap.Door(HuntMap.ToMeadow,HuntMap.Meadow), Threshold=HuntMap.Hall(0,0,82);
        // How far along the pilgrim road the player is, in the hall's own numbers: 87 is inside the nave.
        float Nave=>HuntMap.Nave(head.position);
        Vector3 Feet=>new Vector3(head.position.x,0,head.position.z);
        Vector3 Target=>game.InField && targetSlime ? targetSlime.transform.position : idleBoss;
        bool InRange=>game.InField ? targetSlime && targetSlime.Alive && Gap(targetSlime)<=swordReach :
            game.Area==Zone.Guardian && Nave>=87 && (Feet-idleBoss).sqrMagnitude<=26;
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
            fx=stage.gameObject.AddComponent<TrailEffects>();fx.Build(eye);
            stage.gameObject.AddComponent<ValleyAir>().Build(head,GameObject.Find("Mill wheel").transform,GameObject.Find("Astrarium").transform);
            hud=stage.gameObject.AddComponent<TrailHud>();hud.Build(eye,vr);
            left=TrailEffects.Root("Left palm",transform);right=TrailEffects.Root("Right palm",transform);
            belt=TrailEffects.Root("Potion belt",stage);
            stops=new Transform[3];
            // T goes to the door of the slime meadow, then to the front of the gate, then into the hall.
            Vector3[] coords={Meadow,HuntMap.Hall(0,0,74),HuntMap.Hall(0,0,94)};
            for(int i=0;i<3;i++){stops[i]=TrailEffects.Root("Arrival "+(i+1),stage);stops[i].position=coords[i];}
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
            relic=sword.gameObject;
            PrepareArchery();
            PrepareForge();
            PrepareSkills();
            // Red heals and rides on the left hip; blue restores mana and rides on the right.
            potion=fx.CreatePotion("Moonwater • potion",true);
            manaVial=fx.CreatePotion("Starwater • potion");
            belt2=TrailEffects.Root("Mana belt",stage);
            field.basic.health=56;field.splitter.health=96;field.fragmentHealth=34;
            PrepareHunt();
            field.PlayerHit+=OnSlimeHit;
            field.StageChanged+=OnFieldStage;
            // The ranger's own body under the eyes: chest, belt with the flasks at the hips, legs and boots.
            // In the headset it is sized to the player and carries the flasks in its belt cups.
            if(rangerBody)ranger=TrailRanger.Create(stage,transform,head,left,right,vr);
            if(vr)rig=gameObject.AddComponent<TrailXR>();
            else {desk=gameObject.AddComponent<TrailDesktop>();rig=desk;}
            // The whole figure under the camera is optional: its chest hides the belt from a look down.
            rig.Body=body;
            if(vr)rig.Ranger=ranger;
            rig.OnDash=Dash;rig.OnRestart=Restart;
            rig.GripChanged+=GripChanged;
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
            if(rig){rig.GripChanged-=GripChanged;rig.InputCancelled-=ClearWeaponInput;}
            TrailArt.Impact-=OnAnimation;
            if(archery)archery.Landed-=OnArrow;
            if(field){field.PlayerHit-=OnSlimeHit;field.StageChanged-=OnFieldStage;}
            if(slowEnd>0)Time.timeScale=1f;
        }
        void Restart()
        {
            if(restarting)return;
            restarting=true;Time.timeScale=1f;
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
            int next=rig.Held || game.Chosen?game.Next:-1;
            if(lastStop!=next){lastStop=next;rig.SetDestination(next);}
            if(next<0 || !ValleyWalk.AtStop(next,Feet.x,Feet.z) || !game.Travel(next))return;
            rig.SetDestination(-1);lastStop=-1;
            baseline=Mathf.Clamp(Height,.75f,2.35f);
            trace.Clear();charge=0;animationSignal=false;
            if(next==0)
            {
                field.Begin(head);
                fx.Sound("Teleport");
                Note("사냥터가 열렸습니다  ·  북서 초보 / 북 중수 / 북동 고수",2.4f);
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
            if(game.Area!=Zone.Guardian || Nave<87 || game.Attack!=Pattern.None || Now<bossShovedUntil)return;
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
        void ClearWeaponInput()
        {
            trace.Clear(); charge=0;
            guarded=lastGuard=false; lastGuardStart=-9;
            Slacken();
        }
        void GripChanged(bool equipped)
        {
            if(game.Finished || restarting)return;
            bool archer=rig.Bow;
            if(equipped)
            {
                var role=archer?Role.Archer:Role.Swordsman;
                if(game.Class!=role)
                {
                    game.Select(role);rig.Pace=archer?1.25f:1f;
                    // The choice is final for this run: the other weapon is put away.
                    rig.AllowSword=!archer;rig.AllowBow=archer;
                    if(body)body.Quiver=archer;
                    if(ranger)ranger.Quiver=archer;
                    fx.Sound("Select");Note(archer?"궁수 선택 완료":"검사 선택 완료",1);
                }
                // In the headset the sword may go straight from one hand to the other: it is let go and
                // taken up again in the same frame, and never reaches the back.
                else if(Time.frameCount==slungFrame)Note(archer?"활을 다른 손으로 옮겨 잡았습니다":"한손검을 다른 손으로 옮겨 잡았습니다",.8f);
                else Note(archer?"활을 등에서 꺼냈습니다":"한손검을 등에서 뽑았습니다",.8f);
                Carried(archer).SetActive(true);
                if(Time.frameCount!=slungFrame)fx.Sound("Dash");
            }
            else if(game.Chosen)
            {
                // Its own weapon stays with the class: it rides on the back until it is wanted.
                slungFrame=Time.frameCount;
                Note(desk?(archer?"활을 등에 멨습니다  ·  F로 다시 꺼내기":"한손검을 등에 멨습니다  ·  F로 다시 뽑기"):
                    archer?"활을 등에 멨습니다  ·  어깨 뒤로 손을 뻗어 그립으로 꺼내기":"한손검을 등에 멨습니다  ·  어깨 뒤로 손을 뻗어 그립으로 뽑기",1.2f);
            }
            else
            {
                (archer?bowRest:sword).Released(head.position);
                Note(archer?"활을 다시 장착하세요":"한손검을 다시 장착하세요");
            }
        }
        GameObject Carried(bool archer){ return archer && bow?bow.gameObject:relic; }
        int slungFrame=-1;
        // In the headset the bow stays where the controller holds it, and the glove that holds it is
        // turned onto the grip as the desktop bow hand is, so that its fingers close round the leather.
        // The turn round the bow keeps the glove close along the controller; the fingers fit from
        // TrailGrasp.MinRound up.
        const float GloveRound=22f;
        float bowGloveL,bowGloveR;
        void BowGlove(GameObject glove,ref float weight,bool holds,int side)
        {
            if(!glove)return;
            float before=weight;
            weight=Mathf.MoveTowards(weight,holds?1:0,Time.unscaledDeltaTime/.12f);
            // A free glove lies the way the controller points, not up its handle. See TrailWalker.Gloves.cs.
            GloveRest(side,out Vector3 restAt,out Quaternion restTurn);
            if(weight==0 && before==0){glove.transform.localPosition=restAt;glove.transform.localRotation=restTurn;return;}
            Quaternion turn=TrailGrasp.BowTurn(GloveRound,side);
            // The glove hangs .075 behind its palm; the palm lies on the grip of the bow, whose own
            // origin is where the controller holds it, turned in the hand to point where it aims.
            Quaternion bowTurn=rig.BowInPalm(side<0);
            Vector3 at=bowTurn*(TrailGrasp.BowPalm(turn,side)+turn*new Vector3(0,0,-.075f));
            float k=Mathf.SmoothStep(0,1,weight);
            glove.transform.localPosition=Vector3.Lerp(restAt,at,k);
            glove.transform.localRotation=Quaternion.Slerp(restTurn,bowTurn*turn,k);
        }
        void Hands()
        {
            // There is no rack: until a class is chosen the sword and the bow hang in front of the
            // player, and afterwards only the chosen one is left. Whenever it is let go it rides on the
            // back, on the desktop and in the headset alike.
            bool choosing=!game.Chosen && !game.Finished;
            sword.Rest(eye,game.Class==Role.Swordsman,rig.Held&&!rig.Bow,rig.Hovering,choosing?-1:0,desk);
            if(bowRest)bowRest.Rest(eye,Archer,rig.Held&&rig.Bow,rig.HoveringBow,choosing?1:0,desk);
            if(game.Chosen)
            {
                var spare=Archer?relic:bow?bow.gameObject:null;
                if(spare && spare.activeSelf)spare.SetActive(false);
                // Put away, the weapon rides on the back: the bow lies flat on the left of it beside the
                // quiver, its tip over the left shoulder; the sword hangs hilt up behind the right shoulder.
                // In the headset it hangs on the ranger's body, which turns after the head and has the player's size.
                if(!rig.Held)
                {
                    var slung=Carried(Archer);
                    if(!slung.activeSelf)slung.SetActive(true);
                    Vector3 at=head.position;Quaternion f=Facing;float size=1;
                    if(vr && ranger){var frame=ranger.Frame();at=frame.position;f=frame.rotation;size=frame.localScale.y;}
                    if(Archer)slung.transform.SetPositionAndRotation(at+f*(TrailRanger.SlungBow*size),f*TrailRanger.SlungBowTurn);
                    else if(vr && TrailScabbard.Instance)slung.transform.SetPositionAndRotation(TrailScabbard.Instance.SwordAt,TrailScabbard.Instance.SwordTurn);
                    else slung.transform.SetPositionAndRotation(at+f*(new Vector3(.17f,-.22f,-.25f)*size),f*Quaternion.Euler(0,0,158));
                }
            }
            if(!rig.Held)charge=0;
            else if(rig.Charging && charge<1){
                charge=Mathf.Min(1,charge+Time.unscaledDeltaTime/1.1f);
                if(charge>=1){fx.Sound("Charge");rig.Buzz(rig.LeftHeld,.32f,.08f);}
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
            bool red=game.Flasks>0,blue=game.ManaFlasks>0;
            if(potion.activeSelf!=red && !rig.PotionHeld){potion.SetActive(red);if(red)rig.ReturnPotion();}
            if(manaVial.activeSelf!=blue && !rig.ManaHeld){manaVial.SetActive(blue);if(blue)rig.ReturnMana();}
            // A hand whose bow is with the smith holds nothing.
            bool empty=rig.Bow && BowAway;
            bool l=(rig.Held&&rig.LeftHeld&&!empty)||rig.ArrowHand==0||(rig.PotionHeld&&Vector3.Distance(left.position,potion.transform.position)<.17f)||(rig.ManaHeld&&Vector3.Distance(left.position,manaVial.transform.position)<.17f)||(rig.Pulling&&!rig.LeftHeld);
            // Drawing the string on the desktop, the right hand does not make a fist: its fingers hook
            // round the string at the nock over the open hand (TrailGrasp.Hook).
            bool hook=desk && rig.Held && rig.Bow && rig.LeftHeld && desk.OnString;
            bool r=!hook && ((rig.Held&&!rig.LeftHeld&&!empty)||rig.ArrowHand==1||(rig.PotionHeld&&Vector3.Distance(right.position,potion.transform.position)<.17f)||(rig.ManaHeld&&Vector3.Distance(right.position,manaVial.transform.position)<.17f)||(rig.Pulling&&rig.LeftHeld));
            if(l!=gripL){gripL=l;TrailArt.Play(handL,l?"Grip":"Open");}
            // The bow hand closes right round the grip. On the desktop the bow is in the left hand; in the
            // headset it is in whichever hand took it, and that glove is turned onto the grip first.
            bool bowHand=rig.Held&&rig.Bow&&!empty&&(vr || !rig.PotionHeld&&!rig.ManaHeld);
            if(grasp){grasp.Held=l;grasp.Tight=bowHand&&rig.LeftHeld;}
            if(graspR){graspR.Held=r;graspR.Tight=vr&&bowHand&&!rig.LeftHeld;graspR.Hook=hook;}
            if(vr){BowGlove(handL,ref bowGloveL,rig.Held&&rig.Bow&&rig.LeftHeld&&!empty,-1);BowGlove(handR,ref bowGloveR,rig.Held&&rig.Bow&&!rig.LeftHeld&&!empty,1);}
            if(r!=gripR){gripR=r;TrailArt.Play(handR,r?"Grip":"Open");}
        }
        void Update()
        {
            if(restarting||!rig)return;
            if(slowEnd>0 && Now>=slowEnd){slowEnd=0;Time.timeScale=1;}
            bool capture=false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(tools)capture=tools.HandleInput();
#endif
            // The archer stands to draw a skill: until it is let go only the aim can turn, no walking,
            // dashing or teleporting.
            rig.Rooted=(bowRest && !game.Chosen && !game.Finished) || Now<charmUntil || (Archer && owed>=0);
            // The leap moves first, so the desktop pose and the belt are set where it lands.
            HopStep();RecoilStep();ArcherMood();
            if(body)body.Air=hopLeft>0?hopLift/HopLift:0;
            if(desk && !capture)desk.Read(game.Area==Zone.Camp,game.Finished,game.Flasks>0,game.ManaFlasks>0);
            if(restarting)return;
            if(!game.Finished)
            {
                if(Vector3.Distance(head.position,previousHead)>3f && Now-startedAt>.5f)hud.Fade();
                previousHead=head.position;
                Hands();ShieldStep();Trade();Arrival();Pursuit();Hunt();
                targetSlime=game.InField ? Aim(Feet,Facing*Vector3.forward,Archer?bowSight:swordReach) : null;
                if(Archer)
                {
                    // The guardian works through its patterns for as long as the archer is in the nave.
                    trace.Clear();
                    if(game.Area==Zone.Guardian && (Nave>=87 || game.Attack!=Pattern.None)) Battle();
                }
                else if(game.InField) SwordAttack(BladeLocal());
                else if(game.Area==Zone.Guardian && (InRange || game.Attack!=Pattern.None)) Battle();
                else trace.Clear();
                Archery();
                QuiverStep();
                Skills();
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
                if(endTime==0){endTime=Now;rig.ReturnRelic();rig.CancelInput();}
                if(archery)archery.Clear();
                fx.HideAll();rig.SetDestination(-1);Time.timeScale=1;slowEnd=0;
            }
            UpdateHud();
        }
        void OnAnimation(string key)
        {
            if(!game.HasImpact || game.Area!=Zone.Guardian || key!=Motions[(int)game.Attack])return;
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
                animationSignal=false;guarded=lastGuard=false;lastGuardStart=-9;trace.Clear();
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
            Quaternion face=Facing; Vector3 local=Quaternion.Inverse(face)*(Palm.position-head.position);
            bool guardPose=desk?desk.Guarding:(local.z>.08f && local.z<.92f && Mathf.Abs(local.x)<.27f && Mathf.Abs(local.y+.07f)<.16f);
            // The shield parries as the sword does, and needs no sword in the other hand.
            shieldGuard=ShieldUp(face,out float shieldSquare);
            if(shieldGuard)guardPose=true;
            guarded=!Archer && (rig.Held||shieldGuard) && guardPose && game.HasImpact && (game.Attack==Pattern.Overhead || game.Attack==Pattern.Double);
            if(guarded&&!lastGuard)lastGuardStart=Now;
            lastGuard=guarded;
            align=desk?1:Mathf.Max(Mathf.Abs(Vector3.Dot(Palm.right,face*Vector3.right)),shieldSquare);
            if(game.HasImpact && (animationSignal||game.Clock>=Due()+(game.InField?0:.065f)))
            {
                animationSignal=false;
                bool perfect=Now-lastGuardStart<.28f && align>=.7f;
                float offLane=Mathf.Abs(Vector3.Dot(Feet-lockedPosition,Vector3.Cross(Vector3.up,laneForward)));
                // A charge runs the archer down from across the nave; the other blows need arm's reach.
                bool reach=InRange || (Archer && game.Attack==Pattern.Rush && Nave>=87);
                bool dodged=!reach || Now-recentDash<(Archer?.6f:.54f) || (game.Attack==Pattern.Rush&&offLane>1.02f);
                bool deflect=InRange && Looking && guarded && (game.Strikes==0 || lastGuardStart>=clockHold);
                var result=game.Impact(deflect,perfect,Height<baseline-.21f,dodged,reach);
                clockHold=Now;
                if(result==Result.Perfect||result==Result.Parry)
                {
                    bool best=result==Result.Perfect;
                    Note(best?"완벽 패링  ·  시간 감속":"패링 성공",.75f);
                    fx.Sound(best?"Perfect":"Guard");rig.Buzz(rig.LeftHeld,.8f,.14f);if(shieldGuard)rig.Buzz(ShieldLeft,1f,.18f);hud.Flash(false);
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
            if(!Archer)SwordAttack(BladeLocal());
        }
        void SwordAttack(Vector3 local)
        {
            if(!InRange || !Looking || !game.Exposed || !rig.Held || guarded || Now-lastStrike<.48f){trace.Clear();return;}
            if(local.z<.04f || local.z>.97f){trace.Clear();return;}
            var grade=trace.Sample(local.x,local.y+.24f,Now);
            if(desk && desk.Quick)grade=1;
            if(grade>0)
            {
                // An ordinary attack never costs mana: only a full charge makes a strong hit a charged one.
                bool charged=grade==2 && charge>=1;
                Vector3 where;
                bool fieldAttack=game.InField;
                if(fieldAttack)
                {
                    var victim=targetSlime;
                    if(!victim || !victim.Alive)return;
                    where=victim.transform.position+Vector3.up*.55f;
                    var paired=charged && victim.Kind==SlimeKind.Fragment
                        ? FindSecondFragment(victim) : null;
                    int amount=game.Forged(WarriorRun.StrikePower(grade==2,charged));
                    int before=victim.Health,most=victim.Maximum;
                    if(!victim.TakeDamage(amount))return;
                    StruckSlime(victim,where-Vector3.up*.55f,before,most,amount,grade==2);
                    Bounty(victim);
                    if(paired && paired.Alive)
                    {
                        Vector3 beside=paired.transform.position;before=paired.Health;most=paired.Maximum;
                        if(paired.TakeDamage(amount))StruckSlime(paired,beside,before,most,amount,true);
                        Bounty(paired);
                    }
                }
                else
                {
                    int dealt=game.Strike(grade==2,charged);
                    if(dealt<=0)return;
                    StruckGuardian(dealt,grade==2);
                    where=boss.transform.position+Vector3.up*1.35f;
                }
                lastStrike=Now;charge=0;trace.Clear();animationSignal=false;
                fx.Spark(where);fx.At("Trace",where);hud.Flash(false);
                rig.Buzz(rig.LeftHeld,charged?.98f:grade==2?.7f:.32f,charged?.16f:.085f);
                Note(charged?"충전 성공  ·  별빛 파동":grade==2?"궤적 성공  ·  강공격":"일반 적중",.72f);
                if(!fieldAttack && game.Area==Zone.Won){boss.SetActive(false);fx.Sound("Win");endTime=Now;}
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
            game.SetFieldStage(zone);
            if(zone==Zone.Twins){fx.Sound("Pop");Note("작은 슬라임 둘로 분열했습니다");}
            if(zone==Zone.Road){fx.Sound("Pop");Note("초보 사냥터 정리 완료  ·  남쪽 성문의 봉인이 풀렸습니다",2.6f);}
        }

        void OnSlimeHit(FieldSlime attacker)
        {
            if(!game.InField || !attacker.Alive || Now-recentDash<.54f)return;
            if(ShieldStops(attacker))return;
            var result=game.ReceiveSlimeHit(attacker.Kind==SlimeKind.Golem?22:6);
            if(attacker.Kind==SlimeKind.Golem)Note("골렘의 내려찍기  ·  팔을 들면 옆으로 피하세요",.9f);
            fx.Sound(result==Result.Death?"Lose":"Hurt");hud.Flash(true);
            rig.Buzz(rig.LeftHeld,.34f,.11f);
            if(result==Result.Death){field.End();EndHunt();}
        }

        void DrawActors()
        {
            if(game.Area==Zone.Guardian)
            {
                GuardianSlide();
                float rush=game.Attack==Pattern.Rush?Mathf.Pow(Mathf.Sin(Mathf.PI*.5f*Mathf.Clamp01(game.Clock/(game.Duration*.7f))),5)*Mathf.Clamp01((game.Duration-game.Clock)/.56f):0;
                boss.transform.position=Vector3.Lerp(idleBoss,lockedPosition-laneForward*.95f+Vector3.up*.04f,rush);
                var forward=Vector3.ProjectOnPlane(head.position-boss.transform.position,Vector3.up);
                if(forward.sqrMagnitude>.001f)boss.transform.rotation=Quaternion.LookRotation(forward);
            }
        }
        void DrawGuide()
        {
            bool archer=Archer;
            if(!InRange && !(archer && game.Area==Zone.Guardian && game.Attack==Pattern.Rush))
            {
                fx.Guide.gameObject.SetActive(false);fx.Point.gameObject.SetActive(false);
                fx.Warning.gameObject.SetActive(false);fx.Floor.gameObject.SetActive(false);return;
            }
            var a=game.Attack;
            var f=Facing;
            // The trace seals and the guard marker belong to the blade. The archer keeps the warnings.
            bool show=!archer && Looking && game.Exposed && rig.Held&&!guarded && Now-lastStrike>=.48f;
            bool guardingLine=!archer && game.HasImpact && (a==Pattern.Double||a==Pattern.Overhead) && rig.Held;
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
                fx.Seal(trace.Index);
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
            string chapter=HuntMap.InQuarry(Feet)?"중수 사냥터  ·  골렘 채석장":HuntMap.InHollow(Feet)?"고수 사냥터  ·  매혹의 골짜기":
                HuntMap.InMeadow(Feet)?"초보 사냥터  ·  슬라임 들판":
                Nave>86?"별의 전당":Nave>70?"남쪽 성문":HuntMap.OnGateRoad(Feet)?"남쪽 순례길":Feet.z<17?"길잡이 캠프":
                (Feet-new Vector3(-19,0,43)).sqrMagnitude<80?"서쪽 성소":(Feet-new Vector3(19,0,43)).sqrMagnitude<88?"동쪽 물레방아":"세 갈래 길";
            var barFoe=BarFoe;
            bool live=game.InField && barFoe && barFoe.Alive;
            string enemy=live?(barFoe.Kind==SlimeKind.Golem?"바위 골렘":barFoe.Kind==SlimeKind.Succubus?(barFoe.Boss?(court.Raged?"분노한 서큐버스 여왕":"서큐버스 여왕"):"서큐버스"):
                barFoe.Kind==SlimeKind.Splitter?"분열 슬라임":barFoe.Kind==SlimeKind.Fragment?"분열체":"기본 슬라임"):
                game.Area==Zone.Guardian?(game.Life<=72?"분노한 수문장":"수문장"):"";
            bool archer=Archer;
            string help=archer?(vr?(rig.Held && rig.Bow && !rig.LeftHeld?"왼손을 어깨 뒤로 뻗어 화살 꺼내기   ·   손잡이를 쥐면 왼손으로 옮겨 잡기":"반대 손을 어깨 뒤로 뻗어 화살 꺼내기   ·   시위에 걸고 당겨 놓기   ·   A 도약"):"좌클릭 누른 채 당기기   ·   놓아서 발사   ·   Space 도약   ·   H 체력 / G 마력 포션"):
                vr?"트리거 충전   ·   왼쪽 허리 체력 / 오른쪽 허리 마력 포션":"클릭 궤적   ·   Shift 충전   ·   H 체력 / G 마력 포션   ·   R 재시작";
            string traceGoal=archer?(game.Arrows==0?"화살이 없습니다  ·  대장간에서 사세요":
                vr?(rig.ArrowHand<0 && !rig.Pulling?"어깨 뒤 화살통에서 화살을 꺼내세요":"시위에 걸고 끝까지 당겨 조준하고 놓으세요"):"좌클릭을 누른 채 조준하고 놓으세요"):
                vr?"흰 점부터 순서대로 이으세요":"왼쪽 클릭으로 궤적을 따라가세요";
            string goal=traceGoal;
            if(!rig.Held)
            {
                goal=game.Chosen?(desk?(archer?"F 키로 등에서 활을 꺼내세요":"F 키로 등에서 한손검을 뽑으세요"):
                    archer?"어깨 뒤로 손을 뻗어 그립을 쥐면 등의 활을 꺼냅니다":"어깨 뒤로 손을 뻗어 그립을 쥐면 등의 한손검을 뽑습니다"):
                    rig.Hovering?(vr?"그립을 한 번 쥐면 한손검이 손에 붙습니다":"F 키로 한손검을 잡으세요"):
                    rig.HoveringBow?(vr?"그립을 한 번 쥐면 활이 손에 붙습니다":"F 키로 활을 잡으세요"):
                    archer?"활을 다시 장착하세요":game.Chosen?"한손검을 다시 장착하세요":
                    bow?(vr?"눈앞의 검(왼쪽)이나 활(오른쪽)에 손을 대고 그립을 쥐세요":"직업을 선택하세요  ·  눈앞의 검(1) 또는 활(2)"):"눈앞의 한손검을 바라보세요";
                help=rig.Rooted?(vr?"직업을 고르면 움직일 수 있습니다   ·   오른쪽 스틱 회전":"1 검사   ·   2 궁수   ·   직업을 고르면 움직일 수 있습니다"):
                    vr?"왼쪽 스틱 이동   ·   X 캠프 이동   ·   오른쪽 스틱 회전":game.Chosen?"WASD 이동   ·   휠 드래그 시점   ·   F 무기 꺼내기":"WASD 이동   ·   휠 드래그 시점   ·   F 잡기   ·   Tab 북쪽";
            }
            else if(game.Area==Zone.Gate && !game.DoorReady)
            {
                goal=vr?"성문이 열리고 있습니다":"봉인 해제  ·  성문이 열립니다";
                help="문 너머 별의 전당에 수문장이 있습니다";
            }
            else if(game.Next>=0)
            {
                goal=game.Next==0?"캠프 북쪽으로 나가면 사냥터가 열립니다":game.Next==1?"남쪽 성문  ·  "+Bearing(Threshold):"전당으로 입장  ·  "+Bearing(stops[2].position);
                help=vr?"왼쪽 스틱 이동   ·   왼손 Y 다음 지점   ·   오른손 A 대시":"WASD 이동   ·   Ctrl 빠르게   ·   휠 드래그 시점   ·   T 다음 지점";
            }
            else if(game.Fighting && (archer ? (game.InField ? !targetSlime : Nave<87) : !InRange || !Looking))
            {
                goal=game.InField?(HuntMap.InQuarry(Feet)?"골렘을 바라보세요  ·  느리지만 한 방이 큽니다":HuntMap.InHollow(Feet)?(SealLack()!=null?"잠든 봉인  ·  정화의 활이 있어야 깨어납니다":"바닥의 오망성을 밟아 여왕을 불러내세요"):
                    HuntMap.InMeadow(Feet)?"슬라임을 모두 잡으면 남쪽 성문의 봉인이 풀립니다":
                    "초보 "+Bearing(Meadow)+"  ·  중수 "+Bearing(HuntMap.Door(HuntMap.ToQuarry,HuntMap.Quarry))+"  ·  고수 "+Bearing(HuntMap.Door(HuntMap.ToHollow,HuntMap.Hollow))):
                    Nave<87?"전당으로 복귀  ·  "+Bearing(stops[2].position):"수문장  ·  "+Bearing(idleBoss);
                help=vr?"왼쪽 스틱 이동   ·   오른쪽 스틱 회전":"WASD 이동   ·   Q / E 회전   ·   휠 드래그 시점";
            }
            else if(game.Area==Zone.Guardian)
            {
                if(game.Exposed)goal=archer?"빈틈  ·  "+traceGoal:traceGoal;
                else if(archer)
                {
                    if(!game.HasImpact)goal="화살로 견제하며 빈틈을 기다리세요";
                    else
                    {
                        goal=game.Attack==Pattern.Rush?(vr?"바닥 직선  ·  옆으로 도약하세요":"바닥 직선  ·  A 또는 D와 Space로 도약"):
                            game.Attack==Pattern.Sweep?(vr?"굵은 띠  ·  숙이거나 도약하세요":"굵은 띠  ·  C 숙이기 또는 Space 도약"):
                            !InRange?"거리를 유지하세요":game.Strikes==1?"두 번째 일격  ·  다시 도약하세요":"붉은 선  ·  내려치는 순간 도약하세요";
                        help=vr?"오른손 A 도약   ·   왼쪽 스틱으로 방향   ·   중립이면 뒤로":"Space 도약   ·   WASD 방향   ·   C 숙이기   ·   H 포션";
                    }
                }
                else if(game.HasImpact)
                {
                    if(game.Attack==Pattern.Sweep)goal=vr?"굵은 띠  ·  숙이거나 옆으로 대시":"굵은 띠  ·  C 숙이기 또는 Space 대시";
                    else if(game.Attack==Pattern.Rush)goal=vr?"바닥 직선  ·  왼쪽 스틱 옆으로 + 오른손 A 대시":"바닥 직선  ·  A 또는 D와 Space로 대시";
                    else goal=game.Strikes==1?"두 번째 패링  ·  다시 입력하세요":game.Attack==Pattern.Double?"분노  ·  두 번의 패링을 준비하세요":"얇은 선  ·  패링하세요";
                    help=vr?"붉은 선에 손 맞추기   ·   왼쪽 스틱 + 오른손 A 대시":"우클릭 패링   ·   C 숙이기   ·   A/D + Space 대시   ·   H 포션";
                }
                else goal="수문장의 다음 예고를 기다리세요";
            }
            // The queen's court says what it wants of the player for as long as they are in it.
            if(rig.Held && game.Next<0 && CourtGoal.Length>0)goal=CourtGoal;
            if(offerGoal!=null && !game.Finished){goal=offerGoal;help=offerHelp;}
            // Over a PC link the headset only runs the session while it is worn.
            if(vr && !XRSettings.isDeviceActive && !game.Finished)goal="헤드셋을 착용하면 VR이 시작됩니다";
            if(game.Finished)help=vr?"오른손 B를 1초 동안 눌러 다시 시작":"R 키를 눌러 캠프에서 다시 시작";
            if(field.repeatTest && game.InField && !game.Finished)
            {
                help=vr?"기본형 수에는 분열체가 포함됩니다   ·   성문 진행 비활성화":
                    "기본형 수에는 분열체가 포함됩니다   ·   R 재시작";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if(desk)help="F2 개발 도구   ·   기본형 수에는 분열체가 포함됩니다";
#endif
            }
            int developerHint=-1;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(!vr)developerHint=game.Unlimited?1:0;
#endif
            hud.ShowChoice(!game.Chosen && !game.Finished && bow,bow,developerHint);
            hud.ShowOffer(offerGoal!=null && offerTitle!=null && !game.Finished,offerTitle,offerCost,offerBody,offerHow,offerCan);
            hud.ShowPurse(game.Gold,game.Mana,!game.Finished,game.Cores,game.Gems,Archer?game.Arrows:-1,game.Jelly);
            hud.ShowBuffs(MightLeft,SwiftLeft,WarriorRun.ElixirSeconds);
            hud.ShowMap(mapShown && game.Chosen && !game.Finished,Feet,Facing.eulerAngles.y,game.Scrolls);
            hud.MaxHp=game.MaxHp;hud.ManaPotions=game.ManaFlasks;
            hud.ShowLevel(game.Level,game.Xp,game.XpNeed,game.Chosen && !game.Finished);
            ShowSkills();
            hud.ShowField(field,game.Finished);
            if(field.Running && field.SpawnIssue!=null)goal=field.SpawnIssue;
            hud.Show(chapter,goal,help,game.Hp,live?barFoe.Health:game.Life,live?barFoe.Maximum:game.Maximum,enemy,charge,game.Flasks,
                Now<notifyUntil?message:"",game.Finished,game.Area==Zone.Won,(endTime>0?endTime:Now)-startedAt);
        }
    }
}
