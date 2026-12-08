using UnityEditor;
using BladeTrail.Lobby;

namespace BladeTrail.LobbyEditor
{
    // The lobby that set ChosenClass is gone, so the class is picked here for testing in the editor. It is kept in
    // this PC's PlayerPrefs only (default Swordsman), so teammates never get the staff unless they tick it.
    public static class MageChoice
    {
        const string Item = "Tools/Blade Trail/Mage/Play as Mage";

        [MenuItem(Item)]
        static void Toggle()
        {
            ChosenClass.Set(ChosenClass.Current == PlayerClass.Mage ? PlayerClass.Swordsman : PlayerClass.Mage);
            UnityEngine.Debug.Log("[Mage] Chosen class: " + ChosenClass.Current);
        }

        [MenuItem(Item, true)]
        static bool Check()
        {
            Menu.SetChecked(Item, ChosenClass.Current == PlayerClass.Mage);
            return true;
        }
    }
}
