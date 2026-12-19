using System.Collections.Generic;
using System.Linq;
using Sweep.Combat;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Bouwt de first-person armen uit het M4 FPS-pack (Weapons/FPSArms/M4.fbx): import als Generic,
    /// clips per take, materialen (huid, mouw, handschoen, blote hand), een Animator Controller en de prefab.
    /// Daarna hangt <see cref="AttachWeapon"/> onze wapens aan het wapen-bot, uitgelijnd op de M4 in Idle.
    /// </summary>
    public static class FpsArmsBuilder
    {
        public const string Dir = "Assets/_Project/Weapons/FPSArms";
        private const string ModelPath = Dir + "/M4.fbx";
        private const string ControllerPath = Dir + "/FpsArms.controller";
        private const string PrefabPath = Dir + "/FpsArms.prefab";

        private static readonly string[] HiddenParts = { "Main", "Mag1", "Mag2", "Bolt", "BoltCatch", "Trigger", "Safety", "Bullet5_56x45mm", "Bullet5_56x45mm.001", "Bullet5_56x45mm_001" };

        public sealed class Result
        {
            public GameObject Prefab;
            public AnimationClip Idle;
        }

        public static Result Build()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null)
            {
                Debug.LogWarning("[Sweep] FPS-armen ontbreken: " + ModelPath);
                return null;
            }

            ConfigureImporter();
            Dictionary<string, AnimationClip> clips = LoadClips();
            Debug.Log("[Sweep] FPS-armen takes: " + string.Join(", ", clips.Keys));
            if (!clips.ContainsKey(FpsArms.Idle))
            {
                Debug.LogError("[Sweep] FPS-armen: geen Idle-clip gevonden. Takes: " + string.Join(", ", clips.Keys));
                return null;
            }

            AnimatorController controller = BuildController(clips);
            Material skin = Lit("FP_SkinArm", "Hand_D.jpg", "Hand_N.png", Color.white);
            Material sleeve = Lit("FP_Sleeve", null, "Hand_N.png", new Color(0.3f, 0.33f, 0.25f));
            Material glove = Lit("FP_Glove", "Glove_D.png", "Glove_N.png", Color.white);
            // Blote hand: huidkleur, maar de horlogeband/-kast van het handschoen-model zwart (anders lijkt het vlees).
            Material bare = Lit("FP_BareHand", "BareHand_D.png", null, Color.white);

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "FpsArms";

            foreach (Camera camera in model.GetComponentsInChildren<Camera>(true))
            {
                camera.enabled = false;
            }

            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (HiddenParts.Contains(renderer.name))
                {
                    renderer.enabled = false;
                }
            }

            SkinnedMeshRenderer arms = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "Hand_Mesh");
            if (arms != null)
            {
                arms.updateWhenOffscreen = true;
                arms.sharedMaterials = new[] { skin, bare };
            }

            Animator animator = model.GetComponent<Animator>();
            if (animator == null)
            {
                animator = model.AddComponent<Animator>();
            }

            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            FpsArms component = model.AddComponent<FpsArms>();
            SerializedObject so = new SerializedObject(component);
            so.FindProperty("animator").objectReferenceValue = animator;
            so.FindProperty("weaponBone").objectReferenceValue = Find(model.transform, "Main_j");
            so.FindProperty("leftUpper").objectReferenceValue = Find(model.transform, "LeftArm");
            so.FindProperty("leftLower").objectReferenceValue = Find(model.transform, "LeftForeArm");
            so.FindProperty("leftHand").objectReferenceValue = Find(model.transform, "LeftHand");
            so.FindProperty("rightUpper").objectReferenceValue = Find(model.transform, "RightArm");
            so.FindProperty("rightLower").objectReferenceValue = Find(model.transform, "RightForeArm");
            so.FindProperty("rightHand").objectReferenceValue = Find(model.transform, "RightHand");
            so.FindProperty("armsRenderer").objectReferenceValue = arms;
            Renderer[] hidden = model.GetComponentsInChildren<Renderer>(true).Where(r => HiddenParts.Contains(r.name)).ToArray();
            SerializedProperty hiddenList = so.FindProperty("hiddenParts");
            hiddenList.arraySize = hidden.Length;
            for (int i = 0; i < hidden.Length; i++)
            {
                hiddenList.GetArrayElementAtIndex(i).objectReferenceValue = hidden[i];
            }

            so.FindProperty("skinArm").objectReferenceValue = skin;
            so.FindProperty("sleeve").objectReferenceValue = sleeve;
            so.FindProperty("glove").objectReferenceValue = glove;
            so.FindProperty("bareHand").objectReferenceValue = bare;
            so.FindProperty("reloadLength").floatValue = clips.TryGetValue(FpsArms.Reload, out AnimationClip r) ? r.length : 3.6f;
            so.FindProperty("reloadEmptyLength").floatValue = clips.TryGetValue(FpsArms.ReloadEmpty, out AnimationClip re) ? re.length : 3.8f;
            so.FindProperty("drawLength").floatValue = clips.TryGetValue(FpsArms.Draw, out AnimationClip d) ? d.length : 1f;
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(model, PrefabPath);
            Object.DestroyImmediate(model);
            return new Result { Prefab = prefab, Idle = clips[FpsArms.Idle] };
        }

        /// <summary>
        /// Zet een FPS-armen-instantie (al onder de viewmodel-root) in Idle, lijnt hem uit op de camera
        /// (de viewmodel-root) en hangt de wapens eraan: greep op de M4-greep, loop langs de M4-loop,
        /// magazijn aan Mag1_j en een kopie aan Mag2_j (het nieuwe magazijn in de reload).
        /// </summary>
        public static void Align(FpsArms arms, AnimationClip idle, IEnumerable<WeaponVisual> visuals, ICollection<WeaponVisual> ownMagazine = null)
        {
            Transform root = arms.transform;
            Transform view = root.parent;
            AnimationMode.StartAnimationMode();
            try
            {
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(root.gameObject, idle, 0f);
                AnimationMode.EndSampling();

                Camera authored = root.GetComponentsInChildren<Camera>(true).FirstOrDefault();
                Transform weaponBone = Find(root, "Main_j");
                Renderer m4 = root.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Main");
                Transform rightHand = Find(root, "RightHand");
                Transform leftHand = Find(root, "LeftHand");
                if (authored == null || weaponBone == null || m4 == null || rightHand == null || leftHand == null)
                {
                    Debug.LogError("[Sweep] FPS-armen: camera, Main_j, Main of handen niet gevonden.");
                    return;
                }

                // Loop-richting van de M4: langste as van de mesh, van de greep weg.
                Vector3 barrel = LongestAxis(m4, rightHand.position);
                Vector3 camForward = authored.transform.forward;
                Debug.Log("[Sweep] FPS-armen: camera vs loop = " + Vector3.Angle(camForward, barrel).ToString("0.0") + " graden");

                // Wortel van de armen zó dat de camera van het pack op onze camera valt.
                Matrix4x4 rootInCam = authored.transform.worldToLocalMatrix * root.localToWorldMatrix;
                Vector3 rootPosition = rootInCam.GetColumn(3);
                Quaternion rootRotation = Quaternion.LookRotation(rootInCam.GetColumn(2), rootInCam.GetColumn(1));
                SerializedObject so = new SerializedObject(arms);
                so.FindProperty("rootInCameraPosition").vector3Value = rootPosition;
                so.FindProperty("rootInCameraRotation").quaternionValue = rootRotation;

                Vector3 rightGrip = Palm(root, "Right", false);
                Vector3 leftGrip = Palm(root, "Left", true);
                so.FindProperty("leftGripInWeapon").vector3Value = weaponBone.InverseTransformPoint(leftGrip);
                so.ApplyModifiedPropertiesWithoutUndo();

                Vector3 up = Vector3.ProjectOnPlane(authored.transform.up, barrel).normalized;
                Transform mag1 = Find(root, "Mag1_j");
                Transform mag2 = Find(root, "Mag2_j");
                List<GameObject> spares = new List<GameObject>();
                List<GameObject> magazines = new List<GameObject>();
                List<GameObject> owners = new List<GameObject>();
                foreach (WeaponVisual visual in visuals)
                {
                    if (visual == null || visual.GripRight == null)
                    {
                        continue;
                    }

                    if (PrefabUtility.IsPartOfPrefabInstance(visual.gameObject))
                    {
                        PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(visual.gameObject), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    }

                    Transform t = visual.transform;
                    t.rotation = Quaternion.LookRotation(barrel, up);
                    t.position += rightGrip - visual.GripRight.position;
                    t.SetParent(weaponBone, true);

                    Transform magazine = visual.Magazine;
                    // Pistool: magazijn blijft in de greep (eigen reload), niet aan de M4-magazijnbotten.
                    if (magazine != null && mag1 != null && mag2 != null && (ownMagazine == null || !ownMagazine.Contains(visual)))
                    {
                        magazine.SetParent(mag1, true);
                        Vector3 localPosition = magazine.localPosition;
                        Quaternion localRotation = magazine.localRotation;
                        GameObject spare = Object.Instantiate(magazine.gameObject, mag2);
                        spare.name = magazine.name + "_Nieuw";
                        spare.transform.localPosition = localPosition;
                        spare.transform.localRotation = localRotation;
                        spare.transform.localScale = magazine.localScale;
                        spare.SetActive(false);
                        spares.Add(spare);
                        magazines.Add(magazine.gameObject);
                        owners.Add(visual.gameObject);
                    }
                }

                SerializedObject spareSo = new SerializedObject(arms);
                SerializedProperty list = spareSo.FindProperty("spareMagazines");
                list.arraySize = spares.Count;
                for (int i = 0; i < spares.Count; i++)
                {
                    list.GetArrayElementAtIndex(i).objectReferenceValue = spares[i];
                }

                WriteList(spareSo.FindProperty("weaponMagazines"), magazines);
                WriteList(spareSo.FindProperty("magazineOwners"), owners);
                spareSo.ApplyModifiedPropertiesWithoutUndo();
            }
            finally
            {
                AnimationMode.StopAnimationMode();
            }
        }

        private static void WriteList(SerializedProperty list, List<GameObject> items)
        {
            list.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            }
        }

        private static Vector3 LongestAxis(Renderer renderer, Vector3 grip)
        {
            Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
            Vector3 size = mesh != null ? mesh.bounds.size : Vector3.forward;
            Vector3 axis = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
            Vector3 world = renderer.transform.TransformDirection(axis).normalized;
            Vector3 center = renderer.bounds.center;
            return Vector3.Dot(center - grip, world) >= 0f ? world : -world;
        }

        private static Vector3 Palm(Transform root, string side, bool isLeft)
        {
            Transform hand = Find(root, side + "Hand");
            Transform middle = Find(root, side + "HandMiddle1");
            Transform index = Find(root, side + "HandIndex1");
            Transform pinky = Find(root, side + "HandPinky1");
            if (hand == null || middle == null || index == null || pinky == null)
            {
                return hand != null ? hand.position : root.position;
            }

            Vector3 fingers = middle.position - hand.position;
            Vector3 palm = Vector3.Cross(fingers, index.position - pinky.position).normalized;
            if (isLeft)
            {
                palm = -palm;
            }

            return hand.position + fingers * 0.55f + palm * 0.035f;
        }

        private static void ConfigureImporter()
        {
            ModelImporter importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null)
            {
                return;
            }

            bool changed = importer.animationType != ModelImporterAnimationType.Generic || !importer.importCameras
                || importer.materialImportMode != ModelImporterMaterialImportMode.None;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importCameras = true;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;

            List<ModelImporterClipAnimation> wanted = new List<ModelImporterClipAnimation>();
            foreach (TakeInfo take in importer.importedTakeInfos)
            {
                string name = ClipName(take.name);
                if (name == null || !take.name.StartsWith("Armature"))
                {
                    continue;
                }

                wanted.Add(new ModelImporterClipAnimation
                {
                    name = name,
                    takeName = take.name,
                    firstFrame = take.startTime * take.sampleRate,
                    lastFrame = take.stopTime * take.sampleRate,
                    loopTime = name == FpsArms.Idle
                });
            }

            if (wanted.Count > 0 && (changed || importer.clipAnimations.Length != wanted.Count))
            {
                importer.clipAnimations = wanted.ToArray();
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        private static string ClipName(string take)
        {
            // Take-namen zijn "Armature|<Naam>|..." of "Armature|<Naam>": kijk naar de losse delen.
            string[] parts = take.Split('|');
            foreach (string raw in parts)
            {
                string part = raw.Trim();
                if (part == "Reload_Empty" || part == "ReloadEmpty") return FpsArms.ReloadEmpty;
            }

            foreach (string raw in parts)
            {
                switch (raw.Trim())
                {
                    case "Reload": return FpsArms.Reload;
                    case "Idle": return FpsArms.Idle;
                    case "Fire": return FpsArms.Fire;
                    case "Draw": return FpsArms.Draw;
                    case "Holster": return "Holster";
                }
            }

            return null;
        }

        private static Dictionary<string, AnimationClip> LoadClips()
        {
            Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    // De take heet in de FBX "Reload_Empty"; onze state heet "ReloadEmpty".
                    clips[clip.name == "Reload_Empty" ? FpsArms.ReloadEmpty : clip.name] = clip;
                }
            }

            return clips;
        }

        private static AnimatorController BuildController(Dictionary<string, AnimationClip> clips)
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            foreach (AnimatorControllerParameter parameter in controller.parameters)
            {
                if (parameter.name == "Speed")
                {
                    parameter.defaultFloat = 1f;
                }
            }

            controller.parameters = controller.parameters;
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            foreach (string name in new[] { FpsArms.Idle, FpsArms.Fire, FpsArms.Reload, FpsArms.ReloadEmpty, FpsArms.Draw })
            {
                if (!clips.TryGetValue(name, out AnimationClip clip))
                {
                    continue;
                }

                AnimatorState state = machine.AddState(name);
                state.motion = clip;
                state.speedParameter = "Speed";
                state.speedParameterActive = name != FpsArms.Idle && name != FpsArms.Fire;
                if (name == FpsArms.Idle)
                {
                    machine.defaultState = state;
                }
            }

            AnimatorState idleState = machine.states.First(s => s.state.name == FpsArms.Idle).state;
            foreach (ChildAnimatorState child in machine.states)
            {
                if (child.state != idleState)
                {
                    AnimatorStateTransition back = child.state.AddTransition(idleState);
                    back.hasExitTime = true;
                    back.exitTime = 0.95f;
                    back.duration = 0.1f;
                }
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static Material Lit(string name, string texture, string normal, Color color)
        {
            string path = Dir + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + texture) : null);
            Texture2D normalMap = normal != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + normal) : null;
            if (normalMap != null)
            {
                TextureImporter importer = AssetImporter.GetAtPath(Dir + "/" + normal) as TextureImporter;
                if (importer != null && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    importer.SaveAndReimport();
                }

                material.SetTexture("_BumpMap", normalMap);
                material.EnableKeyword("_NORMALMAP");
            }
            else
            {
                material.SetTexture("_BumpMap", null);
                material.DisableKeyword("_NORMALMAP");
            }

            material.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Transform Find(Transform root, string name)
        {
            if (root.name == name)
            {
                return root;
            }

            foreach (Transform child in root)
            {
                Transform found = Find(child, name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
