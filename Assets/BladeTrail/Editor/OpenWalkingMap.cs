using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace BladeTrail.Editor
{
    [InitializeOnLoad]
    public static class OpenWalkingMap
    {
        private const string Map = "Assets/BladeTrail/Scenes/MountainPass.unity";
        private const string Opened = "BladeTrail.OpenedWalkingMap";

        static OpenWalkingMap()
        {
            EditorApplication.delayCall += OpenOnFirstLaunch;
        }

        private static void OpenOnFirstLaunch()
        {
            if (SessionState.GetBool(Opened, false) || EditorApplication.isPlayingOrWillChangePlaymode
                || BuildPipeline.isBuildingPlayer) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += OpenOnFirstLaunch;
                return;
            }
            SessionState.SetBool(Opened, true);
            var active = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path) && !active.isDirty
                && AssetDatabase.LoadAssetAtPath<SceneAsset>(Map) != null)
                EditorSceneManager.OpenScene(Map, OpenSceneMode.Single);
        }

        [MenuItem("Tools/Blade Trail/Open MountainPass Scene")]
        public static void Open()
        {
            if (SceneManager.GetActiveScene().path == Map) return;
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(Map, OpenSceneMode.Single);
        }
    }
}
