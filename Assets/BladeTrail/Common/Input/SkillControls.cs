using UnityEngine;
using UnityEngine.InputSystem;

namespace BladeTrail
{
    internal static class SkillControls
    {
        internal static readonly string[] DesktopLabels = { "1", "2", "3", "4" };
        internal static readonly string[] StickLabels = { "R ↑", "R ↓", "R 클릭", "R 길게" };

        internal const int RogueSkills = 3;

        internal static int KeyboardSlot(Keyboard keyboard)
        {
            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) return 0;
            if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) return 1;
            if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame) return 2;
            if (keyboard.digit4Key.wasPressedThisFrame || keyboard.numpad4Key.wasPressedThisFrame) return 3;
            return -1;
        }
    }

    internal struct RightStickGesture
    {
        bool latched;
        internal void RequireNeutral() => latched = true;

        // A direction owns the stick until both axes and the click have been released.
        // At the exact diagonal wait for the player to commit to either direction.
        internal int Read(Vector2 axes, bool click, bool clickEdge, out int turn)
        {
            turn = 0;
            float x = Mathf.Abs(axes.x), y = Mathf.Abs(axes.y);
            if (latched)
            {
                if (Mathf.Max(x, y) < .36f && !click && !clickEdge) latched = false;
                return -1;
            }
            if (clickEdge) { latched = true; return 2; }
            if (Mathf.Max(x, y) < .68f || Mathf.Abs(x - y) < .10f) return -1;
            latched = true;
            if (y > x) return axes.y > 0 ? 0 : 1;
            turn = axes.x > 0 ? 1 : -1;
            return -1;
        }
    }
}
