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
        public bool Held { get; private set; }
        public bool LeftHeld { get; private set; }
        // Which weapon the grip belongs to. It keeps its value after a release.
        public bool Bow { get; private set; }
        public bool Charging { get; protected set; }
        // The free hand holds the bowstring at PullPoint, in world space.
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
        // Walking speed multiplier of the chosen class.
        public float Pace = 1f;
        // Both stay open until a class is chosen. After that only its own weapon can be taken.
        public bool AllowSword = true, AllowBow = true;
        public bool Choosing => AllowSword && AllowBow;
        // No walking, dashing or teleporting: set until a class has been chosen.
        public bool Rooted;
        // The skill asked for this frame, 0 to 2, or -1. The walker takes it and clears it.
        [System.NonSerialized] public int SkillRequest = -1;
        // Key 7 on the class choice asks to turn the developer's run on or off. The walker takes it and clears it.
        [System.NonSerialized] public bool DeveloperRequest;
        // A skill has been cast. A rig that acts it out returns how long until the moment of release,
        // and the skill is let go then; 0 lets it go at once.
        public virtual float SkillCast(int skill) { return 0; }
        // A blow felt through the view, 0..1. Only the desktop archer's view trembles; a headset is never shaken.
        public virtual void Shake(float amount) {}
        // The turn the rig adds to the view while it acts a cast out (the draw, the kick). Where the
        // player aims leaves it out, or the kick of the release would lift the shot it belongs to.
        public virtual Quaternion ViewTurn => Quaternion.identity;
        // How the bow is turned in the palm of the hand that holds it, for a rig whose hands carry the
        // bow. The desktop sets the hand from the bow instead.
        public virtual Quaternion BowInPalm(bool left) { return Quaternion.identity; }
        // How the sword lies in the hand, in the same way.
        public virtual Quaternion SwordInPalm(bool left) { return Quaternion.identity; }
        public uint GripGeneration { get; private set; }
        public event System.Action<bool> GripChanged;
        public event System.Action InputCancelled;
        protected object gripOwner;
        protected bool waitForNeutral;

        protected uint Attach(object owner,bool left,bool bow=false)
        {
            if (owner==null) return 0;
            if (Held && ReferenceEquals(owner,gripOwner) && bow==Bow) return GripGeneration;
            if (Held) Detach(gripOwner,GripGeneration);
            ++GripGeneration;
            gripOwner=owner; Held=true; LeftHeld=left; Bow=bow;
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
            Charging=false; Pulling=false; waitForNeutral=true; ArrowHand=-1;
            InputCancelled?.Invoke();
        }
        public abstract void Setup(Camera eye, Transform left, Transform right, GameObject relic, GameObject bow,
            GameObject potion, Transform belt, Transform[] targets);
        public abstract void SetDestination(int index);
        public abstract void Buzz(bool left, float gain, float seconds);
        public abstract void ReturnPotion();
        public abstract void ReturnRelic();
        // The stick at the moment of the press: x strafes, y is forward.
        public System.Action<Vector2> OnDash;
        public System.Action OnRestart;
        protected void Dash(Vector2 stick) { OnDash?.Invoke(stick); }
        protected void Restart() { OnRestart?.Invoke(); }
    }
}
