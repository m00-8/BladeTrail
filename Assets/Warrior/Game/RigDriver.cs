using UnityEngine;
namespace BladeTrail
{
    public abstract class RigDriver : MonoBehaviour
    {
        public bool PotionHeld, Hovering;
        public bool Held { get; private set; }
        public bool LeftHeld { get; private set; }
        public bool Charging { get; protected set; }
        public uint GripGeneration { get; private set; }
        public event System.Action<bool> GripChanged;
        public event System.Action InputCancelled;
        protected object gripOwner;
        protected bool waitForNeutral;

        protected uint Attach(object owner,bool left)
        {
            if (owner==null) return 0;
            if (Held && ReferenceEquals(owner,gripOwner)) return GripGeneration;
            if (Held) Detach(gripOwner,GripGeneration);
            ++GripGeneration;
            gripOwner=owner; Held=true; LeftHeld=left;
            CancelInput();
            GripChanged?.Invoke(true);
            return GripGeneration;
        }

        protected bool Detach(object owner,uint generation)
        {
            if (!Held || generation!=GripGeneration || !ReferenceEquals(owner,gripOwner)) return false;
            Held=false; LeftHeld=false; gripOwner=null;
            CancelInput();
            GripChanged?.Invoke(false);
            return true;
        }

        public virtual void CancelInput()
        {
            Charging=false; waitForNeutral=true;
            InputCancelled?.Invoke();
        }
        public abstract void Setup(Camera eye, Transform left, Transform right, GameObject relic,
            GameObject potion, Transform belt, Transform[] targets);
        public abstract void SetDestination(int index);
        public abstract void Buzz(bool left, float gain, float seconds);
        public abstract void ReturnPotion();
        public abstract void ReturnRelic();
        public System.Action<int> OnDash;
        public System.Action OnRestart;
        protected void Dash(int sign) { OnDash?.Invoke(sign); }
        protected void Restart() { OnRestart?.Invoke(); }
    }
}
