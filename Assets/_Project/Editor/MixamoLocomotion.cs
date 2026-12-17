using UnityEditor;
using UnityEngine;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Imports the Mixamo locomotion set (Characters/Mixamo/Locomotion, "In Place" exports) as humanoid
    /// clips that retarget onto the Survivor rig. Root motion is baked into the pose so the controller
    /// stays in charge of movement.
    /// </summary>
    public static class MixamoLocomotion
    {
        private const string Dir = "Assets/_Project/Characters/Mixamo/Locomotion";

        public sealed class Set
        {
            public AnimationClip Idle;
            public AnimationClip LookAround;
            public AnimationClip Walk;
            public AnimationClip Run;
            public AnimationClip Sprint;
            public AnimationClip WalkBack;
            public AnimationClip RunBack;
            public AnimationClip WalkLeft;
            public AnimationClip WalkRight;
            public AnimationClip RunLeft;
            public AnimationClip RunRight;
            public AnimationClip Fall;
            public AnimationClip Jump;

            public bool Complete => Idle != null && Walk != null && Run != null && Sprint != null && WalkBack != null && RunBack != null
                && WalkLeft != null && WalkRight != null && RunLeft != null && RunRight != null;
        }

        public static Set Load()
        {
            return new Set
            {
                Idle = Clip("BreathingIdle", "Idle_Breathing", true),
                LookAround = Clip("LookAround", "Idle_LookAround", true),
                Walk = Clip("Walking", "Walk_Forward", true),
                Run = Clip("StandardRun", "Run_Forward", true),
                Sprint = Clip("FastRun", "Sprint_Forward", true),
                WalkBack = Clip("WalkingBackwards", "Walk_Backward", true),
                RunBack = Clip("RunningBackward", "Run_Backward", true),
                WalkLeft = Clip("LeftStrafeWalking", "Walk_Left", true),
                WalkRight = Clip("RightStrafeWalking", "Walk_Right", true),
                RunLeft = Clip("LeftStrafe", "Run_Left", true),
                RunRight = Clip("RightStrafe", "Run_Right", true),
                Fall = Clip("FallingIdle", "Air_Fall", true),
                Jump = Clip("JumpingUp", "Air_Jump", false)
            };
        }

        private static AnimationClip Clip(string file, string clipName, bool loop)
        {
            string path = Dir + "/" + file + ".fbx";
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Sweep] Mixamo-animatie ontbreekt: " + path);
                return null;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            bool configured = importer.animationType == ModelImporterAnimationType.Human
                && clips != null && clips.Length == 1 && clips[0].name == clipName && clips[0].loopTime == loop;
            if (!configured)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importBlendShapes = false;
                importer.importAnimation = true;
                ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
                if (defaults == null || defaults.Length == 0)
                {
                    Debug.LogWarning("[Sweep] Geen animatie in " + path);
                    return null;
                }

                ModelImporterClipAnimation clip = defaults[0];
                clip.name = clipName;
                clip.loopTime = loop;
                clip.loopPose = loop;
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootHeightY = true;
                clip.keepOriginalPositionY = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalPositionXZ = true;
                importer.clipAnimations = new[] { clip };
                importer.SaveAndReimport();
            }

            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is AnimationClip animation && animation.name == clipName)
                {
                    return animation;
                }
            }

            Debug.LogWarning("[Sweep] Clip " + clipName + " niet gevonden in " + path);
            return null;
        }
    }
}
