using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    public sealed class RogueModule : JobModule, IJobMovement, IJobHudHints
    {
        [Header("그림자 단검")]
        [Min(1)] public int damage = 12;
        [Min(.01f)] public float attackInterval = .30f;
        [Min(.1f)] public float reach = 3.4f;
        [Header("맹독")]
        [Min(1)] public int hitsRequired = 3;
        [Min(.01f)] public float poisonDuration = 5f, poisonInterval = 1f;
        [Min(1)] public int poisonDamage = 4;
        [Header("은신")]
        [Min(.01f)] public float stealthDuration = 4f, cooldown = 10f;
        [Min(0)] public float speedBonus = .4f;

        sealed class Exposure
        {
            public ICombatTarget target;
            public int generation, hits;
            public PeriodicDamage poison;
            public Transform aura;
        }

        readonly List<Exposure> exposures = new List<Exposure>(8);
        RogueEffects effects;
        Renderer[] hands;
        double nextAttack, revealedAt, readyAt;
        bool hidden;
        public bool Concealed => hidden;
        public float MovementMultiplier => hidden ? 1f + speedBonus : 1f;
        public override JobId Id => JobId.Rogue;
        public override bool CombatReady => true;
        static double Now => Time.timeAsDouble;
        int shownSeconds=-1, shownHits;
        bool shownHidden;
        string status, pcControls, xrControls;
        public override string Hint
        {
            get { RefreshStatus();return status; }
        }
        void RefreshStatus()
        {
            int seconds=Mathf.Max(0,Mathf.CeilToInt((float)((hidden?revealedAt:readyAt)-Now)));
            if(status!=null && seconds==shownSeconds && shownHidden==hidden && shownHits==hitsRequired)return;
            shownSeconds=seconds;shownHidden=hidden;shownHits=hitsRequired;
            status="맹독 "+hitsRequired+"회 적중 · "+StealthStatus();
            pcControls="좌클릭 단검 · 우클릭 은신  |  "+status;
            xrControls="주손 단검 · 반대 손 은신  |  "+status;
        }
        string StealthStatus()
        {
            if(hidden)return "은신 "+Mathf.Max(0,Mathf.CeilToInt((float)(revealedAt-Now)))+"초";
            int wait=Mathf.CeilToInt((float)(readyAt-Now));
            return wait>0 ? "은신 대기 "+wait+"초" : "은신 가능";
        }
        public string Controls(bool xr){RefreshStatus();return xr?xrControls:pcControls;}
        public string AttackPrompt(bool xr) => xr?"주손 트리거로 찌르기":"좌클릭으로 찌르기";
        public string DefensePrompt(bool xr) => (xr?"반대 손 트리거":"우클릭")+" 은신 · "+StealthStatus();

        public override void Equip(JobEquipment item,JobHand hand,uint generation)
        {
            effects=item.GetComponent<RogueEffects>();
            hands=hands??Context.HandRenderers?.Invoke();
        }
        public override void Input(JobButton button,bool pressed)
        {
            if(!pressed)return;
            double now=Now;
            if(button==JobButton.Auxiliary)
            {
                if(hidden || now<readyAt)return;
                hidden=true;
                revealedAt=now+stealthDuration;
                readyAt=now+cooldown;
                Context.ConcealmentChanged?.Invoke(true);
                effects?.Shadow(true,hands);
                return;
            }
            if(now<nextAttack)return;
            Reveal();
            nextAttack=now+attackInterval;
            effects?.Slash();
            AdvancePoison(now);
            var target=Context.Aim?.Invoke(reach);
            if(target==null)return;
            using(var action=Context.Combat.Begin(this))
            {
                var hit=new HitRequest(action,target,damage);
                var result=Context.Combat.Hit(hit);
                if(!result.Applied)return;
                Context.Haptic?.Invoke(.35f,.05f);
                effects?.Impact(target.Location.position+Vector3.up*.65f);
                if(result.Killed || hit.Generation!=target.Generation)return;
                var state=Find(target,hit.Generation);
                if(++state.hits<Mathf.Max(1,hitsRequired))return;
                state.hits=0;
                if(state.poison==null)
                    state.poison=(Context.Combat as IPeriodicCombatSink)?.Bind(hit,poisonDamage,now,poisonDuration,poisonInterval);
                else state.poison.Renew(now,poisonDuration);
                if(state.poison!=null && effects)
                {
                    if(!state.aura)state.aura=effects.Aura(target.Location);
                    effects.Pulse(state.aura);
                }
            }
        }
        Exposure Find(ICombatTarget target,int generation)
        {
            foreach(var state in exposures)
                if(ReferenceEquals(state.target,target) && state.generation==generation)return state;
            var added=new Exposure{target=target,generation=generation};
            exposures.Add(added);
            return added;
        }
        void Reveal()
        {
            if(!hidden)return;
            hidden=false;
            Context?.ConcealmentChanged?.Invoke(false);
            effects?.Shadow(false,hands);
        }
        public override void Tick(JobFrame frame)
        {
            if(hidden && (!frame.HeadTracked || !frame.PalmTracked || Now>=revealedAt))Reveal();
            AdvancePoison(Now);
        }
        void AdvancePoison(double now)
        {
            var sink=Context.Combat as IPeriodicCombatSink;
            for(int i=exposures.Count-1;i>=0;i--)
            {
                // A lethal tick may synchronously end the field and clear this list.
                if(i>=exposures.Count)continue;
                var state=exposures[i];
                var target=state.target;
                bool alive=target is Component receiver && receiver && receiver.gameObject.activeInHierarchy && target.Generation==state.generation && target.Health>0;
                var poison=state.poison;
                if(alive && poison!=null)
                {
                    while(poison.Due(now))
                    {
                        var result=sink.Tick(poison,now);
                        if(!result.Applied || result.Killed){alive=false;break;}
                        if(effects && state.aura)effects.Pulse(state.aura);
                    }
                    if(now>=poison.End || !alive)
                    {
                        state.poison=null;
                        ReleaseAura(state);
                    }
                }
                if(!alive || state.poison==null && state.hits==0)
                {
                    ReleaseAura(state);
                    exposures.Remove(state);
                }
            }
        }
        void ReleaseAura(Exposure state)
        {
            if(state.aura && effects)effects.Release(state.aura);
            state.aura=null;
        }
        public override void Cancel()
        {
            Reveal();
            foreach(var state in exposures)ReleaseAura(state);
            exposures.Clear();
            effects?.StopSlash();
        }
        public override void Unequip(){Cancel();effects=null;}
        public override void ResetState(){Unequip();readyAt=nextAttack=0;hands=null;}
    }
}
