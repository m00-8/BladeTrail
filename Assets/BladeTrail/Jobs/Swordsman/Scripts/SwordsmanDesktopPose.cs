using UnityEngine;

namespace BladeTrail
{
    // Keyboard/mouse representation of a sword hand. XR uses the tracked palm directly.
    public sealed class SwordsmanDesktopPose
    {
        float elapsed=-1;
        public bool Swinging=>elapsed>=0;
        public bool Guarding {get;private set;}
        public bool Quick {get;private set;}
        public void Clear(){elapsed=-1;Guarding=Quick=false;}
        public void Read(bool enabled,bool guard,bool swing,bool quick,float dt)
        {
            if(!enabled){Clear();return;}
            Guarding=guard;Quick=quick;
            if(guard)elapsed=-1;
            else if(swing && elapsed<0)elapsed=0;
            else if(elapsed>=0){elapsed+=Mathf.Min(dt,.07f);if(elapsed>.39f)elapsed=-1;}
        }
        public Pose Offset
        {
            get
            {
                var p=new Vector3(.29f,-.04f,-.055f);
                if(Guarding)p=new Vector3(.01f,.17f,-.01f);
                if(Swinging)p=Vector3.Lerp(new Vector3(-.26f,.182f,0),new Vector3(.26f,-.182f,0),elapsed/.34f);
                return new Pose(p,Quaternion.Euler(Guarding?0:-20,Guarding?-65:-7,Guarding?72:12));
            }
        }
    }
}
