using UnityEngine;
using UnityEngine.InputSystem;
using Zone = BladeTrail.WarriorRun.Zone;

namespace BladeTrail
{
    // Shortcuts for filming the demonstration, on the keyboard (the Game view has to have focus).
    // They only move the player between the places of the run and bring a count to its last step, so
    // that each scene of the film can be played by hand without the walk and the grind in between.
    //   F5  this list            F6  meadow, nine slimes already down
    //   F7  quarry, one golem left   F8  in front of the smith
    //   F9  mouth of the hollow  F10 before the gate
    //   F11 the queen counted as fallen   F12 any stone not yet taken dropped in front of the player
    public sealed partial class TrailWalker
    {
        void DemoWarp(Vector3 feet)
        {
            Vector3 by=feet-Feet;by.y=0;
            if(rig is TrailXR xr)xr.DemoWarp(by);else rig.transform.position+=by;
            rig.CancelInput();
        }

        // Out of the camp and into the hunt, as walking through the first stop does.
        void DemoField()
        {
            if(game.Area!=Zone.Camp || !game.Chosen)return;
            if(game.Travel(0,field.repeatTest))field.Begin(head);
        }

        void DemoStep()
        {
            var k=Keyboard.current;
            if(k==null || restarting || game==null || game.Finished)return;
            if(k.f5Key.wasPressedThisFrame)Note("촬영  ·  F6 초원(슬라임 9/10)  F7 채석장(골렘 1마리)  F8 대장장이  F9 여왕 골짜기  F10 성문  F11 여왕 처치  F12 마석 앞에 놓기",8f);
            if(!game.Chosen)return;
            if(k.f6Key.wasPressedThisFrame)
            {
                DemoField();slimesDown=Mathf.Max(slimesDown,SlimeQuota-1);
                DemoWarp(Meadow);Note("촬영  ·  초원  ·  슬라임 한 마리만 더",2.5f);
            }
            if(k.f7Key.wasPressedThisFrame)
            {
                DemoField();
                if(quarry)quarry.LastOne();
                golemsDown=Mathf.Max(golemsDown,GolemQuota-1);
                DemoWarp(HuntMap.Door(HuntMap.ToQuarry,HuntMap.Quarry));Note("촬영  ·  채석장  ·  골렘 한 마리만 더",2.5f);
            }
            if(k.f8Key.wasPressedThisFrame)
            {
                var smith=Smith;
                Vector3 at=smith?smith.transform.position:Vector3.zero;
                // As near him as the ground can be walked, coming from the middle of the camp.
                Vector3 mid=new Vector3(1f,0,at.z), spot=mid;
                for(float u=0;u<=1f;u+=.04f){Vector3 p=Vector3.Lerp(at,mid,u);p.y=0;if(ValleyWalk.Walkable(p.x,p.z)){spot=p;break;}}
                DemoWarp(spot);Note("촬영  ·  대장장이 앞",2f);
            }
            if(k.f9Key.wasPressedThisFrame){DemoField();DemoWarp(HuntMap.Door(HuntMap.ToHollow,HuntMap.Hollow));Note("촬영  ·  여왕의 골짜기",2f);}
            if(k.f10Key.wasPressedThisFrame){DemoField();DemoWarp(HuntMap.Hall(0,0,76));Note("촬영  ·  성문 앞",2f);}
            if(k.f11Key.wasPressedThisFrame){queenDown=true;Note("촬영  ·  여왕 처치로 처리",2f);}
            if(k.f12Key.wasPressedThisFrame && KeysNeeded)
            {
                DemoField();
                if(stones==null)BuildStones();
                Vector3 ahead=Feet+Facing*Vector3.forward*1.1f;
                for(int i=0;i<2;i++)if(!stones[i].taken)
                {
                    DropStone(i,ahead+Facing*Vector3.right*(i==0?-.45f:.45f));
                    stones[i].home.y=head.position.y-.35f;
                }
                if(field)field.spawnEnabled=false;
            }
        }
    }
}
