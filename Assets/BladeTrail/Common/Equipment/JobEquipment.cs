using UnityEngine;

namespace BladeTrail
{
    [DisallowMultipleComponent]
    public class JobEquipment : MonoBehaviour
    {
        public string equipmentId="camp-sword";
        public JobId job=JobId.Swordsman;
        public string displayName="한손검";
        public Transform visualRoot, mainGrip, supportGrip;
        public bool available=true;
        public void FitToHand(Transform hand)
        {
            if(!mainGrip){transform.SetPositionAndRotation(hand.position,hand.rotation);return;}
            transform.rotation=hand.rotation*Quaternion.Inverse(mainGrip.rotation)*transform.rotation;
            transform.position+=hand.position-mainGrip.position;
        }
        public void ReturnToSlot()
        {
            fieldRecovery=false;returnAt=0;
            if(slot)transform.SetPositionAndRotation(slot.TransformPoint(restPosition),slot.rotation*restRotation);
        }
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
        bool highlighted, fieldRecovery;
        MaterialPropertyBlock glow;

        protected virtual void Awake()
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

        protected virtual void OnDisable() { Highlight(false); }

        public void Released(Vector3 head)
        {
            fieldRecovery=!RigDriver.InCamp(head);
            returnAt=Time.unscaledTime+.45f;
        }

        public void Rest(Camera eye,bool chosen,bool held,bool hovering)
        {
            Highlight(!held && hovering);
            if(held || Time.unscaledTime<returnAt) return;
            var t=transform;
            if(!chosen || !fieldRecovery || RigDriver.InCamp(eye.transform.position))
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
