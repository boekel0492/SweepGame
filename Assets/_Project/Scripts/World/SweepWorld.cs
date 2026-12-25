using System;
using System.Collections.Generic;
using System.Diagnostics;
using Sweep.Combat;
using Sweep.Core;
using Sweep.Player;
using Sweep.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace Sweep.WorldGen
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class SweepWorld : MonoBehaviour
    {
        [SerializeField] private WorldSettings settings;

        private WorldData data;
        private WorldGenerator generator;
        private Terrain terrain;
        private TreeRenderer treeRenderer;
        private TerrainData terrainData;
        private readonly List<GameObject> created = new List<GameObject>();
        private readonly List<Mesh> roadMeshes = new List<Mesh>();
        private readonly List<Transform> wreckLoot = new List<Transform>();
        private readonly List<ResourceNode> resourceNodes = new List<ResourceNode>();
        private readonly Dictionary<Material, Material> oreMaterials = new Dictionary<Material, Material>();
        private readonly Dictionary<Material, Material> stoneMaterials = new Dictionary<Material, Material>();

        public static SweepWorld Instance { get; private set; }

        public event Action Built;

        public bool Ready => data != null;
        public int Seed => data != null ? data.Seed : 0;
        public WorldData Data => data;
        public Terrain Terrain => terrain;
        public WorldSettings Settings => settings;

        /// <summary>De map met alle POI-stukken (de server zoekt hier de deurpunten).</summary>
        public Transform PoiRoot { get; private set; }
        public TreeRenderer Trees => treeRenderer;

        private void Awake()
        {
            Instance = this;
            if (settings == null)
            {
                settings = WorldSettings.Load();
            }

            ApplyAtmosphere();
            if (GetComponent<DayNightCycle>() == null)
            {
                gameObject.AddComponent<DayNightCycle>().Init(settings);
            }

            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service != null)
            {
                service.Applied += ApplyGraphics;
                ApplyGraphics(service.Current);
            }
        }

        /// <summary>World side of the graphics settings: view distance, fog, vegetation, terrain detail and bloom.</summary>
        private void ApplyGraphics(GameSettings graphics)
        {
            if (graphics == null || settings == null)
            {
                return;
            }

            float view = Mathf.Clamp(graphics.ViewDistance, 500, 2500);
            RenderSettings.fogEndDistance = Mathf.Min(settings.FogEnd, view * 0.95f);
            RenderSettings.fogStartDistance = Mathf.Min(settings.FogStart, RenderSettings.fogEndDistance * 0.3f);

            Volume volume = GetComponent<Volume>();
            if (volume != null && volume.sharedProfile != null && volume.profile.TryGet(out Bloom bloom))
            {
                bloom.active = graphics.Bloom;
            }

            if (terrain == null)
            {
                return;
            }

            int trees = (int)graphics.Trees;
            // Trees are drawn instanced by TreeRenderer; the terrain only keeps them for the colliders. Their range is
            // a fixed world rule (TreeVisibleDistance), so low settings can't remove forests that hide players.
            terrain.treeDistance = treeRenderer != null ? 0f : settings.TreeVisibleDistance;
            if (treeRenderer != null)
            {
                treeRenderer.MaxDistance = settings.TreeVisibleDistance;
            }

            terrain.treeBillboardDistance = new[] { 60f, 120f, 250f, 400f }[trees];
            terrain.treeMaximumFullLODCount = new[] { 50, 100, 200, 400 }[trees];

            int ground = (int)graphics.Terrain;
            terrain.heightmapPixelError = new[] { 10f, 6f, 4f, 2f }[ground];
            terrain.basemapDistance = new[] { 300f, 500f, 800f, 1500f }[ground];

            int grass = (int)graphics.Grass;
            terrain.detailObjectDistance = new[] { 0f, 50f, 70f, 90f, 130f }[grass];
            terrain.detailObjectDensity = new[] { 0f, 0.35f, 0.6f, 0.85f, 1f }[grass];
        }

        private void ApplyAtmosphere()
        {
            if (settings == null)
            {
                return;
            }

            Light sun = RenderSettings.sun;
            if (sun == null)
            {
                foreach (Light light in FindObjectsByType<Light>())
                {
                    if (light.type == LightType.Directional)
                    {
                        sun = light;
                        break;
                    }
                }
            }

            if (sun != null)
            {
                sun.color = settings.SunColor;
                sun.intensity = settings.SunIntensity;
                RenderSettings.sun = sun;
            }

            if (settings.SkyMaterial != null)
            {
                Material sky = new Material(settings.SkyMaterial);
                if (sun != null)
                {
                    sky.SetVector("_SunDirection", -sun.transform.forward);
                    sky.SetColor("_SunColor", settings.SunColor);
                }

                RenderSettings.skybox = sky;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = settings.AmbientSky;
            RenderSettings.ambientEquatorColor = settings.AmbientEquator;
            RenderSettings.ambientGroundColor = settings.AmbientGround;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = settings.FogColor;
            RenderSettings.fogStartDistance = settings.FogStart;
            RenderSettings.fogEndDistance = settings.FogEnd;

            if (settings.PostProcess != null && GetComponent<Volume>() == null)
            {
                Volume volume = gameObject.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 10f;
                volume.sharedProfile = settings.PostProcess;
            }
        }

        private void OnDestroy()
        {
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service != null)
            {
                service.Applied -= ApplyGraphics;
            }

            Clear();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void Build(int seed)
        {
            if (settings == null)
            {
                Debug.LogError("[Sweep] Geen WorldSettings gevonden. Bouw de map opnieuw via Sweep > Build Play-Test Map.");
                return;
            }

            if (data != null && data.Seed == seed)
            {
                return;
            }

            Clear();
            Stopwatch watch = Stopwatch.StartNew();
            generator = new WorldGenerator(settings, seed);
            data = generator.Generate();
            long generated = watch.ElapsedMilliseconds;

            CreateTerrain();
            CreateRoads();
            CreateRocks();
            CreateDeadwood();
            CreateNodes();
            CreateProps();
            CreatePois();
            CreateWater();
            CreateBridges();
            CreateBounds();
            Shader.SetGlobalVector("_R3DWindVector", new Vector4(0.3f, 0f, 0.2f, 0f));
            // Conifers [BOTD] (CTI shaders) read their wind from these globals.
            Shader.SetGlobalVector("_CTI_SRP_Wind", new Vector4(0.83f, 0f, 0.55f, 0.45f));
            Shader.SetGlobalFloat("_CTI_SRP_Turbulence", 0.15f);

            Debug.Log("[Sweep] Wereld gemaakt met seed " + seed + ": " + data.Trees.Count + " bomen, " + data.Rocks.Count + " rotsen, " + data.Props.Count + " props, " + data.Roads.Count + " wegen, " + generated + " ms genereren, " + watch.ElapsedMilliseconds + " ms totaal.");
            foreach (WorldRoad road in data.Roads)
            {
                if (road.Paved && road.Points.Count > 10)
                {
                    Vector3 middle = road.Points[road.Points.Count / 2];
                    Debug.Log("[Sweep] Voorbeeldweg: tp " + Mathf.RoundToInt(middle.x) + " " + Mathf.RoundToInt(middle.y + 2f) + " " + Mathf.RoundToInt(middle.z));
                    break;
                }
            }

            LogFirst(PropKind.Wreck, "Voorbeeldwrak");
            LogFirst(PropKind.Sign, "Voorbeeldbord");
            LogFirst(PropKind.Pole, "Voorbeeldpaal");
            LogWater();
            WorldHarvest harvest = GetComponent<WorldHarvest>();
            if (harvest == null)
            {
                harvest = gameObject.AddComponent<WorldHarvest>();
            }

            harvest.Init(this, terrain, treeRenderer, settings.Trees.Count, resourceNodes.ToArray());
            Sweep.Building.BuildingManager.Ensure().Init(this);
            Built?.Invoke();
        }

        private void Clear()
        {
            foreach (GameObject item in created)
            {
                if (item != null)
                {
                    Destroy(item);
                }
            }

            created.Clear();
            foreach (Mesh mesh in roadMeshes)
            {
                if (mesh != null)
                {
                    Destroy(mesh);
                }
            }

            roadMeshes.Clear();
            wreckLoot.Clear();
            resourceNodes.Clear();
            if (terrainData != null)
            {
                Destroy(terrainData);
                terrainData = null;
            }

            terrain = null;
            data = null;
            generator = null;
        }

        // Paved roads are mesh strips that follow the (already flattened) terrain; the crumbled edges come
        // from the asphalt texture's alpha. Dirt trails are only painted into the terrain.
        private void CreateRoads()
        {
            if (data.Roads == null || settings.RoadMaterial == null)
            {
                return;
            }

            GameObject parent = new GameObject("Roads");
            parent.transform.SetParent(transform, false);
            created.Add(parent);
            const int columns = 6;
            const int chunk = 48;
            int roadIndex = 0;
            foreach (WorldRoad road in data.Roads)
            {
                roadIndex++;
                if (!road.Paved || road.Points.Count < 2)
                {
                    continue;
                }

                float lift = 0.05f + (roadIndex % 4) * 0.008f;
                float distance = 0f;
                for (int start = 0; start < road.Points.Count - 1; start += chunk)
                {
                    int end = Mathf.Min(road.Points.Count - 1, start + chunk);
                    int rows = end - start + 1;
                    Vector3[] vertices = new Vector3[rows * columns];
                    Vector2[] uvs = new Vector2[rows * columns];
                    int[] triangles = new int[(rows - 1) * (columns - 1) * 6];
                    float rowDistance = distance;
                    for (int r = 0; r < rows; r++)
                    {
                        int i = start + r;
                        Vector3 point = road.Points[i];
                        Vector3 prev = road.Points[Mathf.Max(0, i - 1)];
                        Vector3 next = road.Points[Mathf.Min(road.Points.Count - 1, i + 1)];
                        Vector3 tangent = next - prev;
                        tangent.y = 0f;
                        tangent.Normalize();
                        Vector3 right = new Vector3(tangent.z, 0f, -tangent.x);
                        if (r > 0)
                        {
                            Vector3 step = point - road.Points[i - 1];
                            step.y = 0f;
                            rowDistance += step.magnitude;
                        }

                        for (int c = 0; c < columns; c++)
                        {
                            float u = c / (float)(columns - 1);
                            Vector3 world = point + right * ((u - 0.5f) * road.Width);
                            float ground = WorldGenerator.SampleHeight(data, world.x, world.z);
                            float crown = (1f - Mathf.Abs(u - 0.5f) * 2f) * 0.04f;
                            world.y = Mathf.Max(ground, point.y - 0.08f) + lift + crown;
                            vertices[r * columns + c] = world;
                            uvs[r * columns + c] = new Vector2(u, rowDistance / settings.RoadTileLength);
                        }
                    }

                    int t = 0;
                    for (int r = 0; r < rows - 1; r++)
                    {
                        for (int c = 0; c < columns - 1; c++)
                        {
                            int a = r * columns + c;
                            int b = a + columns;
                            triangles[t++] = a;
                            triangles[t++] = b;
                            triangles[t++] = a + 1;
                            triangles[t++] = a + 1;
                            triangles[t++] = b;
                            triangles[t++] = b + 1;
                        }
                    }

                    distance = rowDistance;
                    Mesh mesh = new Mesh { name = "Road" };
                    mesh.vertices = vertices;
                    mesh.uv = uvs;
                    mesh.triangles = triangles;
                    mesh.RecalculateNormals();
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();

                    GameObject piece = new GameObject("Road");
                    piece.transform.SetParent(parent.transform, false);
                    piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                    MeshRenderer renderer = piece.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = settings.RoadMaterial;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    created.Add(piece);
                    roadMeshes.Add(mesh);
                }
            }
        }

        private void CreateRocks()
        {
            if (data.Rocks == null || data.Rocks.Count == 0)
            {
                return;
            }

            GameObject parent = new GameObject("Rocks");
            parent.transform.SetParent(transform, false);
            created.Add(parent);
            Transform root = parent.transform;
            foreach (RockSpot spot in data.Rocks)
            {
                GameObject prefab = settings.Rocks[spot.Prefab].Prefab;
                if (prefab == null)
                {
                    continue;
                }

                GameObject rock = Instantiate(prefab, spot.Position, spot.Rotation, root);
                rock.transform.localScale = Vector3.one * spot.Scale;
            }
        }

        private void CreateDeadwood()
        {
            if (data.Deadwood == null || data.Deadwood.Count == 0 || settings.DeadwoodPrefabs == null)
            {
                return;
            }

            GameObject parent = new GameObject("Deadwood");
            parent.transform.SetParent(transform, false);
            created.Add(parent);
            float length = (settings.Forest ?? new WorldForestSettings()).FallenTreeLength;
            foreach (RockSpot spot in data.Deadwood)
            {
                GameObject prefab = spot.Prefab < settings.DeadwoodPrefabs.Count ? settings.DeadwoodPrefabs[spot.Prefab] : null;
                if (prefab == null)
                {
                    continue;
                }

                GameObject log = Instantiate(prefab, spot.Position, spot.Rotation, parent.transform);
                log.transform.localScale = Vector3.one * spot.Scale;
                if (log.GetComponentInChildren<Collider>() == null)
                {
                    // Solid trunk (local Y is along the trunk before it fell).
                    CapsuleCollider trunk = log.AddComponent<CapsuleCollider>();
                    trunk.direction = 1;
                    trunk.radius = 0.3f;
                    trunk.height = length * 0.85f;
                    trunk.center = new Vector3(0f, length * 0.42f, 0f);
                }
            }

            RockSpot sample = data.Deadwood[data.Deadwood.Count / 2];
            Debug.Log("[Sweep] Omgevallen bomen: " + data.Deadwood.Count + ", voorbeeld: tp " + Mathf.RoundToInt(sample.Position.x + 4f) + " " + Mathf.RoundToInt(sample.Position.y + 3f) + " " + Mathf.RoundToInt(sample.Position.z + 4f));
        }

        // Stone and metal ore rocks that players can mine (see WorldHarvest / PlayerGather).
        private void CreateNodes()
        {
            if (data.Nodes == null || data.Nodes.Count == 0)
            {
                return;
            }

            GameObject parent = new GameObject("ResourceNodes");
            parent.transform.SetParent(transform, false);
            created.Add(parent);
            WorldGatherSettings gather = settings.Gather ?? new WorldGatherSettings();
            int ore = 0;
            Vector3 sampleStone = Vector3.zero;
            Vector3 sampleOre = Vector3.zero;
            for (int i = 0; i < data.Nodes.Count; i++)
            {
                NodeSpot spot = data.Nodes[i];
                GameObject prefab = spot.Prefab < settings.Rocks.Count ? settings.Rocks[spot.Prefab].Prefab : null;
                GameObject rock = prefab != null ? Instantiate(prefab, spot.Position, spot.Rotation, parent.transform) : new GameObject();
                rock.name = (spot.Kind == NodeKind.Ore ? "OreNode_" : "StoneNode_") + i;
                rock.transform.SetParent(parent.transform, false);
                rock.transform.SetPositionAndRotation(spot.Position, spot.Rotation);
                rock.transform.localScale = Vector3.one * spot.Scale;
                if (rock.GetComponentInChildren<Collider>() == null)
                {
                    rock.AddComponent<SphereCollider>().radius = 0.5f;
                }

                ResourceNode node = rock.AddComponent<ResourceNode>();
                node.Index = i;
                node.Kind = spot.Kind;
                resourceNodes.Add(node);
                bool isOre = spot.Kind == NodeKind.Ore;
                if (isOre)
                {
                    ore++;
                    sampleOre = spot.Position;
                }
                else
                {
                    sampleStone = spot.Position;
                }

                foreach (Renderer renderer in rock.GetComponentsInChildren<Renderer>())
                {
                    Material[] shared = renderer.sharedMaterials;
                    for (int m = 0; m < shared.Length; m++)
                    {
                        shared[m] = NodeMaterial(shared[m], isOre ? gather.OreTint : gather.StoneTint, isOre);
                    }

                    renderer.sharedMaterials = shared;
                }
            }

            Debug.Log("[Sweep] Grondstofrotsen: " + (data.Nodes.Count - ore) + " steen, " + ore + " erts. Steen: tp " + Mathf.RoundToInt(sampleStone.x + 3f) + " " + Mathf.RoundToInt(sampleStone.y + 2f) + " " + Mathf.RoundToInt(sampleStone.z) + ", erts: tp " + Mathf.RoundToInt(sampleOre.x + 3f) + " " + Mathf.RoundToInt(sampleOre.y + 2f) + " " + Mathf.RoundToInt(sampleOre.z));
        }

        // Mineable rocks use the same rock models with their own material copies (one per source material and kind):
        // paler stone, rusty and slightly metallic ore.
        private Material NodeMaterial(Material source, Color tint, bool isOre)
        {
            if (source == null)
            {
                return null;
            }

            Dictionary<Material, Material> cache = isOre ? oreMaterials : stoneMaterials;
            if (!cache.TryGetValue(source, out Material ore) || ore == null)
            {
                ore = new Material(source) { name = source.name + (isOre ? "_Ore" : "_Stone") };
                if (ore.HasProperty("_BaseColor"))
                {
                    ore.SetColor("_BaseColor", ore.GetColor("_BaseColor") * tint);
                }

                if (isOre && ore.HasProperty("_Metallic"))
                {
                    ore.SetFloat("_Metallic", 0.35f);
                }

                if (isOre && ore.HasProperty("_Smoothness"))
                {
                    ore.SetFloat("_Smoothness", Mathf.Max(ore.GetFloat("_Smoothness"), 0.35f));
                }

                cache[source] = ore;
            }

            return ore;
        }

        private void LogWater()
        {
            if (data.Rivers != null)
            {
                foreach (WorldRiver river in data.Rivers)
                {
                    if (river.Main && river.Points.Count > 20)
                    {
                        Vector3 p = river.Points[river.Points.Count / 2];
                        Debug.Log("[Sweep] Voorbeeldrivier: tp " + Mathf.RoundToInt(p.x + 8f) + " " + Mathf.RoundToInt(p.y + 6f) + " " + Mathf.RoundToInt(p.z + 8f));
                        break;
                    }
                }
            }

            if (data.Lakes != null && data.Lakes.Count > 0)
            {
                WorldLake lake = data.Lakes[0];
                Debug.Log("[Sweep] Meer " + lake.Name + ": tp " + Mathf.RoundToInt(lake.Min.x - 10f) + " " + Mathf.RoundToInt(lake.Level + 8f) + " " + Mathf.RoundToInt((lake.Min.y + lake.Max.y) * 0.5f));
            }

            bool paved = false, trail = false;
            foreach (WorldRoad road in data.Roads)
            {
                if (road.Bridges.Count == 0 || (road.Paved ? paved : trail))
                {
                    continue;
                }

                Vector3 p = road.Points[Mathf.Max(0, road.Bridges[0].x - 3)];
                Debug.Log("[Sweep] " + (road.Paved ? "Betonbrug" : "Houten brug") + ": tp " + Mathf.RoundToInt(p.x) + " " + Mathf.RoundToInt(p.y + 3f) + " " + Mathf.RoundToInt(p.z));
                paved |= road.Paved;
                trail |= !road.Paved;
            }

            float snowZ = data.Size * 0.36f;
            Debug.Log("[Sweep] Sneeuw: tp 0 " + Mathf.RoundToInt(WorldGenerator.SampleHeight(data, 0f, snowZ) + 3f) + " " + Mathf.RoundToInt(snowZ));
        }

        private void LogFirst(PropKind kind, string label)
        {
            foreach (PropSpot spot in data.Props)
            {
                if (spot.Kind == kind)
                {
                    Vector3 p = spot.Position;
                    Debug.Log("[Sweep] " + label + ": tp " + Mathf.RoundToInt(p.x + 6f) + " " + Mathf.RoundToInt(p.y + 3f) + " " + Mathf.RoundToInt(p.z + 6f));
                    return;
                }
            }
        }

        private void CreateProps()
        {
            if (data.Props == null || data.Props.Count == 0)
            {
                return;
            }

            GameObject parent = new GameObject("Props");
            parent.transform.SetParent(transform, false);
            created.Add(parent);
            Transform root = parent.transform;
            Transform[] placed = new Transform[data.Props.Count];
            for (int index = 0; index < data.Props.Count; index++)
            {
                PropSpot spot = data.Props[index];
                GameObject prefab;
                if (spot.Kind == PropKind.Pole)
                {
                    prefab = settings.PolePrefab;
                }
                else
                {
                    List<GameObject> list = spot.Kind == PropKind.Sign ? settings.SignPrefabs : settings.WreckPrefabs;
                    prefab = list != null && spot.Prefab < list.Count ? list[spot.Prefab] : null;
                }

                if (prefab == null)
                {
                    continue;
                }

                GameObject prop = Instantiate(prefab, spot.Position, spot.Rotation, root);
                placed[index] = prop.transform;
                if (spot.Kind == PropKind.Wreck)
                {
                    Transform loot = prop.transform.Find("LootPoint");
                    if (loot != null)
                    {
                        wreckLoot.Add(loot);
                    }
                }
            }

            CreateWires(root, placed);
        }

        // POIs: elk stuk uit de kit op zijn plek (statisch, met mesh-colliders uit de prefab).
        private void CreatePois()
        {
            if (data.Pois == null || data.Pois.Count == 0 || settings.PoiKit == null)
            {
                return;
            }

            GameObject parent = new GameObject("POIs");
            parent.transform.SetParent(transform, false);
            created.Add(parent);
            PoiRoot = parent.transform;
            int missing = 0;
            foreach (WorldPoi poi in data.Pois)
            {
                GameObject group = new GameObject("POI_" + poi.Kind + "_" + poi.Name);
                group.transform.SetParent(parent.transform, false);
                group.transform.position = poi.Center;
                foreach (PoiPlacement placement in poi.Pieces)
                {
                    PoiPiece piece = settings.PoiKit.Find(placement.Piece);
                    if (piece == null || piece.Prefab == null)
                    {
                        missing++;
                        continue;
                    }

                    GameObject placed = Instantiate(piece.Prefab, placement.Position, placement.Rotation, group.transform);
                    TintFacade(placed, placement.Position);
                }
            }

            if (data.Harbour != null)
            {
                parent.AddComponent<HarbourMood>().Init(data.Harbour.Centre);
            }

            Debug.Log("[Sweep] " + data.Pois.Count + " POIs geplaatst" + (missing > 0 ? " (" + missing + " stukken niet in de kit)" : "") + ".");
            foreach (WorldPoi poi in data.Pois)
            {
                Debug.Log("[Sweep] POI " + poi.Kind + " '" + poi.Name + "': tp " + Mathf.RoundToInt(poi.Center.x) + " " + Mathf.RoundToInt(poi.Center.y + 3f) + " " + Mathf.RoundToInt(poi.Center.z));
            }
        }

        // Gevelkleuren voor huizen uit de kit: elk huis een eigen (verweerde) verfkleur, vast per plek.
        private static readonly Color[] FacadeColors =
        {
            new Color(1f, 1f, 1f),          // wit
            new Color(0.96f, 0.90f, 0.74f), // crème
            new Color(0.80f, 0.86f, 0.76f), // saliegroen
            new Color(0.74f, 0.80f, 0.86f), // grijsblauw
            new Color(0.93f, 0.80f, 0.62f), // oker
            new Color(0.84f, 0.66f, 0.60f), // verbleekt rood
        };

        private static MaterialPropertyBlock facadeBlock;

        // Containerkleuren (verweerde scheepvaartverf); de verf in de kit is lichtgrijs en wordt hiermee getint.
        private static readonly Color[] ContainerColors =
        {
            new Color(0.62f, 0.22f, 0.17f), // roestrood
            new Color(0.22f, 0.32f, 0.50f), // marineblauw
            new Color(0.26f, 0.42f, 0.29f), // groen
            new Color(0.80f, 0.45f, 0.16f), // oranje
            new Color(0.64f, 0.65f, 0.64f), // grijs
            new Color(0.46f, 0.31f, 0.21f), // bruin
            new Color(0.18f, 0.42f, 0.45f), // petrol
        };

        private static int PlaceHash(Vector3 position)
        {
            return Mathf.Abs(Mathf.RoundToInt(position.x * 7.3f) * 73856093 ^ Mathf.RoundToInt(position.z * 5.1f) * 19349663);
        }

        private static bool IsContainerPaint(Material material)
        {
            // Kit-materialen heten naar PoiKitBuilder.Key: kleine letters zonder '_' (CT_Paint -> ctpaint).
            return material != null && material.name.StartsWith("ctpaint") && !material.name.StartsWith("ctpaintin");
        }

        /// <summary>
        /// Deurbladen worden los gespawnd (WorldDoor); geef ze dezelfde verf als het stuk waar hun deurpunt in zit
        /// (een groene container krijgt groene deuren).
        /// </summary>
        public static void TintDoorLeaf(GameObject leaf, Vector3 spotPosition)
        {
            SweepWorld world = Instance;
            if (world == null || world.PoiRoot == null)
            {
                return;
            }

            foreach (Transform t in world.PoiRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("DoorSpot__") || (t.position - spotPosition).sqrMagnitude > 0.01f)
                {
                    continue;
                }

                // Het geplaatste stuk is het kind van de POI-groep.
                Transform piece = t;
                while (piece.parent != null && piece.parent.parent != world.PoiRoot)
                {
                    piece = piece.parent;
                }

                Tint(leaf, piece.position, IsContainerPaint, ContainerColors);
                Tint(leaf, piece.position, m => m != null && m.name.StartsWith("shwall"), FacadeColors);
                return;
            }
        }

        private static void TintFacade(GameObject placed, Vector3 position)
        {
            Tint(placed, position, m => m != null && m.name.StartsWith("shwall"), FacadeColors);
            Tint(placed, position, IsContainerPaint, ContainerColors);
        }

        private static void Tint(GameObject placed, Vector3 position, System.Func<Material, bool> match, Color[] palette)
        {
            Color color = palette[PlaceHash(position) % palette.Length];
            foreach (Renderer renderer in placed.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (!match(materials[i]))
                    {
                        continue;
                    }

                    if (facadeBlock == null)
                    {
                        facadeBlock = new MaterialPropertyBlock();
                    }

                    renderer.GetPropertyBlock(facadeBlock, i);
                    Color baseColor = materials[i].GetColor("_BaseColor");
                    facadeBlock.SetColor("_BaseColor", baseColor * color);
                    renderer.SetPropertyBlock(facadeBlock, i);
                }
            }
        }

        // Sagging power lines between linked poles: thin tubes along a catenary-like curve, merged into a few meshes.
        private void CreateWires(Transform root, Transform[] placed)
        {
            if (settings.WireMaterial == null)
            {
                return;
            }

            const int Segments = 14;
            const int Sides = 5;
            const float Radius = 0.012f;
            List<Vector3> vertices = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<int> triangles = new List<int>();
            Vector3[] curve = new Vector3[Segments + 1];
            for (int index = 0; index < data.Props.Count; index++)
            {
                PropSpot spot = data.Props[index];
                if (spot.Kind != PropKind.Pole || spot.Link < 0 || placed[index] == null || placed[spot.Link] == null)
                {
                    continue;
                }

                for (int wire = 0; wire < 3; wire++)
                {
                    Transform from = placed[spot.Link].Find("Wire" + wire);
                    Transform to = placed[index].Find("Wire" + wire);
                    if (from == null || to == null)
                    {
                        continue;
                    }

                    Vector3 a = from.position;
                    Vector3 b = to.position;
                    float length = Vector3.Distance(a, b);
                    float sag = length * (0.022f + wire * 0.002f);
                    for (int s = 0; s <= Segments; s++)
                    {
                        float t = s / (float)Segments;
                        curve[s] = Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));
                    }

                    if (vertices.Count + (Segments + 1) * Sides > 60000)
                    {
                        FlushWires(root, vertices, normals, triangles);
                    }

                    int start = vertices.Count;
                    for (int s = 0; s <= Segments; s++)
                    {
                        Vector3 tangent = (curve[Mathf.Min(Segments, s + 1)] - curve[Mathf.Max(0, s - 1)]).normalized;
                        Vector3 side = Vector3.Cross(tangent, Vector3.up).normalized;
                        Vector3 up = Vector3.Cross(side, tangent);
                        for (int k = 0; k < Sides; k++)
                        {
                            float angle = k / (float)Sides * Mathf.PI * 2f;
                            Vector3 normal = side * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                            vertices.Add(curve[s] + normal * Radius);
                            normals.Add(normal);
                        }
                    }

                    for (int s = 0; s < Segments; s++)
                    {
                        for (int k = 0; k < Sides; k++)
                        {
                            int a0 = start + s * Sides + k;
                            int a1 = start + s * Sides + (k + 1) % Sides;
                            int b0 = a0 + Sides;
                            int b1 = a1 + Sides;
                            triangles.Add(a0);
                            triangles.Add(b0);
                            triangles.Add(a1);
                            triangles.Add(a1);
                            triangles.Add(b0);
                            triangles.Add(b1);
                        }
                    }
                }
            }

            FlushWires(root, vertices, normals, triangles);
        }

        private void FlushWires(Transform root, List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            if (vertices.Count == 0)
            {
                return;
            }

            Mesh mesh = new Mesh { name = "Wires" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            roadMeshes.Add(mesh);
            GameObject wires = new GameObject("Wires");
            wires.transform.SetParent(root, false);
            wires.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = wires.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = settings.WireMaterial;
            vertices.Clear();
            normals.Clear();
            triangles.Clear();
        }

        // Openingen in het terrein voor kelders en keldertrappen. Elke terreincel die de opening raakt gaat weg; het
        // POI-model legt er een betonplaat omheen die de rand van de cellen afdekt.
        private void CutTerrainHoles()
        {
            if (data.TerrainHoles == null)
            {
                return;
            }

            int cells = terrainData.holesResolution;
            float cell = data.Size / cells;
            float half = data.Size * 0.5f;
            foreach (Rect hole in data.TerrainHoles)
            {
                int x0 = Mathf.Clamp(Mathf.FloorToInt((hole.xMin + half) / cell), 0, cells - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt((hole.xMax + half) / cell), x0 + 1, cells);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((hole.yMin + half) / cell), 0, cells - 1);
                int z1 = Mathf.Clamp(Mathf.CeilToInt((hole.yMax + half) / cell), z0 + 1, cells);
                terrainData.SetHoles(x0, z0, new bool[z1 - z0, x1 - x0]); // false = gat
            }
        }

        /// <summary>Ligt dit punt in een echte kelder onder een POI (dus terecht onder het terrein)?</summary>
        public bool InBasement(float x, float y, float z)
        {
            if (data == null || data.Basements == null)
            {
                return false;
            }

            foreach (Rect area in data.Basements)
            {
                if (area.Contains(new Vector2(x, z)))
                {
                    float ground = WorldGenerator.SampleHeight(data, x, z);
                    return y < ground && y > ground - 6f;
                }
            }

            return false;
        }

        private void CreateTerrain()
        {
            terrainData = new TerrainData();
            terrainData.heightmapResolution = data.HeightResolution;
            terrainData.alphamapResolution = data.AlphaResolution;
            terrainData.baseMapResolution = 1024;
            WorldGrassSettings grassSettings = settings.Grass ?? new WorldGrassSettings();
            terrainData.SetDetailResolution(data.DetailResolution, Mathf.Clamp(grassSettings.PatchResolution, 8, 128));
            terrainData.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            terrainData.size = new Vector3(data.Size, data.MaxHeight, data.Size);
            terrainData.SetHeights(0, 0, data.Heights);
            CutTerrainHoles();
            terrainData.terrainLayers = settings.Layers;
            terrainData.SetAlphamaps(0, 0, data.Alphas);

            int bushCount = settings.BushPrefabs != null ? settings.BushPrefabs.Count : 0;
            TreePrototype[] prototypes = new TreePrototype[settings.Trees.Count + bushCount];
            for (int i = 0; i < settings.Trees.Count; i++)
            {
                prototypes[i] = new TreePrototype { prefab = settings.Trees[i].Prefab };
            }

            for (int i = 0; i < bushCount; i++)
            {
                // Missing bush prefabs fall back to the first tree so instance indices stay valid.
                GameObject bush = settings.BushPrefabs[i] != null ? settings.BushPrefabs[i] : settings.Trees[0].Prefab;
                prototypes[settings.Trees.Count + i] = new TreePrototype { prefab = bush };
            }

            terrainData.treePrototypes = prototypes;
            terrainData.SetTreeInstances(data.Trees.ToArray(), false);

            List<DetailPrototype> details = new List<DetailPrototype>();
            List<int[,]> layers = new List<int[,]>();
            AddDetail(details, layers, settings.GroundPlant, data.GroundDetail, 0.7f, 1.2f);
            AddDetail(details, layers, settings.ShorePlant, data.ShoreDetail, 0.8f, 1.3f);
            AddGrass(details, layers, settings.GrassTexture, data.GrassDetail, new Color(1f, 1f, 0.94f), new Color(0.88f, 0.92f, 0.76f), grassSettings.CardWidthMin, grassSettings.CardWidthMax, grassSettings.CardHeightMin, grassSettings.CardHeightMax);
            AddGrass(details, layers, settings.DryGrassTexture, data.DryGrassDetail, new Color(1f, 1f, 0.92f), new Color(0.92f, 0.9f, 0.78f), grassSettings.CardWidthMin, grassSettings.CardWidthMax, grassSettings.CardHeightMin * 1.1f, grassSettings.CardHeightMax * 1.1f);
            AddGrass(details, layers, settings.FlowerTexture, data.FlowerDetail, Color.white, new Color(0.95f, 0.95f, 0.9f), 0.4f, 0.65f, 0.35f, 0.6f);
            terrainData.wavingGrassStrength = 0.35f;
            terrainData.wavingGrassSpeed = 0.45f;
            terrainData.wavingGrassAmount = 0.35f;
            terrainData.wavingGrassTint = Color.white;
            terrainData.detailPrototypes = details.ToArray();
            for (int i = 0; i < layers.Count; i++)
            {
                terrainData.SetDetailLayer(0, 0, i, layers[i]);
            }

            GameObject terrainObject = Terrain.CreateTerrainGameObject(terrainData);
            terrainObject.name = "Terrain_" + data.Seed;
            terrainObject.transform.SetParent(transform, false);
            terrainObject.transform.position = new Vector3(-data.Size * 0.5f, 0f, -data.Size * 0.5f);
            created.Add(terrainObject);

            terrain = terrainObject.GetComponent<Terrain>();
            if (settings.TerrainMaterial != null)
            {
                terrain.materialTemplate = settings.TerrainMaterial;
            }

            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 600f;
            terrain.treeDistance = settings.TreeDistance;
            terrain.treeBillboardDistance = 250f;
            terrain.treeCrossFadeLength = 20f;
            terrain.treeMaximumFullLODCount = 200;
            terrain.detailObjectDistance = settings.DetailDistance;
            terrain.detailObjectDensity = 1f;
            terrain.shadowCastingMode = ShadowCastingMode.On;

            // Unity's terrain draws every tree with its own draw call; TreeRenderer instances them instead.
            treeRenderer = terrainObject.AddComponent<TreeRenderer>();
            treeRenderer.Init(terrain, data.Trees.ToArray());
            terrain.treeDistance = 0f;
            SettingsService service = GameRoot.Instance != null ? GameRoot.Instance.Settings : null;
            if (service != null)
            {
                ApplyGraphics(service.Current);
            }
        }

        private static void AddDetail(List<DetailPrototype> details, List<int[,]> layers, GameObject prefab, int[,] layer, float minScale, float maxScale)
        {
            if (prefab == null || layer == null)
            {
                return;
            }

            DetailPrototype prototype = new DetailPrototype
            {
                prototype = prefab,
                usePrototypeMesh = true,
                renderMode = DetailRenderMode.VertexLit,
                useInstancing = true,
                minWidth = minScale,
                maxWidth = maxScale,
                minHeight = minScale,
                maxHeight = maxScale,
                noiseSpread = 0.3f,
                alignToGround = 0.6f
            };

            details.Add(prototype);
            layers.Add(layer);
        }

        private static void AddGrass(List<DetailPrototype> details, List<int[,]> layers, Texture2D texture, int[,] layer, Color healthy, Color dry, float minWidth, float maxWidth, float minHeight, float maxHeight)
        {
            if (texture == null || layer == null)
            {
                return;
            }

            DetailPrototype prototype = new DetailPrototype
            {
                prototypeTexture = texture,
                usePrototypeMesh = false,
                renderMode = DetailRenderMode.Grass,
                useInstancing = false,
                minWidth = minWidth,
                maxWidth = maxWidth,
                minHeight = minHeight,
                maxHeight = maxHeight,
                noiseSpread = 0.15f,
                healthyColor = healthy,
                dryColor = dry
            };

            details.Add(prototype);
            layers.Add(layer);
        }

        private void CreateWater()
        {
            GameObject water;
            if (data.SeaHoles != null)
            {
                water = new GameObject("Sea");
                Mesh sea = SeaMesh(data.Size * 2f);
                roadMeshes.Add(sea);
                water.AddComponent<MeshFilter>().sharedMesh = sea;
                water.AddComponent<MeshRenderer>();
            }
            else
            {
                water = GameObject.CreatePrimitive(PrimitiveType.Plane);
                water.name = "Sea";
                Destroy(water.GetComponent<Collider>());
                water.transform.localScale = new Vector3(data.Size * 0.4f, 1f, data.Size * 0.4f);
            }

            water.transform.SetParent(transform, false);
            water.transform.position = new Vector3(0f, data.SeaLevel, 0f);
            MeshRenderer renderer = water.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            if (settings.WaterMaterial != null)
            {
                renderer.sharedMaterial = settings.WaterMaterial;
            }

            created.Add(water);

            GameObject inland = new GameObject("InlandWater");
            inland.transform.SetParent(transform, false);
            created.Add(inland);
            AddMeshes(inland.transform, "River", WorldMeshes.Rivers(data), settings.RiverMaterial, false, false);
            AddMeshes(inland.transform, "Lake", WorldMeshes.Lakes(data), settings.LakeMaterial, false, false);
        }

        /// <summary>Het zeevlak, strook voor strook, met de uitsparingen (kelders onder zeeniveau, de binnenkant van het schip).</summary>
        private Mesh SeaMesh(float extent)
        {
            List<float> cuts = new List<float> { -extent, extent };
            foreach (SeaHole hole in data.SeaHoles)
            {
                cuts.Add(hole.Z0);
                cuts.Add(hole.Z1);
            }

            cuts.Sort();
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            void Quad(float z0, float z1, float left0, float right0, float left1, float right1)
            {
                int n = vertices.Count;
                vertices.Add(new Vector3(left0, 0f, z0));
                vertices.Add(new Vector3(left1, 0f, z1));
                vertices.Add(new Vector3(right1, 0f, z1));
                vertices.Add(new Vector3(right0, 0f, z0));
                triangles.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }

            List<Vector4> spans = new List<Vector4>();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float z0 = cuts[i];
                float z1 = cuts[i + 1];
                if (z1 - z0 < 0.0005f)
                {
                    continue;
                }

                spans.Clear();
                foreach (SeaHole hole in data.SeaHoles)
                {
                    if (hole.Z0 > z0 + 0.0004f || hole.Z1 < z1 - 0.0004f)
                    {
                        continue;
                    }

                    float a = (z0 - hole.Z0) / (hole.Z1 - hole.Z0);
                    float b = (z1 - hole.Z0) / (hole.Z1 - hole.Z0);
                    spans.Add(new Vector4(Mathf.Lerp(hole.Left0, hole.Left1, a), Mathf.Lerp(hole.Right0, hole.Right1, a), Mathf.Lerp(hole.Left0, hole.Left1, b), Mathf.Lerp(hole.Right0, hole.Right1, b)));
                }

                spans.Sort((p, q) => p.x.CompareTo(q.x));
                float from0 = -extent;
                float from1 = -extent;
                foreach (Vector4 span in spans)
                {
                    Quad(z0, z1, from0, span.x, from1, span.z);
                    from0 = span.y;
                    from1 = span.w;
                }

                Quad(z0, z1, from0, extent, from1, extent);
            }

            Vector3[] normals = new Vector3[vertices.Count];
            Vector4[] tangents = new Vector4[vertices.Count];
            Vector2[] uvs = new Vector2[vertices.Count];
            for (int i = 0; i < normals.Length; i++)
            {
                normals[i] = Vector3.up;
                tangents[i] = new Vector4(-1f, 0f, 0f, -1f);
                uvs[i] = new Vector2(0.5f - vertices[i].x / (extent * 2f), 0.5f - vertices[i].z / (extent * 2f)); // zoals het standaardvlak
            }

            Mesh mesh = new Mesh { name = "Sea" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uvs;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void CreateBridges()
        {
            WorldMeshes.Bridges(data, out List<Mesh> concrete, out List<Mesh> wood);
            if (concrete.Count == 0 && wood.Count == 0)
            {
                return;
            }

            GameObject parent = new GameObject("Bridges");
            parent.transform.SetParent(transform, false);
            created.Add(parent);
            AddMeshes(parent.transform, "ConcreteBridge", concrete, settings.BridgeConcreteMaterial, true, true);
            AddMeshes(parent.transform, "WoodenBridge", wood, settings.BridgeWoodMaterial, true, true);
        }

        private void AddMeshes(Transform parent, string name, List<Mesh> meshes, Material material, bool shadows, bool collider)
        {
            foreach (Mesh mesh in meshes)
            {
                roadMeshes.Add(mesh);
                if (material == null)
                {
                    continue;
                }

                GameObject piece = new GameObject(name);
                piece.transform.SetParent(parent, false);
                piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = piece.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (collider)
                {
                    piece.AddComponent<MeshCollider>().sharedMesh = mesh;
                    SurfaceMaterial surface = piece.AddComponent<SurfaceMaterial>();
                    surface.Surface = name == "WoodenBridge" ? SurfaceType.Wood : SurfaceType.Concrete;
                }
            }
        }

        private void CreateBounds()
        {
            GameObject bounds = new GameObject("WorldBounds");
            bounds.transform.SetParent(transform, false);
            float half = data.Size * 0.5f;
            float height = data.MaxHeight * 2f;
            Wall(bounds.transform, new Vector3(0f, height * 0.5f, half + 0.5f), new Vector3(data.Size + 2f, height, 1f));
            Wall(bounds.transform, new Vector3(0f, height * 0.5f, -half - 0.5f), new Vector3(data.Size + 2f, height, 1f));
            Wall(bounds.transform, new Vector3(half + 0.5f, height * 0.5f, 0f), new Vector3(1f, height, data.Size + 2f));
            Wall(bounds.transform, new Vector3(-half - 0.5f, height * 0.5f, 0f), new Vector3(1f, height, data.Size + 2f));
            created.Add(bounds);
        }

        private static void Wall(Transform parent, Vector3 position, Vector3 size)
        {
            GameObject wall = new GameObject("Wall");
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = position;
            wall.AddComponent<BoxCollider>().size = size;
        }

        public float HeightAt(float x, float z)
        {
            return data != null ? WorldGenerator.SampleHeight(data, x, z) : 0f;
        }

        public SurfaceType SurfaceAt(Vector3 position)
        {
            if (data == null)
            {
                return SurfaceType.Default;
            }

            int resolution = data.AlphaResolution;
            int x = Mathf.Clamp((int)((position.x / data.Size + 0.5f) * resolution), 0, resolution - 1);
            int z = Mathf.Clamp((int)((position.z / data.Size + 0.5f) * resolution), 0, resolution - 1);
            int best = 0;
            float bestWeight = -1f;
            for (int layer = 0; layer < data.Alphas.GetLength(2); layer++)
            {
                float weight = data.Alphas[z, x, layer];
                if (weight > bestWeight)
                {
                    bestWeight = weight;
                    best = layer;
                }
            }

            return best < settings.LayerSurfaces.Length ? settings.LayerSurfaces[best] : SurfaceType.Default;
        }

        public Pose FindSpawn()
        {
            System.Random random = new System.Random();
            float range = data.Size * 0.45f;
            for (int attempt = 0; attempt < 600; attempt++)
            {
                float x = (float)(random.NextDouble() * 2.0 - 1.0) * range;
                float z = (float)(random.NextDouble() * 2.0 - 1.0) * range;
                float height = WorldGenerator.SampleHeight(data, x, z);
                float above = height - data.SeaLevel;
                if (above < 1.2f || above > 9f || WorldGenerator.SampleSlope(data, x, z) > 14f)
                {
                    continue;
                }

                float yaw = Mathf.Atan2(-x, -z) * Mathf.Rad2Deg;
                return new Pose(new Vector3(x, height + 0.2f, z), Quaternion.Euler(0f, yaw, 0f));
            }

            return new Pose(new Vector3(0f, WorldGenerator.SampleHeight(data, 0f, 0f) + 2f, 0f), Quaternion.identity);
        }

        public List<LootSpawnPoint> CreateLoot(Transform parent)
        {
            List<LootSpawnPoint> points = new List<LootSpawnPoint>();
            if (data == null || settings.Loot == null)
            {
                return points;
            }

            System.Random random = new System.Random(data.Seed ^ 0x5EED);
            float range = data.Size * 0.47f;
            foreach (WorldLootSpot spot in settings.Loot)
            {
                if (spot == null || spot.Table == null)
                {
                    continue;
                }

                for (int i = 0; i < spot.Count; i++)
                {
                    for (int attempt = 0; attempt < 80; attempt++)
                    {
                        float x = (float)(random.NextDouble() * 2.0 - 1.0) * range;
                        float z = (float)(random.NextDouble() * 2.0 - 1.0) * range;
                        float height = WorldGenerator.SampleHeight(data, x, z);
                        if (height - data.SeaLevel < 3f || WorldGenerator.SampleSlope(data, x, z) > 20f)
                        {
                            continue;
                        }

                        if (spot.ForestOnly && generator.ForestMask(x, z) < 0.5f)
                        {
                            continue;
                        }

                        GameObject pointObject = new GameObject("Loot_" + spot.Name + "_" + (i + 1));
                        pointObject.transform.SetParent(parent, false);
                        pointObject.transform.position = new Vector3(x, height + 0.3f, z);
                        pointObject.transform.rotation = Quaternion.Euler(0f, (float)(random.NextDouble() * 360.0), 0f);
                        LootSpawnPoint point = pointObject.AddComponent<LootSpawnPoint>();
                        point.Table = spot.Table;
                        point.Crate = spot.Crate;
                        point.CrateRolls = spot.Rolls;
                        point.RespawnSeconds = spot.RespawnSeconds;
                        points.Add(point);
                        break;
                    }
                }
            }

            AddWreckLoot(parent, points);
            AddPoiLoot(parent, points);
            return points;
        }

        // Loot in de POIs: op de plekken die de indeling aangeeft, uit de tabel met dezelfde naam.
        private void AddPoiLoot(Transform parent, List<LootSpawnPoint> points)
        {
            if (data.Pois == null)
            {
                return;
            }

            Dictionary<string, WorldLootSpot> spots = new Dictionary<string, WorldLootSpot>();
            foreach (WorldLootSpot spot in settings.Loot)
            {
                if (spot != null && spot.Table != null && !string.IsNullOrEmpty(spot.Name))
                {
                    spots[spot.Name] = spot;
                }
            }

            int count = 0;
            foreach (WorldPoi poi in data.Pois)
            {
                foreach (PoiLoot loot in poi.Loot)
                {
                    if (!spots.TryGetValue(loot.Spot, out WorldLootSpot spot))
                    {
                        continue;
                    }

                    GameObject pointObject = new GameObject("Loot_POI_" + poi.Name + "_" + (++count));
                    pointObject.transform.SetParent(parent, false);
                    pointObject.transform.SetPositionAndRotation(loot.Position, Quaternion.Euler(0f, loot.Yaw, 0f));
                    LootSpawnPoint point = pointObject.AddComponent<LootSpawnPoint>();
                    point.Table = spot.Table;
                    point.Crate = spot.Crate;
                    point.CrateRolls = spot.Rolls;
                    point.RespawnSeconds = spot.RespawnSeconds;
                    points.Add(point);
                }
            }
        }

        // Pickup wrecks carry a crate in the bed, filled from the civilian table.
        private void AddWreckLoot(Transform parent, List<LootSpawnPoint> points)
        {
            WorldLootSpot civilian = null;
            foreach (WorldLootSpot spot in settings.Loot)
            {
                if (spot != null && spot.Table != null && spot.Crate && (civilian == null || spot.Name == "Huis"))
                {
                    civilian = spot;
                }
            }

            if (civilian == null)
            {
                return;
            }

            for (int i = 0; i < wreckLoot.Count; i++)
            {
                Transform bed = wreckLoot[i];
                if (bed == null)
                {
                    continue;
                }

                GameObject pointObject = new GameObject("Loot_Wreck_" + (i + 1));
                pointObject.transform.SetParent(parent, false);
                pointObject.transform.SetPositionAndRotation(bed.position, bed.rotation);
                LootSpawnPoint point = pointObject.AddComponent<LootSpawnPoint>();
                point.Table = civilian.Table;
                point.Crate = true;
                point.CrateRolls = Mathf.Max(2, civilian.Rolls - 1);
                point.RespawnSeconds = civilian.RespawnSeconds;
                points.Add(point);
            }
        }
    }
}
