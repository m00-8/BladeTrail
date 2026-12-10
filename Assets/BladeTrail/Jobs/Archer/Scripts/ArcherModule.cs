namespace BladeTrail
{
    public sealed class ArcherModule : InputPreviewModule, IJobHudHints
    {
        public override JobId Id => JobId.Archer;
        // Only the main scene supplies the bow and projectile simulation.
        public override bool CombatReady => Equipped && liveBow;
        bool liveBow;
        public override void Equip(JobEquipment item,JobHand hand,uint generation)
        {
            base.Equip(item,hand,generation);
            liveBow=item && item.GetComponent<CampBow>() && Context.Mode?.Invoke()!=JobMode.Lab;
        }
        public override string Hint => CombatReady?"시위를 당겼다가 놓으세요":base.Hint;
        public string Controls(bool xr) => xr?"반대 손 그립으로 시위를 당겼다가 놓기  ·  A 도약":"좌클릭을 누르고 조준한 뒤 놓기  ·  Space 도약  ·  H 체력 / U 마력";
        public string AttackPrompt(bool xr) => xr?"시위를 당겨 조준하고 놓으세요":"좌클릭을 누른 채 조준하고 놓으세요";
        public string DefensePrompt(bool xr) => xr?"왼쪽 스틱과 오른손 A로 도약":"WASD와 Space로 도약  ·  C 숙이기";
    }
}
