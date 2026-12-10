using UnityEngine;
namespace BladeTrail
{
    public abstract class RigDriver : MonoBehaviour
    {
        public bool PotionHeld, ManaHeld, Hovering, HoveringBow;
        // The blue flask on the other hip. Called once, after Setup.
        public virtual void SetupMana(GameObject vial, Transform slot) {}
        // A ware on a counter, which a hand may hover over and take. It stands along its node's up,
        // length long, its middle lift above the node. A rig with hands reports the hover and the taking
        // by the key it was given; the walker clears Taken once it has dealt with it.
        public virtual void Offer(object key, Transform node, float length, float lift) {}
        [System.NonSerialized] public object Hovered, Taken;
        // Asked to read a scroll of return this frame. The walker clears it.
        [System.NonSerialized] public bool RecallRequest;
        // Set down somewhere else, looking the given way.
        public virtual void Place(Vector3 at, float facing) {}
        public virtual void ReturnMana() {}
        // The player's body, when there is one. Its hips carry the flasks.
        public TrailBody Body;
        // The ranger worn in the headset. The flasks stand in the cups on its belt.
        public TrailRanger Ranger;
        protected bool Hip(bool left, Transform slot)
        {
            if (!slot) return false;
            if (Ranger) { Ranger.Hold(left, slot); return true; }
            if (!Body) return false;
            Body.Hold(left, slot);
            return true;
        }
        protected bool ManaLeft;
        protected bool FlaskInHand(bool left) => (PotionHeld && PotionLeft==left) || (ManaHeld && ManaLeft==left);
        public static bool InCamp(Vector3 position) => Mathf.Abs(position.x)<22f && position.z>=-12f && position.z<17f;
        public bool Bow => HeldItem && HeldItem.job==JobId.Archer;
        public bool Pulling { get; protected set; }
        public Vector3 PullPoint { get; protected set; }
        // The archer's arrow, taken from the quiver on the back before every draw: the hand that holds
        // one (0 left, 1 right) or -1. A draw only starts with an arrow, so Pulling means one is on the
        // string. The walker says whether the quiver has any left. A hand that reaches into an empty
        // quiver, or takes the string without an arrow, raises a flag that the walker answers and clears.
        [System.NonSerialized] public int ArrowHand = -1;
        [System.NonSerialized] public bool ArrowsLeft = true, QuiverEmpty, NoArrow;
        // Where the mouth of the quiver on the back is and which way it opens, in world space, while the
        // walker can see the quiver. A rig that moves the hand by itself takes the arrow from there.
        [System.NonSerialized] public bool QuiverSeen;
        [System.NonSerialized] public Vector3 QuiverMouth, QuiverOut;
        public float Pace=1f;
        public bool Rooted;
        [System.NonSerialized] public int SkillRequest=-1;
        // The swordsman's shield: off the back and in a hand, which hand, that hand's trigger, and whether
        // it has been thrown and is not home yet (the walker says so).
        [System.NonSerialized] public bool ShieldOut, ShieldLeft=true, ShieldTrigger, ShieldFlying;
        // The sword hand's grip is squeezed: its strokes are skills, not cuts.
        [System.NonSerialized] public bool SwordStance;
        // Key 7 with empty hands asks to turn the developer's run on or off. The walker takes it and clears it.
        [System.NonSerialized] public bool DeveloperRequest;
        // Outside the rogue's practice room, skills belong to the trail, not to the smith's lab.
        protected internal bool CanRequestSkill => !Rooted && Host && Host.HasSkillLoadout && (!Lab || Host.Selected==JobId.Rogue);
        protected internal void RequestSkill(int slot)
        {
            // The rogue has three skills: the fourth input is refused before it can cost anything.
            if(Host && Host.Selected==JobId.Rogue && slot>=SkillControls.RogueSkills)return;
            if(slot>=0 && slot<WarriorRun.SkillCount && CanUseWeapon && CanRequestSkill)SkillRequest=slot;
        }
        public virtual Quaternion GripCorrection(bool left) => Quaternion.identity;
        public virtual float SkillCast(int skill) => 0f;
        // A blow felt through the view, 0..1. Only the desktop archer's view trembles; a headset is never shaken.
        public virtual void Shake(float amount) {}
        // The turn the rig adds to the view while it acts a cast out (the draw, the kick). Where the
        // player aims leaves it out, or the kick of the release would lift the shot it belongs to.
        public virtual Quaternion ViewTurn => Quaternion.identity;
        public virtual Quaternion BowInPalm(bool left) => Quaternion.identity;
        // How the sword lies in the hand, in the same way.
        public virtual Quaternion SwordInPalm(bool left) { return Quaternion.identity; }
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
        // Set while a job that carries nothing (the healer) is being played: no other job's equipment comes off the rack.
        [System.NonSerialized] public bool Barehanded;
        protected bool CanTake(JobEquipment item) => item && item.available && !Barehanded && (!Host || Host.CanEquip(item));
        protected bool PotionLeft=true;
        public JobHand? PotionHand => PotionHeld ? (PotionLeft ? JobHand.Left : JobHand.Right) :
            ManaHeld ? (ManaLeft ? JobHand.Left : JobHand.Right) : (JobHand?)null;
        public bool Held { get; private set; }
        int drawnDaggers;
        public bool WearsDaggers => Held && HeldItem && HeldItem.job==JobId.Rogue;
        public bool WeaponInHand(bool left) => WearsDaggers ? (drawnDaggers & (left?1:2))!=0 : Held && LeftHeld==left;
        public bool CanUseWeapon => Held && (!WearsDaggers || drawnDaggers!=0);
        internal bool ToggleDagger(bool left)
        {
            if(!WearsDaggers || FlaskInHand(left))return false;
            drawnDaggers^=left?1:2;
            (Host?.Active as RogueModule)?.ResetHand(left);
            return true;
        }
        public bool LeftHeld { get; private set; }
        public bool Charging { get; protected set; }
        public uint GripGeneration { get; private set; }
        public event System.Action<bool> GripChanged;
        public event System.Action InputCancelled;
        internal bool CancellingForFocusLoss { get; private set; }
        protected object gripOwner;
        protected bool waitForNeutral;

