#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace BladeTrail
{
    public sealed class LabTarget : MonoBehaviour,ICombatReceiver
    {
        [Min(1)] public int maximum=100;
        public int Generation {get;private set;}
        public int Health {get;private set;}
        public Transform Location=>transform;
        public bool Vulnerable=>Health>0;
        public void Restore(){Generation++;Health=Mathf.Max(1,maximum);}
        public bool TakeDamage(int amount)
        {
            if(!Vulnerable || amount<=0)return false;
            Health=Mathf.Max(0,Health-amount);return true;
        }
    }
}
#endif
