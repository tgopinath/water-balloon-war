using UnityEngine;
using UnityEngine.InputSystem;

namespace WaterBalloonWar.Characters
{
    /// <summary>
    /// Local human input: on-screen joystick + THROW (hold) + DODGE (tap) on phones; WASD/arrows + J/F/L (throw) +
    /// Space (dodge) in the editor; gamepad. <see cref="Poll"/> runs every frame and latches the dodge press;
    /// <see cref="Consume"/> builds one network input per tick (camera-relative) and clears the latch.
    /// </summary>
    public static class PlayerInputSource
    {
        public static Vector2 TouchMove;   // written by UI.VirtualJoystick
        public static bool TouchJump;      // DODGE: latched by the UI button
        public static bool TouchPunch;     // THROW: held while the UI button is down

        static bool _dodge, _throw;
        static Vector2 _move;

        public static void Poll()
        {
            Vector2 move = TouchMove;
            bool dodge = TouchJump, thr = TouchPunch;
            TouchJump = false;

            var kb = Keyboard.current;
            if (kb != null)
            {
                Vector2 k = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1;
                if (k != Vector2.zero) move = k;
                dodge |= kb.spaceKey.wasPressedThisFrame;
                thr |= kb.jKey.isPressed || kb.fKey.isPressed || kb.lKey.isPressed;
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                if (pad.leftStick.ReadValue().sqrMagnitude > 0.04f) move = pad.leftStick.ReadValue();
                dodge |= pad.buttonSouth.wasPressedThisFrame;
                thr |= pad.buttonWest.isPressed || pad.rightTrigger.isPressed;
            }
            _move = move;
            _dodge |= dodge; _throw = thr;
        }

        public static KKInput Consume()
        {
            Poll();
            Vector2 move = _move;
            var cam = Camera.main != null ? Camera.main.transform : null;
            if (cam != null && move != Vector2.zero)
            {
                Vector3 f = cam.forward; f.y = 0; f.Normalize();
                Vector3 r = cam.right; r.y = 0; r.Normalize();
                Vector3 w = f * move.y + r * move.x;
                move = new Vector2(w.x, w.z);
            }
            var input = new KKInput { Move = move };
            input.Buttons.Set(KKInput.Dodge, _dodge);
            input.Buttons.Set(KKInput.Throw, _throw);
            _dodge = false;
            return input;
        }

        public static void Clear() { TouchMove = Vector2.zero; TouchJump = TouchPunch = false; _dodge = _throw = false; _move = Vector2.zero; }
    }
}
