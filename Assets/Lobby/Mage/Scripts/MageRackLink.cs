using UnityEngine;
using UnityEngine.SceneManagement;

namespace BladeTrail.Lobby.Mage
{
    // In the game scene: the Meshy staff on the camp rack (a JobEquipment for JobId.Mage, put in the rack's
    // MageSlot by Tools > Blade Trail > Mage > Put Staff On Camp Rack). The team rig takes it like the sword, so
    // the team counts the mage as armed (JobHost selects Mage, MageModule is ready, leaving camp opens the hunt).
    // While it is held its rack copy is hidden and MageArms gives the real staff in the right palm (bolts, meteor,
    // blink, barrier). Letting it go (releasing the grip / F on the desk) puts MageArms away and shows the rack
    // copy where the team puts it: back on the rack in camp, slung on the back in the field.
    // Without a rack staff in the scene, the editor's Play as Mage choice (ChosenClass) still gives the staff.
    public sealed class MageRackLink : MonoBehaviour
    {
        JobHost host;
        MageArms arms;

        void Start()
        {
            host = FindFirstObjectByType<JobHost>();
            if (host && HasRackStaff(host))
            {
                host.Equipped += OnEquipped;
                host.Released += OnReleased;
                Debug.Log("[Mage] Staff on the camp rack: take it to play the mage.");
                return;
            }
            host = null;
            if (ChosenClass.Current == PlayerClass.Mage) Arm();
        }

        void OnDestroy()
        {
            if (!host) return;
            host.Equipped -= OnEquipped;
            host.Released -= OnReleased;
        }

        static bool HasRackStaff(JobHost jobs)
        {
            foreach (var item in jobs.equipment) if (item && item.job == JobId.Mage) return true;
            return false;
        }

        void OnEquipped(JobEquipment item, bool changed)
        {
            if (!item || item.job != JobId.Mage) { Disarm(); return; }
            Show(item, false);
            Arm();
        }

        void OnReleased(JobEquipment item)
        {
            if (!item || item.job != JobId.Mage) return;
            Show(item, true);
            Disarm();
        }

        // The rig still carries the rack copy (so the team sees the staff in hand); only its look is hidden.
        static void Show(JobEquipment item, bool visible)
        {
            if (item.visualRoot) { item.visualRoot.gameObject.SetActive(visible); return; }
            foreach (var r in item.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        }

        void Arm()
        {
            if (!arms)
            {
                var go = new GameObject("Mage • staff");
                SceneManager.MoveGameObjectToScene(go, gameObject.scene);
                arms = go.AddComponent<MageArms>();
                return;
            }
            arms.gameObject.SetActive(true);
            if (arms.Staff) arms.Staff.gameObject.SetActive(true);
        }

        void Disarm()
        {
            if (!arms) return;
            if (arms.Staff) arms.Staff.gameObject.SetActive(false);
            arms.gameObject.SetActive(false);
        }
    }
}
