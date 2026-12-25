using System.Collections.Generic;
using System.IO;
using Sweep.Items;
using Sweep.Player;
using Sweep.WorldGen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Sweep.EditorTools
{
    public static class WorldBuilder
    {
        private const string Dir = "Assets/_Project/World/Generated";
        private const string LayerDir = Dir + "/Layers";
        private const string DetailDir = Dir + "/Details";
        private const string SandPath = Dir + "/Textures/Sand.png";
        private const string GroundGrassPath = Dir + "/Textures/Ground_Grass.png";
        private const string GroundMossPath = Dir + "/Textures/Ground_Moss.png";
        private const string SnowPath = Dir + "/Textures/Snow.png";
        private const string SkyShaderPath = Dir + "/Shaders/SweepSky.shader";
        private const string SettingsPath = "Assets/_Project/Resources/Sweep/WorldSettings.asset";
        private const string TextureDir = "Assets/ObjectiveEnvironment_Assets/Realistic Terrain Textures Lite/Textures";
        private const string TreeDir = "Assets/R3DWorks/Free/URP_RiversidePlants/Trees/Prefabs";
        private const string PlantDir = "Assets/R3DWorks/Free/URP_RiversidePlants/Plants/Prefabs";

        public static WorldSettings Build(ItemBuilder.Result items)
        {
            EnsureFolder(LayerDir);
            EnsureFolder(DetailDir);
            EnsureFolder(Dir + "/Textures");
            EnsureFolder("Assets/_Project/Resources/Sweep");

            WorldSettings settings = AssetDatabase.LoadAssetAtPath<WorldSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<WorldSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }

            // 6 km eiland (was 4 km): meer ruimte voor POIs. Hoogte-raster blijft ~1,5 m per punt.
            settings.Size = 6000f;
            settings.HeightmapResolution = 4097;
            settings.AlphamapResolution = 2048;
            settings.DetailResolution = 2048;
            settings.DetailDistance = 80f;
            settings.MaxHeight = 320f;
            settings.SeaLevel = 24f;

            ConfigureSand();
            ConfigureGround(GroundGrassPath);
            ConfigureGround(GroundMossPath);
            ConfigureGround(SnowPath);
            settings.Layers = new[]
            {
                Layer("Grass", "Ground005", 4f, Color.white, AssetDatabase.LoadAssetAtPath<Texture2D>(GroundGrassPath)),
                Layer("DryGrass", "Ground001", 4.5f, Color.white, null),
                Layer("ForestFloor", "Ground002", 3f, new Color(0.92f, 0.92f, 0.9f), null),
                Layer("Dirt", "Ground003", 3.5f, Color.white, null),
                Layer("Sand", "Ground004", 5f, Color.white, AssetDatabase.LoadAssetAtPath<Texture2D>(SandPath)),
                Layer("Rock", "GroundPatchCracked01", 11f, new Color(0.6f, 0.58f, 0.55f), null),
                Layer("Moss", "Ground005", 3.5f, Color.white, AssetDatabase.LoadAssetAtPath<Texture2D>(GroundMossPath)),
                Layer("Snow", "Ground004", 6f, new Color(0.8f, 0.83f, 0.87f), AssetDatabase.LoadAssetAtPath<Texture2D>(SnowPath))
            };
            settings.LayerSurfaces = new[]
            {
                SurfaceType.Grass, SurfaceType.Grass, SurfaceType.Grass, SurfaceType.Dirt, SurfaceType.Sand, SurfaceType.Gravel, SurfaceType.Grass, SurfaceType.Snow
            };

            settings.TerrainMaterial = TerrainMaterial();
            settings.WaterMaterial = WaterMaterial("Sea", 0f, 1f, new Color(0.04f, 0.15f, 0.2f), 3.5f, 0.1f);
            settings.LakeMaterial = WaterMaterial("Lake", 0f, 1f, new Color(0.05f, 0.13f, 0.12f), 2.2f, 0.05f);
            settings.RiverMaterial = WaterMaterial("River", 1.1f, 0f, new Color(0.07f, 0.16f, 0.15f), 1.6f, 0.45f);
            settings.BridgeConcreteMaterial = LitMaterial("BridgeConcrete", Dir + "/Textures/Concrete.png", Dir + "/Textures/Concrete_Normal.png", 0.12f);
            settings.BridgeWoodMaterial = LitMaterial("BridgeWood", Dir + "/Textures/Pole_Wood.png", Dir + "/Textures/Pole_Wood_Normal.png", 0.08f);

            settings.Trees = TreeBuilder.Build();
            settings.DeadwoodPrefabs = new List<GameObject>();
            foreach (WorldTree tree in settings.Trees)
            {
                // The bare dead conifer doubles as a fallen tree.
                if (tree.Prefab != null && tree.Conifer && tree.Prefab.name.Contains("Bare"))
                {
                    settings.DeadwoodPrefabs.Add(tree.Prefab);
                }
            }
            settings.Rocks = RockBuilder.Build();
            PropBuilder.Build(settings);
            settings.RoadMaterial = RoadMaterial();
            settings.RoadTileLength = 14f;
            settings.RockSpacing = 9f;
            settings.Gather = new WorldGatherSettings(); // tuned in code (WorldSettings.cs)
            settings.ForestSpacing = 6.5f;
            settings.TreeDistance = 900f;

            settings.GroundPlant = DetailPrefab("DandelionOnlyLeaves");
            settings.ShorePlant = DetailPrefab("CommonReed");
            settings.GrassTexture = GrassTexture("Grass_Lush");
            settings.DryGrassTexture = GrassTexture("Grass_Dry");
            settings.FlowerTexture = GrassTexture("Flowers");

            settings.SkyMaterial = SkyMaterial();
            settings.PostProcess = PostProcessProfile();
            settings.SunColor = new Color(1f, 0.95f, 0.84f);
            settings.SunIntensity = 1.5f;
            settings.AmbientSky = new Color(0.55f, 0.66f, 0.86f);
            settings.AmbientEquator = new Color(0.5f, 0.56f, 0.56f);
            settings.AmbientGround = new Color(0.3f, 0.29f, 0.23f);
            settings.FogColor = new Color(0.66f, 0.79f, 0.93f);
            settings.FogStart = 120f;
            settings.FogEnd = 1550f;

            settings.Loot = new List<WorldLootSpot>();
            // Count = losse plekken in het wild; de meeste loot staat in de POIs (WorldPois), met dezelfde namen.
            AddLoot(settings, items, "militair", "Militair", true, 4, 3, 240f, false);
            AddLoot(settings, items, "huis", "Huis", true, 5, 12, 180f, false);
            AddLoot(settings, items, "medisch", "Medisch", true, 3, 5, 180f, false);
            AddLoot(settings, items, "militair", "MilitairLos", false, 1, 6, 240f, false);
            AddLoot(settings, items, "huis", "HuisLos", false, 1, 30, 150f, false);
            AddLoot(settings, items, "natuur", "Natuur", false, 1, 320, 120f, true);
            AddLoot(settings, items, "werkplaats", "Werkplaats", false, 1, 0, 180f, false);   // alleen in garages/schuren (WorldPois)
            AddLoot(settings, items, "kluis", "Kluis", true, 6, 0, 900f, false);             // alleen achter de kaartdeuren van Blackwater
            AddLoot(settings, items, "sleutelkaart", "Sleutelkaart", false, 1, 0, 600f, false);
            settings.PoiKit = PoiKitBuilder.Build();

            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            return settings;
        }

        private static void AddTree(WorldSettings settings, string name, float weight, float min, float max)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreeDir + "/" + name + ".prefab");
            if (prefab == null)
            {
                Debug.LogWarning("[Sweep] Boom niet gevonden: " + name + ". Importeer 'Free URP Riverside Plants & Trees'.");
                return;
            }

            settings.Trees.Add(new WorldTree { Prefab = prefab, Weight = weight, MinScale = min, MaxScale = max });
        }

        private static void AddLoot(WorldSettings settings, ItemBuilder.Result items, string table, string name, bool crate, int rolls, int count, float respawn, bool forest)
        {
            if (items == null || !items.Tables.TryGetValue(table, out LootTable loot))
            {
                return;
            }

            settings.Loot.Add(new WorldLootSpot
            {
                Name = name,
                Table = loot,
                Crate = crate,
                Rolls = rolls,
                Count = count,
                RespawnSeconds = respawn,
                ForestOnly = forest
            });
        }

        private static TerrainLayer Layer(string name, string texture, float tile, Color tint, Texture2D diffuseOverride)
        {
            string path = LayerDir + "/" + name + ".terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }

            Texture2D diffuse = diffuseOverride != null ? diffuseOverride : LoadTexture(TextureDir + "/" + texture + ".tif", false, true);
            layer.diffuseTexture = diffuse;
            layer.normalMapTexture = LoadTexture(TextureDir + "/" + texture + "_N.png", true, false);
            layer.maskMapTexture = diffuseOverride != null ? null : LoadTexture(TextureDir + "/" + texture + "_mask.png", false, false);
            layer.normalScale = diffuseOverride != null ? 0.4f : 1f;
            layer.tileSize = new Vector2(tile, tile);
            layer.tileOffset = Vector2.zero;
            layer.diffuseRemapMin = Vector4.zero;
            layer.diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f);
            layer.maskMapRemapMin = Vector4.zero;
            layer.maskMapRemapMax = new Vector4(1f, 1f, 1f, 0.5f);
            layer.metallic = 0f;
            layer.smoothness = 0f;
            layer.specular = Color.black;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static Texture2D LoadTexture(string path, bool normal, bool srgb)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Sweep] Texture niet gevonden: " + path + ". Importeer 'Realistic Terrain Textures FREE'.");
                return null;
            }

            bool changed = false;
            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != type)
            {
                importer.textureType = type;
                changed = true;
            }

            if (!normal && importer.sRGBTexture != srgb)
            {
                importer.sRGBTexture = srgb;
                changed = true;
            }

            if (importer.maxTextureSize != 2048)
            {
                importer.maxTextureSize = 2048;
                changed = true;
            }

            if (!importer.mipmapEnabled)
            {
                importer.mipmapEnabled = true;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void ConfigureSand()
        {
            TextureImporter importer = AssetImporter.GetAtPath(SandPath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            if (importer.maxTextureSize != 2048 || !importer.sRGBTexture || importer.wrapMode != TextureWrapMode.Repeat)
            {
                importer.maxTextureSize = 2048;
                importer.sRGBTexture = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.SaveAndReimport();
            }
        }

        private static void ConfigureGround(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Sweep] Grond texture niet gevonden: " + path);
                return;
            }

            if (importer.maxTextureSize != 1024 || !importer.sRGBTexture || importer.wrapMode != TextureWrapMode.Repeat || !importer.mipmapEnabled)
            {
                importer.textureType = TextureImporterType.Default;
                importer.maxTextureSize = 1024;
                importer.sRGBTexture = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
        }

        private static Material SkyMaterial()
        {
            string path = Dir + "/Sky.mat";
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(SkyShaderPath);
            if (shader == null)
            {
                shader = Shader.Find("Sweep/Sky");
            }

            if (shader == null)
            {
                Debug.LogWarning("[Sweep] Sky shader niet gevonden: " + SkyShaderPath);
                return null;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetColor("_ZenithColor", new Color(0.2f, 0.45f, 0.85f));
            material.SetColor("_HorizonColor", new Color(0.62f, 0.78f, 0.94f));
            material.SetColor("_GroundColor", new Color(0.5f, 0.58f, 0.64f));
            material.SetFloat("_CloudCover", 0.42f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static VolumeProfile PostProcessProfile()
        {
            string path = Dir + "/PostProcess.asset";
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            Tonemapping tonemapping = AddOverride<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.Neutral);

            ColorAdjustments color = AddOverride<ColorAdjustments>(profile);
            color.postExposure.Override(0.2f);
            color.contrast.Override(10f);
            color.saturation.Override(8f);

            WhiteBalance white = AddOverride<WhiteBalance>(profile);
            white.temperature.Override(4f);
            white.tint.Override(-3f);

            ShadowsMidtonesHighlights tones = AddOverride<ShadowsMidtonesHighlights>(profile);
            tones.shadows.Override(new Vector4(0.96f, 0.99f, 1.06f, 0.04f));
            tones.highlights.Override(new Vector4(1.02f, 1f, 0.97f, 0f));

            Bloom bloom = AddOverride<Bloom>(profile);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.3f);
            bloom.scatter.Override(0.6f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T AddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        private static Texture2D GrassTexture(string name)
        {
            string path = Dir + "/Textures/" + name + ".png";
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Sweep] Gras texture niet gevonden: " + path);
                return null;
            }

            if (!importer.alphaIsTransparency || importer.wrapMode != TextureWrapMode.Clamp || !importer.mipMapsPreserveCoverage || importer.maxTextureSize != 512)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = 0.5f;
                importer.maxTextureSize = 512;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material TerrainMaterial()
        {
            string path = Dir + "/TerrainLit.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (shader == null)
            {
                return null;
            }

            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material WaterMaterial(string name, float flow, float worldUV, Color deep, float visibility, float foam)
        {
            string path = Dir + "/" + name + ".mat";
            string normalPath = Dir + "/Textures/Water_Normal.png";
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(Dir + "/Shaders/SweepWater.shader");
            if (shader == null)
            {
                shader = Shader.Find("Sweep/Water");
            }

            if (shader == null)
            {
                Debug.LogWarning("[Sweep] Water shader niet gevonden.");
                return null;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetTexture("_NormalMap", LoadTexture(normalPath, true, false));
            material.SetFloat("_FlowSpeed", flow);
            material.SetFloat("_WorldUV", worldUV);
            material.SetFloat("_DriftSpeed", flow > 0f ? 0f : 0.035f);
            material.SetFloat("_Tiling", flow > 0f ? 0.16f : 0.07f);
            material.SetFloat("_NormalStrength", flow > 0f ? 0.75f : 0.55f);
            material.SetColor("_DeepColor", deep);
            material.SetColor("_ShallowColor", flow > 0f ? new Color(0.6f, 0.72f, 0.66f) : new Color(0.66f, 0.78f, 0.76f));
            material.SetFloat("_DepthDistance", visibility);
            material.SetFloat("_FoamAmount", foam);
            material.renderQueue = (int)RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material LitMaterial(string name, string albedoPath, string normalPath, float smoothness)
        {
            string path = Dir + "/" + name + ".mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            ConfigureGround(albedoPath);
            material.shader = shader;
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath));
            material.SetColor("_BaseColor", Color.white);
            Texture2D normal = LoadTexture(normalPath, true, false);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", 1f);
                material.EnableKeyword("_NORMALMAP");
            }

            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material RoadMaterial()
        {
            string albedoPath = Dir + "/Textures/Road_Asphalt.png";
            TextureImporter importer = AssetImporter.GetAtPath(albedoPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("[Sweep] Weg-texture niet gevonden: " + albedoPath);
                return null;
            }

            if (!importer.alphaIsTransparency || importer.maxTextureSize != 2048 || importer.anisoLevel != 8)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.maxTextureSize = 2048;
                importer.anisoLevel = 8;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            Texture2D normal = LoadTexture(Dir + "/Textures/Road_Asphalt_Normal.png", true, false);

            string path = Dir + "/Road.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetTexture("_BaseMap", albedo);
            material.SetColor("_BaseColor", Color.white);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", 1f);
                material.EnableKeyword("_NORMALMAP");
            }

            material.SetFloat("_Surface", 0f);
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Smoothness", 0.16f);
            material.SetFloat("_Metallic", 0f);
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = (int)RenderQueue.AlphaTest;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject DetailPrefab(string name)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(PlantDir + "/" + name + ".prefab");
            if (source == null)
            {
                return null;
            }

            MeshRenderer sourceRenderer = null;
            LODGroup group = source.GetComponent<LODGroup>();
            if (group != null && group.GetLODs().Length > 0 && group.GetLODs()[0].renderers.Length > 0)
            {
                sourceRenderer = group.GetLODs()[0].renderers[0] as MeshRenderer;
            }

            if (sourceRenderer == null)
            {
                sourceRenderer = source.GetComponentInChildren<MeshRenderer>();
            }

            MeshFilter sourceFilter = sourceRenderer != null ? sourceRenderer.GetComponent<MeshFilter>() : null;
            if (sourceFilter == null || sourceFilter.sharedMesh == null)
            {
                return null;
            }

            foreach (Material material in sourceRenderer.sharedMaterials)
            {
                if (material != null && !material.enableInstancing)
                {
                    material.enableInstancing = true;
                    EditorUtility.SetDirty(material);
                }
            }

            GameObject temp = new GameObject(name + "_Detail");
            temp.AddComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
            temp.AddComponent<MeshRenderer>().sharedMaterials = sourceRenderer.sharedMaterials;
            temp.transform.localScale = sourceRenderer.transform.lossyScale;
            string path = DetailDir + "/" + name + "_Detail.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, path);
            Object.DestroyImmediate(temp);
            return prefab;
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
