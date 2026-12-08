using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeTrail.Lobby
{
    // When the chosen class (ChosenClass) is Mage, gives the player the staff in the game scene (MageArms:
    // mana bolt, meteor, holster). Nothing in the team's scripts or scenes changes; this only adds one object
    // after the scene loads. Without the lobby, pick the class in the editor: Tools > Blade Trail > Mage > Play as Mage.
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
            if (scene.name != GameScene || ChosenClass.Current != PlayerClass.Mage) return;
            var arms = new GameObject("Mage • staff");
            SceneManager.MoveGameObjectToScene(arms, scene);
            arms.AddComponent<Mage.MageArms>();
        }
    }
}
