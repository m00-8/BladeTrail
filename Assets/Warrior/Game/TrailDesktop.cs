using UnityEngine;
using UnityEngine.InputSystem;
namespace BladeTrail
{
    // Shares the run, guide checkpoints, potion and impacts with the controller path.
    public sealed partial class TrailDesktop : RigDriver
    {
        Camera eye; Transform left,right,potion,belt,mana,belt2;
        float sip=-1,takeAt=-9;
        float Out()=>Mathf.SmoothStep(0,1,(Time.time-takeAt)/.32f);
        public override void SetupMana(GameObject vial,Transform slot)
        {
            mana=vial.transform;belt2=slot;Pose(false);
        }
        public override void ReturnMana()
        {
            sip=-1;ManaHeld=false;
            if(mana)mana.SetPositionAndRotation(belt2.position,belt2.rotation);
        }
        public override void Place(Vector3 at,float facing)
        {
            yaw=facing;pitch=0;
            transform.SetPositionAndRotation(at,Quaternion.Euler(0,facing,0));
            eye.transform.localRotation=Quaternion.identity;
        }
        Transform[] targets; int destination=-1;
        float yaw,pitch,drink=-1;
        readonly SwordsmanDesktopPose swordPose=new SwordsmanDesktopPose();
        public bool Guarding => swordPose.Guarding;
        public bool Swinging => swordPose.Swinging;
        public bool Quick => swordPose.Quick;
        public override void Setup(Camera camera,Transform l,Transform r,GameObject token,GameObject longbow,GameObject vial,Transform slot,Transform[] stations)
        {
            bow=longbow?longbow.GetComponent<CampBow>():null;
            primary=token?token.GetComponent<JobEquipment>():null;eye=camera;left=l;right=r;potion=vial.transform;belt=slot;targets=stations;
            eye.transform.localPosition=Vector3.up*1.62f;
            eye.transform.localRotation=Quaternion.identity;
            Pose(false);
        }
        public override void ReturnRelic() { Detach(this,GripGeneration); }
        public override void CancelInput()
        {
            swordPose.Clear();
            pull=0;cast=-1;follow=0;level=raise=0;
            base.CancelInput();
        }
        void OnApplicationFocus(bool focus) { if (!focus) CancelInputForFocusLoss(); }

