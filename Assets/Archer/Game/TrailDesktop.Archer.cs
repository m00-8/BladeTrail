using UnityEngine;
using UnityEngine.InputSystem;
namespace BladeTrail
{
    // Keyboard and mouse for the bow.
    public sealed partial class TrailDesktop
    {
        CampBow bow;
        float pull;

        // Hold to draw, let go to loose. Right click lets the string down.
        void DrawBow(Keyboard k,Mouse m,bool armed,float dt)
        {
            swordPose.Clear();Charging=false;
            bool hold=armed && drink<0 && sip<0 && ((m!=null && m.leftButton.isPressed)||k.kKey.isPressed);
            if(Pulling && m!=null && m.rightButton.wasPressedThisFrame){CancelInput();hold=false;}
            pull=hold?Mathf.Min(1,pull+Mathf.Min(dt,.07f)/.62f):0;
            Pulling=hold;
        }

        // A skill is shot with a draw of its own: the bow comes up, the string is snatched back and let
        // go, and the view moves with it. The piercing shot is loosed level and kicks; the storm is
        // loosed with the bow canted flat; the rain is loosed up into the sky, and the eyes follow it.
        const float CastDraw=.2f, CastEnd=.72f;
        int cast=-1; float castAt; bool castLoosed;
        public override float SkillCast(int skill)
        {
            if(!Held || !Bow || !bow)return 0;
            cast=skill;castAt=Time.time;castLoosed=false;
            return CastDraw;
        }
        // Seconds into the skill's shot, or -1.
        float Casting()
        {
            if(cast<0)return -1;
            float since=Time.time-castAt;
            if(since>CastEnd || !Held || !Bow){cast=-1;return -1;}
            return since;
        }
        // 1 with the string back, easing away after the release.
        static float CastHold(float since){ return Mathf.SmoothStep(0,1,since/CastDraw)*(1-Mathf.SmoothStep(0,1,(since-CastDraw)/(CastEnd-CastDraw))); }
        Quaternion CastView()
        {
            float since=Casting();
            if(since<0)return Quaternion.identity;
            float held=CastHold(since), kick=since<CastDraw?0:Mathf.Exp(-(since-CastDraw)*13f);
            if(cast==0)return Quaternion.Euler(1.8f*held-5.5f*kick,.8f*held,-2.6f*kick);
            if(cast==1)return Quaternion.Euler(3.2f*held-6.5f*kick,-2.6f*kick,8f*held-2f*kick);
            return Quaternion.Euler(-19f*held-3.2f*kick,0,1.5f*kick);
        }

        // 0 with the bow carried low at the side, 1 with it up in front of the eyes.
        float raise, follow, level; int raised=-1;

