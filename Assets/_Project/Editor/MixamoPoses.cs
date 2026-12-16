using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sweep.EditorTools
{
    public static class MixamoPoses
    {
        private const string Dir = "Assets/_Project/Characters/Mixamo";
        private const string RiflePath = Dir + "/RifleAimingIdle.fbx";
        private const string RifleClip = "RifleAimingIdle";
        private const string PistolPath = Dir + "/PistolAim.fbx";
        private const string PistolClip = "PistolAim";

        public static AnimationClip Rifle()
        {
            return Load(RiflePath, RifleClip);
        }

        public static AnimationClip Pistol()
        {
            return Load(PistolPath, PistolClip);
        }

        private static AnimationClip Load(string path, string clipName)
        {
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError("[Sweep] Animatie niet gevonden: " + path);
                return null;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            bool configured = importer.animationType == ModelImporterAnimationType.Human
                && clips != null && clips.Length == 1 && clips[0].name == clipName;
            if (!configured)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = true;
                ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
                if (defaults == null || defaults.Length == 0)
                {
                    Debug.LogError("[Sweep] Geen animatie in " + path);
                    return null;
                }

                ModelImporterClipAnimation clip = defaults[0];
                clip.name = clipName;
                clip.loopTime = true;
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootHeightY = true;
                clip.keepOriginalPositionY = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalPositionXZ = true;
                importer.clipAnimations = new[] { clip };
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
        }
    }
}