        public override void ReturnPotion(){ drink=-1;PotionHeld=false;potion.SetPositionAndRotation(belt.position,belt.rotation); }
        public override void SetDestination(int index){ destination=index; }
        public override void Buzz(bool left,float gain,float seconds){}
        public void Read(bool camp, bool finished, bool canUsePotion, bool canUseMana=false)
        {
            Keyboard k=Keyboard.current; Mouse m=Mouse.current;
            if(k==null || !Application.isFocused)
            {
                if(Charging || Guarding || Swinging || Quick || Pulling)CancelInput();
                return;
            }
            if(k.rKey.wasPressedThisFrame){Restart();return;}
            if(finished || !Lab && ValleyWalk.Finished)return;
            float dt=Time.unscaledDeltaTime;
            if(k.qKey.wasPressedThisFrame) yaw-=30f;
            if(k.eKey.wasPressedThisFrame) yaw+=30f;
            if(m!=null&&m.middleButton.isPressed)
            {
                Vector2 d=m.delta.ReadValue();
                yaw+=d.x*.13f;pitch=Mathf.Clamp(pitch-d.y*.13f,-50,TrailRanger.LookDown);
            }
            if(k.tabKey.wasPressedThisFrame){yaw=pitch=0;}
            transform.rotation=Quaternion.Euler(0,yaw,0);
            viewTurn=CastView();
            eye.transform.localRotation=Quaternion.Euler(pitch,0,0)*viewTurn;
            if(Application.isFocused)
            {
                Vector3 dir=transform.forward*((k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0))+
                    transform.right*((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0));
                float speed=(k.leftCtrlKey.isPressed||k.rightCtrlKey.isPressed)?7.2f:4f;
                Vector3 delta=Rooted?Vector3.zero:Vector3.ClampMagnitude(dir,1)*Mathf.Min(dt,.09f)*speed*Pace*MovementMultiplier;
                Vector3 XZ=eye.transform.position;
                transform.position+=MoveOnGround(XZ,delta)-XZ;
            }
            HoverItem=null;
            float closest=float.PositiveInfinity;
            if(Host)foreach(var candidate in Host.equipment)
            {
                if(candidate==HeldItem || !CanTake(candidate) || !candidate.CanAim(eye))continue;
                float distance=(candidate.transform.position-eye.transform.position).sqrMagnitude;
                if(distance<closest){closest=distance;HoverItem=candidate;}
            }
            else if(!Held && primary && primary.CanAim(eye))HoverItem=primary;
            Hovering=HoverItem;
            HoveringBow=HoverItem && HoverItem.job==JobId.Archer;
            if(k.fKey.wasPressedThisFrame || k.gKey.wasPressedThisFrame)
            {
                bool useLeft=k.gKey.wasPressedThisFrame;
                var target=HoverItem;
                if(!target && !Held && !Lab && Host && !InCamp(eye.transform.position))
                    target=Host.SelectedEquipment;
                if(target)
                {
                    if(TryEquip(target,this,useLeft)!=0)takeAt=Time.time;
                }
                else if(WearsDaggers)ToggleDagger(useLeft);
                else if(Held && LeftHeld==useLeft)ReturnRelic();
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Key 7 turns the developer's run on or off while no equipment is in the hand.
            if(!Held && (k.digit7Key.wasPressedThisFrame || k.numpad7Key.wasPressedThisFrame))DeveloperRequest=true;
#endif
            if(!Rooted && k.tKey.wasPressedThisFrame && destination>=0 && Held && (destination!=2 || ValleyWalk.DoorOpen))
            {
                Transform t=targets[destination];
                Place(t.position,t.eulerAngles.y);
                destination=-1;
            }
            if(!Rooted && k.spaceKey.wasPressedThisFrame)
                Dash(new Vector2((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0),(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0)));
            if(drink<0 && sip<0 && !Pulling)
            {
                if(canUsePotion && k.hKey.wasPressedThisFrame){PotionLeft=FlaskHand(true);drink=0;}
                else if(canUseMana && mana && k.uKey.wasPressedThisFrame){ManaLeft=FlaskHand(false);sip=0;}
            }
            if(sip>=0){sip+=dt;if(sip>.8f)ReturnMana();}
            ManaHeld=sip>=0;
            if(drink>=0){drink+=dt;if(drink>.8f) ReturnPotion();}
            PotionHeld=drink>=0;
            bool rogue=Held && HeldItem.job==JobId.Rogue;
            bool combatDown=(m!=null && m.leftButton.isPressed) || (!rogue &&
                (k.leftShiftKey.isPressed || k.rightShiftKey.isPressed || k.lKey.isPressed ||
                k.jKey.isPressed || k.kKey.isPressed || (m!=null && m.rightButton.isPressed)));
            if(!combatDown)waitForNeutral=false;
            if(CanRequestSkill && !waitForNeutral && drink<0 && sip<0)
            {
                int request=SkillControls.KeyboardSlot(k);
                if(request>=0)
                {
                    if(!Held && !Lab && !InCamp(eye.transform.position) && TryEquip(Host.SelectedEquipment,this,Host.Selected==JobId.Archer)!=0)
                        takeAt=Time.time;
                    RequestSkill(request);
                }
            }
            bool armed=Held && !waitForNeutral;
            if(Held && Bow && bow)
            {
                DrawBow(k,m,armed,dt);
                Pose(k.cKey.isPressed);
                return;
            }
            bool auxiliary=armed && HeldItem.job!=JobId.Rogue && ((m!=null && m.rightButton.isPressed)||k.lKey.isPressed);
            bool shift=armed && (k.leftShiftKey.isPressed||k.rightShiftKey.isPressed);
            bool swordInput=armed && HeldItem.job==JobId.Swordsman;
            Charging=swordInput && shift;
            Button(JobButton.Activate,shift && HeldItem.job!=JobId.Rogue || armed && m!=null && m.leftButton.isPressed);
            Button(JobButton.Auxiliary,auxiliary);
            swordPose.Read(swordInput,auxiliary,(m!=null && m.leftButton.wasPressedThisFrame)||k.kKey.wasPressedThisFrame,k.jKey.wasPressedThisFrame,dt);
            Pose(k.cKey.isPressed);
        }
        bool FlaskHand(bool healing)
        {
            if(!WearsDaggers)return healing?!Held || !LeftHeld:Held && !LeftHeld;
            bool left=!WeaponInHand(true) || WeaponInHand(false);
            if(WeaponInHand(left))ToggleDagger(left);
            return left;
        }
        void Pose(bool duck)
        {
            Transform v=eye.transform;
            v.localPosition=Vector3.up*(duck?1.15f:1.62f);
            Quaternion f=transform.rotation;
            Vector3 center=v.position+f*new Vector3(0,-.24f,.49f);
            if(!Hip(true,belt))belt.SetPositionAndRotation(v.position+f*TrailRanger.Flask(-1),f);
            if(belt2 && !Hip(false,belt2))belt2.SetPositionAndRotation(v.position+f*TrailRanger.Flask(1),f);
            if(Held && Bow && bow)PoseBow(v,f);
            else
            {
                left.SetPositionAndRotation(v.position+f*new Vector3(-.265f,-.28f,.42f),f*Quaternion.Euler(-8,12,16));
                var pose=swordPose.Offset;
                right.SetPositionAndRotation(center+f*pose.position,f*pose.rotation);
                if(WearsDaggers)
                {
                    left.rotation=f;
                    right.SetPositionAndRotation(v.position+f*new Vector3(.265f,-.28f,.42f),f);
                }
                else if(Held && LeftHeld)
                {
                    var free=left.position;var rotation=left.rotation;
                    left.SetPositionAndRotation(right.position,right.rotation);
                    right.SetPositionAndRotation(free,rotation);
                }
                if(HeldItem && !WearsDaggers)HeldItem.FitToHand(LeftHeld?left:right);
            }
            PoseFlask(potion,belt,drink,PotionLeft,v,f);
            if(mana)PoseFlask(mana,belt2,sip,ManaLeft,v,f);
        }
        void PoseFlask(Transform bottle,Transform slot,float time,bool useLeft,Transform v,Quaternion f)
        {
            if(time<0){bottle.SetPositionAndRotation(slot.position,slot.rotation);return;}
            var hand=useLeft?left:right;
            var at=Vector3.Lerp(slot.position,v.position+f*new Vector3(0,-.09f,.095f),Mathf.Clamp01(time*2.6f));
            hand.position=at;
            bottle.SetPositionAndRotation(at,f*Quaternion.Euler(0,0,-45));
        }
    }
}
