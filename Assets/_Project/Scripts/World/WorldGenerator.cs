using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Sweep.WorldGen
{
    public sealed class WorldData
    {
        public int Seed;
        public float Size;
        public float MaxHeight;
        public float SeaLevel;
        public int HeightResolution;
        public int AlphaResolution;
        public int DetailResolution;
        public float[,] Heights;
        public float[,,] Alphas;
        public List<TreeInstance> Trees;
        public List<RockSpot> Rocks;
        public List<PropSpot> Props;
        public List<WorldRoad> Roads;
        public List<WorldRiver> Rivers;
        public List<WorldLake> Lakes;
        public List<WorldLandmark> Landmarks;
        public int WaterGrid;
        public float[] WaterLevel;
        public byte[] WaterKind;
        public float[] ShoreLevel;
        public int RoadGrid;
        public float[] RoadEdge;
        public byte[] RoadKind;
        public int[,] GroundDetail;
        public int[,] ShoreDetail;
        public int[,] GrassDetail;
        public int[,] DryGrassDetail;
        public int[,] FlowerDetail;
    }

    public struct RockSpot
    {
        public int Prefab;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Scale;
    }

    public sealed class WorldGenerator
    {
        private const int LayerCount = 8;

        private readonly WorldSettings settings;
        private readonly int seed;
        private readonly float size;
        private readonly float half;
        private readonly float sea;
        private readonly WorldNoise coastNoise;
        private readonly WorldNoise hillNoise;
        private readonly WorldNoise mountainNoise;
        private readonly WorldNoise ridgeNoise;
        private readonly WorldNoise detailNoise;
        private readonly WorldNoise forestNoise;
        private readonly WorldNoise groundNoise;
        private readonly WorldNoise warpNoise;
        private readonly WorldNoise regionNoise;
        private readonly WorldNoise valleyNoise;
        private readonly WorldNoise snowNoise;
        private readonly Vector3[] mountains;

        private WorldData data;

        public WorldGenerator(WorldSettings settings, int seed)
        {
            this.settings = settings;
            this.seed = seed;
            size = settings.Size;
            half = size * 0.5f;
            sea = settings.SeaLevel;
            coastNoise = new WorldNoise(seed * 31 + 1);
            hillNoise = new WorldNoise(seed * 31 + 2);
            mountainNoise = new WorldNoise(seed * 31 + 3);
            ridgeNoise = new WorldNoise(seed * 31 + 4);
            detailNoise = new WorldNoise(seed * 31 + 5);
            forestNoise = new WorldNoise(seed * 31 + 6);
            groundNoise = new WorldNoise(seed * 31 + 7);
            warpNoise = new WorldNoise(seed * 31 + 8);
            regionNoise = new WorldNoise(seed * 31 + 9);
            valleyNoise = new WorldNoise(seed * 31 + 10);
            snowNoise = new WorldNoise(seed * 31 + 11);

            // One or two big mountain massifs; one of them sits in the snowy north.
            System.Random random = new System.Random(seed);
            int count = 2 + random.Next(2);
            mountains = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float angle = i == 0 ? Mathf.PI * (0.35f + (float)random.NextDouble() * 0.3f) : (float)(random.NextDouble() * Mathf.PI * 2.0);
                float distance = (float)(0.18 + random.NextDouble() * 0.26) * half;
                float radius = (float)(380.0 + random.NextDouble() * 260.0);
                mountains[i] = new Vector3(Mathf.Cos(angle) * distance, radius, Mathf.Sin(angle) * distance);
            }
        }

        public WorldData Generate()
        {
            data = new WorldData
            {
                Seed = seed,
                Size = size,
                MaxHeight = settings.MaxHeight,
                SeaLevel = sea,
                HeightResolution = settings.HeightmapResolution,
                AlphaResolution = settings.AlphamapResolution,
                DetailResolution = settings.DetailResolution
            };

            GenerateHeights();
            new WorldWater(data, seed).Generate();
            new WorldRoads(data, seed, ForestMask).Generate();
            GenerateAlphas();
            GenerateTrees();
            GenerateRocks();
            WorldProps.Generate(data, settings, seed, ForestMask, SnowMask);
            GenerateDetails();
            data.Landmarks = WorldLandmarks.Generate(data, SnowMask);
            return data;
        }

        private void GenerateHeights()
        {
            int resolution = data.HeightResolution;
            float[,] heights = new float[resolution, resolution];
            float step = size / (resolution - 1);
            float max = settings.MaxHeight;

            Parallel.For(0, resolution, z =>
            {
                float worldZ = z * step - half;
                for (int x = 0; x < resolution; x++)
                {
                    float worldX = x * step - half;
                    heights[z, x] = Mathf.Clamp(RawHeight(worldX, worldZ), 0f, max - 1f) / max;
                }
            });

            data.Heights = heights;
        }

        // Island shape: 0 in the sea, 1 well inland. Two noise scales give bays and headlands.
        private float LandMask(float x, float z)
        {
            float dx = x / half;
            float dz = z / half;
            float round = Mathf.Sqrt(dx * dx + dz * dz);
            float square = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz));
            float warp = coastNoise.Fbm(x * 0.0006f, z * 0.0006f, 5) - 0.5f;
            float detail = coastNoise.Fbm(x * 0.0025f + 31f, z * 0.0025f - 7f, 3) - 0.5f;
            float r = round * 0.75f + square * 0.25f + warp * 0.9f + detail * 0.22f;
            return 1f - SmoothStep(0.66f, 0.92f, r);
        }

        /// <summary>Regional character of the land: 0 = open countryside, 1 = big hills.</summary>
        public float Hilliness(float x, float z)
        {
            Warp(x, z, out float wx, out float wz);
            return SmoothStep(0.38f, 0.66f, regionNoise.Fbm(wx / 1500f, wz / 1500f, 3));
        }

        /// <summary>0 = temperate, 1 = snow. The north of the island and the high peaks are snowy.</summary>
        public float SnowMask(float x, float z)
        {
            float edge = z / half + (snowNoise.Fbm(x / 900f, z / 900f, 4) - 0.5f) * 0.55f;
            float north = SmoothStep(0.22f, 0.36f, edge);
            return north;
        }

        private void Warp(float x, float z, out float wx, out float wz)
        {
            wx = x + (warpNoise.Fbm(x / 900f, z / 900f, 3) - 0.5f) * 500f;
            wz = z + (warpNoise.Fbm(x / 900f + 77f, z / 900f - 31f, 3) - 0.5f) * 500f;
        }

        // Rolling hills at three scales (amplitude driven by the region), long winding valley creases,
        // and ridged mountain massifs. Rivers carve into this afterwards.
        private float RawHeight(float x, float z)
        {
            float land = LandMask(x, z);
            float inland = SmoothStep(0.35f, 0.9f, land);
            float height = Mathf.Lerp(sea - 26f, sea + 2.5f, SmoothStep(0f, 0.45f, land));
            if (inland <= 0f)
            {
                return height;
            }

            Warp(x, z, out float wx, out float wz);
            float hilly = SmoothStep(0.38f, 0.66f, regionNoise.Fbm(wx / 1500f, wz / 1500f, 3));
            float snow = SnowMask(x, z);
            hilly = Mathf.Max(hilly, snow * 0.7f);

            float big = hillNoise.Fbm(wx / 1100f, wz / 1100f, 4);
            float medium = hillNoise.Fbm(wx / 320f + 400f, wz / 320f - 90f, 4);
            float small = detailNoise.Fbm(wx / 95f, wz / 95f, 3);
            float tiny = detailNoise.Fbm(x / 28f + 50f, z / 28f, 2);
            float rolling = (big - 0.3f) * (30f + 70f * hilly)
                + (medium - 0.5f) * (10f + 26f * hilly)
                + (small - 0.5f) * (3f + 6f * hilly)
                + (tiny - 0.5f) * 1.2f;

            float crease = 1f - Mathf.Abs(valleyNoise.Perlin(wx / 1200f, wz / 1200f) * 2f - 1f);
            rolling -= Mathf.Pow(SmoothStep(0.55f, 1f, crease), 1.5f) * (14f + 22f * hilly);
            // Soft floor instead of a hard clamp, so valley floors stay gently shaped.
            float soft = -8f + Mathf.Log(1f + Mathf.Exp((rolling + 8f) / 5f)) * 5f;

            float mountain = MountainMask(wx, wz, x, z);
            float peaks = Mathf.Pow(mountain, 1.3f)
                * (0.5f * hillNoise.Fbm(wx / 420f + 200f, wz / 420f + 200f, 4) + 0.5f * Mathf.Pow(ridgeNoise.Ridged(wx / 600f, wz / 600f, 5), 1.1f))
                * (190f + snow * 40f);

            return height + inland * (soft + 14f + peaks);
        }

        private float MountainMask(float wx, float wz, float x, float z)
        {
            float mask = SmoothStep(0.62f, 0.76f, mountainNoise.Fbm(wx / 1400f, wz / 1400f, 3));
            foreach (Vector3 mountain in mountains)
            {
                float distance = Vector2.Distance(new Vector2(wx, wz), new Vector2(mountain.x, mountain.z));
                mask = Mathf.Max(mask, 1f - SmoothStep(mountain.y * 0.15f, mountain.y * 1.1f, distance));
            }

            return mask;
        }

        public float MountainMask(float x, float z)
        {
            Warp(x, z, out float wx, out float wz);
            return MountainMask(wx, wz, x, z);
        }

        public float ForestMask(float x, float z)
        {
            float forest = SmoothStep(0.47f, 0.6f, forestNoise.Fbm(x / 420f, z / 420f, 4));
            return forest * (1f - SmoothStep(0.3f, 0.8f, MountainMask(x, z)) * 0.3f);
        }

        private void GenerateAlphas()
        {
            int resolution = data.AlphaResolution;
            float[,,] alphas = new float[resolution, resolution, LayerCount];
            float step = size / resolution;

            Parallel.For(0, resolution, z =>
            {
                float worldZ = (z + 0.5f) * step - half;
                float[] weights = new float[LayerCount];
                for (int x = 0; x < resolution; x++)
                {
                    float worldX = (x + 0.5f) * step - half;
                    Weights(worldX, worldZ, weights);
                    for (int layer = 0; layer < LayerCount; layer++)
                    {
                        alphas[z, x, layer] = weights[layer];
                    }
                }
            });

            data.Alphas = alphas;
        }

        private void Weights(float x, float z, float[] weights)
        {
            float height = HeightAt(x, z);
            float above = height - sea;
            float slope = SlopeAt(x, z);
            float variation = groundNoise.Fbm(x / 35f, z / 35f, 3) - 0.5f;

            float sand = 1f - SmoothStep(1.8f, 3.8f, above + variation * 1.5f);
            float rock = Mathf.Max(SmoothStep(34f, 44f, slope + variation * 8f), SmoothStep(170f, 210f, above + variation * 30f) * SmoothStep(20f, 30f, slope));
            float forest = ForestMask(x, z);
            float dirt = SmoothStep(0.67f, 0.76f, groundNoise.Fbm(x / 60f + 40f, z / 60f + 40f, 3));
            float dry = Mathf.Clamp01(SmoothStep(0.55f, 0.7f, groundNoise.Fbm(x / 220f - 70f, z / 220f - 70f, 3)) + SmoothStep(80f, 140f, above) * 0.4f + SmoothStep(26f, 36f, slope) * 0.4f);
            float leaves = SmoothStep(0.56f, 0.68f, groundNoise.Fbm(x / 70f + 120f, z / 70f - 60f, 3)) * SmoothStep(0.6f, 0.95f, forest);

            // River banks and lake shores: mud and sand just above the water line.
            float bank = WorldWater.BankWeight(data, x, z, height, variation * 1.2f);
            if (bank > 0f)
            {
                // Mostly mud and pebbles; a little sand only where the noise says so.
                sand = Mathf.Max(sand, bank * Mathf.Clamp01(0.15f + variation * 0.9f));
                rock = Mathf.Max(rock, bank * Mathf.Clamp01(0.25f - variation * 0.8f));
                dirt = Mathf.Max(dirt, bank);
            }

            float land = (1f - sand) * (1f - rock);
            float open = land * (1f - forest) * (1f - dirt);

            weights[(int)WorldLayer.Sand] = sand;
            weights[(int)WorldLayer.Rock] = rock * (1f - sand);
            weights[(int)WorldLayer.ForestFloor] = land * forest * leaves * (1f - dirt * 0.5f);
            weights[(int)WorldLayer.Moss] = land * forest * (1f - leaves) * (1f - dirt * 0.5f);
            weights[(int)WorldLayer.Dirt] = land * dirt * (0.6f + 0.4f * forest);
            weights[(int)WorldLayer.DryGrass] = open * dry;
            weights[(int)WorldLayer.Grass] = open * (1f - dry);

            // Snowy north: snow covers everything but steep rock; it thins out towards its edge.
            float snow = Mathf.Clamp01(SnowMask(x, z) + SmoothStep(150f, 190f, above + variation * 25f)) * (1f - sand);
            snow *= 1f - rock * SmoothStep(30f, 45f, slope);
            snow = SmoothStep(0.15f, 0.75f, snow + variation * 0.4f);
            for (int i = 0; i < LayerCount - 1; i++)
            {
                weights[i] *= 1f - snow;
            }

            weights[(int)WorldLayer.Snow] = snow;

            float roadEdge = WorldRoads.EdgeDistance(data, x, z, out bool paved);
            if (roadEdge < 8f)
            {
                float road = paved
                    ? 1f - SmoothStep(0.5f, 3.5f, roadEdge + variation * 2f)
                    : 1f - SmoothStep(-0.6f, 1.4f, roadEdge + variation * 1.4f);
                for (int i = 0; i < LayerCount; i++)
                {
                    weights[i] *= 1f - road;
                }

                weights[(int)WorldLayer.Dirt] += road;
            }

            float total = 0f;
            for (int i = 0; i < LayerCount; i++)
            {
                total += weights[i];
            }

            if (total <= 0.0001f)
            {
                weights[(int)WorldLayer.Grass] = 1f;
                return;
            }

            for (int i = 0; i < LayerCount; i++)
            {
                weights[i] /= total;
            }
        }

        private void GenerateTrees()
        {
            List<TreeInstance> trees = new List<TreeInstance>();
            data.Trees = trees;
            if (settings.Trees == null || settings.Trees.Count == 0)
            {
                return;
            }

            float spacing = Mathf.Max(3f, settings.ForestSpacing);
            int cells = Mathf.FloorToInt(size / spacing);
            for (int iz = 0; iz < cells; iz++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    float x = (ix + 0.15f + WorldNoise.Hash01(ix, iz, seed + 11) * 0.7f) * spacing - half;
                    float z = (iz + 0.15f + WorldNoise.Hash01(ix, iz, seed + 12) * 0.7f) * spacing - half;
                    float height = HeightAt(x, z);
                    float above = height - sea;
                    if (above < 3.5f || above > 170f || SlopeAt(x, z) > 32f)
                    {
                        continue;
                    }

                    if (WorldRoads.EdgeDistance(data, x, z) < 3.5f)
                    {
                        continue;
                    }

                    float shoreLevel = WorldWater.ShoreAt(data, x, z);
                    if (shoreLevel > float.MinValue && height < shoreLevel + 1.2f)
                    {
                        continue;
                    }

                    float forest = ForestMask(x, z);
                    float groves = SmoothStep(0.64f, 0.74f, detailNoise.Fbm(x / 70f + 900f, z / 70f - 300f, 3));
                    float density = forest * 0.82f + (1f - forest) * (0.006f + groves * 0.3f);
                    density *= 1f - SmoothStep(110f, 160f, above);
                    // Biome: birches in the temperate south, spruces in the snowy north and up the mountains,
                    // mixed forest in between (clumped by noise so it isn't salt-and-pepper).
                    float cold = Mathf.Clamp01(SmoothStep(0.15f, 0.7f, SnowMask(x, z)) + SmoothStep(60f, 120f, above) * 0.6f
                        + (SmoothStep(0.5f, 0.75f, detailNoise.Fbm(x / 260f - 500f, z / 260f + 700f, 3)) - 0.15f) * 0.5f);
                    if (WorldNoise.Hash01(ix, iz, seed + 13) >= density)
                    {
                        continue;
                    }

                    float biomeWeight = 0f;
                    for (int i = 0; i < settings.Trees.Count; i++)
                    {
                        biomeWeight += settings.Trees[i].Weight * (settings.Trees[i].Conifer ? cold + 0.02f : 1.02f - cold);
                    }

                    float pick = WorldNoise.Hash01(ix, iz, seed + 14) * biomeWeight;
                    int prototype = 0;
                    for (int i = 0; i < settings.Trees.Count; i++)
                    {
                        pick -= settings.Trees[i].Weight * (settings.Trees[i].Conifer ? cold + 0.02f : 1.02f - cold);
                        if (pick <= 0f)
                        {
                            prototype = i;
                            break;
                        }
                    }

                    WorldTree definition = settings.Trees[prototype];
                    float scale = Mathf.Lerp(definition.MinScale, definition.MaxScale, WorldNoise.Hash01(ix, iz, seed + 15));
                    trees.Add(new TreeInstance
                    {
                        position = new Vector3(x / size + 0.5f, height / settings.MaxHeight, z / size + 0.5f),
                        prototypeIndex = prototype,
                        widthScale = scale,
                        heightScale = scale,
                        rotation = WorldNoise.Hash01(ix, iz, seed + 16) * Mathf.PI * 2f,
                        color = Color.white,
                        lightmapColor = Color.white
                    });
                }
            }
        }

        // Rust-style rocks: outcrops on steep slopes and mountains, boulders on the coast,
        // scattered stones and small rock fields in meadows, mossy rocks in the forest.
        private void GenerateRocks()
        {
            List<RockSpot> rocks = new List<RockSpot>();
            data.Rocks = rocks;
            if (settings.Rocks == null || settings.Rocks.Count == 0)
            {
                return;
            }

            float spacing = Mathf.Max(4f, settings.RockSpacing);
            int cells = Mathf.FloorToInt(size / spacing);
            for (int iz = 0; iz < cells; iz++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    float x = (ix + 0.1f + WorldNoise.Hash01(ix, iz, seed + 41) * 0.8f) * spacing - half;
                    float z = (iz + 0.1f + WorldNoise.Hash01(ix, iz, seed + 42) * 0.8f) * spacing - half;
                    float height = HeightAt(x, z);
                    float above = height - sea;
                    if (above < 0.2f)
                    {
                        continue;
                    }

                    float slope = SlopeAt(x, z);
                    float forest = ForestMask(x, z);
                    float field = SmoothStep(0.66f, 0.78f, detailNoise.Fbm(x / 55f - 410f, z / 55f + 770f, 3));
                    float chance;
                    float minSize;
                    float maxSize;
                    if (slope > 30f)
                    {
                        chance = 0.22f + SmoothStep(30f, 45f, slope) * 0.25f;
                        minSize = 2.5f;
                        maxSize = 7.5f;
                    }
                    else if (above < 3.5f)
                    {
                        chance = 0.05f + field * 0.25f;
                        minSize = 1f;
                        maxSize = 3.5f;
                    }
                    else if (above > 140f)
                    {
                        chance = 0.07f + field * 0.2f;
                        minSize = 1.2f;
                        maxSize = 5f;
                    }
                    else
                    {
                        chance = 0.006f + field * 0.11f + SmoothStep(14f, 30f, slope) * 0.05f;
                        minSize = 0.5f;
                        maxSize = 2.4f;
                        if (forest > 0.5f)
                        {
                            chance *= 0.8f;
                        }
                    }

                    if (WorldNoise.Hash01(ix, iz, seed + 43) >= chance)
                    {
                        continue;
                    }

                    bool mossy = forest > 0.45f || (above > 3.5f && slope < 30f && WorldNoise.Hash01(ix, iz, seed + 44) < 0.25f);
                    int prefab = PickRock(mossy, WorldNoise.Hash01(ix, iz, seed + 45));
                    float t = WorldNoise.Hash01(ix, iz, seed + 46);
                    float scale = Mathf.Lerp(minSize, maxSize, t * t);
                    if (WorldRoads.EdgeDistance(data, x, z) < 1.5f + scale * 0.6f || WorldWater.InWater(data, x, z, 0.3f))
                    {
                        continue;
                    }

                    float yaw = WorldNoise.Hash01(ix, iz, seed + 47) * 360f;
                    float tiltX = (WorldNoise.Hash01(ix, iz, seed + 48) - 0.5f) * 16f;
                    float tiltZ = (WorldNoise.Hash01(ix, iz, seed + 49) - 0.5f) * 16f;
                    rocks.Add(new RockSpot
                    {
                        Prefab = prefab,
                        Position = new Vector3(x, height, z),
                        Rotation = Quaternion.Euler(tiltX, yaw, tiltZ),
                        Scale = scale
                    });
                }
            }
        }

        private int PickRock(bool mossy, float roll)
        {
            float total = 0f;
            for (int i = 0; i < settings.Rocks.Count; i++)
            {
                if (settings.Rocks[i].Mossy == mossy)
                {
                    total += settings.Rocks[i].Weight;
                }
            }

            if (total <= 0f)
            {
                return Mathf.Min(settings.Rocks.Count - 1, Mathf.FloorToInt(roll * settings.Rocks.Count));
            }

            float pick = roll * total;
            int last = 0;
            for (int i = 0; i < settings.Rocks.Count; i++)
            {
                if (settings.Rocks[i].Mossy != mossy)
                {
                    continue;
                }

                last = i;
                pick -= settings.Rocks[i].Weight;
                if (pick <= 0f)
                {
                    return i;
                }
            }

            return last;
        }

        private void GenerateDetails()
        {
            int resolution = data.DetailResolution;
            int[,] ground = new int[resolution, resolution];
            int[,] shore = new int[resolution, resolution];
            int[,] grass = new int[resolution, resolution];
            int[,] dryGrass = new int[resolution, resolution];
            int[,] flowers = new int[resolution, resolution];
            int alphaResolution = data.AlphaResolution;
            float[,,] alphas = data.Alphas;
            float step = size / resolution;

            Parallel.For(0, resolution, z =>
            {
                float worldZ = (z + 0.5f) * step - half;
                for (int x = 0; x < resolution; x++)
                {
                    float worldX = (x + 0.5f) * step - half;
                    float above = HeightAt(worldX, worldZ) - sea;
                    float roll = WorldNoise.Hash01(x, z, seed + 21);

                    float slope = SlopeAt(worldX, worldZ);
                    float shoreLevel = WorldWater.ShoreAt(data, worldX, worldZ);
                    if (shoreLevel > float.MinValue)
                    {
                        float overWater = above + sea - shoreLevel;
                        if (overWater < 0.05f)
                        {
                            continue; // under water
                        }

                        if (overWater < 0.7f && slope < 25f)
                        {
                            float reeds = detailNoise.Fbm(worldX / 25f + 300f, worldZ / 25f, 2);
                            shore[z, x] = reeds > 0.5f && roll < 0.35f ? 1 : 0;
                            continue;
                        }
                    }

                    if (above > -0.5f && above < 0.8f && slope < 20f)
                    {
                        float patch = detailNoise.Fbm(worldX / 40f + 300f, worldZ / 40f, 2);
                        shore[z, x] = patch > 0.6f && roll < 0.25f ? 1 : 0;
                        continue;
                    }

                    if (above < 2.5f || slope > 32f)
                    {
                        continue;
                    }

                    if (WorldRoads.EdgeDistance(data, worldX, worldZ) < 0.4f)
                    {
                        continue;
                    }

                    int ax = Mathf.Min(alphaResolution - 1, x * alphaResolution / resolution);
                    int az = Mathf.Min(alphaResolution - 1, z * alphaResolution / resolution);
                    float lush = alphas[az, ax, (int)WorldLayer.Grass];
                    float dry = alphas[az, ax, (int)WorldLayer.DryGrass];
                    float floor = alphas[az, ax, (int)WorldLayer.ForestFloor];
                    float moss = alphas[az, ax, (int)WorldLayer.Moss];
                    float sand = alphas[az, ax, (int)WorldLayer.Sand] + alphas[az, ax, (int)WorldLayer.Snow];
                    float steep = (1f - Mathf.Clamp01((slope - 22f) / 10f)) * (1f - Mathf.Clamp01(sand * 1.6f));
                    float vary = 0.55f + WorldNoise.Hash01(x, z, seed + 22) * 0.9f;

                    grass[z, x] = Mathf.Clamp(Mathf.RoundToInt((lush * 20f + moss * 9f + floor * 1.6f + dry * 3.5f) * vary * steep), 0, 24);
                    dryGrass[z, x] = Mathf.Clamp(Mathf.RoundToInt((dry * 4.5f + lush * 0.3f) * vary * steep), 0, 6);

                    float flowerPatch = detailNoise.Fbm(worldX / 22f + 500f, worldZ / 22f - 200f, 3);
                    if (lush > 0.5f && flowerPatch > 0.64f && roll < 0.45f)
                    {
                        flowers[z, x] = roll < 0.12f ? 2 : 1;
                    }

                    if (roll < floor * 0.03f)
                    {
                        ground[z, x] = 1;
                    }
                }
            });

            data.GroundDetail = ground;
            data.ShoreDetail = shore;
            data.GrassDetail = grass;
            data.DryGrassDetail = dryGrass;
            data.FlowerDetail = flowers;
        }

        public float HeightAt(float x, float z)
        {
            return SampleHeight(data, x, z);
        }

        public float SlopeAt(float x, float z)
        {
            return SampleSlope(data, x, z);
        }

        public static float SampleHeight(WorldData world, float x, float z)
        {
            int resolution = world.HeightResolution;
            float fx = Mathf.Clamp((x / world.Size + 0.5f) * (resolution - 1), 0f, resolution - 1.001f);
            float fz = Mathf.Clamp((z / world.Size + 0.5f) * (resolution - 1), 0f, resolution - 1.001f);
            int ix = (int)fx;
            int iz = (int)fz;
            float tx = fx - ix;
            float tz = fz - iz;
            float[,] h = world.Heights;
            float a = Mathf.Lerp(h[iz, ix], h[iz, ix + 1], tx);
            float b = Mathf.Lerp(h[iz + 1, ix], h[iz + 1, ix + 1], tx);
            return Mathf.Lerp(a, b, tz) * world.MaxHeight;
        }

        public static float SampleSlope(WorldData world, float x, float z)
        {
            float step = world.Size / (world.HeightResolution - 1);
            float dx = SampleHeight(world, x + step, z) - SampleHeight(world, x - step, z);
            float dz = SampleHeight(world, x, z + step) - SampleHeight(world, x, z - step);
            float gradient = Mathf.Sqrt(dx * dx + dz * dz) / (2f * step);
            return Mathf.Atan(gradient) * Mathf.Rad2Deg;
        }

        private static float SmoothStep(float edge0, float edge1, float value)
        {
            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
