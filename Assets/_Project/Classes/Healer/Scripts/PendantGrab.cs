using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BladeTrail.Healer
{
    // 12/9 펜던트 잡기 (기획 "십자가 쥐는거 처럼 아랫부분만 손으로 쥐어서 윗 부분이 잘 보이게")
    // 먼저 쥐는 손: 펜던트 아래 팔을 주먹에 끼우고 십자가를 엄지 쪽으로 세운다 (HealerConfig.PendantGripPose, 왼손은 거울)
    // 그 손이 쥐고 있는 동안 다른 손(두 손 기도)과 가슴 소켓은 XRI 기본 그대로 = 닿은 자리 (동적 잡는 자리)
    // XRI는 잡을 때(OnSelectEntering, 그 손이 선택 목록에 들어가기 전) 손마다 동적 잡는 자리를 만들고 이 함수로 자세를 정한다.
    // useDynamicAttach는 켜 둔다: 잡는 자리가 손마다 따로라 한 손이 놓거나 두 번째 손이 쥐어도 먼저 쥔 손의 자리가 안 바뀐다
    public class PendantGrab : XRGrabInteractable
    {
        public HealerConfig cfg;

        protected override void InitializeDynamicAttachPose(IXRSelectInteractor interactor, Transform dynamicAttachTransform)
        {
            if (cfg && cfg.pendantGripHold && !(interactor is XRSocketInteractor) && !OtherHandHolds(interactor))
            {
                cfg.PendantGripPose(interactor.handedness != InteractorHandedness.Left, out var p, out var q);
                var inv = Quaternion.Inverse(q);
                // 잡는 자리(펜던트 자식) = 손 잡는 자리에서 본 펜던트 자세의 역. 펜던트 크기는 1이라 로컬 = m
                dynamicAttachTransform.localPosition = inv * -p;
                dynamicAttachTransform.localRotation = inv;
                return;
            }
            base.InitializeDynamicAttachPose(interactor, dynamicAttachTransform);
        }

        bool OtherHandHolds(IXRSelectInteractor interactor)
        {
            foreach (var i in interactorsSelecting)
                if (!ReferenceEquals(i, interactor) && !(i is XRSocketInteractor)) return true;
            return false;
        }
    }
}
