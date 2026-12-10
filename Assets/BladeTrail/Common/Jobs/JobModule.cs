using System;
using UnityEngine;

namespace BladeTrail
{
    public enum JobId { None = 0, Swordsman = 1, Archer = 2, Mage = 3, Rogue = 4, Healer = 5 }
    public static class JobNames
    {
        public static bool Valid(JobId id) => id >= JobId.Swordsman && id <= JobId.Healer;
        public static string Label(this JobId id) => id == JobId.Swordsman ? "검사" : id == JobId.Archer ? "궁수" : id == JobId.Mage ? "마법사" : id == JobId.Rogue ? "도적" : id == JobId.Healer ? "힐러" : "미선택";
    }
    public sealed class JobContext
    {
        public ICombatSink Combat { get; internal set; }
        internal RigDriver Rig;
        internal TrailRanger WornTorso;
        public Action<System.Collections.Generic.List<ICombatTarget>> CollectEnemies;
        public Func<JobMode> Mode;
        public Func<float, ICombatTarget> Aim;
        internal Func<float, ICombatTarget> AimForStatus;
        public Action<float, System.Collections.Generic.List<ICombatTarget>> CollectFront;
        public Func<ICombatTarget, ICombatTarget> NearbyFragment;
        public Action<string, float> Notify;
        public Action<string, Vector3> Effect;
        public Action<string> Sound;
        public Action<bool> ConcealmentChanged;
        public Func<Renderer[]> HandRenderers;
        public Action<float,float> Haptic;
    }

    public interface IJobModule
    {
        JobId Id { get; }
        bool CombatReady { get; }
        string Hint { get; }
        void Initialize(JobContext context);
        void Equip(JobEquipment item, JobHand hand, uint generation);
        void Unequip();
        void Input(JobButton button, bool pressed);
        void Tick(JobFrame frame);
        void Cancel();
        void OnCombatResult(CombatResult result);
        void ResetState();
        void Shutdown();
    }
    // Optional HUD copy. Modules that only supply Hint remain compatible.
    public interface IJobHudHints
    {
        string Controls(bool xr);
        string AttackPrompt(bool xr);
        string DefensePrompt(bool xr);
    }
    public interface IJobMovement
    {
        float MovementMultiplier { get; }
    }
    public interface IJobDefense
    {
        bool Guarding { get; }
        bool Perfect { get; }
        float GuardStarted { get; }
    }
    // A job that can stop a hunt foe's blow or charm as it reaches the player (the mage's barrier).
    // TrailWalker asks before the hit is applied; true cancels that hit. Jobs without it are unchanged.
    public interface IJobWard
    {
        bool Wards(FieldSlime attacker);
    }
    public interface IJobImpactListener
    {
        void OnPlayerImpact(WarriorRun.Outcome outcome,int remainingHealth);
    }
    public abstract class JobModule : MonoBehaviour, IJobModule
    {
        protected JobContext Context { get; private set; }
        public abstract JobId Id { get; }
        public virtual bool CombatReady => false;
        public virtual string Hint => CombatReady ? Id.Label() : Id.Label()+" · 전투 준비 중";
        public virtual void Initialize(JobContext context) { Context=context; }
        public virtual void Equip(JobEquipment item, JobHand hand, uint generation) {}
        public virtual void Unequip() {}
        public virtual void Input(JobButton button, bool pressed) {}
        public virtual void Tick(JobFrame frame) {}
        public virtual void Cancel() {}
        public virtual void OnCombatResult(CombatResult result) {}
        public virtual void ResetState() {}
        public virtual void Shutdown() { Context=null; }
    }
}
