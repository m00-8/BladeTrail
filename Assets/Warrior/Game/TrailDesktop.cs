using UnityEngine;
using UnityEngine.InputSystem;
namespace BladeTrail
{
    // Shares the run, guide checkpoints, potion and impacts with the controller path.
    public sealed partial class TrailDesktop : RigDriver
    {
        CampSword sword;
        Camera eye; Transform left,right,relic,potion,belt,mana,belt2;
        float sip=-1;
        public override void SetupMana(GameObject vial,Transform slot){mana=vial.transform;belt2=slot;Pose(false);}
        public override void ReturnMana(){sip=-1;ManaHeld=false;if(mana)mana.SetPositionAndRotation(belt2.position,belt2.rotation);}
        Transform[] targets; int destination=-1;
        float yaw,pitch,trace=-1,drink=-1;
        // How far down the view tilts, in degrees. The ranger's body is laid out for this angle.
        const float LookDown=TrailRanger.LookDown;
        // Once a class is chosen its weapon is never put down: F slings it on the back and takes it
        // out again from anywhere. takeAt and stowAt time the reach over the shoulder.
        float takeAt=-9,stowAt=-1; bool had;
        const float TakeTime=.32f,StowTime=.24f;
        void Take(){ if(AllowBow && !AllowSword)Attach(this,true,true);else Attach(this,false); }
        // 0 with the weapon behind the shoulder, 1 with it out in the hand.
        float Out()
        {
            float o=stowAt>=0?1-(Time.time-stowAt)/StowTime:(Time.time-takeAt)/TakeTime;
            return Mathf.SmoothStep(0,1,o);
        }
        public bool Guarding { get; private set; }
        public bool Swinging => trace>=0;
        public bool Quick { get; private set; }
        public override void Setup(Camera camera,Transform l,Transform r,GameObject token,GameObject longbow,GameObject vial,Transform slot,Transform[] stations)
        {
            sword=token.GetComponent<CampSword>();eye=camera;left=l;right=r;relic=token.transform;potion=vial.transform;belt=slot;targets=stations;
            if(longbow){bow=longbow.GetComponent<CampBow>();bowRest=longbow.GetComponent<CampSword>();}
            eye.transform.localPosition=Vector3.up*1.62f;
            eye.transform.localRotation=Quaternion.identity;
            Pose(false);
        }
        public override void ReturnRelic() { Detach(this,GripGeneration); }
        public override void Place(Vector3 at,float facing)
        {
            yaw=facing;pitch=0;
            transform.SetPositionAndRotation(at,Quaternion.Euler(0,facing,0));
            eye.transform.localRotation=Quaternion.identity;
        }
        public override void CancelInput()
        {
            trace=-1; pull=0; Guarding=Quick=false;
            base.CancelInput();
        }
        void OnApplicationFocus(bool focus) { if (!focus) CancelInput(); }

