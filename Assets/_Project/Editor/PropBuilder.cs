using System.Collections.Generic;
using System.IO;
using Sweep.WorldGen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.EditorTools
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    // Turns the imported prop packs (US road signs, pickup truck, Yughues bushes) into Sweep prefabs:
    // URP materials, weathered colours, merged meshes and colliders, ready for the world generator.
    public static class PropBuilder
    {
        private const string Dir = "Assets/_Project/World/Generated/Props";
        private const string MaterialDir = Dir + "/Materials";
        private const string SignDir = "Assets/CS - Signs Free/Prefabs/Medium";
        private const string PickupPath = "Assets/PickupTruck/Assets/Prefabs/Pickup.prefab";
        private const string BushDir = "Assets/YughuesFreeBushes2018/Prefabs";
        private const string WreckShaderPath = "Assets/_Project/World/Generated/Shaders/SweepWreck.shader";
        private const string RustPath = "Assets/_Project/World/Generated/Textures/Wreck_Rust.png";

        private static readonly Dictionary<Material, Material> converted = new Dictionary<Material, Material>();

        // Order matters: WorldRoads picks signs by these indices.
        public static readonly string[] SignNames =
        {
            "Sign_Sharp_Left", "Sign_Sharp_Right", "Sign_Chevron_L", "Sign_Chevron_R",
            "Sign_Slight_Left", "Sign_Slight_Right", "Sign_Speed_55", "Sign_Speed_40",
            "Sign_Hill", "Sign_Stop", "Sign_Crossroad", "Sign_Yield"
        };

        private static readonly Color[] PaintColors =
        {
            new Color(0.42f, 0.12f, 0.09f), // faded red
            new Color(0.16f, 0.26f, 0.36f), // faded blue
            new Color(0.62f, 0.6f, 0.55f),  // dirty white
            new Color(0.25f, 0.29f, 0.2f),  // olive
            new Color(0.38f, 0.3f, 0.2f)    // tan
        };

        public static void Build(WorldSettings settings)
        {
            converted.Clear();
            EnsureFolder(MaterialDir);
            settings.SignPrefabs = BuildSigns();
            settings.WreckPrefabs = BuildWrecks();
            settings.BushPrefabs = BuildBushes();
            AssetDatabase.SaveAssets();
        }

        // ---------------------------------------------------------------- signs
        private static List<GameObject> BuildSigns()
        {
            List<GameObject> result = new List<GameObject>();
            GameObject post = AssetDatabase.LoadAssetAtPath<GameObject>(SignDir + "/SignPost_1.prefab");
            foreach (string name in SignNames)
            {
                GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SignDir + "/" + name + ".prefab");
                if (source == null)
                {
                    Debug.LogWarning("[Sweep] Bord niet gevonden: " + name + ". Importeer 'US Road Signs Free'.");
                    result.Add(null);
                    continue;
                }

                GameObject root = new GameObject("Sweep_" + name);
                Unpacked(source, root.transform);
                if (post != null)
                {
                    Unpacked(post, root.transform);
                }

                foreach (Collider collider in root.GetComponentsInChildren<Collider>())
                {
                    Object.DestroyImmediate(collider);
                }

                ConvertMaterials(root, new Color(0.82f, 0.8f, 0.74f), 0.25f);
                CapsuleCollider pole = root.AddComponent<CapsuleCollider>();
                pole.radius = 0.06f;
                pole.height = 2.6f;
                pole.center = new Vector3(0f, 1.3f, 0f);
                AddCull(root, 0.02f);
                result.Add(Save(root, Dir + "/Sweep_" + name + ".prefab"));
            }

            return result;
        }

        // ---------------------------------------------------------------- wrecks
        private static List<GameObject> BuildWrecks()
        {
            List<GameObject> result = new List<GameObject>();
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(PickupPath);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(WreckShaderPath);
            Texture2D rust = AssetDatabase.LoadAssetAtPath<Texture2D>(RustPath);
            if (source == null || shader == null)
            {
                Debug.LogWarning("[Sweep] Pickup of wreck-shader niet gevonden. Importeer 'Free Pickup Truck'.");
                return result;
            }

            for (int variant = 0; variant < PaintColors.Length * 2; variant++)
            {
                bool wheels = variant % 2 == 0;
                Color paint = PaintColors[variant / 2];
                GameObject prefab = BuildWreck(source, shader, rust, paint, wheels, 0.45f + (variant % 3) * 0.18f, variant);
                if (prefab != null)
                {
                    result.Add(prefab);
                }
            }

            return result;
        }

        private static GameObject BuildWreck(GameObject source, Shader shader, Texture2D rust, Color paint, bool wheels, float rustAmount, int variant)
        {
            GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(temp, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            temp.transform.position = Vector3.zero;
            temp.transform.rotation = Quaternion.identity;

            // Collect every mesh part in the truck's own space, grouped by (weathered) material.
            Dictionary<string, List<CombineInstance>> groups = new Dictionary<string, List<CombineInstance>>();
            Dictionary<string, Material> groupMaterials = new Dictionary<string, Material>();
            Matrix4x4 toRoot = temp.transform.worldToLocalMatrix;
            foreach (MeshFilter filter in temp.GetComponentsInChildren<MeshFilter>())
            {
                MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || filter.sharedMesh == null)
                {
                    continue;
                }

                Material[] materials = renderer.sharedMaterials;
                for (int sub = 0; sub < filter.sharedMesh.subMeshCount; sub++)
                {
                    Material original = sub < materials.Length ? materials[sub] : null;
                    string key = original != null ? original.name : "Default";
                    string lower = key.ToLowerInvariant();
                    if (lower.Contains("glass") || lower.Contains("mirror"))
                    {
                        continue; // wrecks have no windows left
                    }

                    bool isWheel = lower.Contains("tire") || lower.Contains("wheel") || lower.Contains("brake");
                    if (isWheel && !wheels)
                    {
                        continue;
                    }

                    if (!groups.TryGetValue(key, out List<CombineInstance> list))
                    {
                        list = new List<CombineInstance>();
                        groups[key] = list;
                        groupMaterials[key] = WreckMaterial(shader, rust, original, paint, rustAmount, isWheel, variant);
                    }

                    list.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = sub, transform = toRoot * filter.transform.localToWorldMatrix });
                }
            }

            Object.DestroyImmediate(temp);
            if (groups.Count == 0)
            {
                return null;
            }

            List<CombineInstance> parts = new List<CombineInstance>();
            List<Material> partMaterials = new List<Material>();
            foreach (KeyValuePair<string, List<CombineInstance>> group in groups)
            {
                Mesh part = new Mesh { indexFormat = IndexFormat.UInt32 };
                part.CombineMeshes(group.Value.ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
                partMaterials.Add(groupMaterials[group.Key]);
            }

            Mesh mesh = new Mesh { name = "Wreck_" + variant, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), false, false);
            foreach (CombineInstance part in parts)
            {
                Object.DestroyImmediate(part.mesh);
            }

            // Normalise: longest axis becomes forward (Z), 5.4 m long, sitting on the ground.
            Bounds bounds = mesh.bounds;
            Quaternion turn = bounds.size.x > bounds.size.z ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
            float length = Mathf.Max(bounds.size.x, bounds.size.z);
            float scale = 5.4f / Mathf.Max(0.01f, length);
            Vector3[] vertices = mesh.vertices;
            Vector3 centre = bounds.center;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = turn * (vertices[i] - centre);
                vertices[i] = new Vector3(v.x, v.y + bounds.extents.y, v.z) * scale;
            }

            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            // The pickup bed is the lower end of the truck.
            float frontTop = 0f;
            float rearTop = 0f;
            float half = mesh.bounds.extents.z;
            foreach (Vector3 v in vertices)
            {
                if (v.z > half * 0.35f)
                {
                    frontTop = Mathf.Max(frontTop, v.y);
                }
                else if (v.z < -half * 0.35f)
                {
                    rearTop = Mathf.Max(rearTop, v.y);
                }
            }

            float bedSide = rearTop <= frontTop ? -1f : 1f;
            float height = mesh.bounds.size.y;
            Vector3 bed = new Vector3(0f, height * 0.47f + 0.3f, bedSide * half * 0.58f);

            string meshPath = Dir + "/Wreck_" + variant + ".asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            GameObject root = new GameObject("Sweep_Wreck_" + variant);
            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            if (!wheels)
            {
                body.transform.localPosition = new Vector3(0f, -0.32f, 0f);
                body.transform.localRotation = Quaternion.Euler(1.5f, 0f, 2.5f);
            }

            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer bodyRenderer = body.AddComponent<MeshRenderer>();
            bodyRenderer.sharedMaterials = partMaterials.ToArray();
            body.AddComponent<MeshCollider>().sharedMesh = mesh;

            GameObject loot = new GameObject("LootPoint");
            loot.transform.SetParent(root.transform, false);
            loot.transform.localPosition = bed + body.transform.localPosition;
            AddCull(root, 0.012f);
            return Save(root, Dir + "/Sweep_Wreck_" + variant + ".prefab");
        }

        private static Material WreckMaterial(Shader shader, Texture2D rust, Material original, Color paint, float rustAmount, bool wheel, int variant)
        {
            string name = original != null ? original.name : "Default";
            string path = MaterialDir + "/Wreck_" + variant + "_" + Safe(name) + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            string lower = name.ToLowerInvariant();
            bool body = lower.Contains("body") || lower.StartsWith("m_");
            Color colour = original != null && original.HasProperty("_Color") ? original.GetColor("_Color") : Color.gray;
            if (body)
            {
                colour = paint;
            }
            else if (wheel)
            {
                colour = new Color(0.07f, 0.07f, 0.07f);
            }
            else
            {
                float grey = colour.grayscale;
                colour = Color.Lerp(colour, new Color(grey, grey, grey), 0.5f) * 0.7f;
            }

            material.SetColor("_BaseColor", colour);
            material.SetTexture("_RustMap", rust);
            material.SetFloat("_RustAmount", wheel ? 0.15f : (body ? rustAmount : rustAmount + 0.15f));
            material.SetFloat("_RustScale", 0.55f);
            material.SetFloat("_DirtHeight", 0.7f);
            material.SetFloat("_Smoothness", wheel ? 0.1f : 0.3f);
            material.SetFloat("_Metallic", wheel ? 0f : 0.25f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---------------------------------------------------------------- bushes
        private static List<GameObject> BuildBushes()
        {
            List<GameObject> result = new List<GameObject>();
            for (int i = 1; i <= 5; i++)
            {
                if (i == 2)
                {
                    continue; // red autumn bush: doesn't fit the green Rust look
                }

                GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(BushDir + "/P_Bush0" + i + ".prefab");
                if (source == null)
                {
                    Debug.LogWarning("[Sweep] Bosje niet gevonden: P_Bush0" + i + ". Importeer 'Yughues Free Bushes'.");
                    continue;
                }

                // The bush itself is the prefab root: terrain trees need the LODGroup there.
                GameObject root = (GameObject)PrefabUtility.InstantiatePrefab(source);
                PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                root.name = "Sweep_Bush0" + i;
                root.transform.position = Vector3.zero;
                root.transform.rotation = Quaternion.identity;
                foreach (Collider collider in root.GetComponentsInChildren<Collider>())
                {
                    Object.DestroyImmediate(collider);
                }

                // Rust-like foliage: a bit more olive and less blue.
                ConvertMaterials(root, new Color(0.93f, 0.95f, 0.78f), 0.08f);
                BakeBushMeshes(root, i, 1.7f);
                LODGroup group = root.GetComponent<LODGroup>();
                if (group != null)
                {
                    SerializedObject serialized = new SerializedObject(group);
                    SerializedProperty lods = serialized.FindProperty("m_LODs");
                    float[] heights = { 0.25f, 0.1f, 0.04f, 0.012f };
                    for (int l = 0; l < lods.arraySize; l++)
                    {
                        lods.GetArrayElementAtIndex(l).FindPropertyRelative("screenRelativeHeight").floatValue = heights[Mathf.Clamp(l + (heights.Length - lods.arraySize), 0, heights.Length - 1)];
                    }

                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    group.RecalculateBounds();
                }
                else
                {
                    AddCull(root, 0.012f);
                }

                result.Add(Save(root, Dir + "/Sweep_Bush0" + i + ".prefab"));
            }

            return result;
        }

        // Terrain trees don't reliably honour child transforms, so every LOD mesh gets its transform baked in,
        // normalised so the bush is targetHeight tall, and the children are reset to identity.
        private static void BakeBushMeshes(GameObject root, int index, float targetHeight)
        {
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>();
            float top = 0f;
            float bottom = float.MaxValue;
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
            foreach (MeshFilter filter in filters)
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Matrix4x4 m = toRoot * filter.transform.localToWorldMatrix;
                foreach (Vector3 v in filter.sharedMesh.vertices)
                {
                    float y = m.MultiplyPoint3x4(v).y;
                    top = Mathf.Max(top, y);
                    bottom = Mathf.Min(bottom, y);
                }
            }

            float scale = targetHeight / Mathf.Max(0.01f, top - Mathf.Min(0f, bottom));
            for (int f = 0; f < filters.Length; f++)
            {
                MeshFilter filter = filters[f];
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Matrix4x4 m = Matrix4x4.Scale(Vector3.one * scale) * toRoot * filter.transform.localToWorldMatrix;
                Mesh mesh = Object.Instantiate(filter.sharedMesh);
                mesh.name = "Bush0" + index + "_" + filter.name;
                Vector3[] vertices = mesh.vertices;
                Vector3[] normals = mesh.normals;
                Vector4[] tangents = mesh.tangents;
                for (int v = 0; v < vertices.Length; v++)
                {
                    vertices[v] = m.MultiplyPoint3x4(vertices[v]);
                }

                for (int v = 0; v < normals.Length; v++)
                {
                    normals[v] = m.MultiplyVector(normals[v]).normalized;
                }

                for (int v = 0; v < tangents.Length; v++)
                {
                    Vector3 t = m.MultiplyVector(tangents[v]).normalized;
                    tangents[v] = new Vector4(t.x, t.y, t.z, tangents[v].w);
                }

                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.tangents = tangents;
                mesh.RecalculateBounds();
                string path = Dir + "/Bush0" + index + "_" + f + ".asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);
                filter.sharedMesh = mesh;
            }

            foreach (MeshFilter filter in filters)
            {
                if (filter.transform != root.transform)
                {
                    filter.transform.localPosition = Vector3.zero;
                    filter.transform.localRotation = Quaternion.identity;
                    filter.transform.localScale = Vector3.one;
                }
            }
        }

        // ---------------------------------------------------------------- helpers
        private static GameObject Unpacked(GameObject source, Transform parent)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            return instance;
        }

        private static void ConvertMaterials(GameObject root, Color tint, float smoothness)
        {
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = Convert(materials[i], tint, smoothness);
                }

                renderer.sharedMaterials = materials;
            }
        }

        private static Material Convert(Material original, Color tint, float smoothness)
        {
            if (original == null)
            {
                return null;
            }

            if (converted.TryGetValue(original, out Material done))
            {
                return done;
            }

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            string path = MaterialDir + "/" + Safe(original.name) + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(lit);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = lit;
            Texture main = original.HasProperty("_MainTex") ? original.GetTexture("_MainTex") : null;
            Color colour = original.HasProperty("_Color") ? original.GetColor("_Color") : Color.white;
            material.SetTexture("_BaseMap", main);
            material.SetColor("_BaseColor", colour * tint);
            Texture normal = original.HasProperty("_BumpMap") ? original.GetTexture("_BumpMap") : null;
            material.SetTexture("_BumpMap", normal);
            if (normal != null)
            {
                material.EnableKeyword("_NORMALMAP");
            }
            else
            {
                material.DisableKeyword("_NORMALMAP");
            }

            bool cutout = original.IsKeywordEnabled("_ALPHATEST_ON") || (original.HasProperty("_Mode") && Mathf.Approximately(original.GetFloat("_Mode"), 1f));
            material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            material.SetFloat("_Cutoff", original.HasProperty("_Cutoff") ? original.GetFloat("_Cutoff") : 0.5f);
            if (cutout)
            {
                material.EnableKeyword("_ALPHATEST_ON");
                material.SetFloat("_Cull", 0f);
                material.doubleSidedGI = true;
                material.renderQueue = (int)RenderQueue.AlphaTest;
                material.SetOverrideTag("RenderType", "TransparentCutout");
            }
            else
            {
                material.DisableKeyword("_ALPHATEST_ON");
                material.SetFloat("_Cull", 2f);
                material.renderQueue = -1;
            }

            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            converted[original] = material;
            return material;
        }

        private static void AddCull(GameObject root, float height)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0 || root.GetComponent<LODGroup>() != null)
            {
                return;
            }

            LODGroup group = root.AddComponent<LODGroup>();
            SerializedObject serialized = new SerializedObject(group);
            SerializedProperty lods = serialized.FindProperty("m_LODs");
            lods.arraySize = 1;
            SerializedProperty lod = lods.GetArrayElementAtIndex(0);
            lod.FindPropertyRelative("screenRelativeHeight").floatValue = height;
            SerializedProperty list = lod.FindPropertyRelative("renderers");
            list.arraySize = renderers.Length;
            for (int i = 0; i < renderers.Length; i++)
            {
                list.GetArrayElementAtIndex(i).FindPropertyRelative("renderer").objectReferenceValue = renderers[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            group.RecalculateBounds();
        }

        private static GameObject Save(GameObject root, string path)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }

            return name.Replace(' ', '_');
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
    }
}
