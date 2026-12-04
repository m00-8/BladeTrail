using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail
{
    // All positions in this file share the coordinate system of the valley map.
    // The full field of motes is a single static mesh. The GPU animates the quads.
    [DisallowMultipleComponent]
    public sealed class ValleyAir : MonoBehaviour
    {
        static readonly Vector3 Hearth = new Vector3(-4.36f, .91f, 1.08f);
        static readonly Vector3 Mill = new Vector3(16.46f, .71f, 42.7f);
        static readonly Vector3 Stars = new Vector3(-19, 2.58f, 43);
        Transform eye, millWheel, armillary;
        Quaternion millRest, starRest;
        AudioSource wind, fire, water, chimes, hall;
        float initialWind, elapsed;
        Mesh dust;
        Material skyDust;
        Transform root;

        public void Build(Transform viewer, Transform wheel, Transform orrery)
        {
            if (root || !viewer) return;
            eye = viewer;
            millWheel = wheel;
            armillary = orrery;
            if (millWheel) millRest = millWheel.localRotation;
            if (armillary) starRest = armillary.localRotation;
            root = new GameObject("Valley • air and echoes").transform;
            root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.SetParent(transform, true);

            FindWind();
            fire = Loop("Hearth", Hearth, .92f, 10f);
            water = Loop("Millstream", Mill, .96f, 19f);
            chimes = Loop("Astrarium", Stars, .77f, 17f);
            hall = Loop("Nave", new Vector3(0, 7, 103), .12f, 39f);
            BuildMotes();
            Mix(1);
        }

        void Start() { if (root && !wind) FindWind(); }

        void FindWind()
        {
            if (!eye) return;
            foreach (AudioSource s in eye.GetComponents<AudioSource>())
            {
                if (!s.loop || !s.clip || s.clip.name != "Ambient") continue;
                wind = s; initialWind = s.volume;
                break;
            }
        }

        AudioSource Loop(string key, Vector3 point, float space, float radius)
        {
            var clip = Resources.Load<AudioClip>("Air/" + key);
            if (!clip) return null;
            var node = new GameObject("Foley • " + key);
            node.transform.SetParent(root, false);
            node.transform.position = point;
            var a = node.AddComponent<AudioSource>();
            a.clip = clip; a.loop = true; a.playOnAwake = false; a.volume = 0;
            a.dopplerLevel = 0; a.spatialBlend = space; a.spread = key == "Nave" ? 155 : 38;
            a.priority = 188;
            // The overlap is shaped in Mix, so Unity rolloff remains flat throughout the audible area.
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = radius; a.maxDistance = radius + 2;
            a.Play();
            return a;
        }

        static float Range(Vector3 p, Vector3 center, float inner, float outer)
        {
            float x = p.x - center.x, z = p.z - center.z;
            return Mathf.SmoothStep(1, 0, Mathf.InverseLerp(inner, outer, Mathf.Sqrt(x*x + z*z)));
        }

        static void Gain(AudioSource src, float level, float smooth)
        {
            if (src) src.volume = Mathf.Lerp(src.volume, level, smooth);
        }

        void Mix(float smooth)
        {
            Vector3 p = eye.position;
            float indoor = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(79.4f, 87.7f, p.z));
            float spring = Range(p, Mill, 3.1f, 18.5f);
            float bells = Range(p, Stars, 3.2f, 16);
            Gain(fire, .61f * Range(p, Hearth, 1.8f, 9.5f), smooth);
            Gain(water, .52f * spring, smooth);
            Gain(chimes, .45f * bells, smooth);
            Gain(hall, .55f * indoor, smooth);
            Gain(wind, initialWind * (1 - .965f*indoor) * (1 - .36f*Mathf.Max(bells, spring)), smooth);
        }

        void LateUpdate()
        {
            if (!eye) return;
            float dt = Time.unscaledDeltaTime;
            elapsed = Mathf.Repeat(elapsed + dt, 120);
            // Twenty paddles and a 1.5 Hz splash rhythm give 27 degrees per second.
            if (millWheel) millWheel.localRotation = millRest * Quaternion.AngleAxis(27f*elapsed, Vector3.right);
            if (armillary) armillary.localRotation = starRest * Quaternion.AngleAxis(12f*elapsed, Vector3.up);
            Mix(1 - Mathf.Exp(-dt*3.6f));
        }

        void BuildMotes()
        {
            var shader = Resources.Load<Shader>("Air/Firelight");
            if (!shader || !shader.isSupported) return;
            var seed = new System.Random(814317);
            float R(float low, float high) => Mathf.Lerp(low, high, (float)seed.NextDouble());
            const int Meadow = 970, Sanctuary = 285, Camp = 53, Portal = 31, Aisles = 9, Shrine = 42, Spray = 48;
            const int Count = Meadow + Sanctuary + Camp + Portal*2 + Aisles*12 + Shrine + Spray;
            var pos = new Vector3[Count*4];
            var tex = new Vector2[Count*4];
            var flow = new Vector4[Count*4];
            var tint = new Color32[Count*4];
            var faces = new int[Count*6];
            int n = 0;
            void Add(Vector3 p, Color32 c, float mode, float width, float speed)
            {
                int j = n*4, k = n*6;
                var data = new Vector4(mode, width, speed, R(.002f,.998f));
                for (int i = 0; i < 4; ++i)
                {
                    pos[j+i] = p; flow[j+i] = data; tint[j+i] = c;
                    tex[j+i] = new Vector2((i==1 || i==2)?1:-1, i<2?-1:1);
                }
                faces[k]=j; faces[k+1]=j+1; faces[k+2]=j+2; faces[k+3]=j; faces[k+4]=j+2; faces[k+5]=j+3;
                n++;
            }
            void Sparks(Vector3 p, int number)
            {
                for (int i=0; i<number; i++)
                {
                    var point = p + new Vector3(R(-.18f,.18f), R(.02f,.2f), R(-.18f,.18f));
                    Add(point, new Color32(255, (byte)seed.Next(104,211), 54, 214), 1, R(.013f,.034f), R(.37f,.85f));
                }
            }
            for (int i=0; i<Meadow; i++)
            {
                float z=R(-8,79.5f), half=z>30 && z<57?27f:18.5f;
                float x=R(-half,half);
                bool warm=i%4!=0;
                var c=warm?new Color32(255,222,139,183):new Color32(157,255,202,194);
                Add(new Vector3(x, R(.44f,2.31f), z), c, 0, R(.013f,.047f), R(.52f,1.32f));
            }
            for (int i=0; i<Sanctuary; i++)
                Add(new Vector3(R(-13.8f,13.8f),R(.78f,8.65f),R(84,116)), new Color32(140,218,255,167), 0, R(.016f,.056f),R(.25f,.8f));
            Sparks(Hearth, Camp);
            for (int s=-1;s<=1;s+=2)
            {
                Sparks(new Vector3(s*3.985f,2.12f,80.03f),Portal);
                for (int i=0; i<6; i++) Sparks(new Vector3(s*13.82f,1.57f,85.16f+6*i),Aisles);
            }
            for (int i=0;i<Shrine;i++)
                Add(Stars+new Vector3(R(-1.85f,1.85f),R(-1.2f,1.65f),R(-1.85f,1.85f)),new Color32(145,237,251,201),0,R(.022f,.061f),R(.4f,.9f));
            for (int i=0;i<Spray;i++)
                Add(new Vector3(R(15.69f,17.20f),.27f,R(42.84f,43.56f)),new Color32(170,217,235,179),2,R(.017f,.046f),R(1.1f,2.33f));

            dust = new Mesh { name = "Valley • pollen and drifting sparks" };
            dust.vertices=pos; dust.uv=tex; dust.colors32=tint; dust.SetUVs(1,flow); dust.triangles=faces;
            dust.bounds=new Bounds(new Vector3(0,5,54),new Vector3(63,15,135));dust.UploadMeshData(true);
            skyDust=new Material(shader);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh=dust;
            var mr=root.gameObject.AddComponent<MeshRenderer>();
            mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;
            mr.lightProbeUsage=LightProbeUsage.Off;mr.reflectionProbeUsage=ReflectionProbeUsage.Off;mr.sharedMaterial=skyDust;
        }

        void OnDestroy()
        {
            if (wind) wind.volume = initialWind;
            if (root) Destroy(root.gameObject);
            if (dust) Destroy(dust);
            if (skyDust) Destroy(skyDust);
        }
    }
}
