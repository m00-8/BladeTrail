using UnityEngine;

namespace BladeTrail
{
    // Secondary motion follows the final body pose, including the planted-leg solve.
    [DefaultExecutionOrder(170)]
    [DisallowMultipleComponent]
    public sealed class IgrisRegalia : MonoBehaviour
    {
        [SerializeField] Transform head, mantle;
        [SerializeField] Transform[] springs;
        [System.Serializable]
        public struct SurfacePoint
        {
            public Transform first,second;
            public Vector3 p,q;
            public float blend,fallWeight;
            public Vector3 World()=>Vector3.LerpUnclamped(first.TransformPoint(p),second.TransformPoint(q),blend);
        }
        [SerializeField] SurfacePoint[] mantleBack,plumeFront;
        Vector3[] backSamples;
        Vector3 springOrigin,fallOrigin;
        IgrisMarch march;
        Matrix4x4 poseToWorld,worldToPose;
        float trailingOffset;
        Quaternion[] rest;
        Vector3 previousPosition, crestBend, capeBend, crestRate, capeRate;
        Quaternion previousHead,previousChest;
        float wind, previousYaw, yawLag;
        bool seeded;

        public void Bind(Transform headBone,Transform capeBone,Transform[] chain)
        {
            head=headBone;mantle=capeBone;springs=chain;
        }
        public void BindSurface(SurfacePoint[] back,SurfacePoint[] front)
        {
            mantleBack=back;plumeFront=front;
        }
        void OnEnable()
        {
            if(springs==null || springs.Length<5)return;
            march=GetComponent<IgrisMarch>();
            if(rest==null){
                rest=new Quaternion[springs.Length];
                for(int i=0;i<springs.Length;i++)rest[i]=springs[i].localRotation;
            }
            springOrigin=springs[0].localPosition;fallOrigin=springs[1].localPosition;
            if(mantleBack!=null && (backSamples==null || backSamples.Length!=mantleBack.Length))
                backSamples=new Vector3[mantleBack.Length];
            trailingOffset=0;seeded=false;
        }
        void OnDisable()
        {
            if(rest!=null)for(int i=0;i<rest.Length;i++)if(springs[i])springs[i].localRotation=rest[i];
            if(rest!=null && springs[0] && springs[1]){
                springs[0].localPosition=springOrigin;springs[1].localPosition=fallOrigin;
            }
            seeded=false;yawLag=0;crestRate=capeRate=crestBend=capeBend=Vector3.zero;
        }
        static Vector3 Turn(Quaternion before, Quaternion after, Quaternion inverse, float dt)
        {
            Quaternion q=after*Quaternion.Inverse(before);
            float sign=q.w<0?-1:1;
            return Vector3.ClampMagnitude(inverse*new Vector3(q.x,q.y,q.z)*(sign*2*Mathf.Rad2Deg/dt),360);
        }
        void LateUpdate()
        {
            if(rest==null || !head || !mantle || Time.deltaTime<=0)return;
            float dt=Mathf.Min(.05f,Time.deltaTime);
            springs[0].localPosition=springOrigin;springs[1].localPosition=fallOrigin;
            var at=transform.position;var delta=at-previousPosition;
            var heading=march?march.Heading:transform.rotation;
            poseToWorld=Matrix4x4.TRS(at,heading,transform.lossyScale);worldToPose=poseToWorld.inverse;
            if(!seeded || delta.sqrMagnitude>4 || Time.deltaTime>.15f){
                previousHead=head.rotation;previousChest=mantle.rotation;previousYaw=heading.eulerAngles.y;yawLag=0;delta=Vector3.zero;
                crestRate=capeRate=crestBend=capeBend=Vector3.zero;seeded=true;
            }
            var inverse=Quaternion.Inverse(heading);
            Vector3 speed=Vector3.ClampMagnitude(inverse*delta/dt,8);
            Vector3 drag=new Vector3(speed.z*2.5f,0,-speed.x*2.7f);
            var crestGoal=Vector3.ClampMagnitude(drag-Turn(previousHead,head.rotation,inverse,dt)*.080f,26);
            var capeGoal=Vector3.ClampMagnitude(drag*.80f-Turn(previousChest,mantle.rotation,inverse,dt)*.049f,18);
            crestBend=Vector3.SmoothDamp(crestBend,crestGoal,ref crestRate,.14f,220,dt);
            capeBend=Vector3.SmoothDamp(capeBend,capeGoal,ref capeRate,.23f,140,dt);
            wind=Mathf.Repeat(wind+dt*2.5f,Mathf.PI*2);
            float yaw=heading.eulerAngles.y;
            yawLag=Mathf.Clamp(yawLag*Mathf.Exp(-dt*4.2f)-Mathf.DeltaAngle(previousYaw,yaw),-36,36);
            previousYaw=yaw;
            for(int i=0;i<springs.Length;i++){
                bool plume=i<3 || i==5 || i==6;
                int link=i<3?i:i<5?i-3:2;
                float side=i==5 || i==7?-1:i>=6?1:0;
                Vector3 bend=(plume?crestBend:capeBend)*(.35f+.22f*link);
                bend.y+=yawLag*(.16f+.17f*link)*(plume?1:.77f);
                bend.x+=Mathf.Sin(wind-.72f*link+side*.9f)*(plume?2.3f:1.35f);
                bend.z+=Mathf.Cos(wind-.86f*link+side*.7f)*(plume?1.7f:.95f);
                springs[i].localRotation=rest[i]*Quaternion.Euler(bend);
            }
            // Keep hanging lengths behind the articulated torso. Do this on the
            // parent before its children so an upper-body attack cannot drag the tips forward.
            Hang(springs[3],new Vector3(0,-.60f,-.21f),33);
            KeepBehind(springs[3],new Vector3(0,-.60f,-.21f),-.34f);
            Hang(springs[4],new Vector3(0,-.65f,-.39f),40);
            KeepBehind(springs[4],new Vector3(0,-.65f,-.39f),-.45f);
            KeepBehind(springs[1],new Vector3(-.13f,-.40f,-.32f),-.47f);
            KeepBehind(springs[2],new Vector3(-.03f,-.54f,-.41f),-.65f);
            for(int i=5;i<springs.Length;i++){
                Hang(springs[i],new Vector3(0,-.53f,-.19f),i<7?46:40);
                KeepBehind(springs[i],new Vector3(0,-.53f,i<7?-.24f:-.20f),i<7?-.67f:-.38f);
            }
            SeparateLengths(dt);
            previousPosition=at;previousHead=head.rotation;previousChest=mantle.rotation;
        }
        void Hang(Transform joint,Vector3 tip,float limit)
        {
            var from=joint.TransformDirection(tip).normalized;
            var to=Vector3.RotateTowards(-transform.up,from,limit*Mathf.Deg2Rad,0);
            joint.rotation=Quaternion.FromToRotation(from,to)*joint.rotation;
        }
        void SeparateLengths(float dt)
        {
            if(mantleBack==null || plumeFront==null || mantleBack.Length==0)return;
            // Support plane slopes with the back of the mantle. Probe weights come from
            // the actual skinned surfaces; both the head turn and the cape pose enter this test.
            var inverse=worldToPose;
            for(int i=0;i<mantleBack.Length;i++)backSamples[i]=inverse.MultiplyPoint3x4(mantleBack[i].World());
            float required=0;
            foreach(var p in plumeFront){
                var point=inverse.MultiplyPoint3x4(p.World());float back=float.PositiveInfinity;
                foreach(var cloth in backSamples){
                    if(Mathf.Abs(point.x-cloth.x)>.39f || Mathf.Abs(point.y-cloth.y)>.35f)continue;
                    back=Mathf.Min(back,cloth.z+.32f*(point.y-cloth.y));
                }
                float depth=point.z-back+.050f;
                required=Mathf.Max(required,depth/Mathf.Max(.42f,p.fallWeight));
            }
            trailingOffset=Mathf.Max(required,Mathf.MoveTowards(trailingOffset,0,dt*.92f));
            springs[1].position-=poseToWorld.MultiplyVector(Vector3.forward*trailingOffset);
        }
        void KeepBehind(Transform joint,Vector3 tip,float back)
        {
            var world=joint.TransformPoint(tip);
            var local=worldToPose.MultiplyPoint3x4(world);
            if(local.z<=back)return;
            local.z=back;
            var from=world-joint.position;
            var to=poseToWorld.MultiplyPoint3x4(local)-joint.position;
            joint.rotation=Quaternion.FromToRotation(from,to)*joint.rotation;
        }
    }
}
