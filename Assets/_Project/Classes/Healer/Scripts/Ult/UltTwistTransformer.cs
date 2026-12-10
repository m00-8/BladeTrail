using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace BladeTrail.Healer
{
    // 꽂힌 펜던트 자세 (설계 6.3): 위치는 홈, 회전은 홈 축 둘레 비틀기만. 계산은 UltKeyhole이 한다.
    // UltKeyhole이 펜던트 잡기 변환기 목록 맨 끝에 넣는다(기본 변환기 뒤에 돌아야 이 자세가 이긴다).
    // 펜던트가 아니라 열쇠 구멍 오브젝트에 붙고, 자동 등록은 끈다
    public class UltTwistTransformer : XRBaseGrabTransformer
    {
        public UltKeyhole keyhole;
        protected override RegistrationMode registrationMode => RegistrationMode.None;

        public override void Process(XRGrabInteractable grabInteractable, XRInteractionUpdateOrder.UpdatePhase updatePhase, ref Pose targetPose, ref Vector3 localScale)
        {
            if (keyhole) keyhole.Process(grabInteractable, updatePhase, ref targetPose);
        }
    }
}
