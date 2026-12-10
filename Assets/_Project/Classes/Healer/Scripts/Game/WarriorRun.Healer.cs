using System;

namespace BladeTrail
{
    public sealed partial class WarriorRun
    {
        // 힐러의 기도·궁 회복: 포션을 안 쓰고 체력만 채운다
        internal void Mend(int amount)
        {
            if(Finished || amount<=0)return;
            Hp=Math.Min(MaxHp,Hp+amount);
        }
    }
}
