using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeTrail
{
    // XZ movement always starts at the viewer's horizontal position, not the XR origin.
    // Keep the height from tracking. Only the origin's horizontal offset is changed.
    public static class ValleyWalk
    {
        public static bool DoorOpen, Finished;
        const float Padding = .30f;
        const float Step = .07f;
        struct Disk
        {
            public readonly float x,z,r;
            public Disk(float x,float z,float radius) {this.x=x;this.z=z;r=radius+Padding;}
        }
        static readonly List<Disk> circles = new List<Disk>(160);
        internal static IReadOnlyList<FieldSlime> FieldActors;
        // Open ground added beside the valley: round clearings and the straight lanes that lead to them.
        static readonly List<Disk> grounds = new List<Disk>(4);
        static readonly List<Vector4> lanes = new List<Vector4>(4);
        public static void AddGround(float x,float z,float radius) { grounds.Add(new Disk(x,z,radius-Padding)); }
        public static void AddLane(float minX,float maxX,float minZ,float maxZ) { lanes.Add(new Vector4(minX,maxX,minZ,maxZ)); }
        static bool InAddedGround(float x,float z)
        {
            for(int i=0;i<grounds.Count;i++)if(Inside(grounds[i],x,z))return true;
            for(int i=0;i<lanes.Count;i++)
            {
                var l=lanes[i];
                if(x>=l.x && x<=l.y && z>=l.z && z<=l.w)return true;
            }
            return false;
        }
        static int encounterIndex=-1;
        static ValleyWalk(){Clear();}
        // A single extra footprint keeps the camera outside the animated actor.
        public static void SetEncounter(float x,float z,float radius)
        {
            if(radius<=0)
            {
                if(encounterIndex>=0)circles.RemoveAt(encounterIndex);
                encounterIndex=-1;
                return;
            }
            if(encounterIndex<0){encounterIndex=circles.Count;circles.Add(new Disk(x,z,radius));}
            else circles[encounterIndex]=new Disk(x,z,radius);
        }
        public static void Clear()
        {
            DoorOpen=Finished=false; circles.Clear();encounterIndex=-1; FieldActors=null;
            grounds.Clear();lanes.Clear();
            // The awning poles of the potion stall.
            AddCircle(-6.27f,2.2f,.06f);
            AddCircle(-6.27f,6.8f,.06f);
            AddCircle(-4.36f,1.08f,.68f);
            AddCircle(4.16f,3.1f,.32f);
            AddCircle(-1.26f,2.7f,.42f);
            AddCircle(-19f,43f,1.2f);
            for(int i=0;i<7;i++)
            {
                double a=(i+.5)*2*Math.PI/7;
                AddCircle(-19+4.28f*(float)Math.Cos(a),43+4.28f*(float)Math.Sin(a),.58f);
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                AddCircle(sign*4.716f,14.231f,.34f);
                AddCircle(sign*5,23,.43f);
                AddCircle(sign*5,57,.43f);
                AddCircle(sign*5,70,.43f);
            }
        }
        public static void AddCircle(float x,float z,float radius)
        {
            if(radius>0)circles.Add(new Disk(x,z,radius));
        }
        static bool InBox(float x,float z,float minX,float maxX,float minZ,float maxZ)
        {
            return x>minX-Padding && x<maxX+Padding && z>minZ-Padding && z<maxZ+Padding;
        }
        static bool InBounds(float x,float z)
        {
            if(InAddedGround(x,z))return true;
            if(z < -10 || z>115 || (!DoorOpen && z>=81.25f)) return false;
            float width = z<=23 ? 21 : z<31 ? 21+(z-23)*1.25f :
                          z<=60 ? 31 : z<75 ? 31-(z-60)*(10f/15f) :
                          z<78 ? 21 : z<=86 ? 2.42f : 12.8f;
            if(Math.Abs(x)>width) return false;
            if(InBox(x,z,15.2f,26.8f,37.3f,48.7f))return false;
            // The smithy on the east side of the camp and the potion stall on the west.
            if(z<16 && (InBox(x,z,6.2f,11.15f,3.25f,9.95f) ||
                        InBox(x,z,-10.4f,-6.85f,2.2f,6.8f))) return false;
            return true;
        }
        static bool Inside(Disk d,float x,float z)
        {
            float dx=x-d.x,dz=z-d.z;
            return dx*dx+dz*dz<d.r*d.r;
        }
        public static bool AtStop(int next,float x,float z)
        {
            if(next==0)return x*x+(z-40)*(z-40)<=36;
            if(next==1)return x*x+(z-82)*(z-82)<=110.25f;
            return next==2 && DoorOpen && z>=88;
        }
        static int FootprintCount => circles.Count + (FieldActors == null ? 0 : FieldActors.Count);
        static bool TryFootprint(int index,out Disk disk)
        {
            if(index<circles.Count){disk=circles[index];return true;}
            var actor=FieldActors[index-circles.Count];
            if(actor && actor.Alive)
            {
                var p=actor.transform.position;
                disk=new Disk(p.x,p.z,actor.HitRadius);
                return true;
            }
            disk=default;
            return false;
        }
        public static bool Walkable(float x,float z)
        {
            if(!InBounds(x,z))return false;
            for(int i=0;i<FootprintCount;i++)if(TryFootprint(i,out var disk) && Inside(disk,x,z))return false;
            return true;
        }
        // Small substeps keep a long dash or dropped frame from crossing a whole trunk or wall.
        // Slide tangent to a round obstacle; use independent axes along corners and the doorway.
        public static Vector3 Move(Vector3 start,Vector3 delta)
        {
            if(Finished || (delta.x==0 && delta.z==0))return start;
            int n=Math.Max(1,(int)Math.Ceiling(Math.Max(Math.Abs(delta.x),Math.Abs(delta.z))/Step));
            float dx=delta.x/n,dz=delta.z/n,x=start.x,z=start.z;
            for(int pass=0;pass<n;pass++)
            {
                float tx=x+dx,tz=z+dz;
                if(InBounds(tx,tz))
                {
                    bool corrected=false;
                    for(int i=0;i<FootprintCount;i++)
                    {
                        if(!TryFootprint(i,out var d) || !Inside(d,tx,tz))continue;
                        float cx=tx-d.x,cz=tz-d.z;
                        float len=(float)Math.Sqrt(cx*cx+cz*cz);
                        if(len<1e-5f) {tx=x;tz=z;break;}
                        float factor=(d.r+.0005f)/len;
                        tx=d.x+cx*factor;tz=d.z+cz*factor;corrected=true;
                    }
                    if(!corrected || Walkable(tx,tz)) {x=tx;z=tz;continue;}
                }
                if(dx!=0 && Walkable(x+dx,z))x+=dx;
                if(dz!=0 && Walkable(x,z+dz))z+=dz;
            }
            return new Vector3(x,start.y,z);
        }
    }
}
