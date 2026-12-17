using System.Collections.Generic;
using Sweep.Core;
using Sweep.Settings;
using UnityEngine.InputSystem;

namespace Sweep.Player
{
    /// <summary>
    /// Cached lookup of the player's key bindings (Settings > Controls) for HUD and gameplay code,
    /// so every rebindable action really uses the key the player chose.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class Keybinds
    {
        private static readonly Dictionary<string, Key> keys = new Dictionary<string, Key>();
        private static SettingsService hooked;

        public static Key Get(string action, Key fallback)
        {
            Hook();
            return keys.TryGetValue(action, out Key key) && key != Key.None ? key : fallback;
        }

        public static bool WasPressed(Keyboard keyboard, string action, Key fallback)
        {
            return keyboard != null && keyboard[Get(action, fallback)].wasPressedThisFrame;
        }

        /// <summary>Short label for HUD hints, e.g. "TAB", "LEFTALT".</summary>
        public static string Label(string action, Key fallback)
        {
            return Get(action, fallback).ToString().ToUpperInvariant();
        }

        private static void Hook()
        {
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service == hooked)
            {
                return;
            }

            if (hooked != null)
            {
                hooked.Applied -= Refresh;
            }

            hooked = service;
            keys.Clear();
            if (service != null)
            {
                service.Applied += Refresh;
                Refresh(service.Current);
            }
        }

        private static void Refresh(GameSettings settings)
        {
            keys.Clear();
            if (settings == null || settings.KeyBindings == null)
            {
                return;
            }

            foreach (KeyBinding binding in settings.KeyBindings)
            {
                keys[binding.Action] = KeyNames.ToKey(binding.Key, Key.None);
            }
        }
    }
}
