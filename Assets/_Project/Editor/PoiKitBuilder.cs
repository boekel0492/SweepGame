using System;
using System.Collections.Generic;
using System.IO;
using Sweep.WorldGen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Maakt de POI-kit: voor elke map in World/POI/Kit (FBX'en + Textures + manifest.json, gemaakt met
    /// tools/poikit.py uit de Sketchfab-packs) URP-materialen, prefabs met mesh-colliders (oorsprong = midden
    /// onderkant) en één PoiKit-asset waar WorldPois de stukken op naam uit haalt.
    /// </summary>
    public static class PoiKitBuilder
    {
        public const string KitDir = "Assets/_Project/World/POI/Kit";
        public const string KitAsset = "Assets/_Project/World/POI/PoiKit.asset";

        [Serializable]
        private sealed class Manifest
        {
            public string pack;
            public Piece[] pieces;
            public Mat[] materials;
        }

        [Serializable]
        private sealed class Piece
        {
            public string name;
            public string file;
            public float[] size;
            public bool keepOrigin;   // deurblad: oorsprong = scharnier, box-collider, niet statisch
            public bool lod;          // groot gebouw: objecten eindigen op __g/__m/__k/__v (groot, midden, klein, verre ruiten)
            public bool keepPivot;    // gebouw/stuk met betekenisvolle oorsprong (vloer, palen of treden lopen onder 0 door): niet hercentreren
        }

        [Serializable]
        private sealed class Mat
        {
            public string name;
            public float[] color;
            public float metallic;
            public float smoothness;
            public string @base;
            public string normal;
            public bool cutout;
            public bool transparent;  // glas
            public string shader;     // leeg = URP/Lit, "industrie" = Sweep/Industrie, "gloei" = lichtgevend
            public float emission;
            public string under;      // laag onder de verf (roest, beton) voor "industrie"
            public float[] tint;      // lineair
            public float[] underTint;
            public float paint;
            public float lum;
            public float amount;
            public float streak;
            public float macro;
            public float dirt;
            public float wet;
            public float bump;
            public float[] inside;    // binnenruimte van het gebouw in modelruimte: min xyz, max xyz; één getal = los onderdeel
        }

        public static PoiKit Build()
        {
            PoiKit kit = AssetDatabase.LoadAssetAtPath<PoiKit>(KitAsset);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<PoiKit>();
                AssetDatabase.CreateAsset(kit, KitAsset);
            }

            kit.Pieces = new List<PoiPiece>();
            if (!AssetDatabase.IsValidFolder(KitDir))
            {
                Debug.LogWarning("[Sweep] Geen POI-kit gevonden in " + KitDir);
                return kit;
            }

            foreach (string folder in AssetDatabase.GetSubFolders(KitDir))
            {
                string manifestPath = folder + "/manifest.json";
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
                if (manifest == null || manifest.pieces == null)
                {
                    continue;
                }

                Dictionary<string, Material> materials = BuildMaterials(folder, manifest);
                EnsureFolder(folder + "/Prefabs");
                foreach (Piece piece in manifest.pieces)
                {
                    GameObject prefab = BuildPiece(folder, piece, materials, out Vector3 size);
                    if (prefab != null)
                    {
                        kit.Pieces.Add(new PoiPiece { Name = piece.name, Prefab = prefab, Size = size });
                    }
                }
            }

            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log("[Sweep] POI-kit: " + kit.Pieces.Count + " stukken.");
            return kit;
        }

        private static string Key(string name)
        {
            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            foreach (char c in name.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c))
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        private static Dictionary<string, Material> BuildMaterials(string folder, Manifest manifest)
        {
            Dictionary<string, Material> result = new Dictionary<string, Material>();
            if (manifest.materials == null)
            {
                return result;
            }

            EnsureFolder(folder + "/Materials");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (Mat info in manifest.materials)
            {
                string path = folder + "/Materials/" + Key(info.name) + ".mat";
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(lit);
                    AssetDatabase.CreateAsset(material, path);
                }

                if (info.shader == "industrie")
                {
                    Industrial(material, folder, info);
                    result[Key(info.name)] = material;
                    continue;
                }

                material.shader = lit;
                Color color = info.color != null && info.color.Length >= 3 ? new Color(info.color[0], info.color[1], info.color[2], 1f) : Color.white;
                material.SetColor("_BaseColor", color);
                material.SetFloat("_Metallic", Mathf.Clamp01(info.metallic));
                material.SetFloat("_Smoothness", Mathf.Clamp(info.smoothness, 0f, 0.6f));
                material.SetTexture("_BaseMap", Texture(folder, info.@base, false, info.cutout));
                Texture2D normal = Texture(folder, info.normal, true, false);
                material.SetTexture("_BumpMap", normal);
                if (normal != null)
                {
                    material.EnableKeyword("_NORMALMAP");
                }
                else
                {
                    material.DisableKeyword("_NORMALMAP");
                }

                if (info.cutout)
                {
                    material.SetFloat("_AlphaClip", 1f);
                    material.SetFloat("_Cutoff", 0.5f);
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                    material.SetFloat("_Cull", 0f); // gaas/bladeren van twee kanten
                }
                else
                {
                    material.SetFloat("_AlphaClip", 0f);
                    material.DisableKeyword("_ALPHATEST_ON");
                    material.renderQueue = -1;
                }

                if (info.transparent)
                {
                    float alpha = info.color != null && info.color.Length >= 4 ? info.color[3] : 0.3f;
                    material.SetColor("_BaseColor", new Color(color.r, color.g, color.b, alpha));
                    material.SetFloat("_Surface", 1f);
                    material.SetFloat("_Blend", 0f);
                    material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_ZWrite", 0f);
                    material.SetFloat("_Cull", 0f);
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetOverrideTag("RenderType", "Transparent");
                    material.renderQueue = (int)RenderQueue.Transparent;
                    if (info.name.StartsWith("bw_"))
                    {
                        // De spiegeling is overdag gebakken: zonder dit zijn de ruiten 's nachts lichtblauw.
                        material.SetFloat("_EnvironmentReflections", 0f);
                        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                    }
                }
                else
                {
                    material.SetFloat("_Surface", 0f);
                    material.SetFloat("_ZWrite", 1f);
                    material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetOverrideTag("RenderType", info.cutout ? "TransparentCutout" : "Opaque");
                }

                if (info.shader == "gloei")
                {
                    material.EnableKeyword("_EMISSION");
                    material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    material.SetColor("_EmissionColor", color * info.emission);
                }

                material.enableInstancing = true;
                EditorUtility.SetDirty(material);
                result[Key(info.name)] = material;
            }

            return result;
        }

        /// <summary>Beton, staal en verf met roest, druipsporen en verwering (shader Sweep/Industrie).</summary>
        private static void Industrial(Material material, string folder, Mat info)
        {
            Shader shader = Shader.Find("Sweep/Industrie");
            if (shader == null)
            {
                Debug.LogError("[Sweep] Shader Sweep/Industrie ontbreekt.");
                return;
            }

            material.shader = shader;
            material.SetTexture("_BaseMap", Texture(folder, info.@base, false, false, 2048));
            Texture2D normal = Texture(folder, info.normal, true, false, 2048);
            material.SetTexture("_BumpMap", normal);
            material.SetTexture("_UnderMap", Texture(folder, info.under, false, false));
            material.SetTexture("_Noise", Texture(folder, "ruis.png", false, false, 1024, true));
            material.SetVector("_Tint", Linear(info.tint));
            material.SetVector("_UnderTint", Linear(info.underTint));
            material.SetFloat("_Paint", info.paint);
            material.SetFloat("_Lum", Mathf.Max(0.02f, info.lum));
            material.SetFloat("_Smoothness", info.smoothness);
            material.SetFloat("_Metallic", info.metallic);
            material.SetFloat("_Amount", info.amount);
            material.SetFloat("_Streak", info.streak);
            material.SetFloat("_Macro", info.macro);
            material.SetFloat("_Dirt", info.dirt);
            material.SetFloat("_Wet", info.wet);
            material.SetFloat("_BumpScale", normal != null ? info.bump : 0f);
            bool box = info.inside != null && info.inside.Length == 6;
            material.SetVector("_InsideMin", box ? new Vector4(info.inside[0], info.inside[1], info.inside[2], 0f) : Vector4.zero);
            material.SetVector("_InsideMax", box ? new Vector4(info.inside[3], info.inside[4], info.inside[5], 1f) : new Vector4(0f, 0f, 0f, info.inside != null && info.inside.Length == 1 ? 2f : 0f));
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
        }

        private static Vector4 Linear(float[] v)
        {
            return v != null && v.Length >= 3 ? new Vector4(v[0], v[1], v[2], 1f) : Vector4.one;
        }

        private static Texture2D Texture(string folder, string file, bool normal, bool alpha, int maxSize = 1024, bool linear = false)
        {
            if (string.IsNullOrEmpty(file))
            {
                return null;
            }

            string path = folder + "/Textures/" + file;
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                return null;
            }

            bool changed = false;
            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != type)
            {
                importer.textureType = type;
                changed = true;
            }

            if (!normal && importer.sRGBTexture == linear)
            {
                importer.sRGBTexture = !linear;
                changed = true;
            }

            if (importer.maxTextureSize != maxSize)
            {
                importer.maxTextureSize = maxSize;
                changed = true;
            }

            if (!normal && importer.alphaIsTransparency != alpha)
            {
                importer.alphaIsTransparency = alpha;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static GameObject BuildPiece(string folder, Piece piece, Dictionary<string, Material> materials, out Vector3 size)
        {
            size = Vector3.zero;
            string modelPath = folder + "/" + piece.file;
            ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Sweep] POI-stuk ontbreekt: " + modelPath);
                return null;
            }

            // Ingebedde materialen van het FBX koppelen aan onze URP-materialen (op naam).
            bool changed = importer.importAnimation || importer.importCameras || importer.importLights || importer.isReadable || importer.addCollider
                || importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = false;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            if (changed)
            {
                importer.SaveAndReimport();
            }

            bool remapped = false;
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(modelPath))
            {
                if (asset is Material embedded && materials.TryGetValue(Key(embedded.name), out Material ours))
                {
                    AssetImporter.SourceAssetIdentifier id = new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name);
                    Dictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> map = importer.GetExternalObjectMap();
                    if (!map.TryGetValue(id, out UnityEngine.Object current) || current != ours)
                    {
                        importer.AddRemap(id, ours);
                        remapped = true;
                    }
                }
            }

            if (remapped)
            {
                importer.SaveAndReimport();
            }

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                return null;
            }

            GameObject root = new GameObject(piece.name);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            // Schaal controleren tegen het manifest (Blender-FBX kan in cm binnenkomen).
            Bounds bounds = WorldBounds(instance);
            float expected = piece.size != null && piece.size.Length == 3 ? Mathf.Max(piece.size[0], Mathf.Max(piece.size[1], piece.size[2])) : 0f;
            float actual = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (expected > 0.01f && actual > 0.0001f && Mathf.Abs(actual / expected - 1f) > 0.1f)
            {
                instance.transform.localScale *= expected / actual;
                bounds = WorldBounds(instance);
                Debug.Log("[Sweep] POI-stuk " + piece.name + " geschaald x" + (expected / actual).ToString("0.###"));
            }

            if (piece.keepOrigin)
            {
                // Deurblad: oorsprong blijft op het scharnier; één box-collider om het blad, en niet statisch (hij draait).
                size = bounds.size;
                BoxCollider box = root.AddComponent<BoxCollider>();
                box.center = root.transform.InverseTransformPoint(bounds.center);
                box.size = new Vector3(Mathf.Max(bounds.size.x, 0.05f), bounds.size.y, Mathf.Max(bounds.size.z, 0.05f));
                foreach (Renderer leafRenderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    leafRenderer.shadowCastingMode = ShadowCastingMode.On;
                }

                string leafPath = folder + "/Prefabs/" + piece.name + ".prefab";
                GameObject leafPrefab = PrefabUtility.SaveAsPrefabAsset(root, leafPath);
                UnityEngine.Object.DestroyImmediate(root);
                return leafPrefab;
            }

            // Oorsprong = midden onderkant (behalve bij stukken die hun eigen oorsprong houden: daar kloppen
            // de coördinaten voor loot en de grondhoogte met het model; palen/treden steken de grond in).
            if (!piece.keepPivot)
            {
                instance.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }

            bounds = WorldBounds(instance);
            size = bounds.size;

            foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<Collider>() != null)
                {
                    continue;
                }

                // Kleine onderdelen (bouten, meters, kabels) en de verre ruiten hebben geen botsing nodig.
                if (piece.lod && (filter.name.EndsWith("__k") || filter.name.EndsWith("__v")))
                {
                    continue;
                }

                MeshCollider collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
            }

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(child.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }

            if (piece.lod)
            {
                AddLods(instance);
                AddSpots(root, instance);
            }

            string prefabPath = folder + "/Prefabs/" + piece.name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Details verdwijnen op afstand; van de ramen blijft dan een donkere ruit per raam over.</summary>
        private static void AddLods(GameObject instance)
        {
            Dictionary<string, Renderer> far = new Dictionary<string, Renderer>();
            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name.EndsWith("__v"))
                {
                    far[renderer.name.Substring(0, renderer.name.Length - 3)] = renderer;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool small = renderer.name.EndsWith("__k");
                if (!small && !renderer.name.EndsWith("__m"))
                {
                    continue;
                }

                // Inrichting op de gewone verdiepingen krijgt nauwelijks zon: die schaduw kost alleen maar.
                if (small || renderer.name.StartsWith("bw_v") || renderer.name.StartsWith("bw_b") || renderer.name.StartsWith("bw_i_") || renderer.name.StartsWith("bw_r_"))
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }

                Bounds local = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
                float size = Mathf.Max(local.size.x, Mathf.Max(local.size.y, local.size.z));
                LODGroup group = renderer.gameObject.AddComponent<LODGroup>();
                float cut = ScreenHeight(size, (size * 0.6f + (small ? 24f : renderer.name.StartsWith("bw_r_") ? 45f : 110f)) / UsualLodBias);
                far.TryGetValue(renderer.name.Substring(0, renderer.name.Length - 3), out Renderer panes);
                if (!small && panes != null)
                {
                    group.SetLODs(new[] { new LOD(cut, new Renderer[] { renderer }), new LOD(ScreenHeight(size, 1800f), new[] { panes }) });
                }
                else
                {
                    group.SetLODs(new[] { new LOD(cut, new Renderer[] { renderer }) });
                }

                group.RecalculateBounds();
            }
        }

        // De instelling "Trees" (High) zet QualitySettings.lodBias op 1,5: zonder correctie blijft alles 1,5x te ver zichtbaar.
        private const float UsualLodBias = 1.5f;

        // Deel van de schermhoogte dat een object van deze grootte inneemt op deze afstand (beeldhoek 60 graden).
        private static float ScreenHeight(float size, float distance)
        {
            return Mathf.Clamp(size / (distance * 1.155f), 0.002f, 0.95f);
        }

        /// <summary>
        /// Bakt het loopnet voor de bewakers uit de botsing van gebouw, inrichting, terrein en haven. Alleen hier in de editor
        /// (in een build zijn de meshes niet leesbaar). Coordinaten = die van het gebouw, zie BlackwaterGuards.
        /// </summary>
        public static UnityEngine.AI.NavMeshData BuildBlackwaterNavMesh()
        {
            GameObject root = new GameObject("BlackwaterNav");
            try
            {
                foreach (string piece in new[] { "bw_hoofdgebouw", "bw_inrichting", "bw_inrichting2", "bw_terrein", "bw_haven", "bw_schip" })
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + "/blackwater/Prefabs/" + piece + ".prefab");
                    if (prefab == null)
                    {
                        Debug.LogWarning("[Sweep] Geen loopnet voor de bewakers: " + piece + " ontbreekt.");
                        return null;
                    }

                    UnityEngine.Object.Instantiate(prefab, root.transform, false);
                }

                Physics.SyncTransforms();
                List<UnityEngine.AI.NavMeshBuildSource> sources = new List<UnityEngine.AI.NavMeshBuildSource>();
                UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, ~0, UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders, 0,
                    new List<UnityEngine.AI.NavMeshBuildMarkup>(), sources);
                UnityEngine.AI.NavMeshBuildSettings settings = UnityEngine.AI.NavMesh.GetSettingsByID(0);
                settings.agentRadius = 0.3f;
                settings.agentHeight = 1.8f;
                settings.agentClimb = 0.32f;
                settings.agentSlope = 46f;
                settings.overrideVoxelSize = true;
                settings.voxelSize = 0.1f;
                settings.minRegionArea = 1.5f;
                // x -22..140, y -82..58 in modelmaten (Unity: -x, z, -y), met het schip erbij.
                Bounds bounds = new Bounds(new Vector3(-59f, 9f, 12f), new Vector3(162f, 32f, 140f));
                UnityEngine.AI.NavMeshData data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                if (data == null)
                {
                    Debug.LogError("[Sweep] Loopnet bakken mislukt (" + sources.Count + " bronnen).");
                    return null;
                }

                const string path = KitDir + "/blackwater/bewakers_navmesh.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(data, path);
                Debug.Log("[Sweep] Loopnet bewakers: " + sources.Count + " bronnen.");
                return data;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>LadderSpot__hoogte (cm) wordt een beklimbare ladder, LampSpot__soort een lamp.</summary>
        private static void AddSpots(GameObject root, GameObject instance)
        {
            List<Light> lamps = new List<Light>();
            List<Light> extra = new List<Light>();
            foreach (Transform spot in instance.GetComponentsInChildren<Transform>(true))
            {
                if (spot.name.StartsWith("LadderSpot__"))
                {
                    GameObject ladder = new GameObject("Ladder");
                    ladder.transform.SetParent(root.transform, false);
                    ladder.transform.position = spot.position;
                    // LadderSpot__hoogte[__hoek]; zonder hoek zitten de sporten aan de noordkant van het gat (Blender +y = Unity -z).
                    string[] parts = spot.name.Substring(12).Split(' ', '.')[0].Split(new[] { "__" }, System.StringSplitOptions.None);
                    float.TryParse(parts[0], out float centimetres);
                    float turn = parts.Length > 1 && float.TryParse(parts[1], out float angle) ? angle : 180f;
                    ladder.transform.rotation = Quaternion.Euler(0f, turn, 0f);
                    ladder.AddComponent<Sweep.Player.Ladder>().Height = centimetres * 0.01f;
                }
                else if (spot.name.StartsWith("LampSpot__"))
                {
                    string kind = spot.name.Substring(10).Split(' ', '.')[0];
                    GameObject lamp = new GameObject("Lamp");
                    lamp.transform.SetParent(root.transform, false);
                    lamp.transform.position = spot.position;
                    Light light = lamp.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = kind == "straat" ? new Color(1f, 0.6f, 0.28f) : kind == "rood" ? new Color(1f, 0.07f, 0.04f)
                        : kind == "blauw" ? new Color(0.14f, 0.34f, 1f) : new Color(1f, 0.86f, 0.66f);
                    light.range = kind == "hal" || kind == "straat" ? 22f : kind == "rood" ? 6.5f : kind == "blauw" ? 2f : 8.5f;
                    light.intensity = kind == "hal" ? 24f : kind == "straat" ? 55f : kind == "rood" ? 9f : kind == "blauw" ? 0.9f : 7f;
                    light.shadows = LightShadows.None;
                    if (kind == "rood")
                    {
                        // Rode lampen krijgen dichtbij schaduw (LampGroup); klein formaat, want een puntlamp heeft er zes nodig.
                        SerializedObject extraData = new SerializedObject(lamp.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>());
                        SerializedProperty tier = extraData.FindProperty("m_AdditionalLightsShadowResolutionTier");
                        if (tier != null)
                        {
                            tier.intValue = 0;
                            extraData.ApplyModifiedPropertiesWithoutUndo();
                        }
                    }

                    (kind == "uit" ? extra : lamps).Add(light);
                }
                else if (spot.name.StartsWith("StoomSpot__"))
                {
                    AddSteam(root, spot.position, spot.name.Substring(11).Split(' ', '.')[0]);
                }
            }

            if (lamps.Count > 0)
            {
                Sweep.WorldGen.LampGroup group = root.AddComponent<Sweep.WorldGen.LampGroup>();
                group.Lamps = lamps.ToArray();
                group.Extra = extra.ToArray();
                group.OnGrid = !root.name.Contains("schip");
            }
        }

        /// <summary>Stoom en rook: brede pluim uit een koeltoren, dunnere rook uit de schoorsteen, of een lek in een leiding.</summary>
        private static void AddSteam(GameObject root, Vector3 position, string kind)
        {
            const string path = KitDir + "/blackwater/Materials/stoom.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Sweep/Stoom");
            if (shader == null)
            {
                Debug.LogError("[Sweep] Shader Sweep/Stoom ontbreekt.");
                return;
            }

            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetTexture("_Noise", AssetDatabase.LoadAssetAtPath<Texture2D>(KitDir + "/blackwater/Textures/ruis.png"));
            EditorUtility.SetDirty(material);
            bool tower = kind == "toren";
            bool leak = kind == "lek";
            GameObject go = new GameObject("Stoom");
            go.transform.SetParent(root.transform, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(leak ? -50f : -90f, leak ? 40f : 0f, 0f);
            ParticleSystem steam = go.AddComponent<ParticleSystem>();
            steam.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = steam.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 20f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(leak ? 2.2f : tower ? 17f : 13f, leak ? 3.4f : tower ? 24f : 18f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(leak ? 2.6f : tower ? 1.8f : 2.4f, leak ? 3.8f : tower ? 2.8f : 3.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(leak ? 0.5f : tower ? 11f : 3f, leak ? 1f : tower ? 17f : 4.5f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = kind == "schoorsteen" ? new Color(0.5f, 0.5f, 0.5f, 0.6f) : new Color(0.86f, 0.87f, 0.88f, leak ? 0.5f : 0.95f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 90;
            ParticleSystem.EmissionModule emission = steam.emission;
            emission.rateOverTime = leak ? 11f : tower ? 3.6f : 3f;
            ParticleSystem.ShapeModule shape = steam.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = leak ? 9f : 5f;
            shape.radius = leak ? 0.06f : tower ? 6.5f : 1f;
            ParticleSystem.ForceOverLifetimeModule wind = steam.forceOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.World;
            wind.x = leak ? 0.3f : 0.16f;
            wind.y = 0f;
            wind.z = leak ? 0.1f : 0.07f;
            ParticleSystem.SizeOverLifetimeModule grow = steam.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, leak ? 0.35f : 0.55f, 1f, leak ? 2f : tower ? 1.9f : 3.2f));
            ParticleSystem.RotationOverLifetimeModule turn = steam.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            ParticleSystem.ColorOverLifetimeModule fade = steam.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 4f;
            renderer.sortMode = ParticleSystemSortMode.Distance;
        }

        // Uit de meshes zelf (Renderer.bounds is in een editor-script soms nog leeg).
        private static Bounds WorldBounds(GameObject go)
        {
            bool any = false;
            Bounds bounds = new Bounds(go.transform.position, Vector3.zero);
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                Bounds local = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 world = matrix.MultiplyPoint3x4(corner);
                    if (!any)
                    {
                        bounds = new Bounds(world, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(world);
                    }
                }
            }

            return bounds;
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