        // The left-hand pose described below is mirrored for a right-handed grip.
        // At rest the bow is carried upright, close in at the left side, turned a little outward, and the
        // right arm hangs by the hip. To shoot, the bow arm reaches out from the lower left and stands
        // the bow upright just right of the centre of the view. The right hand comes in from the lower
        // right to take the string at the bow, then draws it back under the right eye, so that the
        // arrow runs from the bow down to the lower right of the view and still leaves for its centre.
        // The bow stays up for a moment after the arrow has gone. Everything rides on the breath.
        void PoseBow(Transform v,Quaternion f)
        {
            // The player's own draw comes before a skill's.
            float since=Pulling?-1:Casting();
            bool casting=since>=0, taut=Pulling||(casting && since<CastDraw);
            float held=casting?CastHold(since):0, drawn01=casting?(taut?Mathf.SmoothStep(0,1,since/CastDraw):0):pull;
            if(Pulling||casting)follow=Time.time+.35f;
            if(raised!=Time.frameCount)
            {
                raised=Time.frameCount;
                bool up=Pulling||casting||Time.time<follow;
                raise=Mathf.MoveTowards(raise,up?1:0,Time.deltaTime/(casting?.11f:up?.16f:.3f));
                // The arrow goes where the bow points, so with a hand on the string the bow is brought
                // onto the centre of the view at once, ahead of the rest of the lift.
                level=Pulling||casting?Mathf.MoveTowards(level,1,Time.deltaTime/.05f):Mathf.Min(level,Mathf.SmoothStep(0,1,raise));
            }
            float lift=Mathf.SmoothStep(0,1,raise);
            Quaternion look=v.rotation;
            int side=LeftHeld?-1:1;
            // A breath every four seconds or so lifts the hands a little, with a slower drift sideways.
            float t=Time.time;
            Vector3 breath=new Vector3(.004f*Mathf.Sin(t*.83f)+.0015f*Mathf.Sin(t*2.9f),.007f*Mathf.Sin(t*1.55f)+.002f*Mathf.Sin(t*3.7f),0);
            Vector3 grip=v.position+look*(Vector3.Lerp(new Vector3(side*.27f,-.27f,.42f),new Vector3(-side*.09f,-.17f,.52f),lift)+breath+
                held*(cast==1?new Vector3(-.1f,-.04f,.05f):cast==2?new Vector3(-.03f,.1f,0):new Vector3(-.02f,.02f,.08f)));
            Vector3 aim=Vector3.Slerp(look*new Vector3(side*.3f,.12f,1).normalized,(v.position+v.forward*42f-grip).normalized,level);
            // Taken from the back, the bow swings in over the left shoulder.
            float o=Out();
            grip=Vector3.Lerp(v.position+f*new Vector3(side*.26f,.16f,-.32f),grip,o);
            if(casting && cast==2)aim=Quaternion.AngleAxis(-30f*held,look*Vector3.right)*aim;
            Quaternion hold=Quaternion.LookRotation(aim,look*Vector3.up)*Quaternion.Euler(Mathf.Lerp(25,0,level),0,0)*Quaternion.Euler(0,0,-side*(Mathf.Lerp(8,0,lift)-(casting && cast==1?78f*held:0)))*Quaternion.Euler(-95*(1-o),0,side*40*(1-o));
            bow.transform.SetPositionAndRotation(grip,hold);
            // The bow hand closes round the grip with its knuckles up the bow and the back of the hand
            // outward. The hand is set from the bow itself, so that the palm lies on the leather and the
            // fingers of TrailGrasp close exactly round it, with the index finger just under the arrow
            // pass. Round the grip it is turned until its forearm runs back towards the left shoulder,
            // as a bow arm is held; the fingers fit within these limits. The arm comes first, though:
            // with the bow canted flat for a skill the hand only leans that way, and the forearm still
            // comes in level from the shoulder instead of dropping in from above.
            var gripHand=LeftHeld?left:right;
            var drawHand=LeftHeld?right:left;
            {
                Vector3 back=grip-(v.position+look*new Vector3(side*.27f,-.17f,.08f)), arm=Quaternion.Inverse(hold)*back;
                Quaternion round=hold*TrailGrasp.BowTurn(Mathf.Clamp(Mathf.Atan2(-side*arm.x,arm.z)*Mathf.Rad2Deg,TrailGrasp.MinRound,TrailGrasp.MaxRound),side);
                Quaternion fist=Quaternion.RotateTowards(Quaternion.LookRotation(back.normalized,side*(hold*Vector3.right)),round,14f);
                gripHand.SetPositionAndRotation(grip+hold*TrailGrasp.BowPalm(Quaternion.Inverse(hold)*fist,side),fist);
            }
            Vector3 rest=bow.transform.TransformPoint(0,bow.shelf,0);
            PullPoint=rest-aim*(bow.braceHeight+bow.fullDraw*drawn01);
            if(casting)
            {
                if(taut)bow.Pull(PullPoint);
                else if(!castLoosed){castLoosed=true;bow.Relax();}
            }
            // The right forearm comes in from the right shoulder, the back of the hand to the eyes.
            // Reaching for the string it points up the view at the bow; drawn, the elbow is out to the right.
            Quaternion drawn=Quaternion.LookRotation(look*Vector3.Slerp(new Vector3(side*.3f,.38f,.8f).normalized,new Vector3(side*.36f,.17f,.24f).normalized,Mathf.SmoothStep(0,1,drawn01)),look*Vector3.up)*Quaternion.Euler(0,0,side*70);
            Vector3 low=v.position+f*new Vector3(-side*.36f,-.66f,0)+look*(breath*.6f);
            // Let go, the hand opens by the cheek and falls away to the hip.
            // On the string the palm sits behind it, so that the fingers hook round it at the nock.
            Vector3 to=taut?PullPoint-drawn*new Vector3(0,-.035f,-.01f):v.position+look*new Vector3(-side*.16f,-.22f,.05f);
            drawHand.SetPositionAndRotation(Vector3.Lerp(low,to,lift),Quaternion.Slerp(f*Quaternion.Euler(80,0,0)*Quaternion.Euler(0,0,side*90),drawn,lift));
        }
    }
}
