using UnityEngine;

namespace BladeTrail
{
    // The swordsman's shield, in the headset.
    //
    // It rides on the back of the hand that does not hold the sword. Raised between the player and a
    // blow it stops it: a slime's hit is turned aside, and the guardian's overhead and double strokes
    // are parried by it just as by the sword (squarely met and in good time, a perfect parry).
    // Thrust forward at a slime within reach, it knocks it back for a little damage.
    // Every one of these is felt in the shield hand.
    public sealed partial class TrailWalker
    {
        const float BashSpeed=1.5f, BashReach=1.9f, BashRest=1.1f; const int BashDamage=10;

        Transform shield; bool shieldGuard; float bashedAt=-9; Vector3 shieldWas, shieldSpeed; bool shieldSeen;

        bool Shielded=>vr && !desk && rig && game.Chosen && swordsman && !game.Finished && !TrailOpening.Running;
        // The sword hand is the right unless the sword is in the left.
        bool ShieldLeft=>!(rig.Held && rig.LeftHeld && !rig.Bow);
        Transform ShieldPalm=>ShieldLeft?left:right;

        void BuildShield()
        {
            shield=new GameObject("Shield").transform;
            var oak=new Material(Shader.Find("Standard")){color=new Color(.33f,.2f,.11f)};
            oak.SetFloat("_Glossiness",.2f);
            var steel=new Material(Shader.Find("Standard")){color=new Color(.62f,.66f,.7f)};
            steel.SetFloat("_Metallic",.9f);steel.SetFloat("_Glossiness",.65f);
            var teal=new Material(Shader.Find("Standard")){color=new Color(.1f,.42f,.4f)};
            Disc("Rim",Vector3.zero,new Vector3(.44f,.007f,.44f),steel);
            Disc("Face",new Vector3(0,.004f,0),new Vector3(.41f,.008f,.41f),oak);
            Disc("Field",new Vector3(0,.009f,0),new Vector3(.25f,.004f,.25f),teal);
            var boss=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            boss.name="Boss";Destroy(boss.GetComponent<Collider>());
            boss.transform.SetParent(shield,false);boss.transform.localPosition=new Vector3(0,.012f,0);boss.transform.localScale=new Vector3(.1f,.05f,.1f);
            boss.GetComponent<MeshRenderer>().sharedMaterial=steel;
        }

        void Disc(string name,Vector3 at,Vector3 size,Material look)
        {
            var disc=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name=name;Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(shield,false);disc.transform.localPosition=at;disc.transform.localScale=size;
            disc.GetComponent<MeshRenderer>().sharedMaterial=look;
        }

        // The way the shield faces: out of the back of its hand.
        Vector3 ShieldFace=>ShieldPalm.right*(ShieldLeft?-1:1);

        void ShieldStep()
        {
            bool worn=Shielded && ShieldPalm && ShieldPalm.gameObject.activeInHierarchy;
            if(!worn){if(shield && shield.gameObject.activeSelf)shield.gameObject.SetActive(false);shieldSeen=false;return;}
            if(!shield)BuildShield();
            if(!shield.gameObject.activeSelf)shield.gameObject.SetActive(true);
            Transform palm=ShieldPalm;
            // On the back of the hand, a little way down the forearm, which runs back from where the controller points.
            Vector3 face=ShieldFace, arm=palm.rotation*rig.BowInPalm(ShieldLeft)*Vector3.back;
            shield.SetPositionAndRotation(palm.position+face*.055f+arm*.09f,Quaternion.FromToRotation(Vector3.up,face));

            Quaternion facing=Facing;
            Vector3 local=Quaternion.Inverse(facing)*(palm.position-head.position);
            float dt=Mathf.Max(Time.unscaledDeltaTime,1e-4f);
            if(shieldSeen)shieldSpeed=Vector3.Lerp(shieldSpeed,(local-shieldWas)/dt,.5f);
            shieldWas=local;shieldSeen=true;

            // The bash: the shield driven forward, face first, at a slime in front.
            if(!game.InField || Now-bashedAt<BashRest || shieldSpeed.z<BashSpeed || Vector3.Dot(face,facing*Vector3.forward)<.35f)return;
            var victim=targetSlime;
            if(!victim || !victim.Alive || Gap(victim)>BashReach)return;
            bashedAt=Now;
            int before=victim.Health,most=victim.Maximum;
            rig.Buzz(ShieldLeft,1f,.12f);fx.Sound("Guard");
            if(!victim.TakeDamage(BashDamage))return;
            StruckSlime(victim,victim.transform.position,before,most,BashDamage,false);
            Bounty(victim);
            Note("방패 밀치기",.5f);
        }

        // Held up in front, facing the way the player does. How squarely is given back for the parry.
        bool ShieldUp(Quaternion facing,out float square)
        {
            square=0;
            if(!Shielded || !shield || !shield.gameObject.activeSelf)return false;
            Vector3 local=Quaternion.Inverse(facing)*(ShieldPalm.position-head.position);
            if(local.z<.12f || local.z>.95f || Mathf.Abs(local.x)>.42f || local.y<-.5f || local.y>.28f)return false;
            square=Vector3.Dot(ShieldFace,facing*Vector3.forward);
            return square>.45f;
        }

        // A slime's blow on the raised shield: nothing gets through.
        bool ShieldStops(FieldSlime attacker)
        {
            if(!ShieldUp(Facing,out _))return false;
            Vector3 to=Vector3.ProjectOnPlane(attacker.transform.position-head.position,Vector3.up);
            if(to.sqrMagnitude>.01f && Vector3.Dot(to.normalized,Facing*Vector3.forward)<.3f)return false;
            rig.Buzz(ShieldLeft,.9f,.14f);fx.Sound("Guard");
            fx.Spark(shield.position);
            Note("방패로 막았습니다",.5f);
            return true;
        }
    }
}
