using UnityEngine;

namespace BladeTrail
{
    // The stroke is drawn with the point of the sword, not with the hand.
    //
    // The three seals hang on a plane in front of the eyes. In the headset the point of the sword is
    // seen against them, so where it counts as being is where it is seen to be: on the line from the
    // eyes through the point, where that line meets the plane. A sword held nearer or further than
    // the seals then still cuts the seal it covers. On a screen the hand draws, as before.
    public sealed partial class TrailWalker
    {
        const float SealPlane=.86f;   // how far in front of the eyes the seals are measured (and hang, on a screen)
        const float SealFar=1.3f;     // how far off they hang in the headset

        bool BladeDraws=>vr && !desk && rig && rig.Held && rig.HeldItem && rig.HeldItem.job==JobId.Swordsman;
        Vector3 BladeTip=>rig.HeldItem.transform.TransformPoint(0,.98f,0);

        // The marker is not on the point itself but out where the seals are, on the line from the eyes
        // through the point: it lies on the seals exactly where the stroke is counted.
        Vector3 BladeMark
        {
            get
            {
                Vector3 tip=Quaternion.Inverse(Facing)*(BladeTip-head.position);
                if(tip.z<.2f)return BladeTip;
                return head.position+Facing*(tip*(SealFar/tip.z))-Facing*Vector3.forward*.01f;
            }
        }

        // Before the jobs tick: what the swordsman's module cannot see for itself.
        void SwordsmanSenses()
        {
            var module=swordsman;
            if(!module){shieldGuard=false;return;}
            module.Stroke=BladeDraws?BladeLocal():(Vector3?)null;
            BladeSwing(module);
            shieldGuard=module.ShieldGuard=ShieldUp(Facing,out float square);
            module.ShieldSquare=square;
        }

        // How fast the point of the sword moves past the body, and the pale wake it leaves.
        const float SwingSpeed=2.6f, HardSwing=4.6f;
        Vector3 tipWas, tipSpeed; bool tipSeen; TrailRenderer wake;

        void BladeSwing(SwordsmanModule module)
        {
            if(!wake)
            {
                wake=new GameObject("Sword • wake").AddComponent<TrailRenderer>();
                wake.time=.16f;wake.minVertexDistance=.02f;wake.numCapVertices=2;
                wake.widthCurve=new AnimationCurve(new Keyframe(0,.42f),new Keyframe(1,.1f));
                wake.material=new Material(Shader.Find("Sprites/Default"));
                var fade=new Gradient();
                fade.SetKeys(new[]{new GradientColorKey(new Color(.85f,1f,1f),0),new GradientColorKey(new Color(.4f,.9f,1f),1)},
                    new[]{new GradientAlphaKey(.3f,0),new GradientAlphaKey(0,1)});
                wake.colorGradient=fade;wake.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;wake.receiveShadows=false;
                wake.emitting=false;
            }
            if(!BladeDraws){wake.emitting=false;tipSeen=false;return;}
            // The wake hangs from the outer half of the blade.
            wake.transform.position=rig.HeldItem.transform.TransformPoint(0,.72f,0);
            Vector3 tip=Quaternion.Inverse(Facing)*(BladeTip-head.position);
            float dt=Mathf.Max(Time.unscaledDeltaTime,1e-4f);
            if(tipSeen)tipSpeed=Vector3.Lerp(tipSpeed,(tip-tipWas)/dt,.6f);
            tipWas=tip;tipSeen=true;
            float speed=tipSpeed.magnitude;
            wake.emitting=speed>1.4f;
            // With the grip squeezed the stroke is a skill's (TrailXR.Sword), not a cut.
            if(rig.SwordStance || speed<SwingSpeed)return;
            module.Swing=Mathf.Max(module.Swing,speed>=HardSwing?2:1);
        }

        // What the stroke is judged on: across, up and forward of the eyes, in the way the player faces.
        Vector3 BladeLocal()
        {
            Quaternion face=Facing;
            if(!BladeDraws)return Quaternion.Inverse(face)*(Palm.position-head.position);
            Vector3 tip=Quaternion.Inverse(face)*(BladeTip-head.position);
            // A point behind or beside the eyes is not over the seals at all.
            if(tip.z<.2f)return new Vector3(tip.x,tip.y,0);
            float onto=SealPlane/tip.z;
            return new Vector3(tip.x*onto,tip.y*onto,.5f);
        }
    }
}
