using System;
using System.Collections.Generic;
using Sweep.Items;
using Sweep.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.WorldGen
{
    public enum WorldLayer
    {
        Grass = 0,
        DryGrass = 1,
        ForestFloor = 2,
        Dirt = 3,
        Sand = 4,
        Rock = 5,
        Moss = 6,
        Snow = 7
    }

    [Serializable]
    public sealed class WorldTree
    {
        public GameObject Prefab;
        public float Weight = 1f;
        public float MinScale = 0.85f;
        public float MaxScale = 1.2f;
        public bool Conifer; // spruces: dominate the snowy north and the mountains
    }

    [Serializable]
    public sealed class WorldRock
    {
        // Prefab normalised by RockBuilder: 1 m wide, pivot at the ground line.
        public GameObject Prefab;
        public bool Mossy;
        public float Weight = 1f;
    }

    [Serializable]
    public sealed class WorldLootSpot
    {
        public string Name;
        public LootTable Table;
        public bool Crate;
        public int Rolls = 4;
        public int Count = 10;
        public float RespawnSeconds = 120f;
        public bool ForestOnly;
    }

    /// <summary>Shape of the land: lowland relief and the mountain ranges. All in metres unless noted.</summary>
    [Serializable]
    public sealed class WorldTerrainSettings
    {
        [Header("Lowland relief")]
        public float LowlandBase = 14f;       // height of the open land above sea level before relief
        public float SwellAmplitude = 36f;    // very broad rises and dips (2 km)
        public float HillAmplitude = 45f;     // rolling hills (~550 m), eroded noise
        public float HillAmplitudeHilly = 70f; // extra in hilly regions
        public float KnollAmplitude = 10f;    // small ridged knolls (~250 m) in hilly regions
        public float ValleyDepth = 26f;       // long winding valley creases
        public float MinLowland = 6f;         // soft floor above sea for inland ground

        [Header("Mountain ranges")]
        public int RangeSegments = 40;
        public float NorthRangeLength = 1900f;
        public float NorthRangeHeight = 200f;
        public float SecondRangeLength = 1500f;
        public float SecondRangeHeight = 150f;
        public float RangeWidth = 300f;       // half width of the main massif (plus up to RangeWidthVariation)
        public float RangeWidthVariation = 260f;
        public float FoothillWidth = 1.9f;    // foothills reach this many times the range width
        public float FoothillHeight = 40f;
        public float ErosionDetail = 34f;     // eroded noise (gullies, shoulders) on the massif
    }

    /// <summary>Ground cover: how grass is spread over the land. Densities are instances per detail cell.</summary>
    [Serializable]
    public sealed class WorldGrassSettings
    {
        public float LushDensity = 22f;        // full meadow
        public float DryDensity = 4.5f;        // dry grass tufts on dry ground
        public float ForestFloorDensity = 1.6f;
        public int MaxPerCell = 24;
        public float MeadowScale = 46f;        // organic patches of thick and thin grass (m)
        public float SparseFactor = 0.3f;      // density in the thin parts of the patch pattern
        public float ClumpScale = 6f;          // tussocks inside a patch (m)
        public float BareScale = 28f;          // bare spots where only the terrain texture shows (m)
        public float BareAmount = 0.12f;       // share of the land that is bare
        public float DryPatchScale = 70f;      // patches of dry grass in green meadows (m)
        public float DryPatchShare = 0.35f;
        public float RoadClearance = 0.4f;     // no grass this close to a road edge (m)
        public float RoadFade = 2.6f;          // then thickens over this distance (m)
        public float WaterBoost = 0.35f;       // lusher near rivers and lakes
        public float SlopeFadeStart = 22f;     // degrees
        public float SlopeFadeRange = 10f;
        [Header("Rendering")]
        public int PatchResolution = 32;       // detail cells per render patch; smaller patches = no big squares of grass popping in
        public float CardWidthMin = 0.34f;     // grass card size (m)
        public float CardWidthMax = 0.55f;
        public float CardHeightMin = 0.42f;
        public float CardHeightMax = 0.7f;
    }

    /// <summary>How forests are composed: dense stands, open woodland, edges, groves and the treeline.</summary>
    [Serializable]
    public sealed class WorldForestSettings
    {
        public float CoreDensity = 0.84f;      // chance of a tree per spacing cell deep in a forest
        public float EdgeDensity = 0.4f;       // at the forest edge (plus clustering)
        public float WoodlandScale = 900f;     // regions of open woodland instead of closed forest (m)
        public float WoodlandShare = 0.3f;
        public float WoodlandDensity = 0.42f;  // relative density of open woodland
        public float ClusterScale = 22f;       // trees bunch together at edges and in woodland (m)
        public float GroveScale = 70f;         // small groves out in the open (m)
        public float GroveDensity = 0.3f;
        public float LoneTreeDensity = 0.006f;
        public float StandScale = 260f;        // birch / spruce stands instead of salt-and-pepper mixing (m)
        public float YoungEdgeScale = 0.72f;   // edge trees are younger and smaller
        public float TreelineStart = 115f;     // metres above sea where trees start to thin out
        public float TreelineEnd = 165f;
        public float MaxSlope = 32f;
        public float RoadClearance = 3.5f;
        [Header("Deadwood")]
        public float FallenTreeSpacing = 16f;  // one candidate per cell of this size (m)
        public float FallenTreeChance = 0.07f; // chance per cell deep in a forest
        public float FallenTreeLength = 16f;   // trunk length of the dead tree prefab at scale 1 (m)
        public float FallenTreeLift = 0.2f;    // trunk centre above the ground (m)
    }

    /// <summary>How rocks sit in the land: buried depth and outcrops around big rocks.</summary>
    [Serializable]
    public sealed class WorldRockSettings
    {
        public float BuryFraction = 0.12f;     // part of the rock size below ground
        public float SlopeBury = 0.25f;        // extra burying per unit of slope (tan)
        public float FormationMinSize = 2.4f;  // rocks at least this big get smaller rocks around them
        public float FormationChance = 0.6f;
        public int FormationMaxExtra = 4;
        public float MountainSlope = 20f;      // on mountains, slopes steeper than this get big rocks
        public float MountainRockChance = 0.16f;
    }

    /// <summary>Gathering: tree chopping, stone and ore nodes, hand gathering and regrowth.</summary>
    [Serializable]
    public sealed class WorldGatherSettings
    {
        [Header("Bereik")]
        public float Range = 2.6f;
        public float ServerTolerance = 1.5f;

        [Header("Met de hand")]
        public float HandPower = 5f;
        public float HandWoodEfficiency = 1f;
        public float HandStoneEfficiency = 0.5f;
        public float HandYield = 0.5f;
        public float HandInterval = 0.8f;

        [Header("Bomen")]
        public float TreeHealth = 150f;       // at tree scale 1; scales with tree size
        public float WoodPerDamage = 1.5f;
        public float FellBonus = 0.25f;       // share of the tree's total wood added when it falls
        public float TrunkSearchRadius = 1.4f;
        public float TrunkRadius = 0.32f;     // at tree scale 1, for aiming at trunks
        public float TrunkHeight = 6f;
        public float TreeRegrowMinutes = 40f;
        public float FallSeconds = 3.2f;

        [Header("Steen- en ertsrotsen")]
        public float NodeSpacing = 30f;
        public float StoneNodeChance = 0.07f;
        public float StoneNodeFieldChance = 0.12f;
        public float OreNodeChance = 0.35f;    // scaled by the mountain mask
        public float OreMinMountain = 0.25f;
        public float NodeSizeMin = 1.3f;
        public float NodeSizeMax = 1.9f;
        public float NodeMaxSlope = 30f;
        public float StoneNodeHealth = 300f;
        public float OreNodeHealth = 360f;
        public float StonePerDamage = 1.2f;
        public float OrePerDamage = 0.6f;
        public float StoneFromOre = 0.5f;     // ore rocks also give some stone per hit
        public float NodeRespawnMinutes = 25f;
        public Color OreTint = new Color(0.9f, 0.55f, 0.36f);
        public Color StoneTint = new Color(1.18f, 1.17f, 1.2f); // paler than decorative rocks

        [Header("Teruggroeien")]
        public float RespawnClearRadius = 30f; // nothing grows back while a player is this close
        public float SaveIntervalSeconds = 30f;
    }

    public sealed class WorldSettings : ScriptableObject
    {
        public const string ResourcePath = "Sweep/WorldSettings";

        public float Size = 4000f;
        public int HeightmapResolution = 2049;
        public int AlphamapResolution = 1024;
        public int DetailResolution = 2048;
        public float MaxHeight = 320f;
        public float SeaLevel = 24f;
        public WorldTerrainSettings Terrain = new WorldTerrainSettings();

        public TerrainLayer[] Layers = new TerrainLayer[8];
        public SurfaceType[] LayerSurfaces =
        {
            SurfaceType.Grass, SurfaceType.Grass, SurfaceType.Grass, SurfaceType.Dirt, SurfaceType.Sand, SurfaceType.Gravel, SurfaceType.Grass, SurfaceType.Snow
        };

        public Material TerrainMaterial;
        public Material WaterMaterial;
        public Material RiverMaterial;
        public Material LakeMaterial;
        public Material BridgeConcreteMaterial;
        public Material BridgeWoodMaterial;

        public List<WorldTree> Trees = new List<WorldTree>();
        public float ForestSpacing = 7f;
        public WorldForestSettings Forest = new WorldForestSettings();
        public float TreeDistance = 900f;
        // Every client draws trees (as billboards far away) up to this distance, whatever its graphics settings.
        public float TreeVisibleDistance = 1500f;

        public Material RoadMaterial;
        public float RoadTileLength = 14f;

        public List<WorldRock> Rocks = new List<WorldRock>();
        public float RockSpacing = 9f;
        public float RockCullHeight = 0.012f;
        public WorldRockSettings RockShape = new WorldRockSettings();
        public List<GameObject> DeadwoodPrefabs = new List<GameObject>();
        public WorldGatherSettings Gather = new WorldGatherSettings();

        public List<GameObject> SignPrefabs = new List<GameObject>();
        public float SignYawOffset;
        public List<GameObject> WreckPrefabs = new List<GameObject>();
        public List<GameObject> BushPrefabs = new List<GameObject>();
        public GameObject PolePrefab;
        public Material WireMaterial;

        public GameObject GroundPlant;
        public GameObject ShorePlant;
        public Texture2D GrassTexture;
        public Texture2D DryGrassTexture;
        public Texture2D FlowerTexture;
        public float DetailDistance = 80f;
        public WorldGrassSettings Grass = new WorldGrassSettings();

        [Header("Atmosphere")]
        public Material SkyMaterial;
        public VolumeProfile PostProcess;
        public Color SunColor = new Color(1f, 0.95f, 0.84f);
        public float SunIntensity = 1.5f;
        public Color AmbientSky = new Color(0.55f, 0.66f, 0.86f);
        public Color AmbientEquator = new Color(0.5f, 0.56f, 0.56f);
        public Color AmbientGround = new Color(0.3f, 0.29f, 0.23f);
        public Color FogColor = new Color(0.66f, 0.79f, 0.93f);
        public float FogStart = 120f;
        public float FogEnd = 1550f;

        public List<WorldLootSpot> Loot = new List<WorldLootSpot>();

        [Header("POIs")]
        public PoiKit PoiKit;

        public static WorldSettings Load()
        {
            return Resources.Load<WorldSettings>(ResourcePath);
        }
    }
}
