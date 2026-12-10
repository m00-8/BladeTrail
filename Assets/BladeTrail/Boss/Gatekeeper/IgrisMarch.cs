using UnityEngine;

namespace BladeTrail
{
    [DefaultExecutionOrder(140), DisallowMultipleComponent]
    public sealed class IgrisMarch : MonoBehaviour
    {
        const float Stride=1.92f, Support=.50f;
        [SerializeField] Animation player;
        [SerializeField] AnimationClip march;
        [SerializeField] Transform skeleton;
        AnimationState marchState;
        [SerializeField] Transform[] left,right;
        sealed class Foot
        {
            public Transform hip,knee,ankle;
            public Vector3 neutral,anchor,start,target;
            public Quaternion neutralRotation,landRotation,swingRotation;
            public float thigh,shin;
            public bool swing;
            public Vector3 hipLocal;
            public bool lowered;
        }
        Foot a,b;
        Transform swordHand,swordArm;
        Quaternion sampledArm;
        bool armRaised;
        // Farthest steel vertex expressed in Hand.R bind space (CourtArmour).
        static readonly Vector3 SwordTip=new Vector3(-.167019f,1.181658f,-.026582f);
        float phase,previousYaw,visualYaw,turnRemaining;
        Vector3 previousPosition;
        bool seeded,stepping;
        internal Quaternion Heading=>Quaternion.Euler(0,visualYaw,0);
        public void Bind(Animation animationPlayer,AnimationClip clip,Transform[] bones)
        {
            player=animationPlayer;march=clip;
            skeleton=bones[0];
            left=new[]{bones[13],bones[14],bones[15]};right=new[]{bones[16],bones[17],bones[18]};
        }
        void OnEnable(){seeded=stepping=false;turnRemaining=0;phase=.25f;}
        void Update()
        {
            if(armRaised){swordArm.localRotation=sampledArm;armRaised=false;}
            // Release the previous frame's hip compression before animation sampling.
            if(a!=null && a.lowered && a.hip){a.hip.localPosition=a.hipLocal;a.lowered=false;}
            if(b!=null && b.lowered && b.hip){b.hip.localPosition=b.hipLocal;b.lowered=false;}
        }
        void OnDisable(){Update();}
        Foot Seed(Transform[] leg)
        {
            var p=leg[2].position;var q=leg[2].rotation;
            return new Foot{hip=leg[0],knee=leg[1],ankle=leg[2],neutral=transform.InverseTransformPoint(p),
                anchor=p,start=p,target=p,landRotation=q,swingRotation=q,
                neutralRotation=Quaternion.Inverse(transform.rotation)*q,
                thigh=Vector3.Distance(leg[0].position,leg[1].position),shin=Vector3.Distance(leg[1].position,p)};
        }
        void LateUpdate()
        {
            if(!player || !march || Time.deltaTime<=0)return;
            var root=transform.position;float yaw=transform.eulerAngles.y;
            var delta=Vector3.ProjectOnPlane(root-previousPosition,Vector3.up);
            if(!seeded || delta.sqrMagnitude>2.25f){
                if(player.GetClip("March")!=march)player.AddClip(march,"March");
                marchState=player["March"];
                a=Seed(left);b=Seed(right);previousPosition=root;previousYaw=visualYaw=yaw;seeded=true;
                return;
            }
            float distance=delta.magnitude,turn=Mathf.Abs(Mathf.DeltaAngle(previousYaw,yaw));
            previousPosition=root;previousYaw=yaw;
            bool idle=player.IsPlaying("Idle"),walking=player.IsPlaying("March");
            bool rushing=player.IsPlaying("Rush");
            turnRemaining=Mathf.Min(.85f,turnRemaining+turn*Mathf.Deg2Rad*.29f);
            float turnStep=Mathf.Min(turnRemaining,Time.deltaTime*2.1f);turnRemaining-=turnStep;
            float travelled=Mathf.Max(distance,turnStep);
            bool moving=travelled>.00015f && (idle || walking || rushing);
            if(moving){
                visualYaw=Mathf.MoveTowardsAngle(visualYaw,yaw,Time.deltaTime*480);
                if(turn>50 && stepping){
                    // A reversal changes the next footfall, not the location of the
                    // planted boot. Give the airborne leg a new swing from its current pose.
                    phase=a.swing?Support:0;
                    a.start=a.target;b.start=b.target;
                    a.swingRotation=a.landRotation;b.swingRotation=b.landRotation;
                }
                phase=Mathf.Repeat(phase+travelled/Stride,1);
                // Shorten the last part of support when a reversing step would
                // otherwise leave the ankle beyond the reach of its hip.
                if(Release(a,phase))phase=Support;
                else if(Release(b,Mathf.Repeat(phase+.5f,1)))phase=0;
                if(!rushing){
                    if(!walking)player.Play("March");
                    marchState.speed=0;marchState.wrapMode=WrapMode.Loop;
                    marchState.normalizedTime=phase;player.Sample();
                    skeleton.rotation=Quaternion.AngleAxis(Mathf.DeltaAngle(yaw,visualYaw),Vector3.up)*skeleton.rotation;
                }
                var direction=distance>.00015f?delta/distance:Vector3.zero;
                Step(a,phase,direction);Step(b,Mathf.Repeat(phase+.5f,1),direction);
                stepping=true;
            }else{
                visualYaw=yaw;
                if(walking)TrailArt.Play(gameObject,"Idle");
                if(stepping){a.start=a.target;b.start=b.target;stepping=false;}
                // Return to the neutral stance one foot at a time. The sole is lifted during transfer.
                if(!Recover(a))Recover(b);
            }
            Solve(a);Solve(b);
            if(idle || walking || player.IsPlaying("March"))ClearBlade();
        }
        void ClearBlade()
        {
            if(!swordHand){
                var bones=GetComponentInChildren<SkinnedMeshRenderer>().bones;
                swordHand=bones[12];swordArm=bones[10];
            }
            var tip=swordHand.TransformPoint(SwordTip);
            float floor=transform.position.y+.102f;
            if(tip.y>=floor)return;
            var axis=tip-swordArm.position;
            var planar=Vector3.ProjectOnPlane(axis,Vector3.up);
            if(planar.sqrMagnitude<.0004f)planar=transform.right;
            float y=Mathf.Clamp(floor-swordArm.position.y,-axis.magnitude,axis.magnitude);
            var target=planar.normalized*Mathf.Sqrt(Mathf.Max(0,axis.sqrMagnitude-y*y))+Vector3.up*y;
            sampledArm=swordArm.localRotation;armRaised=true;
            swordArm.rotation=Quaternion.FromToRotation(axis,target)*swordArm.rotation;
        }
        static bool Release(Foot foot,float cycle)
        {
            if(cycle<.29f || cycle>=Support || foot.swing)return false;
            var delta=foot.anchor-foot.hip.position;
            return delta.x*delta.x+delta.z*delta.z>.585f*.585f;
        }
        void Step(Foot foot,float cycle,Vector3 direction)
        {
            bool swing=cycle>=Support;
            if(swing){
                if(!foot.swing){foot.start=foot.target;foot.swingRotation=foot.landRotation;}
                float u=(cycle-Support)/(1-Support);
                var facing=Quaternion.Euler(0,visualYaw,0);
                var landing=transform.position+facing*foot.neutral+direction*(Stride*(1-cycle+Support*.5f));
                var desired=Vector3.Lerp(foot.start,landing,Mathf.SmoothStep(0,1,u));
                desired.y=transform.position.y+foot.neutral.y+.155f*Mathf.Sin(Mathf.PI*u);
                foot.target=Vector3.MoveTowards(foot.target,desired,10.4f*Time.deltaTime);
                var yaw=Quaternion.Slerp(foot.swingRotation,facing*foot.neutralRotation,Mathf.SmoothStep(0,1,u));
                foot.landRotation=Quaternion.RotateTowards(foot.landRotation,yaw,Time.deltaTime*480);
                foot.anchor=foot.target;
            }else{
                foot.target=foot.anchor;
                foot.target.y=transform.position.y+foot.neutral.y;
            }
            foot.swing=swing;
        }
        bool Recover(Foot foot)
        {
            var home=transform.TransformPoint(foot.neutral);
            if((foot.target-home).sqrMagnitude<.000064f){
                foot.target=foot.anchor=home;foot.start=home;foot.swing=false;return false;
            }
            var horizontal=Vector3.ProjectOnPlane(foot.target-home,Vector3.up);
            var start=Vector3.ProjectOnPlane(foot.start-home,Vector3.up);
            float total=Mathf.Max(.025f,start.magnitude);
            var remaining=Vector3.MoveTowards(horizontal,Vector3.zero,2.8f*Time.deltaTime);
            float progress=1-Mathf.Clamp01(remaining.magnitude/total);
            foot.target=home+remaining+Vector3.up*(Mathf.Sin(Mathf.PI*progress)*Mathf.Min(.12f,total*.32f));
            foot.landRotation=Quaternion.RotateTowards(foot.landRotation,transform.rotation*foot.neutralRotation,Time.deltaTime*450);
            foot.anchor=foot.target;foot.swing=remaining.sqrMagnitude>.000064f;
            return foot.swing;
        }
        void Solve(Foot foot)
        {
            // Analytic two-link IK. Preserve segment lengths and rotate the shin towards the boot.
            var hip=foot.hip.position;var aim=foot.target-hip;
            float reach=foot.thigh+foot.shin-.001f;
            if(aim.y<0 && aim.sqrMagnitude>reach*reach){
                // Flex at the hip socket under the overlapping tasset during the lunge.
                // This gives the planted leg reach without moving the pelvis or the attack pose.
                float vertical=Mathf.Sqrt(Mathf.Max(0,reach*reach-aim.x*aim.x-aim.z*aim.z));
                float drop=Mathf.Min(.115f,-aim.y-vertical);
                foot.hipLocal=foot.hip.localPosition;foot.lowered=true;
                hip-=Vector3.up*drop;aim=foot.target-hip;
                if(aim.sqrMagnitude>reach*reach){
                    // Transfer weight over the stance leg during a reversing step.
                    var horizontal=Vector3.ProjectOnPlane(aim,Vector3.up);
                    float allowed=Mathf.Sqrt(Mathf.Max(0,reach*reach-aim.y*aim.y));
                    hip+=horizontal.normalized*Mathf.Clamp(horizontal.magnitude-allowed,0,.11f);
                }
                foot.hip.position=hip;aim=foot.target-hip;
            }
            float length=Mathf.Clamp(aim.magnitude,.04f,foot.thigh+foot.shin-.0001f);
            var axis=aim.normalized;
            var pole=Vector3.ProjectOnPlane(transform.forward,axis).normalized;
            float along=(foot.thigh*foot.thigh-foot.shin*foot.shin+length*length)/(2*length);
            var knee=hip+axis*along+pole*Mathf.Sqrt(Mathf.Max(0,foot.thigh*foot.thigh-along*along));
            foot.hip.rotation=Quaternion.FromToRotation(foot.knee.position-hip,knee-hip)*foot.hip.rotation;
            var ankle=hip+axis*length;
            foot.knee.rotation=Quaternion.FromToRotation(foot.ankle.position-foot.knee.position,ankle-foot.knee.position)*foot.knee.rotation;
            foot.ankle.rotation=foot.landRotation;
        }
    }
}
