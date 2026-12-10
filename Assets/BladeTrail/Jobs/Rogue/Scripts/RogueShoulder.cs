using UnityEngine;

namespace BladeTrail
{
    // Classify the grip path in head-relative space. Translation of the rig or the room-scale
    // player does not count as travel toward a holster.
    internal sealed class RogueShoulder
    {
        internal enum Motion { Free, ContactOnly, Storage }
        Vector3 previous, exitHeading;
        float previousTime, settled;
        bool seeded, drawing;

        internal void Reset(){seeded=drawing=false;settled=0;exitHeading=Vector3.zero;}
        internal void BeginDraw(){Reset();drawing=true;}

        internal Motion Sample(JobFrame frame,bool left)
        {
            var p=Quaternion.Inverse(frame.Facing)*(frame.Palm.position-frame.Head.position);
            if(left)p.x=-p.x;
            var step=p-previous;
            float dt=frame.Time-previousTime;
            previous=p;previousTime=frame.Time;
            bool pocket=p.x>.035f && p.x<.48f && p.y>-.34f && p.y<.34f && p.z<-.045f;
            if(!seeded || dt<=0 || dt>.12f || step.sqrMagnitude>.64f)
            {
                seeded=true;drawing|=pocket;settled=0;exitHeading=Vector3.zero;
                return drawing || pocket?Motion.Storage:Motion.Free;
            }
            if(pocket)
            {
                drawing=true;settled=0;exitHeading=Vector3.zero;
                return Motion.Storage;
            }
            if(drawing)
            {
                float speed=step.magnitude/dt;
                settled=speed<.36f?settled+dt:0;
                bool redirected=speed>.48f && exitHeading.sqrMagnitude>.5f &&
                    Vector3.Dot(step.normalized,exitHeading)<.40f;
                if(settled>=.045f || redirected){drawing=false;return Motion.Free;}
                if(speed>.36f && exitHeading.sqrMagnitude<.5f)exitHeading=step.normalized;
                // Allow an uninterrupted draw into a target once the hand clears the head plane.
                return p.z>=0?Motion.ContactOnly:Motion.Storage;
            }
            if(step.z>=-.0004f || -step.z<Mathf.Abs(step.x)*.50f || p.z>.75f)return Motion.Free;
            // Project the current retreat onto the same shoulder plane that accepts the grip.
            float t=(-.09f-p.z)/step.z;
            if(t<0)return Motion.Free;
            var arrival=p+step*t;
            return arrival.x>.035f && arrival.x<.48f && arrival.y>-.34f && arrival.y<.34f
                ?Motion.ContactOnly:Motion.Free;
        }
    }
}
