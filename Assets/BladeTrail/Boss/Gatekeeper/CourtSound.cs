using UnityEngine;
namespace BladeTrail
{
    public sealed class CourtSound : MonoBehaviour
    {
        const string Path="IgrisAudio/";
        AudioSource score,wind;
        readonly AudioSource[] voices=new AudioSource[8];
        readonly AudioClip[] themes=new AudioClip[3],cues=new AudioClip[17];
        int voice;
        AudioSource Source(string name,bool spatial,bool loop)
        {
            var o=new GameObject(name);o.transform.SetParent(transform,false);
            var s=o.AddComponent<AudioSource>();s.playOnAwake=false;s.loop=loop;s.spatialBlend=spatial?1:0;
            s.rolloffMode=AudioRolloffMode.Linear;s.minDistance=3;s.maxDistance=32;s.dopplerLevel=0;return s;
        }
        public void Build(){
            score=Source("Throne score",false,true);wind=Source("Wind in the gallery",true,true);wind.transform.position=HuntMap.Hall(0,4,103);
            wind.clip=Resources.Load<AudioClip>(Path+"Wind");wind.volume=.25f;
            for(int i=0;i<3;i++)themes[i]=Resources.Load<AudioClip>(Path+"Phase"+(i+1));
            for(int i=0;i<cues.Length;i++)cues[i]=Resources.Load<AudioClip>(Path+"Cue"+i);
            for(int i=0;i<voices.Length;i++)voices[i]=Source("Court echo",true,false);
        }
        public void Ambient(bool on){if(on && !wind.isPlaying)wind.Play();else if(!on && wind.isPlaying)wind.Stop();}
        public void Score(int phase){score.clip=themes[phase-1];score.volume=.37f;score.Play();}
        public void Silence(){score.Stop();wind.Stop();foreach(var s in voices)s.Stop();}
        public void Cue(int index,Vector3 where)=>Play(index,where,.63f,1);
        public void Strike(int index,Vector3 where)=>Play(index,where,.82f,.78f);
        public void Foot(Vector3 where)=>Play(13,where,.30f,Random.Range(.91f,1.04f));
        void Play(int i,Vector3 p,float volume,float pitch){var s=voices[voice++%voices.Length];s.Stop();s.transform.position=p;s.clip=cues[i];s.pitch=pitch;s.volume=volume;s.Play();}
    }
}

