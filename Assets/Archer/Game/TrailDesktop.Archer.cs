using UnityEngine;
using UnityEngine.InputSystem;
namespace BladeTrail
{
    // Keyboard and mouse for the bow.
    public sealed partial class TrailDesktop
    {
        CampSword bowRest;
        CampBow bow;
        float pull;

        // Hold to draw, let go to loose. Right click lets the string down.
        void DrawBow(Keyboard k,Mouse m,bool armed,float dt)
        {
            Guarding=Charging=Quick=false;trace=-1;
            bool hold=armed && drink<0 && ((m!=null && m.leftButton.isPressed)||k.kKey.isPressed);
            if(Pulling && m!=null && m.rightButton.wasPressedThisFrame){CancelInput();hold=false;}
            pull=hold?Mathf.Min(1,pull+Mathf.Min(dt,.07f)/.62f):0;
            Pulling=hold;
        }

        // The arrow leaves for the centre of the view from a bow held low and canted,
        // which keeps the limbs and the string out of the line of sight.
        void PoseBow(Transform v,Quaternion f)
        {
            Quaternion look=v.rotation;
            Vector3 grip=v.position+look*new Vector3(-.2f,-.3f,.7f);
            Vector3 aim=(v.position+v.forward*42f-grip).normalized;
            Quaternion hold=Quaternion.LookRotation(aim,look*Vector3.up)*Quaternion.Euler(0,0,32);
            bow.transform.SetPositionAndRotation(grip,hold);
            if(drink<0)left.SetPositionAndRotation(grip,hold);
            Vector3 rest=bow.transform.TransformPoint(0,bow.shelf,0);
            PullPoint=rest-aim*(bow.braceHeight+bow.fullDraw*pull);
            right.SetPositionAndRotation(Pulling?PullPoint:v.position+f*new Vector3(.27f,-.3f,.4f),hold*Quaternion.Euler(0,-70,0));
        }
    }
}
