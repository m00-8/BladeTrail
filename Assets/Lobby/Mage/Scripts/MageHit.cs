using UnityEngine;

namespace BladeTrail.Lobby.Mage
{
    // Where every mage spell hands its damage over. In the hunt it goes through the team's combat resolver
    // (MageModule.Strike), as the sword's and the dagger's hits do: level scaling, the floating number, the
    // health bar, and the guardian. Anywhere else (labs, lobby) the slime simply takes the raw damage.
    public static class MageHit
    {
        // A live field slime or the guardian behind a collider (both use trigger bodies), or null.
        public static ICombatTarget Foe(Collider c)
        {
            if (!c) return null;
            var slime = c.GetComponentInParent<FieldSlime>();
            if (slime) return slime.Alive ? slime : null;
            var guardian = c.GetComponentInParent<GuardianTarget>();
            return guardian && guardian.Health > 0 ? guardian : null;
        }

        // True when the target lost health.
        public static bool Deal(ICombatTarget target, int damage)
        {
            if (target == null || damage <= 0) return false;
            int lost = MageModule.Strike(target, damage);
            if (lost >= 0) return lost > 0;
            return target is FieldSlime slime && slime && slime.TakeDamage(damage);
        }
    }
}
