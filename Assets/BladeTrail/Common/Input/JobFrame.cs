using UnityEngine;

namespace BladeTrail
{
    public enum JobHand { Left, Right }
    public enum JobButton { Activate, Auxiliary }
    public enum JobMode { Story, Repeat, Lab }

    public struct JobFrame
    {
        public Pose Head, Left, Right;
        public Pose TrackingOrigin;
        public Quaternion EquipmentRotation;
        public bool HeadTracked, LeftTracked, RightTracked, Desktop, Quick, ChargeHeld;
        public static JobFrame Sample(RigDriver rig,Transform head,Transform left,Transform right)
        {
            var pc=rig as TrailDesktop;
            // The XR camera-offset node is the reference shared by HMD and both controllers.
            var space=!pc && left.parent ? left.parent : rig.transform;
            return new JobFrame {
                Head=new Pose(head.position,head.rotation), Left=new Pose(left.position,left.rotation), Right=new Pose(right.position,right.rotation),
                TrackingOrigin=new Pose(space.position,space.rotation),EquipmentRotation=rig.GripCorrection(rig.LeftHeld),
                HeadTracked=rig.Tracks(RigDriver.XRNodeHint.Head),LeftTracked=rig.Tracks(RigDriver.XRNodeHint.Left),RightTracked=rig.Tracks(RigDriver.XRNodeHint.Right),
                Hand=rig.LeftHeld?JobHand.Left:JobHand.Right,PotionHand=rig.PotionHand,Desktop=pc,Quick=pc && pc.Quick,ChargeHeld=rig.Charging,
                Time=UnityEngine.Time.unscaledTime,Delta=UnityEngine.Time.unscaledDeltaTime
            };
        }
        public float Time, Delta;
        public JobHand Hand;
        public JobHand? PotionHand;
        public Pose Palm => Hand == JobHand.Left ? Left : Right;
        public bool PalmTracked => Hand == JobHand.Left ? LeftTracked : RightTracked;
        public Quaternion Facing
        {
            get
            {
                var forward = Vector3.ProjectOnPlane(Head.rotation * Vector3.forward, Vector3.up);
                return forward.sqrMagnitude > .001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
            }
        }
    }
}
