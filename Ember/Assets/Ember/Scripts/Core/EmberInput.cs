using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Ember.Core
{
    /// <summary>
    /// Unified keyboard + gamepad input matching SRS 3.1 exact bindings.
    /// Supports Unity 6's Input System package and gracefully falls back to legacy Input Manager.
    /// </summary>
    public static class EmberInput
    {
        const float StickDeadzone = 0.2f;

        public static float MoveX
        {
            get
            {
                float x = 0f;
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
                }
                var pad = Gamepad.current;
                if (pad != null)
                {
                    float sx = pad.leftStick.x.ReadValue();
                    if (Mathf.Abs(sx) > StickDeadzone && Mathf.Abs(sx) > Mathf.Abs(x)) x = sx;
                    float dx = pad.dpad.x.ReadValue();
                    if (Mathf.Abs(dx) > 0.5f && Mathf.Abs(dx) > Mathf.Abs(x)) x = dx;
                }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Mathf.Abs(x) < 0.01f)
                {
                    if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
                    if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
                }
#endif
                return Mathf.Clamp(x, -1f, 1f);
            }
        }

        public static float AimY
        {
            get
            {
                float y = 0f;
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
                }
                var pad = Gamepad.current;
                if (pad != null)
                {
                    float sy = pad.leftStick.y.ReadValue();
                    if (Mathf.Abs(sy) > 0.35f && Mathf.Abs(sy) > Mathf.Abs(y)) y = sy;
                }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Mathf.Abs(y) < 0.01f)
                {
                    if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
                    if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
                }
#endif
                return Mathf.Clamp(y, -1f, 1f);
            }
        }

        public static bool CrouchHeld
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed || kb.leftCtrlKey.isPressed || kb.cKey.isPressed))
                    return true;
                var pad = Gamepad.current;
                if (pad != null && (pad.leftStick.y.ReadValue() < -0.55f || pad.dpad.down.isPressed || pad.buttonEast.isPressed))
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C))
                    return true;
#endif
                return false;
            }
        }

        public static bool JumpPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame))
                    return true;
                var pad = Gamepad.current;
                if (pad != null && pad.buttonSouth.wasPressedThisFrame)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow))
                    return true;
#endif
                return false;
            }
        }

        public static bool JumpHeld
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && (kb.spaceKey.isPressed || kb.wKey.isPressed || kb.upArrowKey.isPressed))
                    return true;
                var pad = Gamepad.current;
                if (pad != null && pad.buttonSouth.isPressed)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow))
                    return true;
#endif
                return false;
            }
        }

        public static bool DashPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && (kb.leftShiftKey.wasPressedThisFrame || kb.rightShiftKey.wasPressedThisFrame))
                    return true;
                var pad = Gamepad.current;
                if (pad != null && pad.rightShoulder.wasPressedThisFrame)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift))
                    return true;
#endif
                return false;
            }
        }

        public static bool LightBurstPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && kb.qKey.wasPressedThisFrame)
                    return true;
                var pad = Gamepad.current;
                if (pad != null && pad.leftShoulder.wasPressedThisFrame)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.Q))
                    return true;
#endif
                return false;
            }
        }

        public static bool FireballPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && (kb.fKey.wasPressedThisFrame || kb.jKey.wasPressedThisFrame))
                    return true;
                var pad = Gamepad.current;
                if (pad != null && pad.buttonWest.wasPressedThisFrame)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.J))
                    return true;
#endif
                return false;
            }
        }

        public static bool InteractHeld
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && kb.eKey.isPressed)
                    return true;
                var pad = Gamepad.current;
                if (pad != null && pad.buttonNorth.isPressed)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKey(KeyCode.E))
                    return true;
#endif
                return false;
            }
        }

        public static bool PausePressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                    return true;
                var pad = Gamepad.current;
                if (pad != null && pad.startButton.wasPressedThisFrame)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.Escape))
                    return true;
#endif
                return false;
            }
        }

        public static bool DebugTogglePressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && kb.f1Key.wasPressedThisFrame)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.F1))
                    return true;
#endif
                return false;
            }
        }

        public static bool DebugUnlockAbilitiesPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var kb = Keyboard.current;
                if (kb != null && kb.f2Key.wasPressedThisFrame)
                    return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.F2))
                    return true;
#endif
                return false;
            }
        }
    }
}
