using UnityEngine;
namespace BladeTrail
{
    public sealed class GuardianTarget : MonoBehaviour,ICombatReceiver
    {
        WarriorRun run;
        bool hasHitboxes;

        public void Bind(WarriorRun session)
        {
            run=session;
            if(hasHitboxes)return;
            hasHitboxes=true;

            // One kinematic body receives trigger contacts without pushing the rig or
            // driving the animated visual. Rays can resolve the receiver on its parent.
            var body=GetComponent<Rigidbody>();
            if(!body)body=gameObject.AddComponent<Rigidbody>();
            body.isKinematic=true;
            body.useGravity=false;
            var bones=GetComponentsInChildren<Transform>(true);
            Transform Bone(string name)=>System.Array.Find(bones,t=>t.name==name);
            var pelvis=Bone("Pelvis");
            var chest=Bone("Chest");
            var head=Bone("Head");
            if(!pelvis || !chest || !head)
            {
                AddVolume(transform,1f,1.95f,.32f);
                return;
            }
            AddVolume(pelvis,-.32f,1.25f,.27f);
            AddVolume(chest,.01f,.78f,.32f);
            AddVolume(head,.07f,.42f,.20f);
        }

        void AddVolume(Transform bone,float verticalOffset,float height,float radius)
        {
            var volume=new GameObject("Hitbox "+bone.name).transform;
            volume.gameObject.layer=gameObject.layer;
            volume.SetPositionAndRotation(bone.position+transform.up*verticalOffset,transform.rotation);
            volume.SetParent(bone,true);
            var capsule=volume.gameObject.AddComponent<CapsuleCollider>();
            capsule.isTrigger=true;
            capsule.height=height;
            capsule.radius=radius;
        }
        public Transform Location=>transform;
        public int Generation=>1;
        public int Health=>run?.Life??0;
        public bool Vulnerable=>run!=null && run.Area==WarriorRun.Zone.Guardian && run.Exposed;
        internal bool TakePeriodicDamage(int amount)=>run!=null && run.ApplyGuardianDamage(amount);
        internal bool TakeSkillDamage(int amount)=>run!=null && run.Blast(amount)>0;
        public bool TakeDamage(int amount)=>Vulnerable && run.DamageGuardian(amount);
    }
}
