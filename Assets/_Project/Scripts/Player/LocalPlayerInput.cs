using Sweep.Core;
using Sweep.Settings;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sweep.Player
{
    public sealed class LocalPlayerInput : MonoBehaviour
    {
        private Key forward = Key.W;
        private Key backward = Key.S;
        private Key left = Key.A;
        private Key right = Key.D;
        private Key jump = Key.Space;
        private Key crouch = Key.C;
        private Key sprint = Key.LeftShift;
        private Key freeLook = Key.LeftAlt;
        private Key autorun = Key.X;
        private bool autorunOn;

        public bool Blocked { get; set; }

        /// <summary>Inventory/crafting open: the player can still walk, but not look around or use items.</summary>
        public bool MovementOnly { get; set; }

        public bool FreeLookHeld { get; private set; }
        public bool AutorunActive => autorunOn;

        private void OnEnable()
        {
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service == null)
            {
                return;
            }

            ApplyBindings(service.Current);
            service.Applied += ApplyBindings;
        }

        private void OnDisable()
        {
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service != null)
            {
                service.Applied -= ApplyBindings;
            }
        }

        public PlayerInputState Read()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (Blocked || keyboard == null)
            {
                FreeLookHeld = false;
                return default;
            }

            if (keyboard[autorun].wasPressedThisFrame)
            {
                autorunOn = !autorunOn;
            }
            else if (keyboard[forward].wasPressedThisFrame || keyboard[backward].wasPressedThisFrame)
            {
                autorunOn = false;
            }

            Vector2 move = Vector2.zero;
            if (keyboard[forward].isPressed) move.y += 1f;
            if (keyboard[backward].isPressed) move.y -= 1f;
            if (keyboard[right].isPressed) move.x += 1f;
            if (keyboard[left].isPressed) move.x -= 1f;
            if (autorunOn) move.y = 1f;

            bool canLook = !MovementOnly && mouse != null && Cursor.lockState == CursorLockMode.Locked;
            FreeLookHeld = canLook && keyboard[freeLook].isPressed;
            return new PlayerInputState
            {
                Move = move,
                Look = canLook ? mouse.delta.ReadValue() : Vector2.zero,
                Sprint = keyboard[sprint].isPressed,
                CrouchPressed = keyboard[crouch].wasPressedThisFrame,
                JumpPressed = keyboard[jump].wasPressedThisFrame
            };
        }

        public string GetKeyLabel(string action)
        {
            switch (action)
            {
                case "Move forward": return forward.ToString();
                case "Move backward": return backward.ToString();
                case "Move left": return left.ToString();
                case "Move right": return right.ToString();
                case "Jump": return jump.ToString();
                case "Crouch": return crouch.ToString();
                case "Sprint": return sprint.ToString();
                case "Free look": return freeLook.ToString();
                case "Autorun": return autorun.ToString();
                default: return "";
            }
        }

        private void ApplyBindings(GameSettings settings)
        {
            forward = Find(settings, "Move forward", Key.W);
            backward = Find(settings, "Move backward", Key.S);
            left = Find(settings, "Move left", Key.A);
            right = Find(settings, "Move right", Key.D);
            jump = Find(settings, "Jump", Key.Space);
            crouch = Find(settings, "Crouch", Key.C);
            sprint = Find(settings, "Sprint", Key.LeftShift);
            freeLook = Find(settings, "Free look", Key.LeftAlt);
            autorun = Find(settings, "Autorun", Key.X);
        }

        private static Key Find(GameSettings settings, string action, Key fallback)
        {
            if (settings == null || settings.KeyBindings == null)
            {
                return fallback;
            }

            foreach (KeyBinding binding in settings.KeyBindings)
            {
                if (binding.Action == action)
                {
                    return KeyNames.ToKey(binding.Key, fallback);
                }
            }

            return fallback;
        }
    }
}
