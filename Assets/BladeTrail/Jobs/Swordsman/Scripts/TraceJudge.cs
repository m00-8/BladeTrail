using System;
namespace BladeTrail
{
    // Input is the motion of a virtual cursor on the guide plane, in metres.
    public sealed class TraceJudge
    {
        public int Index { get; private set; }
        float lastTime,started,px,py,lockUntil; bool have;
        public const float Radius=.095f;
        public static float X(int i) => -.20f+.2f*i;
        public static float Y(int i) => .14f-.14f*i;
        public void Clear(){have=false;Index=0;lockUntil=0;}
        public int Sample(float x,float y,float t)
        {
            if(!have || t-lastTime>.22f || t<lastTime)
            {have=true;Index=0;lastTime=t;px=x;py=y;return 0;}
            float dx=x-px,dy=y-py,dt=t-lastTime,ds=dx*dx+dy*dy;
            if(Index>0 && t-started>.85f) Index=0;
            int score=0;
            if(t>=lockUntil && dt>.00001f)
            {
                float prev=-1;
                while(Index<3)
                {
                    float ax=X(Index)-px,ay=Y(Index)-py;
                    float k=ds>1e-8f?Math.Max(0,Math.Min(1,(ax*dx+ay*dy)/ds)):0;
                    float ex=ax-dx*k,ey=ay-dy*k;
                    if(k<prev || ex*ex+ey*ey>Radius*Radius) break;
                    if(Index==0) started=lastTime+k*dt;
                    prev=k; Index++;
                }
                if(Index==3)
                {
                    float elapsed=t-started;
                    score=elapsed<=.58f && elapsed>0 ? 2 : 1;
                    Index=0;lockUntil=t+.47f;
                }
            }
            px=x;py=y;lastTime=t;
            return score;
        }
    }
}
