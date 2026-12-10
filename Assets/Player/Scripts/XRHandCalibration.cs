using UnityEngine;

namespace BladeTrail
{
    [System.Serializable]
    public sealed class XRHandCalibration
    {
        [Tooltip("OpenXR grip-relative glove rotation in degrees. The glove mesh has its knuckles on local +Y.")]
        public Vector3 leftGlove = new Vector3(0, 0, 90);
        public Vector3 rightGlove = new Vector3(0, 0, -90);
        static readonly Vector3 DefaultEquipment = new Vector3(8, 0, 0);
        [Tooltip("Additional grip rotation for weapons and flasks. The equipment's own GripAnchor supplies its model offset.")]
        public Vector3 leftEquipment = DefaultEquipment;
        public Vector3 rightEquipment = DefaultEquipment;

        public Quaternion Glove(bool left) => Quaternion.Euler(left ? leftGlove : rightGlove);
        public Quaternion Equipment(bool left) => Quaternion.Euler(left ? leftEquipment : rightEquipment);
        // The dagger stands upright in the controller's aim pose. Keep any per-hand adjustment.
        public Quaternion DaggerTrim(bool left) => Quaternion.Euler((left ? leftEquipment : rightEquipment) - DefaultEquipment);
    }
}
