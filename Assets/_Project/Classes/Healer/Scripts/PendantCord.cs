using UnityEngine;

namespace BladeTrail.Healer
{
    // 진짜 펜던트 모양(HealerPendantVisual)의 가죽끈 두 끝을 목 둘레(PendantMount.NeckPoints)에 건다 (12/9).
    // HealerController.BuildPendant가 펜던트에 모양이 있을 때만 붙인다.
    // 가슴에 걸려 있으면 펜던트 기준 목 자리가 늘 같아서 끈을 다시 안 만든다. 손에 들거나 돌아가는 동안만 매 프레임 다시 만든다(SetCord가 메시를 새로 짠다).
    // 손에 들고 멀리 뻗으면 끈이 그만큼 늘어난다 (길이 제한 없음).
    [DefaultExecutionOrder(230)]   // 팀 몸통(TrailRanger 210)·PendantMount(220)가 이번 프레임 자리를 잡은 뒤
    public class PendantCord : MonoBehaviour
    {
        public Pendant pendant;
        public PendantMount mount;
        public HealerPendantVisual visual;
        [Tooltip("끈 끝이 이만큼(m) 넘게 움직였을 때만 끈 메시를 다시 만든다")]
        public float rebuildDistance = 0.001f;

        Vector3 lastL, lastR;
        bool sent;

        void LateUpdate()
        {
            if (!pendant || !mount || !visual || !visual.isActiveAndEnabled) return;
            if (!mount.NeckPoints(out var l, out var r)) return;
            // 소켓에 걸려 있으면 펜던트는 그리기 직전(XRI)에야 이번 프레임 소켓 자리로 옮겨진다 → 소켓 자리를 펜던트 자리로 보고 잰다.
            // 모양(Visual)은 펜던트 루트와 같은 자리·같은 방향(프리팹에서 0 · 회전 없음)
            Transform frame = pendant.Seated && pendant.SocketTarget ? pendant.SocketTarget : visual.transform;
            Vector3 ll = frame.InverseTransformPoint(l), lr = frame.InverseTransformPoint(r);
            if (frame != visual.transform)
            {
                // 소켓 기준 → 모양 기준 (모양이 펜던트 루트 아래 0이 아닐 때를 대비)
                Matrix4x4 m = visual.transform.worldToLocalMatrix * pendant.transform.localToWorldMatrix;
                ll = m.MultiplyPoint3x4(ll);
                lr = m.MultiplyPoint3x4(lr);
            }
            float d = rebuildDistance * rebuildDistance;
            if (sent && (ll - lastL).sqrMagnitude < d && (lr - lastR).sqrMagnitude < d) return;
            visual.SetCord(ll, lr);
            lastL = ll; lastR = lr; sent = true;
        }
    }
}
