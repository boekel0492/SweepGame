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

    public sealed class WorldSettings : ScriptableObject
    {
        public const string ResourcePath = "Sweep/WorldSettings";

        public float Size = 4000f;
        public int HeightmapResolution = 2049;
        public int AlphamapResolution = 1024;
        public int DetailResolution = 2048;
        public float MaxHeight = 320f;
        public float SeaLevel = 24f;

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
        public float TreeDistance = 900f;

        public Material RoadMaterial;
        public float RoadTileLength = 14f;

        public List<WorldRock> Rocks = new List<WorldRock>();
        public float RockSpacing = 9f;
        public float RockCullHeight = 0.012f;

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

        public static WorldSettings Load()
        {
            return Resources.Load<WorldSettings>(ResourcePath);
        }
    }
}
