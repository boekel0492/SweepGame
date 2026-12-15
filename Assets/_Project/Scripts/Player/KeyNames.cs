using System;
using UnityEngine.InputSystem;

namespace Sweep.Player
{
    public static class KeyNames
    {
        public static Key ToKey(string keyCodeName, Key fallback)
        {
            if (string.IsNullOrEmpty(keyCodeName))
            {
                return fallback;
            }

            switch (keyCodeName)
            {
                case "LeftControl": return Key.LeftCtrl;
                case "RightControl": return Key.RightCtrl;
                case "LeftCommand":
                case "LeftWindows": return Key.LeftMeta;
                case "RightCommand":
                case "RightWindows": return Key.RightMeta;
                case "Return": return Key.Enter;
                case "KeypadEnter": return Key.NumpadEnter;
                case "BackQuote": return Key.Backquote;
            }

            string name = keyCodeName;
            if (name.Length == 6 && name.StartsWith("Alpha") && char.IsDigit(name[5]))
            {
                name = "Digit" + name[5];
            }
            else if (name.Length == 7 && name.StartsWith("Keypad") && char.IsDigit(name[6]))
            {
                name = "Numpad" + name[6];
            }

            if (Enum.TryParse(name, true, out Key key) && key != Key.None)
            {
                return key;
            }

            return fallback;
        }
    }
}
