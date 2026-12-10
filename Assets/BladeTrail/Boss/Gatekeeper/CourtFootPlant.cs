using UnityEngine;
namespace BladeTrail
{
    // Distance-driven gait with one world-space stance anchor per boot.
    internal sealed class CourtFootPlant
    {
        readonly Transform hip,knee,foot;
        Vector3 anchored;bool planted;
        public CourtFootPlant(Transform thigh,Transform shin,Transform boot){hip=thigh;knee=shin;foot=boot;}
        public void Sample(float cycle,bool walking,Vector3 forward)
        {
            if(!walking || cycle>.46f){planted=false;return;}
            if(!planted){anchored=foot.position;planted=true;return;}
            var h=hip.position;var delta=anchored-h;float a=Vector3.Distance(h,knee.position),b=Vector3.Distance(knee.position,foot.position);
            if(delta.sqrMagnitude<.001f || (anchored-foot.position).sqrMagnitude>.60f){planted=false;return;}
            float len=Mathf.Clamp(delta.magnitude,Mathf.Abs(a-b)+.001f,a+b-.001f);
            var axis=delta.normalized;var pole=Vector3.ProjectOnPlane(knee.position-h,axis);
            if(pole.sqrMagnitude<.0001f)pole=Vector3.ProjectOnPlane(forward,axis);
            float along=(a*a-b*b+len*len)/(2*len);
            var pivot=h+axis*along+pole.normalized*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            var rotation=foot.rotation;
            hip.rotation=Quaternion.FromToRotation(knee.position-h,pivot-h)*hip.rotation;
            knee.rotation=Quaternion.FromToRotation(foot.position-knee.position,h+axis*len-knee.position)*knee.rotation;
            foot.rotation=rotation;
        }
    }
}

