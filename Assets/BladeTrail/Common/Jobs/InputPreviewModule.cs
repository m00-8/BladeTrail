namespace BladeTrail
{
    // Event feedback for equipment whose combat is still in development.
    public abstract class InputPreviewModule : JobModule
    {
        public bool Equipped {get;private set;}
        public bool ActivateHeld {get;private set;}
        public bool AuxiliaryHeld {get;private set;}
        public int InputCount {get;private set;}
        public override string Hint=>Id.Label()+" · 장비 선택 완료 / 전투 준비 중";
        public override void Equip(JobEquipment item,JobHand hand,uint generation){Equipped=true;}
        public override void Unequip(){Equipped=false;Cancel();}
        public override void Input(JobButton button,bool pressed)
        {
            if(button==JobButton.Activate)ActivateHeld=pressed;else AuxiliaryHeld=pressed;
            InputCount++;
        }
        public override void Cancel(){ActivateHeld=AuxiliaryHeld=false;}
        public override void ResetState(){Unequip();InputCount=0;}
    }
}
