using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LevelsKit {
    // Клавиша «взаимодействовать» (по умолчанию E). Работает и с новой системой ввода, и со старой.
    public static class LevelsInput
    {
        public static bool InteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                return true;
            if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame)
                return true;
            return false;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        public static Vector2 Move()
        {
#if ENABLE_INPUT_SYSTEM
            Vector2 v = Vector2.zero;
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) v.y += 1f;
                if (kb.sKey.isPressed) v.y -= 1f;
                if (kb.dKey.isPressed) v.x += 1f;
                if (kb.aKey.isPressed) v.x -= 1f;
            }
            if (Gamepad.current != null)
                v += Gamepad.current.leftStick.ReadValue();
            return Vector2.ClampMagnitude(v, 1f);
#else
            return Vector2.ClampMagnitude(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f);
#endif
        }

        public static Vector2 Look()
        {
#if ENABLE_INPUT_SYSTEM
            Vector2 v = Vector2.zero;
            if (Mouse.current != null)
                v += Mouse.current.delta.ReadValue() * 0.1f;
            if (Gamepad.current != null)
                v += Gamepad.current.rightStick.ReadValue() * 2.5f;
            return v;
#else
            return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 2f;
#endif
        }
    }
}
