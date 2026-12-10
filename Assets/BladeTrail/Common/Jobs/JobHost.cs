using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    [DisallowMultipleComponent]
    public sealed class JobHost : MonoBehaviour
    {
        public JobModule[] modules = Array.Empty<JobModule>();
        public JobEquipment[] equipment = Array.Empty<JobEquipment>();
        readonly Dictionary<JobId,JobModule> registered = new Dictionary<JobId,JobModule>();
        readonly HashSet<JobEquipment> catalog = new HashSet<JobEquipment>();
        public IEnumerable<JobEquipment> Catalog => catalog;
        WarriorRun run;
        JobContext context;
        Func<bool> atRack;
        bool activate,auxiliary,initialized;
        public RigDriver Rig { get; private set; }
        public JobEquipment Item => Rig ? Rig.HeldItem : null;
        public JobId Selected => run?.SelectedJob ?? JobId.None;
        public JobModule Active { get; private set; }
        public bool HasSkillLoadout => run!=null && run.SkillsAvailable && !run.Finished;
        public bool Ready => Active && Active.CombatReady && !run.Finished;
        public CombatResolver Combat { get; private set; }
        public bool Registered(JobId id) => registered.ContainsKey(id);
        public event Action<JobEquipment,bool> Equipped;
        public event Action<JobEquipment> Released;

        public void Initialize(WarriorRun session,RigDriver rig,JobContext services,Func<bool> rack,Func<ICombatTarget,bool> accepts)
        {
            if(initialized)throw new InvalidOperationException("직업 관리자가 이미 초기화되었습니다.");
            initialized=true; run=session; Rig=rig; context=services; context.Rig=rig; atRack=rack;
            Combat=new CombatResolver(this,accepts); context.Combat=Combat;
            foreach(var module in modules)
            {
                if(!module || !JobNames.Valid(module.Id) || registered.ContainsKey(module.Id))
                { Debug.LogWarning("비어 있거나 중복된 직업 모듈 또는 잘못된 ID를 건너뜁니다.",this); continue; }
                registered.Add(module.Id,module);module.Initialize(context);
            }
            var ids=new HashSet<string>();
            foreach(var item in equipment)
            {
                if(item && JobNames.Valid(item.job) && !string.IsNullOrWhiteSpace(item.equipmentId) && ids.Add(item.equipmentId))
                    catalog.Add(item);
                else Debug.LogWarning("장비 참조·직업·고유 ID를 확인하세요.",this);
            }
            rig.Host=this;
            rig.GripChanged+=Grip;
            rig.InputCancelled+=OnInputCancelled;
            rig.ButtonChanged+=Button;
        }

        public bool CanEquip(JobEquipment item) => item && catalog.Contains(item) && !run.Finished &&
            (atRack() || Selected==item.job && item==lastItem);
        JobEquipment lastItem;
        public JobEquipment SelectedEquipment => lastItem;
        void Grip(bool held)
        {
            if(held)
            {
                var item=Item;
                bool changed=Selected!=item.job;
                if(lastItem && lastItem!=item)lastItem.ReturnToSlot();
                lastItem=item;run.Select(item.job);
                registered.TryGetValue(item.job,out var module);
                Active=module;
                Active?.Equip(item,Rig.LeftHeld?JobHand.Left:JobHand.Right,Rig.GripGeneration);
                Equipped?.Invoke(item,changed);
            }
            else
            {
                Active?.Unequip();Active=null;
                if(lastItem)Released?.Invoke(lastItem);
            }
        }
        public void Button(JobButton button,bool pressed)
        {
            if(!Item || !Active)return;
            ref bool previous=ref (button==JobButton.Activate ? ref activate : ref auxiliary);
            if(previous==pressed)return;
            previous=pressed;Active.Input(button,pressed);
        }
        public void Tick(JobFrame frame) { if(Item && Active && !run.Finished)Active.Tick(frame); }
        void OnInputCancelled()
        {
            if(Rig.CancellingForFocusLoss && Rig.WearsDaggers && Active is RogueModule rogue)
            {
                activate=auxiliary=false;
                rogue.InterruptForFocusLoss();
                return;
            }
            Cancel();
        }
        public void Cancel() { Combat?.Invalidate(); activate=auxiliary=false; Active?.Cancel(); }
        public void Shutdown()
        {
            if(!initialized)return;
            initialized=false; Cancel();Active?.Unequip();Active=null;
            if(Rig){Rig.GripChanged-=Grip;Rig.InputCancelled-=OnInputCancelled;Rig.ButtonChanged-=Button;Rig.Host=null;}
            foreach(var module in registered.Values)if(module){module.ResetState();module.Shutdown();}
            registered.Clear();catalog.Clear();lastItem=null;Combat=null;
        }
        void OnDestroy() { Shutdown(); }
    }
}
