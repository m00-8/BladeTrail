using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail
{
    // The bow of cleansing is not only shot. Held in the hand (XR Grab) and called on (Activate: the trigger
    // of the hand that holds it, or the X key at a desk) it gives out its light, heard and felt in the hand
    // that holds it. Shown to the star in the hollow, that light is what wakes the seal there: only then do
    // the star's points answer to being walked, and the queen can be called. So the last bow is the key to
    // the last fight, and it is turned by using the bow, not by owning it.
    //   Grab the bow  →  Activate  →  the light  →  (before the star) the seal wakes  →  walk the star
    // Nothing of the rig is changed for it: the listener is added here, to the bow's own interactable.
    public sealed partial class TrailWalker
    {
        // How long between one light and the next, how near the middle of the star it must be shown, how
        // long the crystal of the bow stays lit by it, and how long a desk's archer takes to hold the bow up.
        const float RiteEvery = 1.2f, RiteReach = 17.5f, RiteGlow = 1.1f, RiteLift = .18f;
        // Where the halo stands in front of the grip (TrailBowBuilder's HaloAt).
        const float RiteHalo = .146f;
        static readonly int RiteGlowId = Shader.PropertyToID("_Glow");
        bool sealWoken, riteAsked, riteBound, riteLit;
        float riteAt = -9, riteDue = -1, riteLitAt;
        MaterialPropertyBlock riteBlock;
        // The parts of the bow that have a light of their own, and how bright each is left alone.
        readonly List<MeshRenderer> riteParts = new List<MeshRenderer>();
        readonly List<float> riteUsual = new List<float>();

        // What an archer with the bow has still to do before the star, in words.
        string RiteHow => vr ? "정화의 활을 쥔 손의 트리거를 당겨 빛을 비추세요" : "정화의 활을 들고 X 키로 빛을 비추세요";
        // The bow is in the hand, its string let down, and no skill is on it.
        bool RiteReady => rig.Held && rig.Bow && !rig.Pulling && owed < 0;

        void Rite()
        {
            if (!bow) return;
            if (!riteBound && vr)
            {
                var grab = bow.GetComponentInParent<XRGrabInteractable>();
                if (grab)
                {
                    riteBound = true;
                    // Activate, from the hand that has the bow. Grip and trigger held together put the bow
                    // down (StickyHand), so a trigger pulled on a closed grip is not a call for the light.
                    grab.activated.AddListener(e =>
                    {
                        var hand = e.interactorObject as XRBaseInputInteractor;
                        if (hand == null || !hand.selectInput.ReadIsPerformed()) riteAsked = true;
                    });
                }
            }
            RiteShine();
            if (riteDue >= 0 && Now >= riteDue)
            {
                riteDue = -1;
                if (RiteReady && game.HasPurifier && !game.Finished && !restarting) RiteLight();
            }
            var k = Keyboard.current;
            bool asked = riteAsked || (!vr && k != null && Application.isFocused && k.xKey.wasPressedThisFrame);
            riteAsked = false;
            if (!asked || !Archer || !game.Chosen || game.Finished || restarting) return;
            if (!RiteReady || Now - riteAt < RiteEvery) return;
            riteAt = Now;
            if (!game.HasPurifier)
            {
                Note("이 활은 빛을 내지 못합니다  ·  대장간의 정화의 활이 필요합니다", 1.6f);
                rig.Buzz(rig.LeftHeld, .12f, .03f);
                return;
            }
            // At a desk the bow is carried low at the side: it is held up first, and lights as it comes up.
            // In a headset it is wherever the hand has it.
            if (!vr && desk) { desk.Present(RiteGlow + RiteLift + .15f); riteDue = Now + RiteLift; }
            else RiteLight();
        }

        void RiteLight()
        {
            Vector3 halo = bow.transform.TransformPoint(0, bow.shelf, RiteHalo), way = bow.transform.forward;
            Vector3 star = new Vector3(HuntMap.Hollow.x, transform.position.y, HuntMap.Hollow.z);
            Vector3 off = Feet - HuntMap.Hollow; off.y = 0;
            bool before = court && court.State == HollowBoss.Stage.Ritual && off.sqrMagnitude < RiteReach * RiteReach;
            bool wake = before && !sealWoken && !game.Unlimited;
            if (skills) skills.Cleanse(halo, way, wake, star);
            fx.Sound("Focus", wake ? .85f : .6f);
            // Felt most in the hand that holds the bow.
            rig.Buzz(rig.LeftHeld, wake ? .7f : .4f, wake ? .22f : .1f);
            rig.Buzz(!rig.LeftHeld, wake ? .35f : .15f, wake ? .12f : .05f);
            RiteKindle();
            // The star says its own piece as it wakes (HollowBoss.Ritual); elsewhere the bow says where to go.
            if (wake) { sealWoken = true; Note("정화의 빛에 봉인이 깨어납니다  ·  빛나는 꼭짓점부터 선을 따라 차례로 밟으세요", 4.5f); }
            else if (!sealWoken && !game.Unlimited) Note("정화의 빛  ·  고수 사냥터의 오망성 앞에서 비추면 봉인이 깨어납니다", 2.2f);
            else Note("정화의 빛", .9f);
        }

        // Finds the crystal of the bow as it is now (the smith may have changed its parts).
        void RiteKindle()
        {
            RiteSettle();
            foreach (var part in bow.GetComponentsInChildren<MeshRenderer>())
                foreach (var m in part.sharedMaterials)
                    if (m && m.HasProperty(RiteGlowId)) { riteParts.Add(part); riteUsual.Add(m.GetFloat(RiteGlowId)); break; }
            riteLit = riteParts.Count > 0; riteLitAt = Now;
        }

        void RiteSettle()
        {
            if (riteBlock == null) riteBlock = new MaterialPropertyBlock();
            for (int i = 0; i < riteParts.Count; i++)
            {
                if (!riteParts[i]) continue;
                riteParts[i].GetPropertyBlock(riteBlock);
                riteBlock.SetFloat(RiteGlowId, riteUsual[i]);
                riteParts[i].SetPropertyBlock(riteBlock);
            }
            riteParts.Clear(); riteUsual.Clear(); riteLit = false;
        }

        // The crystal of the bow brightens with the light and settles again.
        void RiteShine()
        {
            if (!riteLit) return;
            float t = (Now - riteLitAt) / RiteGlow;
            if (t >= 1) { RiteSettle(); return; }
            float lift = 1 + 1.6f * (1 - t) * (1 - t);
            for (int i = 0; i < riteParts.Count; i++)
            {
                if (!riteParts[i]) continue;
                riteParts[i].GetPropertyBlock(riteBlock);
                riteBlock.SetFloat(RiteGlowId, riteUsual[i] * lift);
                riteParts[i].SetPropertyBlock(riteBlock);
            }
        }
    }
}
