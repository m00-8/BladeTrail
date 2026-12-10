using UnityEngine;

namespace BladeTrail
{
    internal sealed class RogueDouble
    {
        readonly RogueInk ink;
        readonly Transform root;
        readonly RogueDoublePose pose;
        readonly SkinnedMeshRenderer regalia;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        readonly RogueSpiritWake wake;
        readonly Material steel;
        static readonly int Phase=Shader.PropertyToID("_Phase"),Pulse=Shader.PropertyToID("_Pulse");
        static readonly int Anchor=Shader.PropertyToID("_SpiritOrigin"),Release=Shader.PropertyToID("_Release");
        Vector3 velocity,target;
        Quaternion cutFacing;
        float nextMist,summoned,vanished,struck=-10;
        bool leaving,crossing,leftLead,disposed;
        internal Vector3 Foot=>root.position;
        internal Vector3 Origin=>Foot+Vector3.up*1.10f;
        internal Vector3 Forward=>root.forward;
        internal bool Visible=>!disposed && root && root.gameObject.activeSelf;

        public RogueDouble(RogueEffects owner,RogueInk ink)
        {
            this.ink=ink;
            // This prefab contains only a skinned renderer, its bones, and an imprint mesh.
            root=Object.Instantiate(Resources.Load<GameObject>("ShadowAssassin/AbyssRevenant")).transform;
            root.name="Nightthorn • shadow double";
            regalia=root.GetComponent<SkinnedMeshRenderer>();steel=owner.CreateSpiritSteel();
            pose=new RogueDoublePose(root,owner,steel);
            var vapor=Resources.Load<Texture2D>("ShadowAssassin/SpiritFlow");
            block.SetTexture("_Vapor",vapor);
            wake=new RogueSpiritWake(root,regalia.bones,vapor);
            Hide();
        }
        public void Follow(Vector3 eye,Vector3 forward,float floor)
        {
            if(disposed || !root || (Visible && !leaving))return;
            forward=Vector3.ProjectOnPlane(forward,Vector3.up);
            var facing=forward.sqrMagnitude>.001f?Quaternion.LookRotation(forward):Quaternion.identity;
            var at=eye+facing*new Vector3(-.94f,0,1.92f);at.y=floor+.025f;
            root.SetPositionAndRotation(at,facing);root.gameObject.SetActive(true);
            summoned=Time.time;nextMist=summoned;struck=-10;leaving=false;velocity=Vector3.zero;
            wake.Reset(at);pose.Ground();ink.SpiritBreath(at,facing,false);
        }
        internal void Pursue(Vector3 at,Vector3 look,float dt)
        {
            if(dt<=0)return;
            var delta=at-Foot;float distance=delta.magnitude;
            if(distance>12){
                root.position=at;velocity=Vector3.zero;pose.Ground();wake.Reset(at);
            }else{
                var desired=delta.normalized*Mathf.Min(6.2f,Mathf.Sqrt(42f*distance));
                velocity=Vector3.MoveTowards(velocity,desired,dt*25f);
                var travel=velocity*dt;
                if(distance<.008f || (travel.sqrMagnitude>=delta.sqrMagnitude && Vector3.Dot(travel,delta)>0)){
                    root.position=at;velocity=Vector3.zero;
                }else root.position+=travel;
            }
            var heading=Vector3.ProjectOnPlane(look-Foot,Vector3.up);
            if(heading.sqrMagnitude>.002f)
                root.rotation=Quaternion.RotateTowards(root.rotation,Quaternion.LookRotation(heading),dt*520);
        }
        public void BeginStrike(bool cross,Vector3 aimPoint,Quaternion facingAtCast)
        {
            if(!Visible || leaving)return;
            crossing=cross;leftLead=!leftLead;target=aimPoint;struck=Time.time;
            cutFacing=cross?facingAtCast:root.rotation;
        }
        public void Leave()
        {
            if(!Visible || leaving)return;
            vanished=Time.time;leaving=true;struck=-10;velocity=Vector3.zero;
            ink.SpiritBreath(Foot,root.rotation,true);
        }
        public void Draw(float now)
        {
            if(!Visible)return;
            float phase=leaving?1-Mathf.Clamp01((now-vanished)/.48f):Mathf.Clamp01((now-summoned)/.46f);
            if(leaving && phase<=0){Hide();return;}
            float age=now-struck;
            ink.GroundShadow(Foot,root.rotation,phase);
            pose.Animate(now,Time.deltaTime,velocity,age,crossing,leftLead,target);
            float charge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.015f,.095f,age))*
                         (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.10f,.33f,age)));
            block.SetFloat(Phase,phase);block.SetFloat(Pulse,charge);block.SetFloat(Release,leaving?1:0);
            block.SetVector(Anchor,Foot);regalia.SetPropertyBlock(block);
            steel.SetFloat(Phase,phase);steel.SetFloat(Pulse,charge);
            if(age<.31f){
                float reach=Mathf.InverseLerp(.035f,.15f,age),tail=Mathf.InverseLerp(.15f,.31f,age);
                var center=Origin+cutFacing*Vector3.forward*.48f;
                ink.Crescent(center,cutFacing,leftLead?-1:1,reach,tail,.49f,.78f*(1-tail));
                if(crossing)ink.Crescent(center,cutFacing,leftLead?1:-1,reach,tail,.49f,.78f*(1-tail));
            }
            wake.Draw(now,!leaving && phase>.85f,velocity);
            ink.SpiritStreams(Foot,root.rotation,velocity,phase,leaving,now-summoned);
            if(now>=nextMist && !leaving && phase>.7f){
                float curl=Mathf.Sin(now*3.4f);
                var hem=Foot+root.rotation*new Vector3(.15f+.14f*curl,.16f+.08f*curl,-.23f);
                ink.HemSmoke(hem,root.right*.15f-root.forward*.14f-velocity*.065f);
                nextMist=now+.17f;
            }
        }
        public void Hide(){wake.Clear();if(!disposed && root)root.gameObject.SetActive(false);leaving=false;struck=-10;}
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            wake.Dispose();
            if(steel)Object.Destroy(steel);
            if(root)Object.Destroy(root.gameObject);
        }
    }
}
