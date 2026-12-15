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

        public bool Blocked { get; set; }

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
                return default;
            }

            Vector2 move = Vector2.zero;
            if (keyboard[forward].isPressed) move.y += 1f;
            if (keyboard[backward].isPressed) move.y -= 1f;
            if (keyboard[right].isPressed) move.x += 1f;
            if (keyboard[left].isPressed) move.x -= 1f;

            return new PlayerInputState
            {
                Move = move,
                Look = mouse != null && Cursor.lockState == CursorLockMode.Locked ? mouse.delta.ReadValue() : Vector2.zero,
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
