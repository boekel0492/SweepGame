using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sweep.Combat;
using Sweep.Player;
using Sweep.UI.PlayTest;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sweep.EditorTools
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class PlayTestBuilder
    {
        private const string Root = "Assets/_Project";
        private const string WorldDir = Root + "/World/PlayTest";
        private const string MaterialsDir = WorldDir + "/Materials";
        private const string GridTexturePath = WorldDir + "/Textures/PlayTest_Grid.png";
        private const string FootstepsDir = Root + "/Audio/Footsteps";
        private const string DataDir = Root + "/ScriptableObjects/Player";
        private const string MovementPath = DataDir + "/PlayerMovementSettings.asset";
        private const string FootstepLibraryPath = DataDir + "/FootstepLibrary.asset";
        private const string PrefabDir = Root + "/Prefabs/Player";
        private const string PrefabPath = PrefabDir + "/Player.prefab";
        private const string SceneDir = Root + "/Scenes/PlayTest";
        private const string ScenePath = SceneDir + "/PlayTest.unity";
        private const string LayoutPath = Root + "/UI/Layouts/PlayTest.uxml";
        private const string PanelSettingsPath = Root + "/Resources/Sweep/SweepPanelSettings.asset";
        private const string ViewmodelLayerName = "Viewmodel";
        private const string CharacterDir = Root + "/Characters/SurvivorCC";
        private const string CharacterModelPath = CharacterDir + "/Survivor_CC.fbx";
        private const string CharacterTextureDir = CharacterDir + "/Textures";
        private const string CharacterMaterialDir = CharacterDir + "/Materials";
        private const string AnimationDir = CharacterDir + "/Animations";
        private const string CharacterControllerPath = CharacterDir + "/Survivor.controller";
        private const string ViewmodelControllerPath = CharacterDir + "/ViewmodelArms.controller";
        private const string CorpsePath = Root + "/Prefabs/Network/Corpse.prefab";
        private static RuntimeAnimatorController viewmodelController;
        private const float CharacterHeight = 1.8f;

        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        [MenuItem("Sweep/Build Play-Test Map", priority = 40)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Play-test map",
                    "De PlayTest scène en de Player prefab worden opnieuw opgebouwd. Doorgaan?", "Bouwen", "Annuleren"))
            {
                return;
            }

            EnsureFolder(MaterialsDir);
            EnsureFolder(DataDir);
            EnsureFolder(PrefabDir);
            EnsureFolder(SceneDir);

            int viewmodelLayer = EnsureLayer(ViewmodelLayerName);
            int playerLayer = EnsureLayer("Player");
            int interactLayer = EnsureLayer("Interact");
            if (viewmodelLayer < 0 || playerLayer < 0 || interactLayer < 0)
            {
                Debug.LogError("[Sweep] Geen vrije layers gevonden voor Viewmodel/Player/Interact.");
                return;
            }

            ConfigureGridTexture();
            CreateMaterials();
            PlayerMovementSettings movement = EnsureMovementSettings();
            FootstepLibrary footsteps = EnsureFootstepLibrary();
            EnsureFolder(CharacterMaterialDir);
            EnsureFolder(AnimationDir);
            SetupCharacterMaterials();
            RuntimeAnimatorController characterController = SetupCharacterModel(movement);
            WeaponBuilder.Result weapons = WeaponBuilder.Build(interactLayer);
            GameObject corpse = BuildCorpsePrefab(characterController, interactLayer);
            GameObject prefab = BuildPlayerPrefab(movement, footsteps, viewmodelLayer, playerLayer, characterController, weapons);
            BuildScene(prefab, weapons, corpse);
            AddToBuildSettings();

            AssetDatabase.SaveAssets();
            ItemDatabaseBuilder.Build();
            Debug.Log("[Sweep] Play-test map gebouwd. Start via Play > Servers > Sweep Play-test.");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static int EnsureLayer(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0)
            {
                return existing;
            }

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                return -1;
            }

            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty layer = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(layer.stringValue))
                {
                    layer.stringValue = layerName;
                    tagManager.ApplyModifiedPropertiesWithoutUndo();
                    return i;
                }
            }

            return -1;
        }

        private static void ConfigureGridTexture()
        {
            TextureImporter importer = AssetImporter.GetAtPath(GridTexturePath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.sRGBTexture = true;
            importer.SaveAndReimport();
        }

        private static void CreateMaterials()
        {
            Materials.Clear();
            Texture2D grid = AssetDatabase.LoadAssetAtPath<Texture2D>(GridTexturePath);

            CreateMaterial("Ground", new Color(0.36f, 0.42f, 0.30f), grid, new Vector2(25f, 25f), 0.05f, 0f);
            CreateMaterial("Gravel", new Color(0.45f, 0.43f, 0.40f), grid, new Vector2(1f, 25f), 0.05f, 0f);
            CreateMaterial("Concrete", new Color(0.55f, 0.56f, 0.57f), grid, new Vector2(4f, 4f), 0.15f, 0f);
            CreateMaterial("Prop", new Color(1f, 0.42f, 0f), null, Vector2.one, 0.25f, 0f);
            CreateMaterial("Wall", new Color(0.62f, 0.60f, 0.56f), null, Vector2.one, 0.1f, 0f);
            CreateMaterial("Wood", new Color(0.42f, 0.30f, 0.20f), null, Vector2.one, 0.15f, 0f);
            CreateMaterial("Metal", new Color(0.30f, 0.34f, 0.38f), null, Vector2.one, 0.45f, 0.8f);
            CreateMaterial("Container", new Color(0.20f, 0.32f, 0.42f), null, Vector2.one, 0.35f, 0.6f);
            CreateMaterial("Trunk", new Color(0.30f, 0.22f, 0.16f), null, Vector2.one, 0.05f, 0f);
            CreateMaterial("Leaves", new Color(0.18f, 0.30f, 0.16f), null, Vector2.one, 0.05f, 0f);
            CreateMaterial("Clothing", new Color(0.22f, 0.25f, 0.22f), null, Vector2.one, 0.1f, 0f);
            CreateMaterial("Skin", new Color(0.78f, 0.60f, 0.48f), null, Vector2.one, 0.25f, 0f);
            CreateMaterial("Gloves", new Color(0.12f, 0.12f, 0.12f), null, Vector2.one, 0.2f, 0f);
            CreateMaterial("Rifle", new Color(0.10f, 0.11f, 0.12f), null, Vector2.one, 0.5f, 0.6f);
        }

        private static void CreateMaterial(string name, Color color, Texture2D texture, Vector2 tiling, float smoothness, float metallic)
        {
            string path = MaterialsDir + "/PlayTest_" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", tiling);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(material);
            Materials[name] = material;
        }

        private static PlayerMovementSettings EnsureMovementSettings()
        {
            PlayerMovementSettings settings = AssetDatabase.LoadAssetAtPath<PlayerMovementSettings>(MovementPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PlayerMovementSettings>();
                AssetDatabase.CreateAsset(settings, MovementPath);
            }

            return settings;
        }

        private static FootstepLibrary EnsureFootstepLibrary()
        {
            FootstepLibrary library = AssetDatabase.LoadAssetAtPath<FootstepLibrary>(FootstepLibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<FootstepLibrary>();
                AssetDatabase.CreateAsset(library, FootstepLibraryPath);
            }

            library.FallbackSurface = SurfaceType.Dirt;
            library.Entries = new List<FootstepLibrary.Entry>();

            SurfaceType[] surfaces =
            {
                SurfaceType.Grass, SurfaceType.Dirt, SurfaceType.Gravel,
                SurfaceType.Concrete, SurfaceType.Wood, SurfaceType.Metal
            };

            foreach (SurfaceType surface in surfaces)
            {
                List<AudioClip> clips = new List<AudioClip>();
                for (int i = 1; i <= 4; i++)
                {
                    string path = FootstepsDir + "/Footstep_" + surface + "_0" + i + ".wav";
                    AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip != null)
                    {
                        clips.Add(clip);
                    }
                }

                library.Entries.Add(new FootstepLibrary.Entry
                {
                    Surface = surface,
                    Clips = clips.ToArray(),
                    Volume = surface == SurfaceType.Metal ? 0.5f : 0.6f
                });
            }

            EditorUtility.SetDirty(library);
            return library;
        }

        private static GameObject BuildPlayerPrefab(PlayerMovementSettings movement, FootstepLibrary footsteps, int viewmodelLayer, int playerLayer, RuntimeAnimatorController characterController, WeaponBuilder.Result weapons)
        {
            GameObject root = new GameObject("Player");
            root.layer = playerLayer;
            root.AddComponent<NetworkObject>();
            CharacterController controller = root.AddComponent<CharacterController>();
            controller.height = movement.StandingHeight;
            controller.radius = movement.Radius;
            controller.center = new Vector3(0f, movement.StandingHeight * 0.5f, 0f);
            controller.slopeLimit = 46f;
            controller.stepOffset = 0.35f;
            controller.skinWidth = 0.04f;
            controller.minMoveDistance = 0f;

            PlayerMotor motor = root.AddComponent<PlayerMotor>();
            FirstPersonLook look = root.AddComponent<FirstPersonLook>();
            root.AddComponent<LocalPlayerInput>();
            AudioSource audioSource = root.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            FootstepAudio footstepAudio = root.AddComponent<FootstepAudio>();
            CharacterBodyAnimator bodyAnimator = root.AddComponent<CharacterBodyAnimator>();
            PlayerController playerController = root.AddComponent<PlayerController>();
            root.AddComponent<PlayerIdentity>();
            PlayerHealth playerHealth = root.AddComponent<PlayerHealth>();
            PlayerWeapons playerWeapons = root.AddComponent<PlayerWeapons>();
            root.AddComponent<PlayerInteraction>();
            root.AddComponent<Sweep.Items.PlayerInventory>();

            GameObject weaponAudioObject = new GameObject("WeaponAudio");
            weaponAudioObject.transform.SetParent(root.transform, false);
            weaponAudioObject.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            AudioSource weaponAudio = weaponAudioObject.AddComponent<AudioSource>();
            weaponAudio.playOnAwake = false;

            Transform body = BuildBody(root.transform, bodyAnimator, characterController);
            BodyWeapon bodyWeapon = BuildBodyWeapon(body, weapons);

            Transform pivot = new GameObject("CameraPivot").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = new Vector3(0f, movement.StandingEyeHeight, 0f);

            GameObject cameraObject = new GameObject("PlayerCamera") { tag = "MainCamera" };
            cameraObject.transform.SetParent(pivot, false);
            Camera playerCamera = cameraObject.AddComponent<Camera>();
            playerCamera.nearClipPlane = 0.05f;
            playerCamera.farClipPlane = 1000f;
            playerCamera.fieldOfView = Camera.HorizontalToVerticalFieldOfView(90f, 16f / 9f);
            playerCamera.cullingMask = ~(1 << viewmodelLayer);
            cameraObject.AddComponent<AudioListener>();
            UniversalAdditionalCameraData baseData = playerCamera.GetUniversalAdditionalCameraData();
            baseData.renderType = CameraRenderType.Base;
            baseData.renderPostProcessing = false;

            GameObject viewmodelCameraObject = new GameObject("ViewmodelCamera");
            viewmodelCameraObject.transform.SetParent(cameraObject.transform, false);
            Camera viewmodelCamera = viewmodelCameraObject.AddComponent<Camera>();
            viewmodelCamera.nearClipPlane = 0.01f;
            viewmodelCamera.farClipPlane = 5f;
            viewmodelCamera.fieldOfView = 55f;
            viewmodelCamera.cullingMask = 1 << viewmodelLayer;
            UniversalAdditionalCameraData overlayData = viewmodelCamera.GetUniversalAdditionalCameraData();
            overlayData.renderType = CameraRenderType.Overlay;
            overlayData.renderShadows = false;
            baseData.cameraStack.Add(viewmodelCamera);

            ViewmodelAnimator viewmodel = BuildViewmodel(cameraObject.transform, viewmodelLayer, weapons, out ViewmodelWeapon viewmodelWeapon);

            SetReference(motor, "settings", movement);
            SetReference(look, "cameraPivot", pivot);
            SetReference(look, "playerCamera", playerCamera);
            SetReference(footstepAudio, "library", footsteps);
            SetReference(playerController, "viewmodel", viewmodel);
            SetReference(playerController, "body", bodyAnimator);
            SetReference(playerController, "footsteps", footstepAudio);
            SetReference(playerController, "bodyRoot", body);
            SetReference(playerController, "cameraRoot", cameraObject);
            SetReference(playerController, "footstepSource", audioSource);
            SetReference(playerWeapons, "viewmodel", viewmodelWeapon);
            SetReference(playerWeapons, "bodyWeapon", bodyWeapon);
            SetReference(playerWeapons, "audioSource", weaponAudio);
            SetReference(playerHealth, "bodyRoot", body.gameObject);
            SetReference(playerHealth, "viewmodelRoot", viewmodel.gameObject);
            cameraObject.SetActive(false);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static Transform BuildBody(Transform parent, CharacterBodyAnimator bodyAnimator, RuntimeAnimatorController controller)
        {
            Transform body = new GameObject("Body").transform;
            body.SetParent(parent, false);

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterModelPath);
            if (modelAsset == null)
            {
                Debug.LogError("[Sweep] Karakter niet gevonden: " + CharacterModelPath);
                return body;
            }

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            model.name = "Survivor";
            model.transform.SetParent(body, false);

            foreach (SkinnedMeshRenderer skinned in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skinned.updateWhenOffscreen = true;
                if (skinned.name == "TearLine" || skinned.name == "EyeOcclusion")
                {
                    skinned.enabled = false;
                }
            }

            FitModel(model.transform, body);

            Animator animator = model.GetComponent<Animator>();
            if (animator == null)
            {
                animator = model.AddComponent<Animator>();
            }

            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            SetReference(bodyAnimator, "animator", animator);
            return body;
        }

        private static void FitModel(Transform model, Transform body)
        {
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;
            model.localScale = Vector3.one;

            Transform foot = FindChild(model, "L_Foot");
            Transform toe = FindChild(model, "L_ToeBase");
            if (foot != null && toe != null)
            {
                Vector3 direction = toe.position - foot.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.0000001f)
                {
                    model.rotation = Quaternion.FromToRotation(direction.normalized, body.forward) * model.rotation;
                }
            }

            Bounds bounds = GetBounds(model);
            if (bounds.size.y > 0.001f)
            {
                model.localScale *= CharacterHeight / bounds.size.y;
            }

            bounds = GetBounds(model);
            Vector3 offset = new Vector3(body.position.x - bounds.center.x, body.position.y - bounds.min.y, body.position.z - bounds.center.z);
            model.position += offset;
        }

        private static Transform FindChild(Transform parent, string name)
        {
            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name)
                {
                    return child;
                }
            }

            return null;
        }

        private static Bounds GetBounds(Transform model)
        {
            Bounds bounds = new Bounds(model.position, Vector3.zero);
            bool first = true;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (first)
                {
                    bounds = renderer.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return bounds;
        }

        private static Texture2D CharacterTexture(string file, bool normalMap, bool srgb)
        {
            string path = CharacterTextureDir + "/" + file;
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError("[Sweep] Texture niet gevonden: " + path);
                return null;
            }

            importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb;
            importer.mipmapEnabled = true;
            importer.alphaIsTransparency = !normalMap && srgb;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material CharacterMaterial(string name, Color color, string baseMap, string normalMap, string maskMap, float smoothness, float alphaClip, bool doubleSided)
        {
            string path = CharacterMaterialDir + "/" + name + ".mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", baseMap != null ? CharacterTexture(baseMap, false, true) : null);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_SmoothnessTextureChannel", 0f);

            if (normalMap != null)
            {
                material.SetTexture("_BumpMap", CharacterTexture(normalMap, true, false));
                material.SetFloat("_BumpScale", 1f);
                material.EnableKeyword("_NORMALMAP");
            }
            else
            {
                material.SetTexture("_BumpMap", null);
                material.DisableKeyword("_NORMALMAP");
            }

            if (maskMap != null)
            {
                material.SetTexture("_MetallicGlossMap", CharacterTexture(maskMap, false, false));
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                material.SetFloat("_Smoothness", 1f);
            }
            else
            {
                material.SetTexture("_MetallicGlossMap", null);
                material.DisableKeyword("_METALLICSPECGLOSSMAP");
            }

            if (alphaClip > 0f)
            {
                material.SetFloat("_AlphaClip", 1f);
                material.SetFloat("_Cutoff", alphaClip);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else
            {
                material.SetFloat("_AlphaClip", 0f);
                material.DisableKeyword("_ALPHATEST_ON");
                material.renderQueue = -1;
            }

            material.SetFloat("_Cull", doubleSided ? 0f : 2f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static readonly Dictionary<string, Material> CharacterMaterials = new Dictionary<string, Material>();

        private static void SetupCharacterMaterials()
        {
            CharacterMaterials.Clear();
            Color white = Color.white;
            Color hidden = new Color(1f, 1f, 1f, 0f);

            Material head = CharacterMaterial("Skin_Head", white, "Skin_Head_BaseColor.png", "Skin_Head_Normal.png", "Skin_Head_MetallicSmoothness.png", 0.5f, 0f, false);
            Material skinBody = CharacterMaterial("Skin_Body", white, "Skin_Body_BaseColor.png", "Skin_Body_Normal.png", "Skin_Body_MetallicSmoothness.png", 0.5f, 0f, false);
            Material arm = CharacterMaterial("Skin_Arm", white, "Skin_Arm_BaseColor.png", "Skin_Arm_Normal.png", "Skin_Arm_MetallicSmoothness.png", 0.5f, 0f, false);
            Material leg = CharacterMaterial("Skin_Leg", white, "Skin_Leg_BaseColor.png", "Skin_Leg_Normal.png", "Skin_Leg_MetallicSmoothness.png", 0.5f, 0f, false);
            Material nails = CharacterMaterial("Nails", white, "Nails_BaseColor.png", "Nails_Normal.png", null, 0.55f, 0f, false);
            Material eyelash = CharacterMaterial("Eyelash", white, "Eyelash_BaseColor.png", null, null, 0.2f, 0.4f, true);
            Material eyeLeft = CharacterMaterial("Eye_L", white, "Eye_L_BaseColor.png", null, null, 0.85f, 0f, false);
            Material eyeRight = CharacterMaterial("Eye_R", white, "Eye_R_BaseColor.png", null, null, 0.85f, 0f, false);
            Material invisible = CharacterMaterial("Hidden", hidden, null, null, null, 0f, 0.5f, false);
            Material teeth = CharacterMaterial("Teeth", new Color(0.86f, 0.83f, 0.76f), null, null, null, 0.6f, 0f, false);
            Material tongue = CharacterMaterial("Tongue", new Color(0.62f, 0.32f, 0.30f), null, null, null, 0.5f, 0f, false);
            Material boxers = CharacterMaterial("Boxers", white, "Boxers_BaseColor.png", "Boxers_Normal.png", "Boxers_MetallicSmoothness.png", 0.1f, 0f, false);
            Material hairMain = CharacterMaterial("Hair_Main", white, "Hair_Main_BaseColor.png", null, null, 0.35f, 0.35f, true);
            Material hairFly = CharacterMaterial("Hair_Flyaway", white, "Hair_Flyaway_BaseColor.png", null, null, 0.35f, 0.35f, true);
            Material scalp = CharacterMaterial("Scalp", white, "Scalp_BaseColor.png", null, null, 0.2f, 0.3f, false);

            CharacterMaterials["Std_Skin_Head"] = head;
            CharacterMaterials["Std_Skin_Body"] = skinBody;
            CharacterMaterials["Std_Skin_Arm"] = arm;
            CharacterMaterials["Std_Skin_Leg"] = leg;
            CharacterMaterials["Std_Nails"] = nails;
            CharacterMaterials["Std_Eyelash"] = eyelash;
            CharacterMaterials["Std_Eye_L"] = eyeLeft;
            CharacterMaterials["Std_Eye_R"] = eyeRight;
            CharacterMaterials["Std_Cornea_L"] = invisible;
            CharacterMaterials["Std_Cornea_R"] = invisible;
            CharacterMaterials["Std_Tearline_L"] = invisible;
            CharacterMaterials["Std_Tearline_R"] = invisible;
            CharacterMaterials["Std_Eye_Occlusion_L"] = invisible;
            CharacterMaterials["Std_Eye_Occlusion_R"] = invisible;
            CharacterMaterials["Std_Upper_Teeth"] = teeth;
            CharacterMaterials["Std_Lower_Teeth"] = teeth;
            CharacterMaterials["Std_Tongue"] = tongue;
            CharacterMaterials["Boxers"] = boxers;
            CharacterMaterials["submesh_2_joelHair1_Transparency"] = hairMain;
            CharacterMaterials["submesh_0_flyOff1_Transparency"] = hairFly;
            CharacterMaterials["Scalp1_Transparency"] = scalp;
            CharacterMaterials["lambert1"] = skinBody;
        }

        private static RuntimeAnimatorController SetupCharacterModel(PlayerMovementSettings movement)
        {
            ModelImporter importer = AssetImporter.GetAtPath(CharacterModelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError("[Sweep] Karakter niet gevonden: " + CharacterModelPath);
                return null;
            }

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (KeyValuePair<string, Material> pair in CharacterMaterials)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
            }

            importer.importBlendShapes = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();

            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(CharacterModelPath).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogError("[Sweep] Humanoid avatar lukte niet voor " + CharacterModelPath);
                return null;
            }

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterModelPath);
            GameObject temp = Object.Instantiate(modelAsset);
            temp.transform.position = Vector3.zero;
            temp.transform.rotation = Quaternion.identity;
            Animator tempAnimator = temp.GetComponent<Animator>();
            if (tempAnimator == null)
            {
                tempAnimator = temp.AddComponent<Animator>();
            }

            tempAnimator.avatar = avatar;
            PoseSampler sampler = new PoseSampler(tempAnimator);

            AnimationClip idle = sampler.CreateClip(AnimationDir + "/Idle.anim", Gait.Idle(), 2f);
            AnimationClip walk = sampler.CreateClip(AnimationDir + "/Walk.anim", Gait.Walk(), 0.9f);
            AnimationClip run = sampler.CreateClip(AnimationDir + "/Run.anim", Gait.Run(), 0.7f);
            AnimationClip crouchIdle = sampler.CreateClip(AnimationDir + "/CrouchIdle.anim", Gait.CrouchIdle(), 2f);
            AnimationClip crouchWalk = sampler.CreateClip(AnimationDir + "/CrouchWalk.anim", Gait.CrouchWalk(), 1f);
            AnimationClip hold = sampler.CreateClip(AnimationDir + "/ViewmodelHold.anim", Gait.Hold(), 1f);
            Object.DestroyImmediate(temp);

            AssetDatabase.DeleteAsset(ViewmodelControllerPath);
            AnimatorController armsController = AnimatorController.CreateAnimatorControllerAtPath(ViewmodelControllerPath);
            AnimatorControllerLayer[] armsLayers = armsController.layers;
            armsLayers[0].iKPass = false;
            armsController.layers = armsLayers;
            AnimatorStateMachine armsMachine = armsController.layers[0].stateMachine;
            AnimatorState holdState = armsMachine.AddState("Hold");
            holdState.motion = hold;
            armsMachine.defaultState = holdState;
            foreach (AnimationClip pose in new[] { MixamoPoses.Rifle(), MixamoPoses.Pistol() })
            {
                if (pose != null)
                {
                    AnimatorState poseState = armsMachine.AddState(pose.name);
                    poseState.motion = pose;
                }
            }

            armsController.AddLayer("Grip");
            AnimatorControllerLayer[] gripLayers = armsController.layers;
            gripLayers[1].avatarMask = CreateFingerMask(AnimationDir + "/Fingers.mask");
            gripLayers[1].defaultWeight = 1f;
            gripLayers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            armsController.layers = gripLayers;
            AnimatorState gripState = armsController.layers[1].stateMachine.AddState("Grip");
            gripState.motion = CreateGripClip(AnimationDir + "/HandGrip.anim");

            EditorUtility.SetDirty(armsController);
            viewmodelController = armsController;

            AssetDatabase.DeleteAsset(CharacterControllerPath);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(CharacterControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Direction", AnimatorControllerParameterType.Float);
            controller.AddParameter("Crouch", AnimatorControllerParameterType.Float);
            AnimatorControllerParameter[] parameters = controller.parameters;
            parameters[1].defaultFloat = 1f;
            controller.parameters = parameters;

            AnimatorState state = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Crouch";
            tree.useAutomaticThresholds = false;

            BlendTree stand = tree.CreateBlendTreeChild(0f);
            stand.name = "Stand";
            stand.blendType = BlendTreeType.Simple1D;
            stand.blendParameter = "Speed";
            stand.useAutomaticThresholds = false;
            stand.AddChild(idle, 0f);
            stand.AddChild(walk, movement.WalkSpeed);
            stand.AddChild(run, movement.SprintSpeed);

            BlendTree crouch = tree.CreateBlendTreeChild(1f);
            crouch.name = "Crouch";
            crouch.blendType = BlendTreeType.Simple1D;
            crouch.blendParameter = "Speed";
            crouch.useAutomaticThresholds = false;
            crouch.AddChild(crouchIdle, 0f);
            crouch.AddChild(crouchWalk, movement.CrouchSpeed);

            state.speedParameter = "Direction";
            state.speedParameterActive = true;
            AnimatorControllerLayer[] bodyLayers = controller.layers;
            bodyLayers[0].iKPass = true;
            controller.layers = bodyLayers;
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AvatarMask CreateFingerMask(string path)
        {
            AvatarMask mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                AvatarMaskBodyPart part = (AvatarMaskBodyPart)i;
                mask.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers);
            }

            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mask, path);
            return mask;
        }

        private static AnimationClip CreateGripClip(string path)
        {
            AnimationClip clip = new AnimationClip();
            foreach (string side in new[] { "Left", "Right" })
            {
                bool right = side == "Right";
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                {
                    for (int joint = 1; joint <= 3; joint++)
                    {
                        float value;
                        if (finger == "Thumb")
                        {
                            value = joint == 1 ? 0.2f : -0.4f;
                        }
                        else if (finger == "Index")
                        {
                            value = right ? -0.55f : -0.7f;
                        }
                        else
                        {
                            value = -0.75f;
                        }

                        GripCurve(clip, side + "Hand." + finger + "." + joint + " Stretched", value);
                    }

                    GripCurve(clip, side + "Hand." + finger + ".Spread", finger == "Thumb" ? 0.3f : 0f);
                }
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        private static void GripCurve(AnimationClip clip, string property, float value)
        {
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), property), AnimationCurve.Constant(0f, 1f, value));
        }

        private sealed class Gait
        {
            public float ThighBase;
            public float ThighAmp;
            public float KneeBase;
            public float KneeAmp;
            public float ArmDown = 72f;
            public float ArmForward;
            public float ArmAmp;
            public float Elbow = 12f;
            public float Lean;
            public float Breath;
            public bool Grip;

            public static Gait Hold()
            {
                return new Gait { ArmDown = 55f, ArmForward = 55f, Elbow = 70f, Grip = true };
            }

            public static Gait Idle()
            {
                return new Gait { KneeBase = 3f, Breath = 1.5f };
            }

            public static Gait Walk()
            {
                return new Gait { ThighAmp = 26f, KneeBase = 4f, KneeAmp = 45f, ArmAmp = 20f, Elbow = 18f, Lean = 3f };
            }

            public static Gait Run()
            {
                return new Gait { ThighAmp = 42f, KneeBase = 10f, KneeAmp = 85f, ArmDown = 65f, ArmAmp = 38f, Elbow = 85f, Lean = 10f };
            }

            public static Gait CrouchIdle()
            {
                return new Gait { ThighBase = 70f, KneeBase = 115f, ArmForward = 20f, Elbow = 35f, Lean = 28f, Breath = 1f };
            }

            public static Gait CrouchWalk()
            {
                return new Gait { ThighBase = 65f, ThighAmp = 18f, KneeBase = 105f, KneeAmp = 30f, ArmForward = 20f, ArmAmp = 10f, Elbow = 35f, Lean = 26f };
            }
        }

        private sealed class PoseSampler
        {
            private readonly Animator animator;
            private readonly Transform root;
            private readonly HumanPoseHandler handler;
            private readonly Transform[] bones;
            private readonly Quaternion[] bind;
            private readonly Vector3 forward;
            private readonly Vector3 right;

            public PoseSampler(Animator animator)
            {
                this.animator = animator;
                root = animator.transform;
                handler = new HumanPoseHandler(animator.avatar, root);
                bones = root.GetComponentsInChildren<Transform>(true);
                bind = bones.Select(b => b.localRotation).ToArray();

                forward = root.forward;
                Transform foot = Bone(HumanBodyBones.LeftFoot);
                Transform toes = Bone(HumanBodyBones.LeftToes);
                if (foot != null && toes != null)
                {
                    Vector3 direction = toes.position - foot.position;
                    direction.y = 0f;
                    if (direction.sqrMagnitude > 0.0000001f)
                    {
                        forward = direction.normalized;
                    }
                }

                right = Vector3.Cross(Vector3.up, forward);
            }

            private Transform Bone(HumanBodyBones bone)
            {
                return animator.GetBoneTransform(bone);
            }

            private void ResetPose()
            {
                for (int i = 0; i < bones.Length; i++)
                {
                    bones[i].localRotation = bind[i];
                }
            }

            private static void Turn(Transform bone, Vector3 axis, float degrees, Transform probe, Vector3 wanted)
            {
                if (bone == null || probe == null || Mathf.Abs(degrees) < 0.001f)
                {
                    return;
                }

                Quaternion start = bone.rotation;
                Vector3 before = probe.position;
                bone.rotation = Quaternion.AngleAxis(1f, axis) * start;
                float sign = Vector3.Dot(probe.position - before, wanted) >= 0f ? 1f : -1f;
                bone.rotation = Quaternion.AngleAxis(degrees * sign, axis) * start;
            }

            private void Leg(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot, float thigh, float knee)
            {
                Transform upperBone = Bone(upper);
                Transform lowerBone = Bone(lower);
                Transform footBone = Bone(foot);
                Turn(upperBone, right, thigh, lowerBone, forward);
                Turn(lowerBone, right, knee, footBone, -forward);
            }

            private void Arm(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand, float down, float forwardAngle, float elbow)
            {
                Transform upperBone = Bone(upper);
                Transform lowerBone = Bone(lower);
                Transform handBone = Bone(hand);
                Turn(upperBone, forward, down, lowerBone, Vector3.down);
                Turn(upperBone, right, forwardAngle, lowerBone, forward);
                Turn(lowerBone, right, elbow, handBone, forward);
            }

            private void Pose(Gait gait, float phase)
            {
                ResetPose();
                float s = Mathf.Sin(phase);
                float c = Mathf.Cos(phase);
                float kneeLeft = gait.KneeBase + gait.KneeAmp * Mathf.Pow(Mathf.Max(0f, c), 1.5f);
                float kneeRight = gait.KneeBase + gait.KneeAmp * Mathf.Pow(Mathf.Max(0f, -c), 1.5f);
                Transform head = Bone(HumanBodyBones.Head);

                Turn(Bone(HumanBodyBones.Spine), right, gait.Lean * 0.5f, head, forward);
                Turn(Bone(HumanBodyBones.Chest), right, gait.Lean * 0.5f + Mathf.Sin(phase * 2f) * gait.Breath, head, forward);

                Leg(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, gait.ThighBase + gait.ThighAmp * s, kneeLeft);
                Leg(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, gait.ThighBase - gait.ThighAmp * s, kneeRight);
                Arm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, gait.ArmDown, gait.ArmForward - gait.ArmAmp * s, gait.Elbow);
                Arm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, gait.ArmDown, gait.ArmForward + gait.ArmAmp * s, gait.Elbow);
            }

            public AnimationClip CreateClip(string path, Gait gait, float length)
            {
                int keys = 31;
                int muscleCount = HumanTrait.MuscleCount;
                AnimationCurve[] curves = new AnimationCurve[muscleCount];
                for (int m = 0; m < muscleCount; m++)
                {
                    curves[m] = new AnimationCurve();
                }

                AnimationCurve rootY = new AnimationCurve();
                HumanPose pose = new HumanPose();
                for (int k = 0; k < keys; k++)
                {
                    float t = k / (float)(keys - 1);
                    Pose(gait, t * Mathf.PI * 2f);
                    handler.GetHumanPose(ref pose);
                    for (int m = 0; m < muscleCount; m++)
                    {
                        curves[m].AddKey(t * length, gait.Grip ? GripMuscle(HumanTrait.MuscleName[m], pose.muscles[m]) : pose.muscles[m]);
                    }

                    rootY.AddKey(t * length, pose.bodyPosition.y);
                }

                ResetPose();

                AnimationClip clip = new AnimationClip();
                for (int m = 0; m < muscleCount; m++)
                {
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), HumanTrait.MuscleName[m]), curves[m]);
                }

                SetRootCurve(clip, "RootT.x", 0f, length);
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), "RootT.y"), rootY);
                SetRootCurve(clip, "RootT.z", 0f, length);
                SetRootCurve(clip, "RootQ.x", 0f, length);
                SetRootCurve(clip, "RootQ.y", 0f, length);
                SetRootCurve(clip, "RootQ.z", 0f, length);
                SetRootCurve(clip, "RootQ.w", 1f, length);

                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                settings.loopBlendOrientation = true;
                settings.loopBlendPositionY = true;
                settings.loopBlendPositionXZ = true;
                settings.keepOriginalOrientation = true;
                settings.keepOriginalPositionXZ = true;
                settings.keepOriginalPositionY = false;
                settings.heightFromFeet = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);

                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(clip, path);
                return clip;
            }

            private static float GripMuscle(string name, float value)
            {
                if (!name.Contains("Stretched"))
                {
                    return value;
                }

                if (name.Contains("Thumb"))
                {
                    return 0.1f;
                }

                if (name.Contains("Index") || name.Contains("Middle") || name.Contains("Ring") || name.Contains("Little"))
                {
                    return -0.6f;
                }

                return value;
            }

            public Quaternion HandRotation(HumanBodyBones hand, HumanBodyBones finger, HumanBodyBones lowerArm, Vector3 wantedForward, Vector3 wantedUp)
            {
                ResetPose();
                Transform handBone = Bone(hand);
                if (handBone == null)
                {
                    return Quaternion.identity;
                }

                Transform fingerBone = Bone(finger);
                Transform armBone = Bone(lowerArm);
                Vector3 direction;
                if (fingerBone != null)
                {
                    direction = fingerBone.position - handBone.position;
                }
                else if (armBone != null)
                {
                    direction = handBone.position - armBone.position;
                }
                else
                {
                    return Quaternion.identity;
                }

                Quaternion frame = Quaternion.LookRotation(forward, Vector3.up);
                Quaternion inverse = Quaternion.Inverse(frame);
                Quaternion from = Quaternion.LookRotation(inverse * direction.normalized, Vector3.up);
                Quaternion to = Quaternion.LookRotation(wantedForward.normalized, wantedUp.normalized);
                return to * Quaternion.Inverse(from) * (inverse * handBone.rotation);
            }

            private static void SetRootCurve(AnimationClip clip, string property, float value, float length)
            {
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), property), AnimationCurve.Constant(0f, length, value));
            }
        }

        private static ViewmodelAnimator BuildViewmodel(Transform cameraTransform, int layer, WeaponBuilder.Result weapons, out ViewmodelWeapon viewmodelWeapon)
        {
            GameObject root = new GameObject("Viewmodel");
            root.transform.SetParent(cameraTransform, false);
            ViewmodelAnimator animator = root.AddComponent<ViewmodelAnimator>();

            GameObject holder = new GameObject("WeaponHolder");
            holder.transform.SetParent(root.transform, false);
            viewmodelWeapon = holder.AddComponent<ViewmodelWeapon>();
            List<Object> definitions = new List<Object>();
            List<Object> visuals = new List<Object>();
            foreach (WeaponDefinition weapon in weapons.Weapons)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(weapon.VisualPrefab);
                instance.transform.SetParent(holder.transform, false);
                instance.SetActive(false);
                definitions.Add(weapon);
                visuals.Add(instance.GetComponent<WeaponVisual>());
            }

            WeaponVisual first = visuals.Count > 0 ? (WeaponVisual)visuals[0] : null;
            ViewmodelArms arms = BuildViewmodelArms(root.transform, first != null ? first.GripRight : null, first != null ? first.GripLeft : null);

            WeaponBuilder.SetArray(viewmodelWeapon, "definitions", definitions);
            WeaponBuilder.SetArray(viewmodelWeapon, "visuals", visuals);
            SetReference(viewmodelWeapon, "arms", arms);

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
            }

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            return animator;
        }

        private static BodyWeapon BuildBodyWeapon(Transform body, WeaponBuilder.Result weapons)
        {
            GameObject pivot = new GameObject("WeaponPivot");
            pivot.transform.SetParent(body, false);
            pivot.transform.localPosition = new Vector3(0f, 1.42f, 0f);
            BodyWeapon bodyWeapon = pivot.AddComponent<BodyWeapon>();

            List<Object> definitions = new List<Object>();
            List<Object> visuals = new List<Object>();
            foreach (WeaponDefinition weapon in weapons.Weapons)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(weapon.VisualPrefab);
                instance.transform.SetParent(pivot.transform, false);
                instance.SetActive(false);
                definitions.Add(weapon);
                visuals.Add(instance.GetComponent<WeaponVisual>());
            }

            WeaponBuilder.SetArray(bodyWeapon, "definitions", definitions);
            WeaponBuilder.SetArray(bodyWeapon, "visuals", visuals);

            Animator animator = body.GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                BodyWeaponIK ik = animator.gameObject.AddComponent<BodyWeaponIK>();
                SetReference(ik, "animator", animator);
                SetReference(ik, "weapon", bodyWeapon);
            }

            return bodyWeapon;
        }

        private static GameObject BuildCorpsePrefab(RuntimeAnimatorController controller, int interactLayer)
        {
            EnsureFolder(Root + "/Prefabs/Network");
            GameObject root = new GameObject("Corpse");
            root.layer = interactLayer;
            root.AddComponent<Unity.Netcode.NetworkObject>();
            BoxCollider trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.25f, -0.8f);
            trigger.size = new Vector3(0.9f, 0.5f, 2f);
            root.AddComponent<Corpse>();

            Transform body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterModelPath);
            if (modelAsset != null)
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
                model.transform.SetParent(body, false);
                foreach (SkinnedMeshRenderer skinned in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    skinned.updateWhenOffscreen = true;
                    if (skinned.name == "TearLine" || skinned.name == "EyeOcclusion")
                    {
                        skinned.enabled = false;
                    }
                }

                FitModel(model.transform, body);
                Animator animator = model.GetComponent<Animator>();
                if (animator == null)
                {
                    animator = model.AddComponent<Animator>();
                }

                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullCompletely;

                body.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                Bounds bounds = GetBounds(model.transform);
                body.position += Vector3.up * (0.02f - bounds.min.y);
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, CorpsePath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static ViewmodelArms BuildViewmodelArms(Transform parent, Transform rightTarget, Transform leftTarget)
        {
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterModelPath);
            if (modelAsset == null || viewmodelController == null)
            {
                return null;
            }

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            model.name = "Arms";
            model.transform.SetParent(parent, false);

            Material hidden = AssetDatabase.LoadAssetAtPath<Material>(CharacterMaterialDir + "/Hidden.mat");
            foreach (SkinnedMeshRenderer skinned in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skinned.updateWhenOffscreen = true;
                if (skinned.name != "Body")
                {
                    skinned.enabled = false;
                    continue;
                }

                Material[] materials = skinned.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || (materials[i].name != "Skin_Arm" && materials[i].name != "Nails"))
                    {
                        materials[i] = hidden;
                    }
                }

                skinned.sharedMaterials = materials;
            }

            FitModel(model.transform, parent);
            Transform head = FindChild(model.transform, "Head");
            if (head != null)
            {
                model.transform.position += parent.TransformPoint(new Vector3(0f, -0.1f, -0.1f)) - head.position;
            }

            Animator animator = model.GetComponent<Animator>();
            if (animator == null)
            {
                animator = model.AddComponent<Animator>();
            }

            animator.runtimeAnimatorController = viewmodelController;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            ViewmodelArms arms = model.AddComponent<ViewmodelArms>();
            SetReference(arms, "animator", animator);
            SetReference(arms, "rightTarget", rightTarget);
            SetReference(arms, "leftTarget", leftTarget);
            return arms;
        }

        private static void Limb(string name, Transform parent, Vector3 from, Vector3 to, float thickness, string material)
        {
            Vector3 direction = to - from;
            GameObject limb = Part(name, PrimitiveType.Cube, parent, (from + to) * 0.5f, new Vector3(thickness, thickness, direction.magnitude), material);
            limb.transform.localRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        }

        private static GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 localPosition, Vector3 localScale, string material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.GetComponent<Renderer>().sharedMaterial = Materials[material];
            return part;
        }

        private static void SetReference(Object target, string field, Object value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null)
            {
                Debug.LogError("[Sweep] Veld " + field + " niet gevonden op " + target.GetType().Name);
                return;
            }

            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildScene(GameObject playerPrefab, WeaponBuilder.Result weapons, GameObject corpsePrefab)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.62f, 0.68f, 0.74f);
            RenderSettings.fogDensity = 0.008f;

            GameObject sun = new GameObject("Sun");
            Light light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.color = new Color(1f, 0.96f, 0.9f);
            light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.sun = light;

            Transform world = new GameObject("World").transform;
            BuildTerrain(world);
            BuildMovementCourse(world);
            BuildBuilding(world, new Vector3(0f, 0f, 30f));
            BuildTrees(world);
            BuildBoundary(world);

            Transform spawns = new GameObject("SpawnPoints").transform;
            Transform[] points = new Transform[8];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / points.Length;
                points[i] = SpawnPoint(spawns, "SpawnPoint_" + (i + 1), new Vector3(Mathf.Sin(angle) * 4f, 0.1f, -8f + Mathf.Cos(angle) * 4f));
            }

            BuildLoot(weapons, corpsePrefab);

            GameObject networkObject = new GameObject("NetworkManager");
            NetworkManager networkManager = networkObject.AddComponent<NetworkManager>();
            UnityTransport transport = networkObject.AddComponent<UnityTransport>();
            if (networkManager.NetworkConfig == null)
            {
                networkManager.NetworkConfig = new NetworkConfig();
            }

            networkManager.NetworkConfig.NetworkTransport = transport;
            networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
            networkManager.NetworkConfig.ConnectionApproval = true;
            networkManager.NetworkConfig.EnableSceneManagement = false;
            networkManager.NetworkConfig.TickRate = 30;
            EditorUtility.SetDirty(networkManager);

            PlayTestNetwork playTestNetwork = networkObject.AddComponent<PlayTestNetwork>();
            SetReference(playTestNetwork, "networkManager", networkManager);
            SetReference(playTestNetwork, "playerPrefab", playerPrefab);
            SerializedObject serializedNetwork = new SerializedObject(playTestNetwork);
            SerializedProperty pointsProperty = serializedNetwork.FindProperty("spawnPoints");
            pointsProperty.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                pointsProperty.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
            }
            serializedNetwork.ApplyModifiedPropertiesWithoutUndo();
            WeaponBuilder.SetArray(playTestNetwork, "networkPrefabs", new List<Object> { weapons.PickupPrefab, corpsePrefab });

            GameObject hudObject = new GameObject("HUD");
            UIDocument document = hudObject.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(LayoutPath);
            hudObject.AddComponent<PlayTestHud>();

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static void BuildLoot(WeaponBuilder.Result weapons, GameObject corpsePrefab)
        {
            GameObject lootObject = new GameObject("WorldLoot");
            WorldLoot loot = lootObject.AddComponent<WorldLoot>();
            SetReference(loot, "pickupPrefab", weapons.PickupPrefab);
            SetReference(loot, "corpsePrefab", corpsePrefab);

            WeaponDefinition ak = weapons.Weapons.Find(w => w.name == "AK47");
            WeaponDefinition pistol = weapons.Weapons.Find(w => w.name == "Pistol");
            WeaponDefinition sniper = weapons.Weapons.Find(w => w.name == "Sniper");

            LootPoint(loot.transform, "AK47_1", new Vector3(-4f, 0f, -2f), ak, AmmoType.None, 30);
            LootPoint(loot.transform, "AK47_2", new Vector3(4f, 0f, -2f), ak, AmmoType.None, 30);
            LootPoint(loot.transform, "AK47_3", new Vector3(-1.5f, 0.1f, 28f), ak, AmmoType.None, 30);
            LootPoint(loot.transform, "AK47_4", new Vector3(20f, 0.05f, 20f), ak, AmmoType.None, 30);
            LootPoint(loot.transform, "Pistol_1", new Vector3(-2f, 0f, -3f), pistol, AmmoType.None, 12);
            LootPoint(loot.transform, "Pistol_2", new Vector3(2f, 0f, -3f), pistol, AmmoType.None, 12);
            LootPoint(loot.transform, "Pistol_3", new Vector3(14f, 0.05f, 10f), pistol, AmmoType.None, 12);
            LootPoint(loot.transform, "Sniper_1", new Vector3(-10f, 1.8f, 16.5f), sniper, AmmoType.None, 5);
            LootPoint(loot.transform, "Sniper_2", new Vector3(2f, 0.1f, 32f), sniper, AmmoType.None, 5);
            LootPoint(loot.transform, "Ammo_Rifle_1", new Vector3(-4f, 0f, 0f), null, AmmoType.Rifle762, 60);
            LootPoint(loot.transform, "Ammo_Rifle_2", new Vector3(4f, 0f, 0f), null, AmmoType.Rifle762, 60);
            LootPoint(loot.transform, "Ammo_Rifle_3", new Vector3(1.5f, 0.1f, 28f), null, AmmoType.Rifle762, 60);
            LootPoint(loot.transform, "Ammo_Pistol_1", new Vector3(0f, 0f, 0f), null, AmmoType.Pistol9mm, 36);
            LootPoint(loot.transform, "Ammo_Sniper_1", new Vector3(-9f, 1.8f, 17.5f), null, AmmoType.Sniper308, 10);
            LootPoint(loot.transform, "Ammo_Sniper_2", new Vector3(3f, 0.1f, 33f), null, AmmoType.Sniper308, 10);
        }

        private static void LootPoint(Transform parent, string name, Vector3 position, WeaponDefinition weapon, AmmoType ammo, int amount)
        {
            GameObject point = new GameObject("Loot_" + name);
            point.transform.SetParent(parent, false);
            point.transform.position = position;
            point.transform.rotation = Quaternion.Euler(0f, (name.GetHashCode() & 0xff) * 1.4f, 0f);
            LootSpawnPoint spawn = point.AddComponent<LootSpawnPoint>();
            spawn.Weapon = weapon;
            spawn.Ammo = ammo;
            spawn.Amount = amount;
            spawn.RespawnSeconds = weapon != null ? 90f : 60f;
        }

        private static void BuildTerrain(Transform world)
        {
            Block("Ground", world, new Vector3(0f, -0.5f, 0f), new Vector3(200f, 1f, 200f), "Ground", SurfaceType.Grass);
            Block("Road", world, new Vector3(-20f, 0.01f, 0f), new Vector3(6f, 0.02f, 200f), "Gravel", SurfaceType.Gravel);
            Block("Yard", world, new Vector3(20f, 0.025f, 15f), new Vector3(30f, 0.05f, 30f), "Concrete", SurfaceType.Concrete);
        }

        private static void BuildMovementCourse(Transform world)
        {
            Transform course = new GameObject("MovementCourse").transform;
            course.SetParent(world, false);

            float[] boxHeights = { 0.5f, 1f, 1.5f };
            for (int i = 0; i < boxHeights.Length; i++)
            {
                float height = boxHeights[i];
                Block("JumpBox_" + height.ToString("0.0").Replace(',', '.'), course,
                    new Vector3(10f + i * 3f, 0.05f + height * 0.5f, 6f), new Vector3(1.5f, height, 1.5f), "Prop", SurfaceType.Wood);
            }

            float[] rampAngles = { 15f, 30f, 45f };
            for (int i = 0; i < rampAngles.Length; i++)
            {
                float angle = rampAngles[i];
                float length = 6f;
                float radians = angle * Mathf.Deg2Rad;
                Vector3 position = new Vector3(30f + i * 4.5f, Mathf.Sin(radians) * length * 0.5f, -12f + Mathf.Cos(radians) * length * 0.5f);
                GameObject ramp = Block("Ramp_" + angle, course, position, new Vector3(3f, 0.3f, length), "Concrete", SurfaceType.Concrete);
                ramp.transform.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            }

            float rise = 0.18f;
            float depth = 0.3f;
            int steps = 10;
            for (int i = 0; i < steps; i++)
            {
                float height = rise * (i + 1);
                Block("Step_" + (i + 1), course, new Vector3(-10f, height * 0.5f, 12f + i * depth),
                    new Vector3(2f, height, depth), "Wood", SurfaceType.Wood);
            }

            float platformHeight = rise * steps;
            float platformZ = 12f + steps * depth - depth * 0.5f + 2f;
            Block("PlatformBase", course, new Vector3(-10f, (platformHeight - 0.05f) * 0.5f, platformZ),
                new Vector3(4f, platformHeight - 0.05f, 4f), "Wall", SurfaceType.Concrete);
            Block("PlatformTop", course, new Vector3(-10f, platformHeight - 0.025f, platformZ),
                new Vector3(4f, 0.05f, 4f), "Metal", SurfaceType.Metal);

            float tunnelHeight = 1.3f;
            Block("TunnelWallLeft", course, new Vector3(-31.15f, tunnelHeight * 0.5f, 0f), new Vector3(0.3f, tunnelHeight, 6f), "Wall", SurfaceType.Concrete);
            Block("TunnelWallRight", course, new Vector3(-28.85f, tunnelHeight * 0.5f, 0f), new Vector3(0.3f, tunnelHeight, 6f), "Wall", SurfaceType.Concrete);
            Block("TunnelRoof", course, new Vector3(-30f, tunnelHeight + 0.15f, 0f), new Vector3(2.6f, 0.3f, 6f), "Wall", SurfaceType.Concrete);

            Block("CoverLow_1", course, new Vector3(6f, 0.6f, -18f), new Vector3(3f, 1.2f, 0.4f), "Wall", SurfaceType.Concrete);
            Block("CoverLow_2", course, new Vector3(-6f, 0.6f, -22f), new Vector3(3f, 1.2f, 0.4f), "Wall", SurfaceType.Concrete);
            Block("CoverHigh_1", course, new Vector3(0f, 1.25f, -26f), new Vector3(4f, 2.5f, 0.4f), "Wall", SurfaceType.Concrete);
            Block("CoverHigh_2", course, new Vector3(10f, 1.25f, -30f), new Vector3(0.4f, 2.5f, 4f), "Wall", SurfaceType.Concrete);

            Block("Container", course, new Vector3(15f, 1.3f, -25f), new Vector3(2.4f, 2.6f, 6f), "Container", SurfaceType.Metal);
        }

        private static void BuildBuilding(Transform world, Vector3 center)
        {
            Transform building = new GameObject("Building").transform;
            building.SetParent(world, false);
            building.localPosition = center;

            float size = 8f;
            float height = 3f;
            float wall = 0.25f;
            float half = size * 0.5f;
            float doorWidth = 1.2f;
            float doorHeight = 2.2f;
            float sideWidth = (size - doorWidth) * 0.5f;

            Block("Floor", building, new Vector3(0f, 0.05f, 0f), new Vector3(size, 0.1f, size), "Wood", SurfaceType.Wood);
            Block("WallBack", building, new Vector3(0f, height * 0.5f, half - wall * 0.5f), new Vector3(size, height, wall), "Wall", SurfaceType.Concrete);
            Block("WallLeft", building, new Vector3(-half + wall * 0.5f, height * 0.5f, 0f), new Vector3(wall, height, size), "Wall", SurfaceType.Concrete);
            Block("WallRight", building, new Vector3(half - wall * 0.5f, height * 0.5f, 0f), new Vector3(wall, height, size), "Wall", SurfaceType.Concrete);
            Block("WallFrontLeft", building, new Vector3(-half + sideWidth * 0.5f, height * 0.5f, -half + wall * 0.5f), new Vector3(sideWidth, height, wall), "Wall", SurfaceType.Concrete);
            Block("WallFrontRight", building, new Vector3(half - sideWidth * 0.5f, height * 0.5f, -half + wall * 0.5f), new Vector3(sideWidth, height, wall), "Wall", SurfaceType.Concrete);
            Block("WallFrontTop", building, new Vector3(0f, doorHeight + (height - doorHeight) * 0.5f, -half + wall * 0.5f), new Vector3(doorWidth, height - doorHeight, wall), "Wall", SurfaceType.Concrete);
            Block("Roof", building, new Vector3(0f, height + 0.1f, 0f), new Vector3(size + 0.4f, 0.2f, size + 0.4f), "Metal", SurfaceType.Metal);
        }

        private static void BuildTrees(Transform world)
        {
            Transform trees = new GameObject("Trees").transform;
            trees.SetParent(world, false);
            Random.State previous = Random.state;
            Random.InitState(1337);

            for (int i = 0; i < 40; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(45f, 92f);
                Vector3 position = new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                float scale = Random.Range(0.8f, 1.3f);

                Transform tree = new GameObject("Tree_" + (i + 1)).transform;
                tree.SetParent(trees, false);
                tree.localPosition = position;

                GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.name = "Trunk";
                trunk.transform.SetParent(tree, false);
                trunk.transform.localPosition = new Vector3(0f, 1.5f * scale, 0f);
                trunk.transform.localScale = new Vector3(0.4f * scale, 1.5f * scale, 0.4f * scale);
                trunk.GetComponent<Renderer>().sharedMaterial = Materials["Trunk"];
                trunk.AddComponent<SurfaceMaterial>().Surface = SurfaceType.Wood;

                GameObject leaves = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                leaves.name = "Leaves";
                Object.DestroyImmediate(leaves.GetComponent<Collider>());
                leaves.transform.SetParent(tree, false);
                leaves.transform.localPosition = new Vector3(0f, 4f * scale, 0f);
                leaves.transform.localScale = Vector3.one * 3f * scale;
                leaves.GetComponent<Renderer>().sharedMaterial = Materials["Leaves"];

                GameObjectUtility.SetStaticEditorFlags(trunk, StaticEditorFlags.BatchingStatic);
                GameObjectUtility.SetStaticEditorFlags(leaves, StaticEditorFlags.BatchingStatic);
            }

            Random.state = previous;
        }

        private static void BuildBoundary(Transform world)
        {
            Transform boundary = new GameObject("Boundary").transform;
            boundary.SetParent(world, false);
            Invisible("BoundaryNorth", boundary, new Vector3(0f, 5f, 100.5f), new Vector3(202f, 12f, 1f));
            Invisible("BoundarySouth", boundary, new Vector3(0f, 5f, -100.5f), new Vector3(202f, 12f, 1f));
            Invisible("BoundaryEast", boundary, new Vector3(100.5f, 5f, 0f), new Vector3(1f, 12f, 202f));
            Invisible("BoundaryWest", boundary, new Vector3(-100.5f, 5f, 0f), new Vector3(1f, 12f, 202f));
        }

        private static void Invisible(string name, Transform parent, Vector3 position, Vector3 size)
        {
            GameObject wall = new GameObject(name);
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = position;
            BoxCollider collider = wall.AddComponent<BoxCollider>();
            collider.size = size;
        }

        private static GameObject Block(string name, Transform parent, Vector3 localPosition, Vector3 size, string material, SurfaceType surface)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetParent(parent, false);
            block.transform.localPosition = localPosition;
            block.transform.localScale = size;
            block.GetComponent<Renderer>().sharedMaterial = Materials[material];
            block.AddComponent<SurfaceMaterial>().Surface = surface;
            GameObjectUtility.SetStaticEditorFlags(block, StaticEditorFlags.BatchingStatic);
            return block;
        }

        private static Transform SpawnPoint(Transform parent, string name, Vector3 position)
        {
            Transform point = new GameObject(name).transform;
            point.SetParent(parent, false);
            point.localPosition = position;
            point.localRotation = Quaternion.identity;
            return point;
        }

        private static void AddToBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == ScenePath))
            {
                return;
            }

            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
