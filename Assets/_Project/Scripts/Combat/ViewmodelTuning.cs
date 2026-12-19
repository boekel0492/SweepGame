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
            Sweep.Player.ViewmodelAnimator.ForceSprint = -1f;
            DevConsole.Register("vm", "vm [hip|rot|aimoff|rl|rr|lh|lr|arms x y z] [dump] [dist d] [aim 0-1|off] [phase 0-1|off [empty]] [sprint 0-1|off] [staat 0-100] [spos|srot|spiv x y z]", "Dev: houding van het wapen in beeld afstellen.", Run);
        }

        private static void Run(string[] args)
        {
            PlayerController local = PlayerController.Local;
            PlayerWeapons weapons = local != null ? local.GetComponent<PlayerWeapons>() : null;
            WeaponDefinition weapon = weapons != null ? weapons.ActiveWeapon : null;
            Sweep.Player.ViewmodelAnimator anim = local != null ? local.GetComponentInChildren<Sweep.Player.ViewmodelAnimator>(true) : null;
            if (weapon == null)
            {
                DevConsole.Print("Geen wapen in je hand.");
                return;
            }

            if (args.Length >= 1)
            {
                string what = args[0].ToLowerInvariant();
                if (what == "dump")
                {
                    Dump(local);
                    return;
                }

                if (what == "aim" && args.Length >= 2)
                {
                    ForceAim = args[1] == "off" ? -1f : Mathf.Clamp01(F(args[1]));
                }
                else if (what == "phase" && args.Length >= 2)
                {
                    ForcePhase = args[1] == "off" ? -1f : Mathf.Clamp01(F(args[1]));
                    PreviewEmpty = args.Length >= 3 && args[2] == "empty";
                }
                else if (what == "sprint" && args.Length >= 2)
                {
                    Sweep.Player.ViewmodelAnimator.ForceSprint = args[1] == "off" ? -1f : Mathf.Clamp01(F(args[1]));
                }
                else if (what == "staat" && args.Length >= 2)
                {
                    weapons.DevSetCondition(F(args[1]));
                    return;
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
                        case "lh": weapon.PistolLeftOffset = value; break;
                        case "lr": weapon.PistolLeftRotation = value; break;
                        case "arms": weapon.PistolArmsOffset = value; break;
                        case "aimarms": weapon.PistolAimArmsShift = value; break;
                        case "spos": if (anim != null) anim.SprintPosition = value; break;
                        case "srot": if (anim != null) anim.SprintRotation = value; break;
                        case "spiv": if (anim != null) anim.SprintPivot = value; break;
                        default: DevConsole.Print("Onbekend: " + what); return;
                    }
                }
            }

            DevConsole.Print(weapon.name + "  hip " + V(weapon.PoseHipOffset) + "  rot " + V(weapon.PoseHipRotation)
                + "  aimoff " + V(weapon.AimOffset) + "  rl " + V(weapon.ReloadPoseOffset) + "  rr " + V(weapon.ReloadPoseRotation) + "  dist " + weapon.AimDistance.ToString("0.###", CultureInfo.InvariantCulture)
                + (weapon.PistolStance ? "  lh " + V(weapon.PistolLeftOffset) + "  lr " + V(weapon.PistolLeftRotation) + "  arms " + V(weapon.PistolArmsOffset) : "")
                + (anim != null ? "  spos " + V(anim.SprintPosition) + "  srot " + V(anim.SprintRotation) + "  spiv " + V(anim.SprintPivot) : "")
                + "  aim " + (ForceAim < 0f ? "muis" : ForceAim.ToString("0.##", CultureInfo.InvariantCulture)));
        }

        /// <summary>Schrijft alle zichtbare renderers van je viewmodel (met plek t.o.v. de camera) naar Logs/vm_dump.txt.</summary>
        private static void Dump(PlayerController local)
        {
            Camera cam = Camera.main;
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            foreach (Renderer r in local.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 c = cam != null ? cam.transform.InverseTransformPoint(r.bounds.center) : r.bounds.center;
                if (c.magnitude > 1.5f)
                {
                    continue;
                }

                string path = r.name;
                for (Transform t = r.transform.parent; t != null && t != local.transform; t = t.parent)
                {
                    path = t.name + "/" + path;
                }

                text.AppendLine(path + "  cam " + V(c) + "  size " + V(r.bounds.size) + "  lossy " + V(r.transform.lossyScale));
            }

            FpsArms fps = local.GetComponentInChildren<FpsArms>(false);
            if (fps != null && cam != null)
            {
                Transform view = fps.transform.parent;
                text.AppendLine("FpsArms pistol=" + fps.PistolMode + " state=" + fps.State + "  view in cam " + V(cam.transform.InverseTransformPoint(view.position))
                    + " rot " + V((Quaternion.Inverse(cam.transform.rotation) * view.rotation).eulerAngles) + " lossy " + V(view.lossyScale)
                    + "  rig local " + V(fps.transform.localPosition) + " rot " + V(fps.transform.localEulerAngles) + " scale " + V(fps.transform.localScale)
                    + "  rest " + V(fps.RootInCameraPosition));
                text.AppendLine(fps.Diagnose());
                ViewmodelWeapon vmw = local.GetComponentInChildren<ViewmodelWeapon>(true);
                WeaponVisual visual = vmw != null ? vmw.CurrentVisual : null;
                if (visual != null && visual.GripRight != null)
                {
                    text.AppendLine("grip in cam " + V(cam.transform.InverseTransformPoint(visual.GripRight.position)) + "  visual in cam " + V(cam.transform.InverseTransformPoint(visual.transform.position))
                        + "  bone in cam " + V(cam.transform.InverseTransformPoint(fps.WeaponBone.position)) + "  visual parent " + visual.transform.parent.name);
                }

                WeaponDefinition def = local.GetComponent<PlayerWeapons>() != null ? local.GetComponent<PlayerWeapons>().ActiveWeapon : null;
                if (def != null)
                {
                    text.AppendLine(def.name + " pistol=" + def.PistolStance + " hip " + V(def.PoseHipOffset) + " rot " + V(def.PoseHipRotation) + " aimdist " + def.AimDistance);
                }
            }

            string file = System.IO.Path.Combine(Application.dataPath, "..", "Logs", "vm_dump.txt");
            System.IO.File.WriteAllText(file, text.ToString());
            DevConsole.Print("Viewmodel gedumpt naar " + file);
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
