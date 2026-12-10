using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    public sealed class CourtKnight : MonoBehaviour
    {
        GameObject model;
        SkinnedMeshRenderer skin;
        AnimationClip[] clips;
        Transform head, pelvis, chest, swordArm, leftLeg, rightLeg, leftShin, rightShin, cape, plume, palm;
        MaterialPropertyBlock block;
        public Transform Grip {get;private set;}
        public Transform BladeTip {get;private set;}
        public Transform BladeHeel {get;private set;}
        public Transform Weapon {get;private set;}
        public bool Royal { get; private set; }
        public float Glow, Seat, Kneel, Fury, Fade, WatchYaw;
        CourtFootPlant leftPlant,rightPlant;
        CourtSwordplay swordplay;
        Renderer[] metal;
        public Vector3 Forward => transform.forward;
        public int Motion { get; private set; }
        public float TimeInMotion { get; private set; }
        float duration=1, stride, turn;
        float lastGlow=-1,lastFade=-1;bool lastShadow;
        Vector3 lastPos;
        static readonly int GlowId=Shader.PropertyToID("_Glow"), ShadowId=Shader.PropertyToID("_Shadow");
        bool shadow;
        int gesture;

        internal void Build(CourtCompany company, bool royal)
        {
            Royal=royal;block=new MaterialPropertyBlock();
            model=Instantiate(royal?company.crimson:company.iron,transform,false);
            foreach(var animator in model.GetComponentsInChildren<Animator>())animator.enabled=false;
            skin=model.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.sharedMesh=royal?company.crimsonMesh:company.ironMesh;
            skin.sharedMaterials=new[]{company.livery}; skin.shadowCastingMode=ShadowCastingMode.Off;
            skin.quality=SkinQuality.Bone2;
            clips=royal?company.crimsonClips:company.ironClips;
            Transform Bone(string key)=>System.Array.Find(skin.bones,b=>b.name==key);
            head=Bone("Head");pelvis=Bone(royal?"Pelvis":"Hips");chest=Bone("Chest");swordArm=Bone("UpperArm.R");
            leftLeg=Bone("Thigh.L");rightLeg=Bone("Thigh.R");leftShin=Bone("Shin.L");rightShin=Bone("Shin.R");
            cape=Bone("MantleFold");plume=Bone("CrestFall");palm=Bone("Hand.R");
            Grip=new GameObject("Palm grip").transform;
            Grip.SetPositionAndRotation(palm.position+palm.rotation*new Vector3(-.016f,.091f,-.031f),palm.rotation);
            Grip.SetParent(palm,true);
            var glove=new GameObject("Articulated knuckles");glove.transform.SetParent(Grip,false);
            glove.AddComponent<MeshFilter>().sharedMesh=royal?company.royalGlove:company.watchGlove;
            glove.AddComponent<MeshRenderer>().sharedMaterial=company.livery;
            if(royal){
                swordplay=new CourtSwordplay(transform,swordArm,Bone("Forearm.R"),palm,chest,Bone("UpperArm.L"));
                var weapon=Instantiate(company.oathblade,Grip,false);weapon.name="Gilded Oathblade";
                var blade=weapon.GetComponentInChildren<MeshFilter>();blade.sharedMesh=company.bladeMesh;
                var renderer=blade.GetComponent<MeshRenderer>();renderer.sharedMaterials=new[]{company.livery};renderer.shadowCastingMode=ShadowCastingMode.Off;
                weapon.transform.localScale=Vector3.one*1.12f;
                weapon.transform.localRotation=Quaternion.identity;
                weapon.transform.localPosition=Vector3.back*(.74f*1.12f);
                Weapon=weapon.transform;
                Transform Marker(string n,float z){var t=new GameObject(n).transform;t.SetParent(Weapon,false);t.localPosition=Vector3.forward*z;return t;}
                BladeTip=Marker("Blade point",-.92f);BladeHeel=Marker("Ricasso",.43f);
            }else{
                void Equip(Mesh mesh,Transform hand,Quaternion angle,Vector3 offset){
                    var item=new GameObject(mesh.name);item.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var r=item.AddComponent<MeshRenderer>();r.sharedMaterial=company.livery;r.shadowCastingMode=ShadowCastingMode.Off;
                    item.transform.SetPositionAndRotation(hand.position+offset,angle);item.transform.SetParent(hand,true);
                }
                Equip(company.halberd,Grip,Grip.rotation*Quaternion.FromToRotation(Vector3.up,Vector3.back),Vector3.zero);
                Equip(company.shield,Bone("Hand.L"),Quaternion.Euler(0,-18,4),new Vector3(-.075f,.10f,.12f));
            }
            metal=GetComponentsInChildren<Renderer>(true);
            leftPlant=new CourtFootPlant(leftLeg,leftShin,Bone("Foot.L"));rightPlant=new CourtFootPlant(rightLeg,rightShin,Bone("Foot.R"));
            lastPos=transform.position;
            Play(0);
        }
        public void Phantom(){shadow=true;Glow=.55f;}
        public void Play(int motion,float seconds=0,int style=0)
        {
            Motion=motion;TimeInMotion=0;gesture=style;
            duration=seconds>0?seconds:clips[motion].length;
        }
        void LateUpdate()
        {
            if(!model)return;
            float dt=Time.deltaTime;
            float travel=Vector3.Distance(lastPos,transform.position);lastPos=transform.position;
            float yaw=transform.eulerAngles.y;
            float yawStep=Mathf.Abs(Mathf.DeltaAngle(turn,yaw));turn=yaw;
            bool walking=(Motion==0 || Motion==1) && Seat<.01f && Kneel<.01f && travel>.0002f && travel<1.5f;
            if(walking)stride=Mathf.Repeat(stride+travel/(Royal?1.64f:1.34f),1);
            int key=walking?1:Motion;
            TimeInMotion+=dt;
            float t=(key<=1)?(walking?stride:Mathf.Repeat(TimeInMotion/duration,1)):Mathf.Clamp01(TimeInMotion/duration);
            var clip=clips[key];clip.SampleAnimation(model,t*clip.length);
            var side=transform.right;var up=transform.up;
            float bend=Seat+Kneel*.85f;
            if(bend>.001f){
                pelvis.position-=up*(Seat*.56f+Kneel*.49f)*transform.lossyScale.y;
                Tilt(leftLeg,side,-65*Seat-64*Kneel);Tilt(rightLeg,side,-65*Seat+20*Kneel);
                Tilt(leftShin,side,74*Seat+91*Kneel);Tilt(rightShin,side,72*Seat+96*Kneel);
                Tilt(chest,side,8*Seat+25*Kneel);Tilt(head,side,Seat*Mathf.Lerp(25,-4,Glow)+17*Kneel);Tilt(head,up,Seat*WatchYaw);
            }
            float arc=Mathf.Sin(Mathf.PI*t);
            if(gesture!=0)Tilt(head,side,-arc*8);
            swordplay?.Apply(gesture,t,Seat,Kneel);
            if(cape){float wave=Mathf.Sin(Time.time*(3+2*Fury));Tilt(cape,side,-4-4*wave-Fury*8);Tilt(plume,transform.forward,Mathf.Clamp(yawStep,0,12)+wave*(4+Fury*5));}
            leftPlant.Sample(stride,walking,Forward);rightPlant.Sample(Mathf.Repeat(stride+.5f,1),walking,Forward);
            if(Mathf.Approximately(Glow,lastGlow) && Mathf.Approximately(Fade,lastFade) && shadow==lastShadow)return;
            lastGlow=Glow;lastFade=Fade;lastShadow=shadow;
            block.SetFloat(GlowId,Glow);block.SetFloat(ShadowId,shadow?1:0);block.SetFloat("_Fade",Fade);
            foreach(var renderer in metal)renderer.SetPropertyBlock(block);
        }
        static void Tilt(Transform joint,Vector3 axis,float degrees){joint.rotation=Quaternion.AngleAxis(degrees,axis)*joint.rotation;}
    }
}

