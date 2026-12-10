using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace BladeTrail.LobbyEditor
{
    // Puts the Meshy staff on the camp rack in MountainPass: in the rack's empty MageSlot, as the mage's team
    // equipment (JobEquipment, JobId.Mage, "camp-staff"), listed in the scene's JobHost so the team rig can take
    // it like the sword (MageRackLink then arms the mage). Only the scene changes on the team side, the way the
    // rogue dagger was added; the rack prefab is untouched. Running it again replaces the staff it put there.
    // The rack copy is built from the game staff (Resources/LobbyMage/Staff) into Assets/Lobby/Mage/Staff/RackStaff.prefab.
    public static class MageRackStaff
    {
        const string ScenePath = "Assets/BladeTrail/Scenes/MountainPass.unity";
        const string PrefabPath = "Assets/Lobby/Mage/Staff/RackStaff.prefab";
        const string StaffPath = "Assets/Lobby/Mage/Resources/LobbyMage/Staff.prefab";
        const string Id = "camp-staff";
        // The item's origin is where the hand closes (MageArms.headsetHoldFraction up the staff); the team rig's
        // hover check aims at it, and the rack slot holds it at grip height.
        const float Hold = .62f;
        // On the rack the staff stands on its foot, crystal up, leaning back a little against the rack.
        const float Lean = -8f;

        [MenuItem("Tools/Blade Trail/Mage/Put Staff On Camp Rack")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Mage] Stop Play mode first."); return; }
            var prefab = BuildPrefab();
            if (!prefab) return;

            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.isLoaded)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            Transform slot = null;
            JobHost host = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == "MageSlot") slot = t;
                if (!host) host = root.GetComponentInChildren<JobHost>(true);
            }
            if (!slot || !host)
            {
                Debug.LogError("[Mage] " + (!slot ? "MageSlot on the camp rack" : "JobHost") + " not found in " + ScenePath + ".");
                return;
            }

            // Take away the staff an earlier run put there.
            var old = new List<JobEquipment>();
            foreach (Transform child in slot)
                if (child.TryGetComponent<JobEquipment>(out var e) && e.equipmentId == Id) old.Add(e);
            foreach (var e in old) Undo.DestroyObjectImmediate(e.gameObject);

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, slot);
            go.name = "MageStaff";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(Lean, 0, 180);
            Undo.RegisterCreatedObjectUndo(go, "Put staff on camp rack");

            Undo.RecordObject(host, "Put staff on camp rack");
            var list = new List<JobEquipment>();
            foreach (var e in host.equipment) if (e && e.equipmentId != Id) list.Add(e);
            list.Add(go.GetComponent<JobEquipment>());
            host.equipment = list.ToArray();
            EditorUtility.SetDirty(host);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = go;
            Debug.Log("[Mage] Put the staff on the camp rack (" + slot.parent.name + "/MageSlot) and listed it in JobHost (" +
                      host.equipment.Length + " items). Saved " + ScenePath + ".");
        }

        static GameObject BuildPrefab()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(StaffPath);
            if (!source)
            {
                Debug.LogError("[Mage] " + StaffPath + " is missing: run Tools > Blade Trail > Mage > Build Mage Staff Prefab first.");
                return null;
            }
            float hold = Mathf.Lerp(MageStaffForge.Bottom, MageStaffForge.Top, Hold);

            var root = new GameObject("MageStaff");
            // Ignore Raycast: the rig keeps carrying this copy (hidden) while the mage holds the real staff, and the
            // bolts, the meteor and the blink cast on the default layers, so they pass through it. The team hands
            // touch every layer their items are on (TrailXR adds this one), and the desk hover check still sees it.
            root.layer = 2;

            // The game staff's look without its scripts and light. Turned over so the crystal is at -Y: the
            // team slings a weapon on the back turned 158° (TrailWalker.Hands), which then puts the crystal up.
            var look = Object.Instantiate(source);
            look.name = "Staff look";
            foreach (var mb in look.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var light in look.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(light.gameObject);
            foreach (var col in look.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            look.transform.SetParent(root.transform, false);
            look.transform.localRotation = Quaternion.Euler(0, 0, 180);
            look.transform.localPosition = new Vector3(0, hold, 0);

            var grip = new GameObject("GripAnchor").transform;
            grip.SetParent(root.transform, false);

            // One capsule along the whole staff, so a hand can take it anywhere on the shaft.
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = .05f;
            capsule.height = MageStaffForge.Top - MageStaffForge.Bottom;
            capsule.center = new Vector3(0, hold - (MageStaffForge.Top + MageStaffForge.Bottom) / 2, 0);

            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            root.AddComponent<XRGrabInteractable>();   // TrailXR sets it up at run time, as for the dagger

            var item = root.AddComponent<JobEquipment>();
            item.equipmentId = Id;
            item.job = JobId.Mage;
            item.displayName = "지팡이";
            item.visualRoot = look.transform;
            item.mainGrip = grip;
            item.highlightBand = look.GetComponentInChildren<MeshRenderer>(true);
            item.highlightMaterialIndex = 0;

            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            Object.DestroyImmediate(root);
            if (!ok) { Debug.LogError("[Mage] Could not save " + PrefabPath + "."); return null; }
            return saved;
        }
    }
}
