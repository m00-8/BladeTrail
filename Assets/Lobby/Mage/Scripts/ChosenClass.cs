using UnityEngine;

namespace BladeTrail.Lobby
{
    public enum PlayerClass { Swordsman, Rogue, Archer, Healer, Mage }

    // The class picked in the lobby. It survives the scene change in memory and in PlayerPrefs,
    // so the game scene can read it with ChosenClass.Current (default: Swordsman).
    public static class ChosenClass
    {
        const string Key = "BladeTrail.ChosenClass";
        static bool loaded;
        static PlayerClass current;

        public static PlayerClass Current
        {
            get
            {
                if (!loaded) { current = (PlayerClass)Mathf.Clamp(PlayerPrefs.GetInt(Key, 0), 0, 4); loaded = true; }
                return current;
            }
        }

        public static void Set(PlayerClass value)
        {
            current = value; loaded = true;
            PlayerPrefs.SetInt(Key, (int)value);
            PlayerPrefs.Save();
        }
    }
}
