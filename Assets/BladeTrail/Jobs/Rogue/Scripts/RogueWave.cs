using UnityEngine;

namespace BladeTrail
{
    // One action stays open for the entire flight, including all colliders of every receiver.
    internal sealed class RogueWave
    {
        internal const float Range=14f;
        const float Speed=16f, Radius=.14f;
        internal CombatAction Action {get;private set;}
        internal bool Active=>Action!=null;
        internal bool Echo {get;private set;}
        internal Quaternion Rotation {get;private set;}
        internal Vector3 Position {get;private set;}
        internal float Distance {get;private set;}
        internal float Width=>Mathf.Lerp(.48f,1.06f,Mathf.Clamp01(Distance/1.4f));
        Collider[] overlaps=new Collider[24];

        internal void Launch(CombatAction action,bool echo,Vector3 start,Quaternion rotation)
        {
            Action=action;Echo=echo;Position=start;Rotation=rotation;Distance=0;
        }
        internal void Stop(){Action?.Dispose();Action=null;}
        internal void Step(RogueModule source,float dt)
        {
            float remaining=Mathf.Min(Speed*dt,Range-Distance);
            while(Active && remaining>0)
            {
                float advance=Mathf.Min(remaining,.21f);
                var next=Position+Rotation*Vector3.forward*advance;
                var centre=(Position+next)*.5f;
                Distance+=advance;remaining-=advance;Position=next;
                for(int edge=-1;Active && edge<=1;edge+=2)
                {
                    var diagonal=Rotation*new Vector3(edge,1,0)*Width;
                    int count;
                    while((count=Physics.OverlapCapsuleNonAlloc(centre-diagonal,centre+diagonal,Radius,overlaps,
                        Physics.AllLayers,QueryTriggerInteraction.Collide))==overlaps.Length)
                        System.Array.Resize(ref overlaps,overlaps.Length*2);
                    for(int i=0;Active && i<count;i++)
                    {
                        var volume=overlaps[i];
                        var enemy=volume.GetComponentInParent<ICombatTarget>();
                        if(enemy==null || Action.Hits.Contains((enemy,enemy.Generation)))continue;
                        var edgePoint=centre+diagonal*Mathf.Clamp(Vector3.Dot(volume.bounds.center-centre,diagonal)/diagonal.sqrMagnitude,-1,1);
                        var forward=Rotation*Vector3.forward;
                        float span=volume.bounds.size.magnitude+1;
                        var point=volume.Raycast(new Ray(edgePoint-forward*span,forward),out var hit,span+Radius)
                            ?hit.point:volume.ClosestPoint(edgePoint);
                        source.WaveContact(this,enemy,point);
                    }
                }
            }
            if(Distance>=Range-.0001f)Stop();
        }
    }
}
