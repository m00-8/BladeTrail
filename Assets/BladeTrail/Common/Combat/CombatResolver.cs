using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    public interface ICombatTarget
    {
        int Generation { get; }
        int Health { get; }
        bool Vulnerable { get; }
        Transform Location { get; }
    }
    internal interface ICombatReceiver : ICombatTarget
    {
        bool TakeDamage(int amount);
    }

    // Keep the action and the captured target generation with a queued hit or projectile.
    public sealed class CombatAction : IDisposable
    {
        internal readonly CombatResolver Owner;
        internal readonly JobModule Source;
        public readonly string EquipmentId;
        public readonly uint GripGeneration;
        public readonly ulong Id, Scope;
        internal readonly HashSet<(ICombatTarget,int)> Hits = new HashSet<(ICombatTarget,int)>();
        internal bool Closed;
        internal CombatAction(CombatResolver owner, JobModule source, string item, uint grip, ulong id, ulong scope)
        { Owner=owner; Source=source; EquipmentId=item; GripGeneration=grip; Id=id; Scope=scope; }
        public void Dispose() { Closed=true; Hits.Clear(); }
    }
    public enum DamageOrigin { Default, Rogue, Shadow }
    public readonly struct HitRequest
    {
        public readonly CombatAction Action;
        public readonly ICombatTarget Target;
        public readonly int Generation, Damage;
        public readonly bool IsSkill;
        public readonly DamageOrigin Origin;
        public HitRequest(CombatAction action,ICombatTarget target,int damage,bool isSkill=false,DamageOrigin origin=DamageOrigin.Default)
        { Action=action; Target=target; Generation=target?.Generation ?? -1; Damage=damage; IsSkill=isSkill; Origin=origin; }
    }
    public readonly struct CombatResult
    {
        public readonly bool Applied, Killed;
        public readonly int Damage, Remaining;
        public readonly DamageOrigin Origin;
        public CombatResult(int damage,int remaining,DamageOrigin origin=DamageOrigin.Default) { Origin=origin; Applied=true; Killed=remaining==0; Damage=damage; Remaining=remaining; }
    }
    // A living receiver can only be bound while its originating hit is still open.
    // Each due time is consumed once, including when several fall in one frame.
    public sealed class PeriodicDamage
    {
        internal readonly CombatAction Origin;
        internal readonly ICombatTarget Target;
        internal readonly int Generation;
        internal readonly DamageOrigin NumberOrigin;
        readonly int baseAmount;
        public int Stacks {get; private set;} = 1;
        internal int Amount => baseAmount*Stacks;
        internal readonly double Interval;
        internal double Next;
        public double End {get; private set;}
        internal PeriodicDamage(HitRequest hit,int amount,double now,double duration,double interval)
        {
            Origin=hit.Action; NumberOrigin=hit.Origin; Target=hit.Target; Generation=hit.Generation; baseAmount=amount;
            Interval=interval; Next=now+interval; End=now+duration;
        }
        public void Renew(double now,double duration){End=now+duration;}
        public void AddStack(double now,double duration,int limit)
        {
            Stacks=Math.Min(Stacks+1,limit);
            Renew(now,duration);
        }
        // Consume all ticks up to and including this boundary before dropping one stack.
        // Advance from the scheduled boundary so slow frames never extend the effect.
        public bool Decay(double now,double duration)
        {
            if(Stacks<=0 || now<End || Due(now))return false;
            if(--Stacks>0)End+=duration;
            return true;
        }
        public bool Due(double now)=>Stacks>0 && Next<=now+1e-8 && Next<=End+1e-8;
    }
    public interface IPeriodicCombatSink
    {
        PeriodicDamage Bind(HitRequest hit,int amount,double now,double duration,double interval);
        CombatResult Tick(PeriodicDamage effect,double now);
    }
    public interface ICombatSink
    {
        CombatAction Begin(JobModule source);
        CombatResult Hit(HitRequest request);
    }
    public sealed class CombatResolver : ICombatSink, IPeriodicCombatSink
    {
        readonly JobHost host;
        readonly Func<ICombatTarget,bool> accepts;
        ulong scope,sequence;
        // MountainPass supplies progression and floating numbers. Labs keep raw damage.
        internal Func<int,int> ScaleDirect;
        internal Action<ICombatTarget,CombatResult> DamageApplied;
        public CombatResolver(JobHost host,Func<ICombatTarget,bool> accepts) { this.host=host; this.accepts=accepts; }
        public void Invalidate() { ++scope; }
        public CombatAction Begin(JobModule source) =>
            host && host.Combat==this && source && source == host.Active && host.Ready && host.Item
                ? new CombatAction(this,source,host.Item.equipmentId,host.Rig.GripGeneration,++sequence,scope) : null;
        bool Valid(CombatAction a,ICombatTarget t,int generation) =>
            a!=null && a.Owner==this && a.Scope==scope && host && host.Combat==this && host.Ready && a.Source==host.Active &&
            host.Item && a.GripGeneration==host.Rig.GripGeneration && a.EquipmentId==host.Item.equipmentId &&
            t is Component component && component && component.gameObject.activeInHierarchy && accepts(t) && t.Generation==generation && t.Health>0;

        public PeriodicDamage Bind(HitRequest hit,int amount,double now,double duration,double interval)
        {
            var a=hit.Action;
            if(!Valid(a,hit.Target,hit.Generation) || a.Closed || !a.Hits.Contains((hit.Target,hit.Generation)) ||
                amount<=0 || duration<=0 || interval<=0)return null;
            return new PeriodicDamage(hit,amount,now,duration,interval);
        }

        public CombatResult Tick(PeriodicDamage effect,double now)
        {
            if(effect==null || !effect.Due(now) || !Valid(effect.Origin,effect.Target,effect.Generation))return default;
            effect.Next+=effect.Interval;
            var t=effect.Target;
            int before=t.Health;
            bool applied=t is GuardianTarget guardian ? guardian.TakePeriodicDamage(effect.Amount) :
                t.Vulnerable && t is ICombatReceiver receiver && receiver.TakeDamage(effect.Amount);
            if(!applied)return default;
            var result=new CombatResult(before-t.Health,t.Health,effect.NumberOrigin);
            effect.Origin.Source.OnCombatResult(result);
            DamageApplied?.Invoke(t,result);
            return result;
        }

        public CombatResult Hit(HitRequest request)
        {
            var a=request.Action; var t=request.Target;
            var skillTarget=request.IsSkill?t as GuardianTarget:null;
            if(!Valid(a,t,request.Generation) || a.Closed || (!skillTarget && !t.Vulnerable) || request.Damage<=0 ||
                !a.Hits.Add((t,request.Generation))) return default;
            int before=t.Health;
            int damage=ScaleDirect?.Invoke(request.Damage) ?? request.Damage;
            bool applied=skillTarget ? skillTarget.TakeSkillDamage(damage) :
                t is ICombatReceiver receiver && receiver.TakeDamage(damage);
            if(!applied)
            {
                a.Hits.Remove((t,request.Generation));
                return default;
            }
            var result=new CombatResult(before-t.Health,t.Health,request.Origin);
            a.Source.OnCombatResult(result);
            DamageApplied?.Invoke(t,result);
            return result;
        }
    }
}
