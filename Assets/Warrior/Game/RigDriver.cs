using UnityEngine;
namespace BladeTrail
{
    public abstract class RigDriver : MonoBehaviour
    {
        public bool PotionHeld, Hovering;
        public JobHost Host { get; internal set; }
        public bool Lab { get; internal set; }
        protected float MovementMultiplier => Host && Host.Active is IJobMovement movement ? movement.MovementMultiplier : 1f;
        protected Vector3 MoveOnGround(Vector3 start,Vector3 delta)
        {
            if(!Lab)return ValleyWalk.Move(start,delta);
            return new Vector3(Mathf.Clamp(start.x+delta.x,-5.5f,5.5f),start.y,Mathf.Clamp(start.z+delta.z,-5.5f,5.5f));
        }
        public JobEquipment HeldItem { get; private set; }
        public JobEquipment HoverItem { get; protected set; }
        protected JobEquipment primary;
        public event System.Action<JobButton,bool> ButtonChanged;
        protected void Button(JobButton button,bool pressed) => ButtonChanged?.Invoke(button,pressed);
        public virtual bool Tracks(XRNodeHint node) => true;
        public enum XRNodeHint { Head, Left, Right }
        protected bool CanTake(JobEquipment item) => item && item.available && (!Host || Host.CanEquip(item));
        protected bool PotionLeft=true;
        public JobHand? PotionHand => PotionHeld ? (PotionLeft ? JobHand.Left : JobHand.Right) : (JobHand?)null;
        public bool Held { get; private set; }
        public bool LeftHeld { get; private set; }
        public bool Charging { get; protected set; }
        public uint GripGeneration { get; private set; }
        public event System.Action<bool> GripChanged;
        public event System.Action InputCancelled;
        protected object gripOwner;
        protected bool waitForNeutral;

        protected uint Attach(object owner,bool left)
            => TryEquip(primary,owner,left);

        protected uint TryEquip(JobEquipment item,object owner,bool left)
        {
            if (owner==null || !CanTake(item) || PotionHeld && PotionLeft==left) return 0;
            if (Held && item==HeldItem && LeftHeld==left && ReferenceEquals(owner,gripOwner)) return GripGeneration;
            if (Held && HeldItem==item) Detach(gripOwner,GripGeneration);
            else if (Held) ReturnRelic();
            if (Held)return 0;
            ++GripGeneration;
            gripOwner=owner; HeldItem=item; Held=true; LeftHeld=left;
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
            HeldItem=null;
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
        int lastRestartFrame=-1;
        protected void Restart()
        {
            if(lastRestartFrame==Time.frameCount)return;
            lastRestartFrame=Time.frameCount;
            OnRestart?.Invoke();
        }
    }
}
