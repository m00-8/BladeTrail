using UnityEngine;

namespace BladeTrail
{
    // The free gloves in the headset.
    // A controller reports its grip pose, whose forward runs up the handle from the little finger to the
    // thumb. A glove left on that pose stands on end: fingers up, palm forward, forearm straight down.
    // So a glove that holds nothing is turned onto the controller's aim pose, which looks where the hand
    // points, and rolled a quarter turn so its palm faces inwards as the hand round a controller does.
    // The bow hand keeps its own pose (BowGlove) and starts from this one.
    public sealed partial class TrailWalker
    {
        void GloveRest(int side,out Vector3 at,out Quaternion turn)
        {
            at=new Vector3(0,0,-.075f);turn=Quaternion.identity;
            if(!vr || !rig)return;
            // The turn from grip to aim, read from each controller once it is tracked. Until then: as before.
            Quaternion aim=rig.BowInPalm(side<0);
            if(Quaternion.Angle(aim,Quaternion.identity)<1f)return;
            turn=aim*Quaternion.Euler(0,0,-side*90f);
            // The glove hangs .075 behind its palm, and the palm stays on the controller.
            at=turn*new Vector3(0,0,-.075f);
            // Round the sword the fist lies along the hilt instead: thumb towards the blade, knuckles
            // leading, palm against the flat. The hilt runs through the curl of the fingers.
            if(rig.Held && rig.HeldItem.job==JobId.Swordsman && rig.LeftHeld==(side<0))
            {
                turn=rig.SwordInPalm(side<0)*Quaternion.LookRotation(Vector3.left,side<0?Vector3.back:Vector3.forward);
                at=turn*new Vector3(0,.03f,-.07f);
            }
        }
    }
}
