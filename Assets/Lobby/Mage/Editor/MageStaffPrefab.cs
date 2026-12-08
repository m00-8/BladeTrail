using UnityEditor;
using UnityEngine;
using BladeTrail.Lobby.Mage;

namespace BladeTrail.LobbyEditor
{
    // Saves the mage's staff (MageStaffForge) with its StaffCaster as Resources/LobbyMage/Staff.prefab, so the
    // game scene can hand it to the player at runtime (MageInGame). Made automatically when missing.
    [InitializeOnLoad]
    public static class MageStaffPrefab
    {
        public const string Path = "Assets/Lobby/Mage/Resources/LobbyMage/Staff.prefab";

        static MageStaffPrefab()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(Path)) Build();
            };
        }

        [MenuItem("Tools/Blade Trail/Mage/Build Mage Staff Prefab")]
        public static void Build()
        {
            var root = MageStaffForge.Build(null);
            root.name = "Staff";
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            var tip = new GameObject("Crystal").transform;
            tip.SetParent(root.transform, false);
            tip.localPosition = MageStaffForge.CrystalPoint;
            root.AddComponent<StaffCaster>().tip = tip;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            PrefabUtility.SaveAsPrefabAsset(root, Path);
            Object.DestroyImmediate(root);
            Debug.Log("[Mage] Saved " + Path);
        }
    }
}
