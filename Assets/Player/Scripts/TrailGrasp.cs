using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // Closes a glove's loose "Grip" into a fist round something thin, such as the grip of a bow:
    // every finger curls a little further and the thumb comes down across them. It runs after the
    // glove's own animation and adds to whatever pose that left.
    [DisallowMultipleComponent]
    public sealed class TrailGrasp : MonoBehaviour
    {
        // Set while the hand holds something to close on.
        public bool Tight;

        sealed class Joint { public Transform bone; public Quaternion more, wrote, under; }
        readonly List<Joint> joints = new List<Joint>();
        float weight;

        void Start()
        {
            foreach (var bone in GetComponentsInChildren<Transform>(true))
            {
                string name = bone.name;
                float curl;
                if (name.StartsWith("Thumb.02") || name.StartsWith("Thumb.03")) curl = 35f;
                else if (name.StartsWith("Thumb.01")) curl = 15f;
                else if (name.Contains(".02.") || name.Contains(".03.")) curl = 12f;
                else continue;
                joints.Add(new Joint { bone = bone, more = Quaternion.Euler(-curl, 0, 0), wrote = bone.localRotation, under = bone.localRotation });
            }
        }

        void LateUpdate()
        {
            weight = Mathf.MoveTowards(weight, Tight ? 1 : 0, Time.deltaTime * 8f);
            foreach (var joint in joints)
            {
                // A clip that has stopped no longer writes the bone: what is there is then our own pose
                // from the last frame, and the pose under it is the one to add to.
                Quaternion now = joint.bone.localRotation;
                if (now != joint.wrote) joint.under = now;
                joint.wrote = joint.under * Quaternion.Slerp(Quaternion.identity, joint.more, weight);
                joint.bone.localRotation = joint.wrote;
            }
        }
    }
}
