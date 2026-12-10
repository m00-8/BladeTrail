using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeTrail.Lobby
{
    // Adds the mage to the game scene after it loads (MageRackLink): taking the staff from the camp rack arms
    // the mage (MageArms: mana bolt, meteor, blink, barrier). With no staff on the rack, the editor's choice
    // (Tools > Blade Trail > Mage > Play as Mage, ChosenClass) gives the staff from the start as before.
    public static class MageInGame
    {
        public const string GameScene = "MountainPass";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            OnLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);   // playing MountainPass directly
        }

        static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != GameScene) return;
            var link = new GameObject("Mage • rack link");
            SceneManager.MoveGameObjectToScene(link, scene);
            link.AddComponent<Mage.MageRackLink>();
        }
    }
}