        protected uint Attach(object owner,bool left)
            => TryEquip(primary,owner,left);

        protected uint TryEquip(JobEquipment item,object owner,bool left)
        {
            if (owner==null || !CanTake(item) || FlaskInHand(left)) return 0;
            if (Held && item==HeldItem && LeftHeld==left && ReferenceEquals(owner,gripOwner)) return GripGeneration;
            if (Held && HeldItem==item) Detach(gripOwner,GripGeneration);
            else if (Held) ReturnRelic();
            if (Held)return 0;
            ++GripGeneration;
            gripOwner=owner; HeldItem=item; Held=true; LeftHeld=left;
            drawnDaggers=(FlaskInHand(true)?0:1)|(FlaskInHand(false)?0:2);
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
            Charging=false; Pulling=false; SkillRequest=-1; RecallRequest=false; waitForNeutral=true; ArrowHand=-1;
            InputCancelled?.Invoke();
        }
        protected void CancelInputForFocusLoss()
        {
            CancellingForFocusLoss=true;
            try { CancelInput(); }
            finally { CancellingForFocusLoss=false; }
        }
        public void Setup(Camera eye, Transform left, Transform right, GameObject relic,
            GameObject potion, Transform belt, Transform[] targets)
            => Setup(eye,left,right,relic,null,potion,belt,targets);
        public abstract void Setup(Camera eye, Transform left, Transform right, GameObject relic, GameObject bow,
            GameObject potion, Transform belt, Transform[] targets);
        public abstract void SetDestination(int index);
        public abstract void Buzz(bool left, float gain, float seconds);
        public abstract void ReturnPotion();
        public abstract void ReturnRelic();
        public System.Action<Vector2> OnDash;
        public System.Action OnRestart;
        protected void Dash(Vector2 stick) { OnDash?.Invoke(stick); }
        int lastRestartFrame=-1;
        protected void Restart()
        {
            if(lastRestartFrame==Time.frameCount)return;
            lastRestartFrame=Time.frameCount;
            OnRestart?.Invoke();
        }
    }
}
