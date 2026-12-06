using UnityEngine;

namespace BladeTrail
{
    [DisallowMultipleComponent]
    public sealed class CampSword : MonoBehaviour
    {
        [Min(.3f)] public float pickupDistance = 1.65f;
        public Renderer highlightBand;
        [Min(0)] public int highlightMaterialIndex=2;
        public Color highlightColor=new Color(.45f,1,.88f);
        [Min(0)] public float highlightIntensity=1.1f;
        Renderer activeBand;
        int activeMaterial;
        MaterialPropertyBlock previous;
        bool hadOverrides;
        readonly System.Collections.Generic.List<Material> materials=new System.Collections.Generic.List<Material>();
        static readonly int Tint=Shader.PropertyToID("_Color"), Emission=Shader.PropertyToID("_EmissionColor");
        Transform slot;
        Vector3 restPosition;
        Quaternion restRotation;
        float returnAt;
        bool highlighted, fieldRecovery, offered;
        Vector3 offerPoint;
        Quaternion offerTurn=Quaternion.identity;
        MaterialPropertyBlock glow;

        void Awake()
        {
            glow=new MaterialPropertyBlock(); previous=new MaterialPropertyBlock();
            slot=transform.parent;
            restPosition=transform.localPosition;
            restRotation=transform.localRotation;
        }

        public void RegisterRack()
        {
            if(!slot || !slot.parent) return;
            var rack=slot.parent;
            for(int i=-4;i<=4;i++)
            {
                var post=rack.TransformPoint(new Vector3(i*.46f,0,0));
                ValleyWalk.AddCircle(post.x,post.z,.22f);
            }
        }

        public bool CanAim(Camera eye)
        {
            Vector3 grip=transform.position;
            Vector3 to=grip-eye.transform.position;
            if(to.sqrMagnitude>pickupDistance*pickupDistance || to.sqrMagnitude<.001f) return false;
            if(Vector3.Dot(eye.transform.forward,to.normalized)<.965f) return false;
            if(Physics.Linecast(eye.transform.position,grip,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                return hit.transform==transform || hit.transform.IsChildOf(transform);
            return true;
        }

        public void Highlight(bool value)
        {
            if(highlighted==value) return;
            highlighted=value;
            if(!value)
            {
                if(activeBand)
                {
                    activeBand.GetSharedMaterials(materials);
                    if(activeMaterial<materials.Count)
                        activeBand.SetPropertyBlock(hadOverrides?previous:null,activeMaterial);
                }
                activeBand=null;
                return;
            }
            if(!highlightBand) return;
            highlightBand.GetSharedMaterials(materials);
            if(materials.Count==0) return;
            int index=Mathf.Clamp(highlightMaterialIndex,0,materials.Count-1);
            var material=materials[index];
            if(!material) return;
            activeBand=highlightBand; activeMaterial=index;
            activeBand.GetPropertyBlock(previous,index);
            hadOverrides=!previous.isEmpty;
            activeBand.GetPropertyBlock(glow,index);
            if(!hadOverrides)activeBand.GetPropertyBlock(glow);
            if(material.HasProperty(Tint))glow.SetColor(Tint,highlightColor);
            if(material.HasProperty(Emission))glow.SetColor(Emission,highlightColor*Mathf.Max(0,highlightIntensity));
            activeBand.SetPropertyBlock(glow,index);
        }

        void OnDisable() { Highlight(false); }

        public void Released(Vector3 head)
        {
            fieldRecovery=head.z>=17 || head.z< -12;
            returnAt=Time.unscaledTime+.45f;
        }

        // While a class is still to be chosen in the headset, the weapon waits within arm's reach:
        // side -1 is to the left of the view, +1 to the right, 0 leaves it on the rack.
        public void Rest(Camera eye,bool chosen,bool held,bool hovering,float offer=0)
        {
            Highlight(!held && hovering);
            if(held){offered=false;return;}
            if(Time.unscaledTime<returnAt) return;
            var t=transform;
            if(offer!=0)
            {
                Vector3 head=eye.transform.position;
                var ahead=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
                Vector3 gap=offerPoint-head;gap.y=0;
                // The player is rooted while choosing, so it hangs where it was first shown. It is only
                // moved again if tracking settles somewhere else or the player turns their back on it.
                bool stale=!offered || gap.sqrMagnitude>1.1f*1.1f || gap.sqrMagnitude<.15f*.15f ||
                    (ahead.sqrMagnitude>.01f && Vector3.Dot(gap.normalized,ahead)<-.1f) || Mathf.Abs(offerPoint.y-(head.y-.45f))>.45f;
                if(stale && !hovering && ahead.sqrMagnitude>.01f)
                {
                    offerTurn=Quaternion.LookRotation(ahead);
                    offerPoint=head+offerTurn*new Vector3(.3f*Mathf.Sign(offer),-.45f,.58f);
                    offered=true;
                }
                if(offered){t.SetPositionAndRotation(offerPoint,offerTurn*Quaternion.Euler(0,0,-12));return;}
            }
            offered=false;
            if(!chosen || !fieldRecovery || (eye.transform.position.z<17 && eye.transform.position.z>=-12))
            {
                if(slot) t.SetPositionAndRotation(slot.TransformPoint(restPosition),slot.rotation*restRotation);
                return;
            }
            if(hovering && t.position.y>.3f && (t.position-eye.transform.position).sqrMagnitude<1.8f) return;
            var forward=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
            Quaternion facing=forward.sqrMagnitude>.01f?Quaternion.LookRotation(forward):Quaternion.identity;
            var near=eye.transform.position+facing*new Vector3(.11f,-.14f,.75f);
            t.SetPositionAndRotation(near,facing*Quaternion.Euler(0,0,-12));
        }
    }
}
