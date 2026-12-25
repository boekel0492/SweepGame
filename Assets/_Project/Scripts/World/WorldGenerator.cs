using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>A strip of open sea surface to leave out: from Z0 to Z1, with its left and right edge at both ends.</summary>
    public struct SeaHole
    {
        public float Z0;
        public float Z1;
        public float Left0;
        public float Right0;
        public float Left1;
        public float Right1;
    }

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
        public List<RockSpot> Deadwood; // fallen dead trees; Prefab indexes WorldSettings.DeadwoodPrefabs
        public List<NodeSpot> Nodes;    // stone and metal ore rocks that can be mined; index = node id
        public List<PropSpot> Props;
        public List<WorldRoad> Roads;
        public List<WorldRiver> Rivers;
        public List<WorldLake> Lakes;
        public List<WorldLandmark> Landmarks;
        public List<WorldPoi> Pois;
        public List<Rect> TerrainHoles; // openings in the terrain (x, z in world metres): cellars and stairs under POIs
        public HarbourSite Harbour;     // where Blackwater lies (null when there is no suitable coast)
        public List<SeaHole> SeaHoles;  // where the sea surface is left out: cellars below sea level and the inside of a ship
        public List<Rect> Basements;    // where a floor lies below the terrain (x, z in world metres)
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

    public enum NodeKind : byte
    {
        Stone = 0,
        Ore = 1
    }

    public struct NodeSpot
    {
        public NodeKind Kind;
        public int Prefab; // WorldSettings.Rocks index (never a mossy one)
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
        private readonly WorldNoise erosionNoise;
        private readonly WorldTerrainSettings shape;

        // Mountain ranges follow meandering spines. Their cross-section (massif + foothills) is baked into coarse
        // grids over the warped domain once, so height, forest and snow masks can sample it cheaply.
        private const int RangeGrid = 513;
        private readonly List<float[]> rangeProfiles = new List<float[]>();
        private readonly List<float[]> rangeFoothills = new List<float[]>();
        private readonly List<float> rangeHeights = new List<float>();
        private float rangeMin;
        private float rangeStep;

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
            erosionNoise = new WorldNoise(seed * 31 + 12);
            shape = settings.Terrain ?? new WorldTerrainSettings();
            BuildRanges();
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
            WorldPois.Generate(data, seed, ForestMask);
            GenerateAlphas();
            GenerateTrees();
            GenerateRocks();
            GenerateDeadwood();
            GenerateNodes();
            WorldProps.Generate(data, settings, seed, ForestMask, SnowMask);
            GenerateDetails();
            data.Landmarks = WorldLandmarks.Generate(data, SnowMask);
            if (data.Pois != null)
            {
                foreach (WorldPoi poi in data.Pois)
                {
                    data.Landmarks.Add(new WorldLandmark { Name = poi.Name, Position = poi.Center, Kind = WorldLandmarkKind.Place });
                }
            }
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
            return SmoothStep(0.3f, 0.7f, regionNoise.Fbm(wx / 1400f, wz / 1400f, 3));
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

        // Lowland: broad swells, eroded rolling hills, knolls and winding valley creases, so open land is never flat.
        // Mountains: ranges along meandering spines (massif with peaks, saddles and spur ridges, eroded flanks,
        // foothills). Rivers carve into this afterwards.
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
            float hilly = SmoothStep(0.3f, 0.7f, regionNoise.Fbm(wx / 1400f, wz / 1400f, 3));
            float swell = (hillNoise.Fbm(wx / 2000f, wz / 2000f, 3) - 0.5f) * shape.SwellAmplitude;
            float hills = hillNoise.Eroded(wx / 560f + 400f, wz / 560f - 90f, 5, 0.8f) * (shape.HillAmplitude + shape.HillAmplitudeHilly * hilly);
            float knolls = (hillNoise.Ridged(wx / 260f + 40f, wz / 260f, 3) - 0.3f) * (3f + shape.KnollAmplitude * hilly);
            float small = (detailNoise.Fbm(wx / 90f, wz / 90f, 3) - 0.5f) * (2f + 4f * hilly);
            float micro = (detailNoise.Fbm(x / 20f + 50f, z / 20f, 2) - 0.5f) * 0.9f;
            float crease = 1f - Mathf.Abs(valleyNoise.Perlin(wx / 1100f, wz / 1100f) * 2f - 1f);
            float valley = Mathf.Pow(SmoothStep(0.62f, 1f, crease), 1.4f) * shape.ValleyDepth * (0.4f + 0.6f * hilly);
            float low = shape.LowlandBase + swell + hills + knolls + small + micro - valley;
            // Soft floor: valley bottoms flatten gently instead of dipping below the sea.
            float floor = shape.MinLowland;
            low = floor + Mathf.Log(1f + Mathf.Exp(Mathf.Min(30f, (low - floor) / 3f))) * 3f;

            return height + inland * (low + RangeHeight(wx, wz));
        }

        private float RangeHeight(float wx, float wz)
        {
            float best = 0f;
            for (int i = 0; i < rangeProfiles.Count; i++)
            {
                float profile = SampleRange(rangeProfiles[i], wx, wz);
                float foot = SampleRange(rangeFoothills[i], wx, wz);
                if (profile <= 0f && foot <= 0f)
                {
                    continue;
                }

                float h = foot * ridgeNoise.Ridged(wx / 420f, wz / 420f, 4) * shape.FoothillHeight;
                if (profile > 0f)
                {
                    float amplitude = rangeHeights[i] * (0.5f + 0.8f * mountainNoise.Fbm(wx / 650f + 9f, wz / 650f, 3));
                    float spurs = ridgeNoise.Ridged(wx / 300f, wz / 300f, 5);
                    float eroded = erosionNoise.Eroded(wx / 300f + 7f, wz / 300f, 6, 1.6f);
                    h += Mathf.Pow(profile, 1.6f) * amplitude * (0.55f + 0.6f * spurs) + profile * eroded * shape.ErosionDetail;
                }

                best = Mathf.Max(best, h);
            }

            return best;
        }

        // Spines: one range across the snowy north, a second one somewhere in the south half.
        private void BuildRanges()
        {
            System.Random random = new System.Random(seed * 7 + 3);
            float margin = 500f;
            rangeMin = -half - margin;
            rangeStep = (size + margin * 2f) / (RangeGrid - 1);

            Vector2 northStart = new Vector2(-900f + (float)random.NextDouble() * 400f, 900f + (float)random.NextDouble() * 300f);
            float northAngle = ((float)random.NextDouble() - 0.5f) * 0.6f;
            AddRange(Spine(random, northStart, northAngle, shape.NorthRangeLength * (0.9f + (float)random.NextDouble() * 0.25f)), shape.NorthRangeHeight);

            float a = Mathf.PI * (1.15f + (float)random.NextDouble() * 0.7f);
            Vector2 centre = new Vector2(Mathf.Cos(a) * 700f, -300f + Mathf.Sin(a) * 500f);
            float direction = a + 1.57f + ((float)random.NextDouble() - 0.5f) * 0.8f;
            Vector2 start = centre - new Vector2(Mathf.Cos(direction), Mathf.Sin(direction)) * 650f;
            AddRange(Spine(random, start, direction, shape.SecondRangeLength * (0.9f + (float)random.NextDouble() * 0.25f)), shape.SecondRangeHeight);
        }

        private List<Vector2> Spine(System.Random random, Vector2 start, float angle, float length)
        {
            int segments = Mathf.Max(4, shape.RangeSegments);
            List<Vector2> points = new List<Vector2> { start };
            for (int i = 0; i < segments; i++)
            {
                angle += ((float)random.NextDouble() - 0.5f) * 0.35f;
                points.Add(points[points.Count - 1] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (length / segments));
            }

            return points;
        }

        private void AddRange(List<Vector2> spine, float height)
        {
            float[] cumulative = new float[spine.Count];
            for (int i = 1; i < spine.Count; i++)
            {
                cumulative[i] = cumulative[i - 1] + Vector2.Distance(spine[i - 1], spine[i]);
            }

            float total = cumulative[spine.Count - 1];
            float[] profiles = new float[RangeGrid * RangeGrid];
            float[] foothills = new float[RangeGrid * RangeGrid];
            Parallel.For(0, RangeGrid, gz =>
            {
                float pz = rangeMin + gz * rangeStep;
                for (int gx = 0; gx < RangeGrid; gx++)
                {
                    float px = rangeMin + gx * rangeStep;
                    float best = float.MaxValue;
                    float along = 0f;
                    for (int i = 0; i < spine.Count - 1; i++)
                    {
                        Vector2 a = spine[i];
                        Vector2 d = spine[i + 1] - a;
                        float t = Mathf.Clamp01(((px - a.x) * d.x + (pz - a.y) * d.y) / d.sqrMagnitude);
                        float ex = px - (a.x + d.x * t);
                        float ez = pz - (a.y + d.y * t);
                        float distance = ex * ex + ez * ez;
                        if (distance < best)
                        {
                            best = distance;
                            along = cumulative[i] + t * d.magnitude;
                        }
                    }

                    best = Mathf.Sqrt(best);
                    float ends = SmoothStep(0f, 350f, along) * SmoothStep(0f, 350f, total - along);
                    float width = shape.RangeWidth + shape.RangeWidthVariation * mountainNoise.Fbm(along / 700f, 3.3f, 2);
                    float profile = Mathf.Clamp01(1f - best / width);
                    profile = profile * profile * (3f - 2f * profile);
                    float foot = Mathf.Clamp01(1f - best / (width * shape.FoothillWidth));
                    profiles[gz * RangeGrid + gx] = profile * ends;
                    foothills[gz * RangeGrid + gx] = foot * foot * ends;
                }
            });

            rangeProfiles.Add(profiles);
            rangeFoothills.Add(foothills);
            rangeHeights.Add(height);
        }

        private float SampleRange(float[] grid, float wx, float wz)
        {
            float fx = Mathf.Clamp((wx - rangeMin) / rangeStep, 0f, RangeGrid - 1.001f);
            float fz = Mathf.Clamp((wz - rangeMin) / rangeStep, 0f, RangeGrid - 1.001f);
            int ix = (int)fx;
            int iz = (int)fz;
            float tx = fx - ix;
            float tz = fz - iz;
            int i0 = iz * RangeGrid + ix;
            float a = grid[i0] + (grid[i0 + 1] - grid[i0]) * tx;
            float b = grid[i0 + RangeGrid] + (grid[i0 + RangeGrid + 1] - grid[i0 + RangeGrid]) * tx;
            return a + (b - a) * tz;
        }

        /// <summary>0 = not in a mountain range, 1 = on the main massif.</summary>
        public float MountainMask(float x, float z)
        {
            Warp(x, z, out float wx, out float wz);
            float best = 0f;
            foreach (float[] grid in rangeProfiles)
            {
                best = Mathf.Max(best, SampleRange(grid, wx, wz));
            }

            return best;
        }

        public float ForestMask(float x, float z)
        {
            float forest = SmoothStep(0.47f, 0.6f, forestNoise.Fbm(x / 420f, z / 420f, 4));
            return Mathf.Max(forest * (1f - SmoothStep(0.3f, 0.8f, MountainMask(x, z)) * 0.3f), WorldHarbour.Wild(data, x, z));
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
            float wild = WorldHarbour.Rocky(data, x, z);
            float shoreRock = sand * wild; // the coast around Blackwater is rock and gravel instead of a beach
            sand *= 1f - wild;
            // Mountains expose rock sooner; high ground is rock on anything but gentle slopes. Below steep rock,
            // a band of scree (dirt/gravel) separates it from the grass.
            float mountain = MountainMask(x, z);
            float rockSlope = Mathf.Lerp(36f, 29f, mountain);
            float rock = Mathf.Max(SmoothStep(rockSlope, rockSlope + 9f, slope + variation * 8f), SmoothStep(150f, 200f, above + variation * 30f) * SmoothStep(18f, 28f, slope));
            rock = Mathf.Max(rock, shoreRock * Mathf.Clamp01(0.6f + variation * 1.8f));
            float scree = SmoothStep(rockSlope - 10f, rockSlope - 2f, slope + variation * 6f) * (1f - rock) * Mathf.Max(mountain, SmoothStep(60f, 120f, above));
            float forest = ForestMask(x, z);
            float dirt = Mathf.Max(SmoothStep(0.67f, 0.76f, groundNoise.Fbm(x / 60f + 40f, z / 60f + 40f, 3)), scree * 0.85f);
            dirt = Mathf.Max(dirt, shoreRock * 0.7f);
            float dry = Mathf.Clamp01(SmoothStep(0.55f, 0.7f, groundNoise.Fbm(x / 220f - 70f, z / 220f - 70f, 3)) + SmoothStep(70f, 130f, above) * 0.5f + SmoothStep(22f, 34f, slope) * 0.45f);
            float leaves = SmoothStep(0.56f, 0.68f, groundNoise.Fbm(x / 70f + 120f, z / 70f - 60f, 3)) * SmoothStep(0.6f, 0.95f, forest);

            // Dark needle floor instead of bright moss under the forest around Blackwater.
            leaves = Mathf.Max(leaves, WorldHarbour.Wild(data, x, z) * Mathf.Clamp01(0.75f + variation * 1.4f));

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
            // Snow: the cold north, plus everything high enough; it slides off steep faces (exposed rock stays dark).
            float snow = Mathf.Clamp01(SnowMask(x, z) + SmoothStep(140f, 185f, above + variation * 25f)) * (1f - sand);
            snow *= 1f - SmoothStep(34f, 46f, slope + variation * 6f) * 0.9f;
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
            WorldForestSettings f = settings.Forest ?? new WorldForestSettings();
            int cells = Mathf.FloorToInt(size / spacing);
            for (int iz = 0; iz < cells; iz++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    float x = (ix + 0.15f + WorldNoise.Hash01(ix, iz, seed + 11) * 0.7f) * spacing - half;
                    float z = (iz + 0.15f + WorldNoise.Hash01(ix, iz, seed + 12) * 0.7f) * spacing - half;
                    float height = HeightAt(x, z);
                    float above = height - sea;
                    float wild = WorldHarbour.Wild(data, x, z);
                    if (above < (wild > 0.2f ? 1.7f : 3.5f) || above > f.TreelineEnd + 10f || SlopeAt(x, z) > f.MaxSlope)
                    {
                        continue;
                    }

                    if (WorldRoads.EdgeDistance(data, x, z) < f.RoadClearance)
                    {
                        continue;
                    }

                    float shoreLevel = WorldWater.ShoreAt(data, x, z);
                    if (shoreLevel > float.MinValue && height < shoreLevel + 1.2f)
                    {
                        continue;
                    }

                    // Forest structure: a closed core, a ragged edge of younger trees in clumps,
                    // regions of open woodland, small groves and the odd lone tree in the open.
                    float forest = ForestMask(x, z);
                    float core = SmoothStep(0.55f, 0.9f, forest);
                    float cluster = SmoothStep(0.42f, 0.62f, detailNoise.Fbm(x / f.ClusterScale + 410f, z / f.ClusterScale - 170f, 3));
                    float woodland = SmoothStep(f.WoodlandShare - 0.06f, f.WoodlandShare + 0.06f, 1f - regionNoise.Fbm(x / f.WoodlandScale + 77f, z / f.WoodlandScale - 41f, 3) - 0.2f);
                    float closed = core * f.CoreDensity + (forest - core * forest) * (f.EdgeDensity + 0.5f * cluster);
                    float open = closed * Mathf.Lerp(1f, f.WoodlandDensity * (0.4f + 1.2f * cluster), woodland);
                    float groves = SmoothStep(0.64f, 0.74f, detailNoise.Fbm(x / f.GroveScale + 900f, z / f.GroveScale - 300f, 3));
                    float density = Mathf.Lerp((1f - forest) * (f.LoneTreeDensity + groves * f.GroveDensity), open, forest);
                    density *= 1f - SmoothStep(f.TreelineStart, f.TreelineEnd, above);
                    // Biome: birches in the temperate south, spruces in the snowy north and up the mountains,
                    // mixed forest in between (in stands, so it isn't salt-and-pepper).
                    float cold = Mathf.Clamp01(SmoothStep(0.15f, 0.7f, SnowMask(x, z)) + SmoothStep(60f, 120f, above) * 0.6f
                        + SmoothStep(0.3f, 0.7f, MountainMask(x, z)) * 0.35f
                        + (SmoothStep(0.5f, 0.75f, detailNoise.Fbm(x / f.StandScale - 500f, z / f.StandScale + 700f, 3)) - 0.15f) * 0.5f);
                    // Around Blackwater: dark, dense spruce forest.
                    // with open spots and stands of different age, so it doesn't read as one even wall.
                    float stand = 0f;
                    if (wild > 0.05f)
                    {
                        stand = Mathf.PerlinNoise(x * 0.031f + 31f, z * 0.031f + 87f);
                        float open2 = SmoothStep(0.3f, 0.42f, Mathf.PerlinNoise(x * 0.045f + 211f, z * 0.045f + 19f));
                        density = Mathf.Max(density * (1f - wild), wild * (0.68f + 0.27f * cluster) * Mathf.Lerp(0.3f, 1f, open2));
                        cold = Mathf.Max(cold, wild * 0.93f);
                    }

                    if (wild > 0.3f)
                    {
                        AddSapling(trees, ix, iz, x, z, spacing, wild);
                    }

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
                    // Younger, smaller trees along edges, in open woodland and near the treeline.
                    float young = Mathf.Max(forest * (1f - core), woodland * forest * 0.6f, SmoothStep(f.TreelineStart - 20f, f.TreelineEnd, above));
                    scale *= Mathf.Lerp(1f, f.YoungEdgeScale + 0.3f * WorldNoise.Hash01(ix, iz, seed + 17), young);
                    float girth = 1f;
                    if (wild > 0.05f)
                    {
                        float age = Mathf.Clamp01(stand * 0.75f + (WorldNoise.Hash01(ix, iz, seed + 18) - 0.35f) * 0.75f);
                        scale = Mathf.Lerp(scale, Mathf.Lerp(definition.MinScale * 0.45f, definition.MaxScale * 1.18f, age), wild);
                        girth = Mathf.Lerp(1f, Mathf.Lerp(1f, 1.45f, WorldNoise.Hash01(ix, iz, seed + 19)), wild);
                    }

                    trees.Add(new TreeInstance
                    {
                        position = new Vector3(x / size + 0.5f, height / settings.MaxHeight, z / size + 0.5f),
                        prototypeIndex = prototype,
                        widthScale = scale * girth,
                        heightScale = scale,
                        rotation = WorldNoise.Hash01(ix, iz, seed + 16) * Mathf.PI * 2f,
                        color = Color.white,
                        lightmapColor = Color.white
                    });
                }
            }
        }

        // Undergrowth around Blackwater: a young spruce between the big trees, so you can't look straight through the trunks.
        private void AddSapling(List<TreeInstance> trees, int ix, int iz, float x, float z, float spacing, float wild)
        {
            if (WorldNoise.Hash01(ix, iz, seed + 60) >= 0.6f * wild)
            {
                return;
            }

            int prototype = -1;
            for (int i = 0; i < settings.Trees.Count; i++)
            {
                if (settings.Trees[i].Conifer && (prototype < 0 || WorldNoise.Hash01(ix * 5 + i, iz, seed + 61) < 0.4f))
                {
                    prototype = i;
                }
            }

            if (prototype < 0)
            {
                return;
            }

            float angle = WorldNoise.Hash01(ix, iz, seed + 62) * Mathf.PI * 2f;
            float sx = x + Mathf.Cos(angle) * spacing * 0.45f;
            float sz = z + Mathf.Sin(angle) * spacing * 0.45f;
            float height = HeightAt(sx, sz);
            if (Mathf.Abs(sx) >= half || Mathf.Abs(sz) >= half || height - sea < 1.8f || WorldRoads.EdgeDistance(data, sx, sz) < 2.5f || WorldWater.InWater(data, sx, sz, 1f))
            {
                return;
            }

            float scale = settings.Trees[prototype].MinScale * Mathf.Lerp(0.18f, 0.5f, WorldNoise.Hash01(ix, iz, seed + 63));
            trees.Add(new TreeInstance
            {
                position = new Vector3(sx / size + 0.5f, height / settings.MaxHeight, sz / size + 0.5f),
                prototypeIndex = prototype,
                widthScale = scale * 1.5f,
                heightScale = scale,
                rotation = WorldNoise.Hash01(ix, iz, seed + 64) * Mathf.PI * 2f,
                color = Color.white,
                lightmapColor = Color.white
            });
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
            WorldRockSettings rockShape = settings.RockShape ?? new WorldRockSettings();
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
                    else if (slope > rockShape.MountainSlope && MountainMask(x, z) > 0.35f)
                    {
                        // Mountain flanks: big rock bodies breaking through the slope.
                        chance = rockShape.MountainRockChance * SmoothStep(0.35f, 0.7f, MountainMask(x, z));
                        minSize = 3f;
                        maxSize = 9f;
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

                    float wild = WorldHarbour.Wild(data, x, z);
                    if (wild > 0.1f)
                    {
                        chance += wild * (above < 3.5f ? 0.3f : 0.05f);
                        minSize = Mathf.Max(minSize, 1.1f * wild);
                        maxSize = Mathf.Max(maxSize, (above < 3.5f ? 5.5f : 4f) * wild);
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
                        Position = new Vector3(x, height - Bury(scale, slope, rockShape), z),
                        Rotation = Quaternion.Euler(tiltX, yaw, tiltZ),
                        Scale = scale
                    });

                    // Big rocks get company: a few smaller, half-buried rocks around them form an outcrop.
                    if (scale >= rockShape.FormationMinSize && WorldNoise.Hash01(ix, iz, seed + 50) < rockShape.FormationChance)
                    {
                        int satellites = 2 + Mathf.FloorToInt(WorldNoise.Hash01(ix, iz, seed + 51) * (rockShape.FormationMaxExtra - 1));
                        for (int k = 0; k < satellites; k++)
                        {
                            float angle = (WorldNoise.Hash01(ix * 7 + k, iz, seed + 52) + k / (float)satellites) * Mathf.PI * 2f;
                            float radius = scale * (0.55f + 0.7f * WorldNoise.Hash01(ix, iz * 7 + k, seed + 53));
                            float sx = x + Mathf.Cos(angle) * radius;
                            float sz = z + Mathf.Sin(angle) * radius;
                            float sScale = scale * (0.25f + 0.35f * WorldNoise.Hash01(ix + k, iz + k, seed + 54));
                            if (WorldRoads.EdgeDistance(data, sx, sz) < 1.5f + sScale * 0.6f || WorldWater.InWater(data, sx, sz, 0.3f))
                            {
                                continue;
                            }

                            float sSlope = SlopeAt(sx, sz);
                            rocks.Add(new RockSpot
                            {
                                Prefab = PickRock(mossy, WorldNoise.Hash01(ix + k, iz, seed + 55)),
                                Position = new Vector3(sx, HeightAt(sx, sz) - Bury(sScale, sSlope, rockShape), sz),
                                Rotation = Quaternion.Euler(tiltX * 1.5f, yaw + 70f * k, tiltZ * 1.5f),
                                Scale = sScale
                            });
                        }
                    }
                }
            }
        }

        // Rocks sit in the ground, not on it: sink them by part of their size, more on slopes
        // so the downhill side doesn't float.
        private static float Bury(float scale, float slope, WorldRockSettings shape)
        {
            return scale * (shape.BuryFraction + Mathf.Tan(Mathf.Min(slope, 50f) * Mathf.Deg2Rad) * shape.SlopeBury);
        }

        private void GenerateDeadwood()
        {
            List<RockSpot> logs = new List<RockSpot>();
            data.Deadwood = logs;
            WorldForestSettings f = settings.Forest ?? new WorldForestSettings();
            if (settings.DeadwoodPrefabs == null || settings.DeadwoodPrefabs.Count == 0 || f.FallenTreeChance <= 0f)
            {
                return;
            }

            // Standing trees by 4 m cell, so a fallen trunk never cuts through one.
            const float grid = 4f;
            int gridCells = Mathf.CeilToInt(size / grid);
            Dictionary<int, List<Vector2>> standing = new Dictionary<int, List<Vector2>>();
            foreach (TreeInstance tree in data.Trees)
            {
                Vector2 p = new Vector2(tree.position.x * size - half, tree.position.z * size - half);
                int key = Mathf.FloorToInt((p.y + half) / grid) * gridCells + Mathf.FloorToInt((p.x + half) / grid);
                if (!standing.TryGetValue(key, out List<Vector2> list))
                {
                    list = new List<Vector2>();
                    standing[key] = list;
                }

                list.Add(p);
            }

            float spacing = Mathf.Max(6f, f.FallenTreeSpacing);
            int cells = Mathf.FloorToInt(size / spacing);
            for (int iz = 0; iz < cells; iz++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    float x = (ix + 0.2f + WorldNoise.Hash01(ix, iz, seed + 61) * 0.6f) * spacing - half;
                    float z = (iz + 0.2f + WorldNoise.Hash01(ix, iz, seed + 62) * 0.6f) * spacing - half;
                    float forest = ForestMask(x, z);
                    if (forest < 0.5f || WorldNoise.Hash01(ix, iz, seed + 63) >= f.FallenTreeChance * forest)
                    {
                        continue;
                    }

                    float height = HeightAt(x, z);
                    float above = height - sea;
                    if (above < 3f || above > f.TreelineEnd || SlopeAt(x, z) > 24f)
                    {
                        continue;
                    }

                    float scale = Mathf.Lerp(0.7f, 1.05f, WorldNoise.Hash01(ix, iz, seed + 64));
                    float length = f.FallenTreeLength * scale;
                    float yaw = WorldNoise.Hash01(ix, iz, seed + 65) * 360f;
                    Vector2 dir = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
                    bool clear = true;
                    for (float d = 0f; d <= length && clear; d += 2f)
                    {
                        Vector2 p = new Vector2(x, z) + dir * d;
                        if (WorldRoads.EdgeDistance(data, p.x, p.y) < 2f || WorldWater.InWater(data, p.x, p.y, 0.5f))
                        {
                            clear = false;
                            break;
                        }

                        int cx = Mathf.FloorToInt((p.x + half) / grid);
                        int cz = Mathf.FloorToInt((p.y + half) / grid);
                        for (int oz = -1; oz <= 1 && clear; oz++)
                        {
                            for (int ox = -1; ox <= 1 && clear; ox++)
                            {
                                if (standing.TryGetValue((cz + oz) * gridCells + cx + ox, out List<Vector2> near))
                                {
                                    foreach (Vector2 t in near)
                                    {
                                        if ((t - p).sqrMagnitude < 1.6f * 1.6f)
                                        {
                                            clear = false;
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }

                    if (!clear)
                    {
                        continue;
                    }

                    // Lie along the ground: pitch follows the slope between the base and the crown end.
                    Vector2 tip = new Vector2(x, z) + dir * length * 0.8f;
                    float drop = HeightAt(tip.x, tip.y) - height;
                    float pitch = 90f - Mathf.Atan2(drop, length * 0.8f) * Mathf.Rad2Deg;
                    logs.Add(new RockSpot
                    {
                        Prefab = Mathf.Min(settings.DeadwoodPrefabs.Count - 1, Mathf.FloorToInt(WorldNoise.Hash01(ix, iz, seed + 66) * settings.DeadwoodPrefabs.Count)),
                        Position = new Vector3(x, height + f.FallenTreeLift * scale, z),
                        Rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f) * Quaternion.Euler(0f, WorldNoise.Hash01(ix, iz, seed + 67) * 360f, 0f),
                        Scale = scale
                    });
                }
            }
        }

        // Mineable rocks: stone everywhere on open ground, metal ore mostly in the mountains.
        private void GenerateNodes()
        {
            List<NodeSpot> nodes = new List<NodeSpot>();
            data.Nodes = nodes;
            WorldGatherSettings g = settings.Gather ?? new WorldGatherSettings();
            if (settings.Rocks == null || settings.Rocks.Count == 0 || g.NodeSpacing <= 0f)
            {
                return;
            }

            bool anyBare = false;
            foreach (WorldRock rock in settings.Rocks)
            {
                anyBare |= !rock.Mossy && rock.Prefab != null;
            }

            const float grid = 4f;
            int gridCells = Mathf.CeilToInt(size / grid);
            HashSet<int> treeCells = new HashSet<int>();
            foreach (TreeInstance tree in data.Trees)
            {
                treeCells.Add(Mathf.FloorToInt(tree.position.z * size / grid) * gridCells + Mathf.FloorToInt(tree.position.x * size / grid));
            }

            // Keep mineable rocks apart from decorative ones, so players can tell them apart.
            foreach (RockSpot rock in data.Rocks)
            {
                treeCells.Add(Mathf.FloorToInt((rock.Position.z + half) / grid) * gridCells + Mathf.FloorToInt((rock.Position.x + half) / grid));
            }

            float spacing = Mathf.Max(8f, g.NodeSpacing);
            int cells = Mathf.FloorToInt(size / spacing);
            for (int iz = 0; iz < cells; iz++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    float x = (ix + 0.15f + WorldNoise.Hash01(ix, iz, seed + 81) * 0.7f) * spacing - half;
                    float z = (iz + 0.15f + WorldNoise.Hash01(ix, iz, seed + 82) * 0.7f) * spacing - half;
                    float height = HeightAt(x, z);
                    float above = height - sea;
                    float slope = SlopeAt(x, z);
                    if (above < 1.5f || slope > g.NodeMaxSlope)
                    {
                        continue;
                    }

                    float mountain = MountainMask(x, z);
                    float field = SmoothStep(0.62f, 0.78f, detailNoise.Fbm(x / 55f - 410f, z / 55f + 770f, 3));
                    float oreChance = mountain > g.OreMinMountain ? g.OreNodeChance * SmoothStep(g.OreMinMountain, 0.8f, mountain) : 0f;
                    float stoneChance = g.StoneNodeChance + field * g.StoneNodeFieldChance + mountain * g.StoneNodeChance;
                    float roll = WorldNoise.Hash01(ix, iz, seed + 83);
                    NodeKind kind;
                    if (roll < oreChance)
                    {
                        kind = NodeKind.Ore;
                    }
                    else if (roll < oreChance + stoneChance)
                    {
                        kind = NodeKind.Stone;
                    }
                    else
                    {
                        continue;
                    }

                    float scale = Mathf.Lerp(g.NodeSizeMin, g.NodeSizeMax, WorldNoise.Hash01(ix, iz, seed + 84));
                    if (WorldRoads.EdgeDistance(data, x, z) < 2f + scale || WorldWater.InWater(data, x, z, 1f))
                    {
                        continue;
                    }

                    int tx = Mathf.FloorToInt((x + half) / grid);
                    int tz = Mathf.FloorToInt((z + half) / grid);
                    bool blocked = false;
                    for (int oz = -1; oz <= 1 && !blocked; oz++)
                    {
                        for (int ox = -1; ox <= 1 && !blocked; ox++)
                        {
                            blocked = treeCells.Contains((tz + oz) * gridCells + tx + ox);
                        }
                    }

                    if (blocked)
                    {
                        continue;
                    }

                    nodes.Add(new NodeSpot
                    {
                        Kind = kind,
                        Prefab = PickRock(!anyBare, WorldNoise.Hash01(ix, iz, seed + 85)),
                        Position = new Vector3(x, height - scale * 0.18f, z),
                        Rotation = Quaternion.Euler((WorldNoise.Hash01(ix, iz, seed + 86) - 0.5f) * 10f, WorldNoise.Hash01(ix, iz, seed + 87) * 360f, (WorldNoise.Hash01(ix, iz, seed + 88) - 0.5f) * 10f),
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
            WorldGrassSettings grassShape = settings.Grass ?? new WorldGrassSettings();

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

                    float roadEdge = WorldRoads.EdgeDistance(data, worldX, worldZ);
                    if (roadEdge < grassShape.RoadClearance)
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
                    float steep = (1f - Mathf.Clamp01((slope - grassShape.SlopeFadeStart) / grassShape.SlopeFadeRange)) * (1f - Mathf.Clamp01(sand * 1.6f));

                    // Organic cover: broad thick/thin patches, tussocks inside them, a few bare spots,
                    // and grass thinning out towards road edges instead of stopping at a line.
                    float meadow = SmoothStep(0.3f, 0.68f, detailNoise.Fbm(worldX / grassShape.MeadowScale + 120f, worldZ / grassShape.MeadowScale - 80f, 3));
                    float clump = SmoothStep(0.3f, 0.7f, detailNoise.Fbm(worldX / grassShape.ClumpScale - 640f, worldZ / grassShape.ClumpScale + 210f, 2));
                    float bareNoise = detailNoise.Fbm(worldX / grassShape.BareScale + 830f, worldZ / grassShape.BareScale + 55f, 3);
                    float bare = SmoothStep(1f - grassShape.BareAmount - 0.06f, 1f - grassShape.BareAmount + 0.06f, bareNoise + 0.21f);
                    float road = SmoothStep(grassShape.RoadClearance, grassShape.RoadClearance + grassShape.RoadFade, roadEdge);
                    float wet = WorldWater.BankWeight(data, worldX, worldZ, above + sea, 0f);
                    float cover = Mathf.Lerp(grassShape.SparseFactor, 1.15f, meadow) * (0.55f + 0.7f * clump) * (1f - bare) * road;
                    float jitter = 0.85f + WorldNoise.Hash01(x, z, seed + 22) * 0.3f;

                    // Dry patches inside green meadows; near water the ground stays green.
                    float dryPatch = SmoothStep(0.55f, 0.7f, detailNoise.Fbm(worldX / grassShape.DryPatchScale - 290f, worldZ / grassShape.DryPatchScale + 460f, 3)) * grassShape.DryPatchShare;
                    float dryShare = Mathf.Clamp01((dry + lush * dryPatch) * (1f - wet * 0.8f));
                    float green = (lush + moss * 0.45f) * (1f - dryPatch * 0.6f) * (1f + wet * grassShape.WaterBoost);

                    float grassAmount = (green * grassShape.LushDensity + floor * grassShape.ForestFloorDensity + dry * grassShape.DryDensity * 0.8f) * cover * jitter * steep;
                    grass[z, x] = Mathf.Clamp(Mathf.RoundToInt(grassAmount), 0, grassShape.MaxPerCell);
                    dryGrass[z, x] = Mathf.Clamp(Mathf.RoundToInt(dryShare * grassShape.DryDensity * (0.4f + cover) * jitter * steep), 0, Mathf.CeilToInt(grassShape.DryDensity * 1.5f));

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
