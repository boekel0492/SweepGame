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
        private const string WoodPath = "Assets/_Project/World/Generated/Textures/Pole_Wood.png";
        private const string WoodNormalPath = "Assets/_Project/World/Generated/Textures/Pole_Wood_Normal.png";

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
            new Color(0.17f, 0.27f, 0.36f), // faded blue
            new Color(0.66f, 0.65f, 0.6f),  // dirty white
            new Color(0.24f, 0.3f, 0.21f),  // olive green
            new Color(0.52f, 0.46f, 0.34f), // sand beige
            new Color(0.19f, 0.33f, 0.31f)  // faded teal
        };

        public static void Build(WorldSettings settings)
        {
            converted.Clear();
            EnsureFolder(MaterialDir);
            settings.SignPrefabs = BuildSigns();
            settings.WreckPrefabs = BuildWrecks();
            settings.BushPrefabs = BuildBushes();
            settings.WireMaterial = LitMaterial("Pole_Wire", new Color(0.06f, 0.06f, 0.06f), 0.35f, 0.3f, null, null);
            settings.PolePrefab = BuildPole();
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
                GameObject prefab = BuildWreck(source, shader, rust, paint, wheels, 0.22f + (variant % 3) * 0.13f, variant);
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
            Vector3 bed = new Vector3(0f, height * 0.34f + 0.22f, bedSide * half * 0.58f);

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
            material.SetFloat("_RustAmount", wheel ? 0.1f : (body ? rustAmount : rustAmount + 0.1f));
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

        // ---------------------------------------------------------------- power poles
        // A weathered wooden utility pole: tapered round trunk, chamfered crossarm, steel braces and
        // glass insulators. Wire attach points are children named Wire0..Wire2.
        public const float PoleWireHeight = 8.42f;
        public static readonly float[] PoleWireX = { -1.05f, -0.42f, 1.05f };
        private const float ArmZ = 0.21f;

        private static GameObject BuildPole()
        {
            Texture2D wood = ImportTexture(WoodPath, false);
            Texture2D woodNormal = ImportTexture(WoodNormalPath, true);
            Material woodMaterial = LitMaterial("Pole_Wood", new Color(0.92f, 0.9f, 0.88f), 0.12f, 0f, wood, woodNormal);
            Material glass = LitMaterial("Pole_Insulator", new Color(0.2f, 0.32f, 0.27f), 0.85f, 0f, null, null);
            Material steel = LitMaterial("Pole_Steel", new Color(0.3f, 0.29f, 0.27f), 0.35f, 0.6f, null, null);

            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>() };

            // Trunk: 22 sides, slightly irregular so it doesn't read as a perfect cylinder.
            const int Sides = 22;
            const float Bottom = -0.9f;
            const float Top = 8.9f;
            int rings = 21;
            int start = vertices.Count;
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                float y = Mathf.Lerp(Bottom, Top, t);
                float radius = Mathf.Lerp(0.155f, 0.115f, t);
                Vector2 bend = new Vector2(Mathf.Sin(t * 2.1f) * 0.02f, Mathf.Sin(t * 1.4f + 1f) * 0.015f);
                for (int i = 0; i <= Sides; i++)
                {
                    float a = i / (float)Sides * Mathf.PI * 2f;
                    float wobble = 1f + Mathf.Sin(a * 3f + t * 5f) * 0.025f + Mathf.Sin(a * 7f) * 0.01f;
                    vertices.Add(new Vector3(Mathf.Cos(a) * radius * wobble + bend.x, y, Mathf.Sin(a) * radius * wobble + bend.y));
                    uvs.Add(new Vector2(i / (float)Sides, (y - Bottom) / 9.8f));
                }
            }

            Grid(triangles[0], start, rings, Sides + 1);
            // Weathered, slightly domed top.
            int ring = start + rings * (Sides + 1);
            int capCentre = vertices.Count;
            Vector3 topCentre = new Vector3(Mathf.Sin(2.1f) * 0.02f, Top + 0.05f, Mathf.Sin(2.4f) * 0.015f);
            vertices.Add(topCentre);
            uvs.Add(new Vector2(0.5f, 0.98f));
            for (int i = 0; i < Sides; i++)
            {
                triangles[0].Add(capCentre);
                triangles[0].Add(ring + i + 1);
                triangles[0].Add(ring + i);
            }

            // Crossarm: chamfered timber beam across X, in front of the trunk.
            Beam(vertices, uvs, triangles[0], new Vector3(-1.25f, 8.2f, ArmZ), new Vector3(1.25f, 8.2f, ArmZ), 0.095f, 0.115f, 0.014f);
            // Steel braces from the trunk up to the arm.
            Tube(vertices, uvs, triangles[2], new Vector3(0f, 7.55f, 0.16f), new Vector3(-0.62f, 8.15f, ArmZ), 0.011f, 6);
            Tube(vertices, uvs, triangles[2], new Vector3(0f, 7.55f, 0.16f), new Vector3(0.62f, 8.15f, ArmZ), 0.011f, 6);
            // Through-bolt.
            Tube(vertices, uvs, triangles[2], new Vector3(0f, 8.2f, -0.17f), new Vector3(0f, 8.2f, ArmZ + 0.08f), 0.012f, 8);

            float[] profileR = { 0.011f, 0.011f, 0.05f, 0.058f, 0.044f, 0.05f, 0.036f, 0.038f, 0.026f, 0.012f, 0f };
            float[] profileY = { 0f, 0.05f, 0.05f, 0.07f, 0.09f, 0.11f, 0.13f, 0.15f, 0.17f, 0.18f, 0.181f };
            foreach (float x in PoleWireX)
            {
                Lathe(vertices, uvs, triangles[1], new Vector3(x, 8.2f + 0.0475f, ArmZ), profileR, profileY, 16);
            }

            Mesh mesh = new Mesh { name = "Sweep_Pole" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++)
            {
                mesh.SetTriangles(triangles[i], i);
            }

            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            string meshPath = Dir + "/Pole.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            GameObject root = new GameObject("Sweep_Pole");
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.AddComponent<MeshRenderer>().sharedMaterials = new[] { woodMaterial, glass, steel };
            CapsuleCollider collider = root.AddComponent<CapsuleCollider>();
            collider.radius = 0.15f;
            collider.height = 9.8f;
            collider.center = new Vector3(0f, 4f, 0f);
            for (int i = 0; i < PoleWireX.Length; i++)
            {
                GameObject attach = new GameObject("Wire" + i);
                attach.transform.SetParent(root.transform, false);
                attach.transform.localPosition = new Vector3(PoleWireX[i], PoleWireHeight, ArmZ);
            }

            AddCull(root, 0.004f);
            return Save(root, Dir + "/Sweep_Pole.prefab");
        }

        private static void Grid(List<int> triangles, int start, int rows, int columns)
        {
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns - 1; c++)
                {
                    int a = start + r * columns + c;
                    int b = a + columns;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(a + 1);
                    triangles.Add(a + 1);
                    triangles.Add(b);
                    triangles.Add(b + 1);
                }
            }
        }

        // Chamfered rectangular beam from a to b (horizontal), height h, depth d.
        private static void Beam(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, Vector3 a, Vector3 b, float h, float d, float chamfer)
        {
            float hy = h * 0.5f;
            float hz = d * 0.5f;
            Vector2[] profile =
            {
                new Vector2(hy, -hz + chamfer), new Vector2(hy, hz - chamfer), new Vector2(hy - chamfer, hz), new Vector2(-hy + chamfer, hz),
                new Vector2(-hy, hz - chamfer), new Vector2(-hy, -hz + chamfer), new Vector2(-hy + chamfer, -hz), new Vector2(hy - chamfer, -hz)
            };
            Vector3 axis = b - a;
            float length = axis.magnitude;
            int start = vertices.Count;
            float perimeter = 0f;
            for (int end = 0; end < 2; end++)
            {
                Vector3 centre = end == 0 ? a : b;
                perimeter = 0f;
                for (int i = 0; i <= profile.Length; i++)
                {
                    Vector2 p = profile[i % profile.Length];
                    if (i > 0)
                    {
                        perimeter += (p - profile[i - 1]).magnitude;
                    }

                    vertices.Add(centre + new Vector3(0f, p.x, p.y));
                    uvs.Add(new Vector2(perimeter * 2.5f + 0.3f, end * length / 9.8f * 2f));
                }
            }

            Grid(triangles, start, 1, profile.Length + 1);
            // End caps (end grain).
            for (int end = 0; end < 2; end++)
            {
                int capStart = vertices.Count;
                Vector3 centre = end == 0 ? a : b;
                foreach (Vector2 p in profile)
                {
                    vertices.Add(centre + new Vector3(0f, p.x, p.y));
                    uvs.Add(new Vector2(0.5f + p.y * 2f, 0.5f + p.x * 2f));
                }

                for (int i = 1; i < profile.Length - 1; i++)
                {
                    triangles.Add(capStart);
                    triangles.Add(capStart + (end == 0 ? i + 1 : i));
                    triangles.Add(capStart + (end == 0 ? i : i + 1));
                }
            }
        }

        private static void Tube(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, Vector3 a, Vector3 b, float radius, int sides)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(side, axis);
            int start = vertices.Count;
            for (int end = 0; end < 2; end++)
            {
                Vector3 centre = end == 0 ? a : b;
                for (int i = 0; i <= sides; i++)
                {
                    float angle = i / (float)sides * Mathf.PI * 2f;
                    vertices.Add(centre + (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius);
                    uvs.Add(new Vector2(i / (float)sides, end));
                }
            }

            Grid(triangles, start, 1, sides + 1);
        }

        private static void Lathe(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, Vector3 origin, float[] radii, float[] heights, int sides)
        {
            int start = vertices.Count;
            for (int r = 0; r < radii.Length; r++)
            {
                for (int i = 0; i <= sides; i++)
                {
                    float angle = i / (float)sides * Mathf.PI * 2f;
                    vertices.Add(origin + new Vector3(Mathf.Cos(angle) * radii[r], heights[r], Mathf.Sin(angle) * radii[r]));
                    uvs.Add(new Vector2(i / (float)sides, r / (float)radii.Length));
                }
            }

            for (int r = 0; r < radii.Length - 1; r++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int a = start + r * (sides + 1) + i;
                    int b = a + sides + 1;
                    triangles.Add(a);
                    triangles.Add(a + 1);
                    triangles.Add(b);
                    triangles.Add(a + 1);
                    triangles.Add(b + 1);
                    triangles.Add(b);
                }
            }
        }

        private static Texture2D ImportTexture(string path, bool normal)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                return null;
            }

            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != type || importer.anisoLevel != 4)
            {
                importer.textureType = type;
                importer.sRGBTexture = !normal;
                importer.anisoLevel = 4;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material LitMaterial(string name, Color colour, float smoothness, float metallic, Texture2D albedo, Texture2D normal)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            string path = MaterialDir + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(lit);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = lit;
            material.SetColor("_BaseColor", colour);
            material.SetTexture("_BaseMap", albedo);
            material.SetTexture("_BumpMap", normal);
            if (normal != null)
            {
                material.EnableKeyword("_NORMALMAP");
            }
            else
            {
                material.DisableKeyword("_NORMALMAP");
            }

            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---------------------------------------------------------------- helpers
        private static GameObject Unpacked(GameObject source, Transform parent)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            // Keep the prefab's own offset (sign posts are rotated and lifted inside their prefab).
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = source.transform.localPosition;
            instance.transform.localRotation = source.transform.localRotation;
            instance.transform.localScale = source.transform.localScale;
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
