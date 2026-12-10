using UnityEngine;

namespace BladeTrail
{
    // Grip and tip are posed as one lever. The elbow follows a two-link arc with an outward pole.
    internal sealed class CourtSwordplay
    {
        readonly Transform actor,upper,lower,hand,chest,other;
        readonly struct Pose
        {
            public readonly Vector3 hold,aim;public readonly float twist;
            public Pose(Vector3 hold,Vector3 aim,float twist){this.hold=hold;this.aim=aim.normalized;this.twist=twist;}
            public static Pose Mix(Pose a,Pose b,float t)=>new Pose(Vector3.Lerp(a.hold,b.hold,t),Vector3.Slerp(a.aim,b.aim,t),Mathf.Lerp(a.twist,b.twist,t));
        }
        // Coordinates are relative to the sword shoulder, expressed in actor space.
        static readonly Pose Rest=new Pose(new Vector3(.05f,-.68f,.24f),new Vector3(.41f,-.44f,.80f),0),
            Coil=new Pose(new Vector3(.58f,.10f,-.16f),new Vector3(.68f,.35f,-.74f),-28),
            Cross=new Pose(new Vector3(-.54f,-.28f,.48f),new Vector3(-.95f,-.16f,.26f),33),
            High=new Pose(new Vector3(-.08f,.61f,.23f),new Vector3(.19f,.92f,-.28f),-13),
            Point=new Pose(new Vector3(-.05f,-.18f,.91f),new Vector3(-.06f,-.03f,1),20),
            Low=new Pose(new Vector3(-.34f,-.67f,.44f),new Vector3(-.26f,-.78f,.57f),30),
            Draw=new Pose(new Vector3(.26f,-.32f,-.42f),new Vector3(-.08f,.08f,1),-22);
        public CourtSwordplay(Transform root,Transform arm,Transform elbow,Transform wrist,Transform body,Transform off){
            actor=root;upper=arm;lower=elbow;hand=wrist;chest=body;other=off;
        }
        static float Ease(float t)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(t));
        static Pose Stroke(float t,Pose wind,Pose cut,float release,float end){
            if(t<release)return Pose.Mix(Rest,wind,Ease(t/release));
            if(t<end)return Pose.Mix(wind,cut,Ease((t-release)/(end-release)));
            return Pose.Mix(cut,Rest,Ease((t-end)/(1-end)));
        }
        public void Apply(int style,float t,float seat,float kneel){
            if(!lower || !hand)return;
            Pose p;float weight=1;
            switch(style){
            case 1:p=Stroke(t,Coil,Cross,.44f,.57f);break;
            case 2:p=Stroke(t,Draw,Point,.53f,.72f);break;
            case 3:p=Stroke(t,High,Low,.43f,.55f);break;
            case 4:p=t<.55f?Stroke(t/.55f,Coil,Cross,.49f,.68f):Stroke((t-.55f)/.45f,Cross,Point,.32f,.60f);break;
            case 5:p=Stroke(t,High,Point,.28f,.66f);break;
            case 6:p=Stroke(t,Draw,Cross,.62f,.76f);break;
            case 7:p=Stroke(t,High,Low,.68f,.77f);break;
            case 8:p=t<.43f?Stroke(t/.43f,Draw,Point,.64f,.81f):t<.68f?Stroke((t-.43f)/.25f,High,Low,.22f,.41f):Stroke((t-.68f)/.32f,Coil,Cross,.29f,.46f);break;
            default:
                p=Pose.Mix(Rest,new Pose(new Vector3(.22f,-.70f,.25f),new Vector3(.36f,-.43f,.83f),0),seat);
                p=Pose.Mix(p,Low,kneel);break;
            }
            if(style>0){
                weight=1;
                chest.rotation=Quaternion.AngleAxis(p.twist*weight,actor.up)*chest.rotation;
                if(other)other.rotation=Quaternion.AngleAxis(-weight*(style==5||style==7?42:16)*Mathf.Sin(t*Mathf.PI),actor.right)*other.rotation;
            }
            Vector3 a=upper.position,b=lower.position,c=hand.position;
            float l1=(b-a).magnitude,l2=(c-b).magnitude;
            if(l1<.001f || l2<.001f)return;
            float span=l1+l2;
            var goal=Vector3.Lerp(c,a+actor.rotation*p.hold*span,weight);
            var axis=(goal-a).normalized;if(axis.sqrMagnitude<.5f)return;
            float len=Mathf.Clamp((goal-a).magnitude,Mathf.Abs(l1-l2)+.0001f,span-.0001f);
            var pole=Vector3.ProjectOnPlane(actor.rotation*new Vector3(.93f,-.45f,-.38f),axis).normalized;
            float along=(l1*l1+len*len-l2*l2)/(2*len);
            var elbow=a+axis*along+pole*Mathf.Sqrt(Mathf.Max(0,l1*l1-along*along));
            upper.rotation=Quaternion.FromToRotation(b-a,elbow-a)*upper.rotation;
            goal=a+axis*len;
            lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,goal-lower.position)*lower.rotation;
            // Preserve the animated wrist roll around the shaft so the hand never spins on the hilt.
            var align=Quaternion.FromToRotation(-hand.forward,actor.rotation*p.aim);
            hand.rotation=Quaternion.Slerp(Quaternion.identity,align,weight)*hand.rotation;
        }
    }
}

