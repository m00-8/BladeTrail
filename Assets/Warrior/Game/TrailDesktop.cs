using UnityEngine;
using UnityEngine.InputSystem;
namespace BladeTrail
{
    // Shares the run, guide checkpoints, potion and impacts with the controller path.
    public sealed class TrailDesktop : RigDriver
    {
        Camera eye; Transform left,right,potion,belt;
        Transform[] targets; int destination=-1;
        float yaw,pitch,drink=-1;
        readonly SwordsmanDesktopPose swordPose=new SwordsmanDesktopPose();
        public bool Guarding => swordPose.Guarding;
        public bool Swinging => swordPose.Swinging;
        public bool Quick => swordPose.Quick;
        public override void Setup(Camera camera,Transform l,Transform r,GameObject token,GameObject vial,Transform slot,Transform[] stations)
        {
            primary=token?token.GetComponent<JobEquipment>():null;eye=camera;left=l;right=r;potion=vial.transform;belt=slot;targets=stations;
            eye.transform.localPosition=Vector3.up*1.62f;
            eye.transform.localRotation=Quaternion.identity;
            Pose(false);
        }
        public override void ReturnRelic() { Detach(this,GripGeneration); }
        public override void CancelInput()
        {
            swordPose.Clear();
            base.CancelInput();
        }
        void OnApplicationFocus(bool focus) { if (!focus) CancelInput(); }

        public override void ReturnPotion(){ drink=-1;PotionHeld=false;potion.SetPositionAndRotation(belt.position,belt.rotation); }
        public override void SetDestination(int index){ destination=index; }
        public override void Buzz(bool left,float gain,float seconds){}
        public void Read(bool camp, bool finished, bool canUsePotion)
        {
            Keyboard k=Keyboard.current; Mouse m=Mouse.current;
            if(k==null || !Application.isFocused)
            {
                if(Charging || Guarding || Swinging || Quick)CancelInput();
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
                yaw+=d.x*.13f;pitch=Mathf.Clamp(pitch-d.y*.13f,-50,50);
            }
            if(k.tabKey.wasPressedThisFrame){yaw=pitch=0;}
            transform.rotation=Quaternion.Euler(0,yaw,0);
            eye.transform.localRotation=Quaternion.Euler(pitch,0,0);
            if(Application.isFocused)
            {
                Vector3 dir=transform.forward*((k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0))+
                    transform.right*((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0));
                float speed=(k.leftCtrlKey.isPressed||k.rightCtrlKey.isPressed)?7.2f:4f;
                Vector3 delta=Vector3.ClampMagnitude(dir,1)*Mathf.Min(dt,.09f)*speed*MovementMultiplier;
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
            if(k.fKey.wasPressedThisFrame || k.gKey.wasPressedThisFrame)
            {
                bool useLeft=k.gKey.wasPressedThisFrame;
                if(HoverItem)TryEquip(HoverItem,this,useLeft);
                else if(Held && LeftHeld==useLeft)ReturnRelic();
            }
            if(k.tKey.wasPressedThisFrame && destination>=0 && Held && (destination!=2 || ValleyWalk.DoorOpen))
            {
                Transform t=targets[destination];yaw=pitch=0;
                transform.SetPositionAndRotation(t.position,Quaternion.identity);eye.transform.localRotation=Quaternion.identity;
                destination=-1;
            }
            if(k.spaceKey.wasPressedThisFrame)Dash(k.aKey.isPressed?-1:1);
            if(canUsePotion && k.hKey.wasPressedThisFrame && drink<0){PotionLeft=!Held || !LeftHeld;drink=0;}
            if(drink>=0){drink+=dt;if(drink>.8f) ReturnPotion();}
            PotionHeld=drink>=0;
            bool combatDown=k.leftShiftKey.isPressed || k.rightShiftKey.isPressed || k.lKey.isPressed ||
                k.jKey.isPressed || k.kKey.isPressed || (m!=null && (m.leftButton.isPressed || m.rightButton.isPressed));
            if(!combatDown)waitForNeutral=false;
            bool armed=Held && !waitForNeutral;
            bool auxiliary=armed && ((m!=null && m.rightButton.isPressed)||k.lKey.isPressed);
            bool shift=armed && (k.leftShiftKey.isPressed||k.rightShiftKey.isPressed);
            bool swordInput=armed && HeldItem.job==JobId.Swordsman;
            Charging=swordInput && shift;
            Button(JobButton.Activate,shift && HeldItem.job!=JobId.Rogue || armed && m!=null && m.leftButton.isPressed);
            Button(JobButton.Auxiliary,auxiliary);
            swordPose.Read(swordInput,auxiliary,(m!=null && m.leftButton.wasPressedThisFrame)||k.kKey.wasPressedThisFrame,k.jKey.wasPressedThisFrame,dt);
            Pose(k.cKey.isPressed);
        }
        void Pose(bool duck)
        {
            Transform v=eye.transform;
            v.localPosition=Vector3.up*(duck?1.15f:1.62f);
            Quaternion f=transform.rotation;
            Vector3 center=v.position+f*new Vector3(0,-.24f,.49f);
            belt.SetPositionAndRotation(v.position+f*new Vector3(-.21f,-.60f,.21f),f);
            left.SetPositionAndRotation(v.position+f*new Vector3(-.265f,-.28f,.42f),f*Quaternion.Euler(-8,12,16));
            var pose=swordPose.Offset;
            right.SetPositionAndRotation(center+f*pose.position,f*pose.rotation);
            if(Held && LeftHeld)
            {
                var free=left.position;var rotation=left.rotation;
                left.SetPositionAndRotation(right.position,right.rotation);
                right.SetPositionAndRotation(free,rotation);
            }
            if(drink>=0)
            {
                var drinkingHand=PotionLeft?left:right;
                var at=Vector3.Lerp(belt.position,v.position+f*new Vector3(0,-.09f,.095f),Mathf.Clamp01(drink*2.6f));
                drinkingHand.position=at;
                potion.SetPositionAndRotation(at,f*Quaternion.Euler(0,0,-45));
            }
            else potion.SetPositionAndRotation(belt.position,f);
            if(HeldItem)HeldItem.FitToHand(LeftHeld?left:right);
        }
    }
}
