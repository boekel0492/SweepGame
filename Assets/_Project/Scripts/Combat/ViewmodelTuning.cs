using System.Globalization;
using Sweep.Player;
using Sweep.UI;
using UnityEngine;

namespace Sweep.Combat
{
    /// <summary>
    /// Console-commando 'vm' om de houding van het wapen in beeld live af te stellen (alleen voor ontwikkelen).
    /// Waarden gaan direct op de WeaponDefinition; zet ze daarna over naar WeaponBuilder.ApplyHold.
    /// </summary>
    public static class ViewmodelTuning
    {
        /// <summary>-1 = normaal richten met de muis, 0..1 = richten vastzetten (voor screenshots).</summary>
        public static float ForceAim = -1f;
        /// <summary>-1 = uit, 0..1 = reload-houding op deze fase laten zien (voor screenshots).</summary>
        public static float ForcePhase = -1f;
        public static bool PreviewEmpty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Register()
        {
            ForceAim = -1f;
            ForcePhase = -1f;
            DevConsole.Register("vm", "vm [hip|rot|aimoff|rl|rr x y z] [dist d] [aim 0-1|off] [phase 0-1|off [empty]]", "Dev: houding van het wapen in beeld afstellen.", Run);
        }

        private static void Run(string[] args)
        {
            PlayerController local = PlayerController.Local;
            PlayerWeapons weapons = local != null ? local.GetComponent<PlayerWeapons>() : null;
            WeaponDefinition weapon = weapons != null ? weapons.ActiveWeapon : null;
            if (weapon == null)
            {
                DevConsole.Print("Geen wapen in je hand.");
                return;
            }

            if (args.Length >= 1)
            {
                string what = args[0].ToLowerInvariant();
                if (what == "aim" && args.Length >= 2)
                {
                    ForceAim = args[1] == "off" ? -1f : Mathf.Clamp01(F(args[1]));
                }
                else if (what == "phase" && args.Length >= 2)
                {
                    ForcePhase = args[1] == "off" ? -1f : Mathf.Clamp01(F(args[1]));
                    PreviewEmpty = args.Length >= 3 && args[2] == "empty";
                }
                else if (what == "dist" && args.Length >= 2)
                {
                    weapon.AimDistance = F(args[1]);
                }
                else if (args.Length >= 4)
                {
                    Vector3 value = new Vector3(F(args[1]), F(args[2]), F(args[3]));
                    switch (what)
                    {
                        case "hip": weapon.PoseHipOffset = value; break;
                        case "rot": weapon.PoseHipRotation = value; break;
                        case "aimoff": weapon.AimOffset = value; break;
                        case "rl": weapon.ReloadPoseOffset = value; break;
                        case "rr": weapon.ReloadPoseRotation = value; break;
                        default: DevConsole.Print("Onbekend: " + what); return;
                    }
                }
            }

            DevConsole.Print(weapon.name + "  hip " + V(weapon.PoseHipOffset) + "  rot " + V(weapon.PoseHipRotation)
                + "  aimoff " + V(weapon.AimOffset) + "  rl " + V(weapon.ReloadPoseOffset) + "  rr " + V(weapon.ReloadPoseRotation) + "  dist " + weapon.AimDistance.ToString("0.###", CultureInfo.InvariantCulture)
                + "  aim " + (ForceAim < 0f ? "muis" : ForceAim.ToString("0.##", CultureInfo.InvariantCulture)));
        }

        private static float F(string text)
        {
            float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float value);
            return value;
        }

        private static string V(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.###} {1:0.###} {2:0.###}", v.x, v.y, v.z);
        }
    }
}