        public override void ReturnPotion(){ drink=-1;PotionHeld=false;potion.SetPositionAndRotation(belt.position,belt.rotation); }
        public override void SetDestination(int index){ destination=index; }
        public override void Buzz(bool left,float gain,float seconds){}
        public void Read(bool camp, bool finished, bool canUsePotion, bool canUseMana=false)
        {
            Keyboard k=Keyboard.current; Mouse m=Mouse.current;
            if(k==null || !Application.isFocused)
            {
                if(Charging || Guarding || Swinging || Quick)CancelInput();
                return;
            }
            if(k.rKey.wasPressedThisFrame){Restart();return;}
            if(finished || ValleyWalk.Finished)return;
            float dt=Time.unscaledDeltaTime;
            if(k.qKey.wasPressedThisFrame) yaw-=30f;
            if(k.eKey.wasPressedThisFrame) yaw+=30f;
            if(m!=null&&m.middleButton.isPressed)
            {
                Vector2 d=m.delta.ReadValue();
                yaw+=d.x*.13f;pitch=Mathf.Clamp(pitch-d.y*.13f,-50,LookDown);
            }
            if(k.tabKey.wasPressedThisFrame){yaw=pitch=0;}
            transform.rotation=Quaternion.Euler(0,yaw,0);
            viewTurn=CastView();
            eye.transform.localRotation=Quaternion.Euler(pitch,0,0)*viewTurn;
            if(Application.isFocused)
            {
                Vector3 dir=transform.forward*((k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0))+
                    transform.right*((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0));
                float speed=((k.leftCtrlKey.isPressed||k.rightCtrlKey.isPressed)?7.2f:4f)*Pace;
                Vector3 delta=Rooted?Vector3.zero:Vector3.ClampMagnitude(dir,1)*Mathf.Min(dt,.09f)*speed;
                Vector3 XZ=eye.transform.position;
                transform.position+=ValleyWalk.Move(XZ,delta)-XZ;
            }
            Hovering=!Held && AllowSword && sword.CanAim(eye);
            HoveringBow=!Held && AllowBow && !Hovering && bowRest && bowRest.CanAim(eye);
            // The class choice at the start: 1 takes the sword, 2 takes the bow, from anywhere.
            if(Application.isFocused && !Choosing)
            {
                if(k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame)SkillRequest=0;
                else if(k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame)SkillRequest=1;
                else if(k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame)SkillRequest=2;
                else if(k.digit4Key.wasPressedThisFrame || k.numpad4Key.wasPressedThisFrame)SkillRequest=3;
                // A skill takes the weapon off the back by itself.
                if(SkillRequest>=0 && !Held)Take();
            }
            else if(Application.isFocused && !Held)
            {
                if(k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame)Attach(this,false);
                else if(bowRest && (k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame))Attach(this,true,true);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                else if(Choosing && (k.digit7Key.wasPressedThisFrame || k.numpad7Key.wasPressedThisFrame))DeveloperRequest=true;
#endif
            }
            if(Application.isFocused && k.fKey.wasPressedThisFrame)
            {
                // The sword rides in the right hand. The bow sits in the left and the right draws.
                if(Held){if(stowAt<0)stowAt=Time.time;}
                else if(!Choosing)Take();
                else if(Hovering)Attach(this,false);else if(HoveringBow)Attach(this,true,true);
            }
            if(stowAt>=0 && (!Held || Time.time-stowAt>=StowTime)){stowAt=-1;if(Held)ReturnRelic();}
            if(k.tKey.wasPressedThisFrame && destination>=0 && Held && (destination!=2 || ValleyWalk.DoorOpen))
            {
                Transform t=targets[destination];yaw=pitch=0;
                transform.SetPositionAndRotation(t.position,Quaternion.identity);eye.transform.localRotation=Quaternion.identity;
                destination=-1;
            }
            if(!Rooted && k.spaceKey.wasPressedThisFrame)
                Dash(new Vector2((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0),(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0)));
            if(canUsePotion && k.hKey.wasPressedThisFrame && drink<0)drink=0;
            if(drink>=0){drink+=dt;if(drink>.8f) ReturnPotion();}
            PotionHeld=drink>=0;
            if(canUseMana && mana && k.gKey.wasPressedThisFrame && sip<0 && drink<0)sip=0;
            if(sip>=0){sip+=dt;if(sip>.8f) ReturnMana();}
            ManaHeld=sip>=0;
            bool combatDown=k.leftShiftKey.isPressed || k.rightShiftKey.isPressed || k.lKey.isPressed ||
                k.jKey.isPressed || k.kKey.isPressed || (m!=null && (m.leftButton.isPressed || m.rightButton.isPressed));
            if(!combatDown)waitForNeutral=false;
            // Reaching for an attack with empty hands takes the weapon out first.
            if(combatDown && !Held && !Choosing && drink<0 && sip<0)Take();
            bool armed=Held && !waitForNeutral && stowAt<0;
            if(Held && Bow){DrawBow(k,m,armed,dt);Pose(k.cKey.isPressed);return;}
            pull=0;Pulling=false;
            Guarding=armed && ((m!=null && m.rightButton.isPressed)||k.lKey.isPressed);
            Charging=armed && (k.leftShiftKey.isPressed||k.rightShiftKey.isPressed);
            Quick=armed && k.jKey.wasPressedThisFrame;
            if(armed && !Guarding && trace<0 && ((m!=null && m.leftButton.wasPressedThisFrame)||k.kKey.wasPressedThisFrame)) trace=0;
            else if(trace>=0){trace+=Mathf.Min(dt,.07f);if(trace>.39f)trace=-1;}
            if(!Held||Guarding)trace=-1;
            Pose(k.cKey.isPressed);
        }
        void Pose(bool duck)
        {
            Transform v=eye.transform;
            v.localPosition=Vector3.up*(duck?1.15f:1.62f);
            Quaternion f=transform.rotation;
            Vector3 center=v.position+f*new Vector3(0,-.24f,.49f);
            // The flasks stand in their cups on the ranger's belt, one at each hip.
            if(!Hip(true,belt))belt.SetPositionAndRotation(v.position+f*TrailRanger.Flask(-1),f);
            if(belt2 && !Hip(false,belt2))belt2.SetPositionAndRotation(v.position+f*TrailRanger.Flask(1),f);
            float lift=drink>=0?drink:sip;
            Vector3 lp=lift<0?v.position+f*new Vector3(-.265f,-.28f,.42f):
                Vector3.Lerp((drink>=0?belt:belt2).position,v.position+f*new Vector3(0,-.09f,.095f),Mathf.Clamp01(lift*2.6f));
            if(mana)mana.SetPositionAndRotation(sip>=0?lp:belt2.position,sip<0?belt2.rotation:f*Quaternion.Euler(0,0,-45));
            left.SetPositionAndRotation(lp,f*Quaternion.Euler(-8,12,16));
            potion.SetPositionAndRotation(drink>=0?lp:belt.position,drink<0?belt.rotation:f*Quaternion.Euler(0,0,-45));
            if(Held && !had)takeAt=Time.time;
            had=Held;
            if(Held && Bow && bow){PoseBow(v,f);return;}
            Vector3 pos=new Vector3(.29f,-.04f,-.055f);
            if(Guarding)pos=new Vector3(.01f,.17f,-.01f);
            if(trace>=0)pos=Vector3.Lerp(new Vector3(-.26f,.182f,0),new Vector3(.26f,-.182f,0),trace/.34f);
            right.SetPositionAndRotation(center+f*pos,f*Quaternion.Euler(Guarding?0:-20,Guarding?-65:-7,Guarding?72:12));
            if(Held)
            {
                // The sword comes over the right shoulder, point first.
                float o=Out();
                right.SetPositionAndRotation(Vector3.Lerp(v.position+f*new Vector3(.24f,.14f,-.32f),right.position,o),
                    right.rotation*Quaternion.Euler(-110*(1-o),0,0));
            }
            if(Held)relic.SetPositionAndRotation(right.position,right.rotation);
        }
    }
}
