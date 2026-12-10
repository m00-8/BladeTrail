using UnityEngine;

namespace BladeTrail
{
    // Distances are metres in the authored rig. Stance feet stay in world space during translation and turns.
    internal sealed class RogueDoublePose
    {
        sealed class Limb
        {
            internal readonly Transform upper, joint, end;
            readonly float first, second;
            internal float Length=>first+second;
            internal Limb(Transform root,string chain)
            {
                upper=root.Find(chain);joint=upper.GetChild(0);end=joint.GetChild(0);
                first=joint.localPosition.magnitude;second=end.localPosition.magnitude;
            }
            internal void Reach(Vector3 goal,Vector3 bend)
            {
                upper.localRotation=joint.localRotation=Quaternion.identity;
                var offset=goal-upper.position;
                float distance=Mathf.Clamp(offset.magnitude,.035f,first+second-.0003f);
                var axis=offset.sqrMagnitude>.00001f?offset.normalized:Vector3.down;
                var plane=Vector3.ProjectOnPlane(bend,axis);
                if(plane.sqrMagnitude<.0001f)plane=Vector3.ProjectOnPlane(upper.right,axis);
                float along=(distance*distance+first*first-second*second)/(2*distance);
                var elbow=upper.position+axis*along+plane.normalized*Mathf.Sqrt(Mathf.Max(0,first*first-along*along));
                upper.rotation=Quaternion.FromToRotation(joint.position-upper.position,elbow-upper.position)*upper.rotation;
                var tip=upper.position+axis*distance;
                joint.rotation=Quaternion.FromToRotation(end.position-joint.position,tip-joint.position)*joint.rotation;
            }
        }
        sealed class Side
        {
            internal readonly Limb leg,arm;
            internal readonly Transform blade;
            internal readonly float sign;
            internal Vector3 planted,start,landing;
            internal Quaternion footTurn,fromTurn,toTurn;
            internal Side(Transform root,RogueEffects owner,Material steel,string suffix,float sign)
            {
                this.sign=sign;
                leg=new Limb(root,"Pelvis/Hip"+suffix);
                arm=new Limb(root,"Pelvis/Spine/Chest/Arm"+suffix);
                blade=owner.CopyBlade(root,steel).transform;
            }
        }
        readonly Transform root,pelvis,spine,chest,head,cape,train,hem;
        readonly Side[] sides;
        readonly Vector3 restPelvis;
        Vector3 clothLag,hemLag;
        float turnLag,previousYaw,stepAge,stepLength,bob;
        int walking=-1,next;
        internal RogueDoublePose(Transform root,RogueEffects owner,Material steel)
        {
            this.root=root;pelvis=root.Find("Pelvis");spine=pelvis.Find("Spine");chest=spine.Find("Chest");head=chest.Find("Head");
            cape=chest.Find("Cape");train=cape.Find("Train");hem=train.Find("Hem");restPelvis=pelvis.localPosition;
            sides=new[]{new Side(root,owner,steel,"L",-1),new Side(root,owner,steel,"R",1)};
        }
        Vector3 Stance(Side side)=>root.TransformPoint(new Vector3(side.sign*.127f,.085f,side.sign*.054f));
        internal void Ground()
        {
            foreach(var side in sides){side.planted=Stance(side);side.footTurn=root.rotation;}
            walking=-1;next=0;bob=0;clothLag=hemLag=Vector3.zero;turnLag=0;previousYaw=root.eulerAngles.y;
        }
        float Feet(Vector3 velocity,float dt)
        {
            float speed=velocity.magnitude;
            stepLength=Mathf.Clamp(.32f/(1.0f+speed*.31f),.108f,.30f);
            if(walking<0)
            {
                var foot=sides[next];var anchor=Stance(foot);
                if((anchor-foot.planted).sqrMagnitude>.075f*.075f || Quaternion.Angle(foot.footTurn,root.rotation)>19f)
                {
                    walking=next;next=1-next;stepAge=0;
                    foot.start=foot.planted;foot.landing=anchor+velocity*(stepLength*1.5f);
                    foot.fromTurn=foot.footTurn;foot.toTurn=root.rotation;
                }
                else if((Stance(sides[1-next])-sides[1-next].planted).sqrMagnitude>.13f*.13f)next=1-next;
            }
            float lift=0;
            if(walking>=0)
            {
                var foot=sides[walking];stepAge+=dt/stepLength;
                float t=Mathf.Clamp01(stepAge);
                float arc=4*t*(1-t);lift=arc*Mathf.Lerp(.042f,.16f,Mathf.Clamp01(speed/5));
                // Correct the landing point during swing when the runner brakes or changes heading.
                var predicted=Stance(foot)+velocity*((1.5f-t)*stepLength);
                foot.landing=Vector3.Lerp(foot.landing,predicted,1-Mathf.Exp(-dt*16));
                foot.planted=Vector3.Lerp(foot.start,foot.landing,Mathf.SmoothStep(0,1,t))+Vector3.up*lift;
                foot.footTurn=Quaternion.Slerp(foot.fromTurn,foot.toTurn,t)*Quaternion.Euler(-arc*10,0,0);
                if(t>=1)walking=-1;
            }
            return lift;
        }
        internal void Animate(float now,float dt,Vector3 velocity,float age,bool cross,bool leadLeft,Vector3 target)
        {
            var flat=Vector3.ProjectOnPlane(velocity,Vector3.up);
            float speed=Mathf.Clamp01(flat.magnitude/6.2f),lift=Feet(flat,dt);
            bob=Mathf.Lerp(bob,lift*.22f,1-Mathf.Exp(-dt*15));
            float breath=Mathf.Sin(now*2.35f);
            float length=cross?.40f:.36f;
            float wind=Mathf.SmoothStep(0,1,age/.055f)*(1-Mathf.SmoothStep(0,1,(age-.055f)/.085f));
            float swing=Mathf.SmoothStep(0,1,(age-.045f)/.105f);
            float recovery=1-Mathf.SmoothStep(0,1,Mathf.Clamp01((age-.15f)/(length-.15f)));
            float strike=swing*recovery,side=leadLeft?-1:1;
            pelvis.localPosition=restPelvis+new Vector3(0,-.044f-.115f*speed+bob-.03f*strike,0);
            pelvis.localRotation=Quaternion.Euler(0,-side*(strike*10-wind*6),0);
            // Keep the support leg within reach while the root accelerates or pivots.
            // The free leg can shorten its stride. The planted boot cannot move.
            float lower=0;
            for(int i=0;i<sides.Length;i++)
            {
                if(i==walking)continue;
                var leg=sides[i].leg;
                var offset=leg.upper.position-sides[i].planted;
                float reach=leg.Length-.004f;
                float vertical=Mathf.Sqrt(Mathf.Max(0,reach*reach-offset.x*offset.x-offset.z*offset.z));
                lower=Mathf.Max(lower,offset.y-vertical);
            }
            pelvis.position-=Vector3.up*lower;
            spine.localRotation=Quaternion.Euler(4+speed*8+strike*6,side*(strike*18-wind*13),0);
            chest.localRotation=Quaternion.Euler(breath*1.2f,side*(strike*(cross?17:25)-wind*15),-side*strike*6);
            head.rotation=root.rotation*Quaternion.Euler(1+speed*4,0,0);
            foreach(var limb in sides)
            {
                limb.leg.Reach(limb.planted,root.forward+root.right*limb.sign*.12f);
                limb.leg.end.rotation=limb.footTurn;
                float stride=root.InverseTransformPoint(limb.planted).z;
                var guard=new Vector3(limb.sign*(.272f+.026f*speed),.995f+breath*.007f+.092f*speed,.12f-stride*.40f);
                Vector3 grip=root.TransformPoint(guard);
                Vector3 edge=root.rotation*new Vector3(limb.sign*.42f,-.87f,.24f);
                if(age<length)
                {
                    bool lead=limb.sign==side;
                    var prep=root.TransformPoint(new Vector3(limb.sign*.38f,1.37f,.13f));
                    Vector3 aim=cross?root.TransformPoint(new Vector3(-limb.sign*.095f,1.025f,.44f)):
                        lead?target-(target-limb.arm.upper.position).normalized*.33f:
                             root.TransformPoint(new Vector3(limb.sign*.30f,1.28f,.27f));
                    float armSwing=lead?strike:Mathf.SmoothStep(0,1,(age-.072f)/.11f)*recovery;
                    grip=Vector3.Lerp(Vector3.Lerp(grip,prep,wind),aim,armSwing);
                    var bladeLine=cross?root.rotation*new Vector3(-limb.sign*.76f,-.41f,.37f):lead?target-limb.arm.upper.position:root.forward+root.up*.8f;
                    edge=Vector3.Slerp(edge,bladeLine.normalized,armSwing);
                }
                limb.arm.Reach(grip,-root.forward*.85f+root.right*limb.sign*.65f-Vector3.up*.20f);
                var orientation=Quaternion.LookRotation(Vector3.Cross(root.right,edge).normalized,edge.normalized);
                // Keep the glove aligned with the forearm in a low reverse grip.
                // The handle pivots in the palm as the cutting edge comes forward.
                var wrist=limb.arm.end;
                wrist.rotation=Quaternion.Slerp(limb.arm.joint.rotation,root.rotation,strike*.45f);
                limb.blade.SetPositionAndRotation(wrist.TransformPoint(new Vector3(0,-.063f,.029f)),orientation);
            }
            var local=root.InverseTransformDirection(flat);
            clothLag=Vector3.Lerp(clothLag,local,1-Mathf.Exp(-dt*5));
            hemLag=Vector3.Lerp(hemLag,clothLag,1-Mathf.Exp(-dt*3.8f));
            float yaw=root.eulerAngles.y;
            float spin=Mathf.Clamp(Mathf.DeltaAngle(previousYaw,yaw)/Mathf.Max(.001f,dt),-280,280);previousYaw=yaw;
            turnLag=Mathf.Lerp(turnLag,spin*.087f,1-Mathf.Exp(-dt*4));
            float billow=Mathf.Sin(now*4+clothLag.z*.28f);
            cape.localRotation=Quaternion.Euler(5+clothLag.z*2.3f,-turnLag*.28f,-clothLag.x*1.3f);
            train.localRotation=Quaternion.Euler(3+clothLag.z*2.5f+billow*2,-turnLag*.55f,-clothLag.x*1.8f);
            hem.localRotation=Quaternion.Euler(3+hemLag.z*2.1f+Mathf.Sin(now*4-.85f)*3,-turnLag*.6f,-hemLag.x*2+billow*2.5f);
        }
    }
}
