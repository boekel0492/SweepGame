using System.Collections.Generic;
using System.IO;
using Sweep.Combat;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.EditorTools
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class WeaponBuilder
    {
        private const string Root = "Assets/_Project";
        private const string WeaponDir = Root + "/Weapons";
        private const string ModelDir = WeaponDir + "/Models";
        private const string PackDir = ModelDir + "/Pack";
        private const string MaterialDir = WeaponDir + "/Materials";
        private const string VisualDir = WeaponDir + "/Prefabs";
        private const string DataDir = WeaponDir + "/Data";
        private const string AudioDir = Root + "/Audio/Weapons";
        private const string NetworkPrefabDir = Root + "/Prefabs/Network";
        private const string DatabasePath = Root + "/Resources/Sweep/WeaponDatabase.asset";
        private const string PickupPath = NetworkPrefabDir + "/ItemPickup.prefab";

        public sealed class Result
        {
            public WeaponDatabase Database;
            public readonly List<WeaponDefinition> Weapons = new List<WeaponDefinition>();
            public GameObject PickupPrefab;
        }

        private sealed class Spec
        {
            public string Name;
            public string Model;
            public byte Id;
            public float Length;
            public Vector2 Grip;
            public Vector2? Left;
            public Vector2 Muzzle;
            public Vector2 Sight;
            /// <summary>Model uit het Weapons Pack (met losse Mag/Bolt en Socket_-punten). Leeg = oud model.</summary>
            public string Pack;
            public string PackTexture;
        }

        private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

        public static Result Build(int interactLayer)
        {
            EnsureFolder(MaterialDir);
            EnsureFolder(VisualDir);
            EnsureFolder(DataDir);
            EnsureFolder(NetworkPrefabDir);
            EnsureFolder(Root + "/Resources/Sweep");

            CreateMaterials();

            Spec[] specs =
            {
                new Spec { Name = "AK47", Model = "AK47.fbx", Id = 1, Length = 0.88f, Grip = new Vector2(0.323f, 0.494f), Left = new Vector2(0.701f, 0.71f), Muzzle = new Vector2(1f, 0.84f), Sight = new Vector2(0.15f, 0.95f), Pack = "AK47_Pack.fbx", PackTexture = "Ak47.png" },
                new Spec { Name = "Pistol", Model = "Pistol.fbx", Id = 2, Length = 0.217f, Grip = new Vector2(0.176f, 0.483f), Left = null, Muzzle = new Vector2(1f, 0.87f), Sight = new Vector2(0.1f, 0.97f), Pack = "M9_Pack.fbx", PackTexture = "M9.png" },
                new Spec { Name = "Sniper", Model = "Sniper.fbx", Id = 3, Length = 1.1f, Grip = new Vector2(0.287f, 0.497f), Left = new Vector2(0.527f, 0.45f), Muzzle = new Vector2(1f, 0.73f), Sight = new Vector2(0.25f, 0.90f), Pack = "M24_Pack.fbx", PackTexture = "M24.png" }
            };

            Result result = new Result();
            foreach (Spec spec in specs)
            {
                string modelPath = ModelDir + "/" + spec.Model;
                string packPath = string.IsNullOrEmpty(spec.Pack) ? null : PackDir + "/" + spec.Pack;
                if (packPath != null && AssetDatabase.LoadAssetAtPath<GameObject>(packPath) != null)
                {
                    modelPath = packPath;
                    CreatePackMaterial(spec);
                }

                if (!ConfigureModel(modelPath))
                {
                    continue;
                }

                GameObject visual = BuildVisual(spec, modelPath);
                if (visual == null)
                {
                    continue;
                }

                result.Weapons.Add(CreateDefinition(spec, visual));
            }

            result.Database = CreateDatabase(result.Weapons);
            result.PickupPrefab = BuildPickupPrefab(interactLayer);
            AssetDatabase.SaveAssets();
            return result;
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

        private static void CreateMaterials()
        {
            materials.Clear();
            Lit("Black", new Color(0.06f, 0.06f, 0.065f), 0.35f, 0.3f);
            Lit("Black2", new Color(0.10f, 0.10f, 0.11f), 0.35f, 0.3f);
            Lit("DarkMetal", new Color(0.16f, 0.165f, 0.17f), 0.5f, 0.8f);
            Lit("Metal", new Color(0.32f, 0.33f, 0.34f), 0.55f, 0.85f);
            Lit("Wood", new Color(0.45f, 0.28f, 0.15f), 0.25f, 0f);
            Lit("DarkWood", new Color(0.28f, 0.17f, 0.10f), 0.25f, 0f);
            Lit("Green", new Color(0.33f, 0.40f, 0.28f), 0.2f, 0f);
            Lit("Grey", new Color(0.45f, 0.46f, 0.45f), 0.3f, 0.2f);
            Lit("Glass", new Color(0.15f, 0.20f, 0.25f), 0.9f, 0.2f);
            Lit("AmmoBox", new Color(0.32f, 0.36f, 0.22f), 0.2f, 0f);
            Unlit("Tracer", new Color(3f, 2.3f, 1.1f)); // HDR: gloeit met bloom
            Unlit("MuzzleFlash", new Color(1f, 0.78f, 0.4f));
            FlashMaterial("MuzzleFront", "MuzzleFlash_Front.png");
            FlashMaterial("MuzzleSide", "MuzzleFlash_Side.png");
            Particle("Particle");
        }

        private static Material LoadOrCreate(string name, string shaderName)
        {
            string path = MaterialDir + "/Weapon_" + name + ".mat";
            Shader shader = Shader.Find(shaderName);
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

            materials[name] = material;
            return material;
        }

        private static void Lit(string name, Color color, float smoothness, float metallic)
        {
            Material material = LoadOrCreate(name, "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(material);
        }

        private static void Unlit(string name, Color color)
        {
            Material material = LoadOrCreate(name, "Universal Render Pipeline/Unlit");
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
        }

        /// <summary>Additief, dubbelzijdig, met een vlam-textuur (geen vierkant blok meer).</summary>
        private static void FlashMaterial(string name, string textureFile)
        {
            string texturePath = WeaponDir + "/Textures/" + textureFile;
            TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
            if (importer != null && (importer.wrapMode != TextureWrapMode.Clamp || !importer.alphaIsTransparency || importer.mipmapEnabled))
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            Material material = LoadOrCreate(name, "Universal Render Pipeline/Particles/Unlit");
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetColor("_BaseColor", new Color(1.6f, 1.35f, 1.1f, 1f));
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f);
            material.SetFloat("_SrcBlend", (float)BlendMode.One);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)RenderQueue.Transparent + 10;
            EditorUtility.SetDirty(material);
        }

        private static void Particle(string name)
        {
            Material material = LoadOrCreate(name, "Universal Render Pipeline/Particles/Unlit");
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
        }

        /// <summary>URP-materiaal met de textuur uit het Weapons Pack (één per wapen).</summary>
        private static void CreatePackMaterial(Spec spec)
        {
            string texturePath = PackDir + "/" + spec.PackTexture;
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            Material material = LoadOrCreate("Pack_" + spec.Name, "Universal Render Pipeline/Lit");
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0.32f);
            material.SetFloat("_Metallic", 0.15f);
            EditorUtility.SetDirty(material);
            // De naam in de FBX is "Pack_<Naam>" (AK47 / M9 / M24): koppel beide spellingen.
            string fbxName = spec.Pack.Replace("_Pack.fbx", string.Empty);
            materials["Pack_" + fbxName] = material;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name)
                {
                    return child;
                }
            }

            return null;
        }

        private static Vector3 SocketOr(Transform model, Transform root, string name, Vector3 fallback)
        {
            Transform socket = FindDeep(model, "Socket_" + name);
            return socket != null ? root.InverseTransformPoint(socket.position) : fallback;
        }

        private static bool ConfigureModel(string path)
        {
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError("[Sweep] Wapenmodel niet gevonden: " + path);
                return false;
            }

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (KeyValuePair<string, Material> pair in materials)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
            }

            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.addCollider = false;
            importer.SaveAndReimport();
            return true;
        }

        private static GameObject BuildVisual(Spec spec, string modelPath)
        {
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelAsset == null)
            {
                return null;
            }

            GameObject root = new GameObject(spec.Name + "_Visual");
            Transform holder = new GameObject("Model").transform;
            holder.SetParent(root.transform, false);
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            model.transform.SetParent(holder, false);
            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(collider);
            }

            List<Vector3> points = Vertices(model.transform);
            Bounds bounds = BoundsOf(points);
            Vector3 size = bounds.size;
            Vector3 longAxis = size.x >= size.z ? Vector3.right : Vector3.forward;
            if (size.y > Mathf.Max(size.x, size.z))
            {
                Debug.LogWarning("[Sweep] " + spec.Name + ": onverwachte oriëntatie van het model.");
            }

            Vector3 muzzleDirection = FindMuzzleDirection(points, bounds, longAxis);
            holder.rotation = Quaternion.Inverse(Quaternion.LookRotation(muzzleDirection, Vector3.up));

            points = Vertices(model.transform);
            bounds = BoundsOf(points);
            float scale = spec.Length / Mathf.Max(0.0001f, bounds.size.z);
            holder.localScale = Vector3.one * scale;

            points = Vertices(model.transform);
            bounds = BoundsOf(points);
            Vector3 grip = SocketOr(model.transform, root.transform, "Grip_R", Landmark(bounds, spec.Grip));
            holder.position -= grip;
            bounds.center -= grip;

            Transform gripRight = Child(root.transform, "Grip_R", Vector3.zero);
            Vector3 leftPosition = spec.Left.HasValue ? Landmark(bounds, spec.Left.Value) : new Vector3(-0.035f, -0.025f, 0.012f);
            Transform gripLeft = Child(root.transform, "Grip_L", SocketOr(model.transform, root.transform, "Grip_L", leftPosition));
            Transform muzzle = Child(root.transform, "Muzzle", SocketOr(model.transform, root.transform, "Muzzle", Landmark(bounds, spec.Muzzle)));
            Transform sight = Child(root.transform, "Sight", SocketOr(model.transform, root.transform, "Sight", Landmark(bounds, spec.Sight)));
            Transform magWellSocket = FindDeep(model.transform, "Socket_MagWell");
            Transform magWell = magWellSocket != null ? Child(root.transform, "MagWell", root.transform.InverseTransformPoint(magWellSocket.position)) : null;
            Transform magazine = FindDeep(model.transform, "Mag");
            Transform bolt = FindDeep(model.transform, "Bolt");

            GameObject flash = BuildMuzzleFlash(muzzle, spec.Name == "Pistol" ? 0.08f : 0.14f);

            WeaponVisual visual = root.AddComponent<WeaponVisual>();
            SetReference(visual, "gripRight", gripRight);
            SetReference(visual, "gripLeft", gripLeft);
            SetReference(visual, "muzzle", muzzle);
            SetReference(visual, "sight", sight);
            SetReference(visual, "muzzleFlash", flash);
            SetReference(visual, "magazine", magazine);
            SetReference(visual, "bolt", bolt);
            SetReference(visual, "magWell", magWell);

            string path = VisualDir + "/" + spec.Name + "_Visual.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject BuildMuzzleFlash(Transform muzzle, float size)
        {
            GameObject flash = new GameObject("MuzzleFlash");
            flash.transform.SetParent(muzzle, false);
            flash.transform.localPosition = new Vector3(0f, 0f, size * 0.05f);

            // Voorkant: ster-vlam naar de camera. Zijkant: twee gekruiste vlammen langs de loop.
            // Textuur: heet bij de loop (rechts in de textuur), naar voren uitwaaierend.
            float length = size * 2.4f;
            AddFlashQuad(flash.transform, "Flash_Front", materials["MuzzleFront"], new Vector3(0f, 0f, size * 0.15f), Quaternion.identity, new Vector3(size * 1.3f, size * 1.3f, 1f));
            AddFlashQuad(flash.transform, "Flash_Side_A", materials["MuzzleSide"], new Vector3(0f, 0f, length * 0.5f), Quaternion.LookRotation(Vector3.right, Vector3.up), new Vector3(length, size * 1.1f, 1f));
            AddFlashQuad(flash.transform, "Flash_Side_B", materials["MuzzleSide"], new Vector3(0f, 0f, length * 0.5f), Quaternion.LookRotation(Vector3.up, Vector3.left), new Vector3(length, size * 1.1f, 1f));

            Light light = flash.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 5f;
            light.intensity = 4f;
            light.color = new Color(1f, 0.72f, 0.4f);
            light.shadows = LightShadows.None;
            flash.SetActive(false);
            return flash;
        }

        private static void AddFlashQuad(Transform parent, string name, Material material, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = position;
            quad.transform.localRotation = rotation;
            quad.transform.localScale = scale;
            Renderer quadRenderer = quad.GetComponent<Renderer>();
            quadRenderer.sharedMaterial = material;
            quadRenderer.shadowCastingMode = ShadowCastingMode.Off;
            quadRenderer.receiveShadows = false;
        }

        private static Vector3 FindMuzzleDirection(List<Vector3> points, Bounds bounds, Vector3 axis)
        {
            float min = Vector3.Dot(bounds.min, axis);
            float max = Vector3.Dot(bounds.max, axis);
            float band = (max - min) * 0.08f;
            float lowA = float.MaxValue, highA = float.MinValue, lowB = float.MaxValue, highB = float.MinValue;
            foreach (Vector3 point in points)
            {
                float along = Vector3.Dot(point, axis);
                if (along <= min + band)
                {
                    lowA = Mathf.Min(lowA, point.y);
                    highA = Mathf.Max(highA, point.y);
                }
                else if (along >= max - band)
                {
                    lowB = Mathf.Min(lowB, point.y);
                    highB = Mathf.Max(highB, point.y);
                }
            }

            float heightA = highA - lowA;
            float heightB = highB - lowB;
            return heightB < heightA ? axis : -axis;
        }

        private static Vector3 Landmark(Bounds bounds, Vector2 fraction)
        {
            return new Vector3(
                bounds.center.x,
                bounds.min.y + fraction.y * bounds.size.y,
                bounds.min.z + fraction.x * bounds.size.z);
        }

        private static List<Vector3> Vertices(Transform model)
        {
            List<Vector3> points = new List<Vector3>();
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                foreach (Vector3 vertex in filter.sharedMesh.vertices)
                {
                    points.Add(matrix.MultiplyPoint3x4(vertex));
                }
            }

            return points;
        }

        private static Bounds BoundsOf(List<Vector3> points)
        {
            Bounds bounds = new Bounds(points.Count > 0 ? points[0] : Vector3.zero, Vector3.zero);
            foreach (Vector3 point in points)
            {
                bounds.Encapsulate(point);
            }

            return bounds;
        }

        private static Transform Child(Transform parent, string name, Vector3 localPosition)
        {
            Transform child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = localPosition;
            return child;
        }

        private static WeaponDefinition CreateDefinition(Spec spec, GameObject visual)
        {
            string path = DataDir + "/" + spec.Name + ".asset";
            WeaponDefinition weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(path);
            if (weapon == null)
            {
                weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
                ApplyDefaults(spec.Name, weapon);
                AssetDatabase.CreateAsset(weapon, path);
            }

            weapon.Id = spec.Id;
            weapon.VisualPrefab = visual;
            ApplyHold(spec.Name, weapon);
            ApplyReload(spec.Name, weapon);
            WeaponBalance.Apply(spec.Name, weapon);
            string fire = spec.Name == "AK47" ? "AK47_Fire" : spec.Name == "Pistol" ? "Pistol_Fire" : "Sniper_Fire";
            // Echte schoten (Crunchy's Gun Sound Pack) in Audio/Weapons/Fire: <naam>_1..n. Anders het oude geluid.
            List<AudioClip> variants = new List<AudioClip>();
            for (int i = 1; i <= 8; i++)
            {
                AudioClip variant = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/Fire/" + fire + "_" + i + ".wav");
                if (variant != null)
                {
                    variants.Add(variant);
                }
            }

            weapon.FireVariants = variants.ToArray();
            weapon.FireSound = variants.Count > 0 ? variants[0] : Clip(fire);
            weapon.ReloadSound = Clip(spec.Name == "Pistol" ? "Pistol_Reload" : "Rifle_Reload");
            weapon.CycleSound = spec.Name == "Sniper" ? Clip("Bolt_Cycle") : null;
            weapon.DrySound = Clip("Dry_Fire");
            weapon.MagOutSound = Clip("Mag_Out");
            weapon.MagInSound = Clip("Mag_In");
            weapon.BoltPullSound = Clip("Bolt_Pull");
            weapon.RoundInSound = Clip("Round_In");
            EditorUtility.SetDirty(weapon);
            return weapon;
        }

        private static void ApplyDefaults(string name, WeaponDefinition weapon)
        {
            switch (name)
            {
                case "AK47":
                    weapon.DisplayName = "AK-47";
                    weapon.Slot = WeaponSlot.Primary;
                    weapon.Ammo = AmmoType.Rifle762;
                    weapon.Mode = FireMode.Automatic;
                    weapon.RoundsPerMinute = 600f;
                    weapon.MagazineSize = 30;
                    weapon.ReloadTime = 2.3f;
                    weapon.MuzzleVelocity = 715f;
                    weapon.Damage = 34f;
                    weapon.HeadMultiplier = 2.5f;
                    weapon.LimbMultiplier = 0.65f;
                    weapon.HipSpread = 2.5f;
                    weapon.AimSpread = 0.3f;
                    weapon.RecoilPitch = 1.1f;
                    weapon.RecoilYaw = 0.45f;
                    weapon.RecoilKick = 0.045f;
                    weapon.AimHorizontalFov = 70f;
                    weapon.AimDistance = 0.17f;
                    break;
                case "Pistol":
                    weapon.DisplayName = "Pistool";
                    weapon.Slot = WeaponSlot.Secondary;
                    weapon.Ammo = AmmoType.Pistol9mm;
                    weapon.Mode = FireMode.SemiAutomatic;
                    weapon.RoundsPerMinute = 400f;
                    weapon.MagazineSize = 12;
                    weapon.ReloadTime = 1.6f;
                    weapon.MuzzleVelocity = 360f;
                    weapon.Damage = 22f;
                    weapon.HeadMultiplier = 2.5f;
                    weapon.LimbMultiplier = 0.65f;
                    weapon.HipSpread = 2f;
                    weapon.AimSpread = 0.6f;
                    weapon.RecoilPitch = 1.6f;
                    weapon.RecoilYaw = 0.6f;
                    weapon.RecoilKick = 0.05f;
                    weapon.AimHorizontalFov = 75f;
                    weapon.AimDistance = 0.3f;
                    break;
                default:
                    weapon.DisplayName = "Sniper";
                    weapon.Slot = WeaponSlot.Primary;
                    weapon.Ammo = AmmoType.Sniper308;
                    weapon.Mode = FireMode.BoltAction;
                    weapon.RoundsPerMinute = 40f;
                    weapon.MagazineSize = 5;
                    weapon.ReloadTime = 3.2f;
                    weapon.MuzzleVelocity = 850f;
                    weapon.Damage = 85f;
                    weapon.HeadMultiplier = 3f;
                    weapon.LimbMultiplier = 0.7f;
                    weapon.HipSpread = 4f;
                    weapon.AimSpread = 0.02f;
                    weapon.RecoilPitch = 3.2f;
                    weapon.RecoilYaw = 0.6f;
                    weapon.RecoilKick = 0.06f;
                    weapon.AimHorizontalFov = 15f;
                    weapon.Scoped = true;
                    weapon.AimDistance = 0.12f;
                    break;
            }
        }

        /// <summary>Gebalanceerde reload-tijden (zie Docs/WEAPONS_PLAN.md). Altijd toegepast.</summary>
        private static void ApplyReload(string name, WeaponDefinition weapon)
        {
            switch (name)
            {
                case "AK47":
                    weapon.MagazineSize = 30;
                    // Afgestemd op de reload-clips van de FPS-armen (3,6 / 3,8 s): bijna op normale snelheid.
                    weapon.ReloadTime = 3.2f;
                    weapon.ReloadEmptyTime = 3.7f;
                    weapon.Reload = ReloadStyle.Magazine;
                    weapon.ChamberRound = true;
                    break;
                case "Pistol":
                    weapon.DisplayName = "M9";
                    weapon.MagazineSize = 15;
                    weapon.ReloadTime = 2.0f;
                    weapon.ReloadEmptyTime = 2.4f;
                    weapon.Reload = ReloadStyle.Magazine;
                    weapon.ChamberRound = true;
                    break;
                default:
                    weapon.DisplayName = "M24";
                    weapon.MagazineSize = 5;
                    weapon.ReloadTime = 3.4f;
                    weapon.ReloadEmptyTime = 4.2f;
                    weapon.Reload = ReloadStyle.SingleRounds;
                    weapon.ChamberRound = false;
                    break;
            }
        }

        private static void ApplyHold(string name, WeaponDefinition weapon)
        {
            weapon.RightFingers = new Vector3(-0.25f, -0.45f, 0.85f);
            weapon.RightThumbSide = new Vector3(0f, 1f, 0.35f);
            weapon.RightCurl = 0.85f;
            weapon.LeftCurl = 0.9f;
            bool pistol = name == "Pistol";
            weapon.HoldPose = pistol ? MixamoPoses.Pistol() : MixamoPoses.Rifle();
            weapon.PoseFromRightHand = pistol;
            weapon.PoseGripOffset = pistol ? new Vector3(0f, -0.025f, 0f) : Vector3.zero;
            weapon.PoseRotationOffset = pistol ? new Vector3(0f, 0f, -12f) : Vector3.zero;
            weapon.AimOffset = name == "AK47" ? new Vector3(0f, -0.006f, -0.04f) : pistol ? new Vector3(0f, -0.005f, -0.03f) : Vector3.zero;
            weapon.PoseHipRotation = pistol ? new Vector3(8f, 7f, 0f) : new Vector3(9f, 11f, -3f);
            // Heup: wapen rechtsonder in beeld, zodat je de reload en je linkerhand ziet (sniper verder weg, anders zit de scope in beeld).
            weapon.PoseHipOffset = pistol ? new Vector3(0.05f, -0.045f, 0f) : name == "Sniper" ? new Vector3(0.08f, -0.06f, -0.02f) : new Vector3(0.055f, -0.035f, -0.01f);
            // Reload: wapen omhoog gekanteld met de zijkant naar je toe, zodat je het magazijn en je linkerhand ziet.
            // Draait om de greep; alleen het wapen en de rechterhand draaien mee, niet je schouders.
            weapon.ReloadPoseOffset = new Vector3(-0.08f, 0.12f, 0.06f);
            weapon.ReloadPoseRotation = new Vector3(-12f, 20f, -20f);
            // Alle wapens op de FPS-armen uit het M4-pack (houding + draw/fire/reload-animaties).
            weapon.UseFpsArms = true;
            // Onderdelen: demper op alle drie, red dot alleen op de AK (de M24 heeft al een scope).
            weapon.AllowSuppressor = true;
            weapon.AllowRedDot = name == "AK47";
            weapon.AllowScope = name == "AK47";
            // Slijtage: elk schot kost staat; de sniper slijt sneller per schot (schiet ook veel minder).
            weapon.WearPerShot = name == "Sniper" ? 3 : 1;
            weapon.JamChanceWorn = 0.12f;
            if (pistol)
            {
                // Pistool-houding op de M4-armen: beide handen om het pistool, eigen draw/reload.
                // PoseHipOffset/Rotation = plek en draaiing van de greep in camera-ruimte (af te stellen met 'vm hip/rot/lh/lr').
                weapon.OneHanded = false;
                weapon.PistolStance = true;
                weapon.PoseHipOffset = new Vector3(0.13f, -0.135f, 0.42f);
                weapon.PoseHipRotation = new Vector3(2f, -3f, -8f);
                weapon.AimOffset = Vector3.zero;
                weapon.ReloadPoseOffset = Vector3.zero;
                weapon.PistolLeftOffset = new Vector3(-0.035f, -0.03f, 0f);
                weapon.PistolLeftRotation = new Vector3(0f, 0f, -90f);
                weapon.PistolArmsOffset = new Vector3(0.1f, -0.11f, 0.14f);
                weapon.PistolAimArmsShift = new Vector3(-0.13f, 0.14f, 0.03f);
            }
            else if (name == "Sniper")
            {
                weapon.PoseHipOffset = new Vector3(0.08f, -0.11f, 0.06f);
                weapon.PoseHipRotation = Vector3.zero;
                weapon.ReloadPoseOffset = new Vector3(-0.03f, 0.07f, 0.02f);
            }
            if (name == "AK47")
            {
                // Afgesteld in Play mode met 'vm': rechtsonder, zijkant zichtbaar, linkerhand onder de handguard.
                // Met de FPS-armen is de houding die van de animatie; dit zijn alleen kleine extra's (vm hip/rot).
                weapon.PoseHipOffset = new Vector3(0.03f, -0.015f, 0.01f);
                weapon.PoseHipRotation = Vector3.zero;
                // Reload: armen iets naar voren i.p.v. omhoog, anders vult de gekantelde AK het hele beeld.
                weapon.ReloadPoseOffset = new Vector3(-0.05f, 0.03f, 0.14f);
            }
            weapon.BodyYaw = name == "Pistol" ? 10f : 30f;
            weapon.ShoulderDrop = name == "Pistol" ? 0.07f : 0.15f;
            weapon.ArmReach = name == "Pistol" ? 0.97f : 0.9f;

            switch (name)
            {
                case "Pistol":
                    weapon.HipPosition = new Vector3(0.1f, -0.13f, 0.42f);
                    weapon.AimDistance = 0.44f;
                    weapon.RightWristOffset = new Vector3(0.035f, -0.015f, -0.065f);
                    weapon.RightFingers = new Vector3(-0.3f, -0.15f, 0.95f);
                    weapon.RightThumbSide = new Vector3(0f, 1f, 0.15f);
                    weapon.LeftWristOffset = new Vector3(-0.035f, 0.055f, -0.05f);
                    weapon.LeftFingers = new Vector3(0.25f, -0.85f, 0.45f);
                    weapon.LeftThumbSide = new Vector3(0f, 0.35f, 1f);
                    weapon.LeftCurl = 0.6f;
                    break;
                case "Sniper":
                    weapon.HipPosition = new Vector3(0.12f, -0.16f, 0.22f);
                    weapon.RightWristOffset = new Vector3(0.03f, 0.02f, -0.08f);
                    weapon.LeftWristOffset = new Vector3(-0.03f, -0.03f, -0.03f);
                    weapon.LeftFingers = new Vector3(0.9f, -0.2f, 0.35f);
                    weapon.LeftThumbSide = new Vector3(-0.3f, 0f, 1f);
                    break;
                default:
                    weapon.HipPosition = new Vector3(0.12f, -0.165f, 0.24f);
                    weapon.RightWristOffset = new Vector3(0.03f, 0.02f, -0.08f);
                    weapon.LeftWristOffset = new Vector3(-0.03f, -0.03f, -0.03f);
                    weapon.LeftFingers = new Vector3(0.9f, -0.2f, 0.35f);
                    weapon.LeftThumbSide = new Vector3(-0.3f, 0f, 1f);
                    break;
            }
        }

        private static AudioClip Clip(string name)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/" + name + ".wav");
            if (clip == null)
            {
                Debug.LogWarning("[Sweep] Geluid ontbreekt: " + name);
            }

            return clip;
        }

        private static WeaponDatabase CreateDatabase(List<WeaponDefinition> weapons)
        {
            WeaponDatabase database = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(DatabasePath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<WeaponDatabase>();
                AssetDatabase.CreateAsset(database, DatabasePath);
            }

            database.Weapons = new List<WeaponDefinition>(weapons);
            database.HitMarkerSound = Clip("Hit_Marker");
            database.PickupSound = Clip("Pickup");
            database.ImpactSound = Clip("Impact");
            database.FillSound = Clip("Mag_Fill");
            database.TracerMaterial = materials["Tracer"];
            database.ParticleMaterial = materials["Particle"];
            database.AmmoBoxMaterial = materials["AmmoBox"];
            EditorUtility.SetDirty(database);
            return database;
        }

        private static GameObject BuildPickupPrefab(int interactLayer)
        {
            GameObject root = new GameObject("ItemPickup");
            if (interactLayer >= 0)
            {
                root.layer = interactLayer;
            }

            root.AddComponent<NetworkObject>();
            BoxCollider trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(0.5f, 0.3f, 0.5f);
            trigger.center = new Vector3(0f, 0.15f, 0f);
            root.AddComponent<ItemPickup>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PickupPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        public static void SetReference(Object target, string field, Object value)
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

        public static void SetArray(Object target, string field, IList<Object> values)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null)
            {
                Debug.LogError("[Sweep] Veld " + field + " niet gevonden op " + target.GetType().Name);
                return;
            }

            property.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
