using UnityEngine;
namespace BladeTrail
{
    public sealed class GuardianTarget : MonoBehaviour,ICombatReceiver
    {
        WarriorRun run;
        bool hasHitboxes;
        int guardHealth;
        public Transform Skull {get;private set;}
        public bool IsGuard { get; private set; }
        public int Maximum=>IsGuard?350:WarriorRun.IgrisHealth;
        public event System.Action<GuardianTarget> Wounded;
        public void BindGuard(WarriorRun session){IsGuard=true;guardHealth=350;Bind(session);}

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
            var pelvis=Bone("Pelvis") ?? Bone("Hips");
            var chest=Bone("Chest");
            var head=Skull=Bone("Head");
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
        public int Health=>IsGuard?guardHealth:run?.Life??0;
        public bool Vulnerable=>run!=null && run.Area==WarriorRun.Zone.Guardian && (IsGuard?guardHealth>0:run.Exposed);
        internal bool TakePeriodicDamage(int amount)=>IsGuard?TakeDamage(amount):Vulnerable && run.ApplyGuardianDamage(amount);
        internal bool TakeSkillDamage(int amount)=>IsGuard?TakeDamage(amount):Vulnerable && run.Blast(amount)>0;
        public bool TakeDamage(int amount)
        {
            if(!Vulnerable || amount<=0)return false;
            if(!IsGuard)return run.DamageGuardian(amount);
            guardHealth=Mathf.Max(0,guardHealth-amount);
            if(guardHealth==0)run.CountCourtGuard();
            Wounded?.Invoke(this);return true;
        }
    }
}
