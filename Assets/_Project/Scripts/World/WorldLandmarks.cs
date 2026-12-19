using System.Collections.Generic;
using UnityEngine;

namespace Sweep.WorldGen
{
    public enum WorldLandmarkKind
    {
        Region,
        Peak,
        Lake,
        River,
        Place
    }

    public struct WorldLandmark
    {
        public string Name;
        public Vector3 Position;
        public WorldLandmarkKind Kind;
    }

    /// <summary>
    /// Names the natural features of a generated island for the map: the snowy region, the highest
    /// peaks, the lakes and the main rivers. Seeded, so every client gets the same names.
    /// </summary>
    public static class WorldLandmarks
    {
        private static readonly string[] PeakNames =
        {
            "Mount Harrow", "Greyspire", "Ravenstone", "Wolf Ridge", "Bleak Fell", "Hollow Crown", "Ironback", "Sentinel Peak"
        };

        private static readonly string[] RiverNames = { "Alder River", "Stonewash", "Cold Creek", "Willow Run", "Black Brook" };
        private static readonly string[] SnowNames = { "The Frostlands", "Whitefell", "Northreach" };

        public static List<WorldLandmark> Generate(WorldData data, System.Func<float, float, float> snowMask)
        {
            List<WorldLandmark> landmarks = new List<WorldLandmark>();
            System.Random random = new System.Random(data.Seed * 7919 + 17);
            float half = data.Size * 0.5f;

            AddSnowRegion(data, snowMask, half, random, landmarks);
            AddPeaks(data, half, random, landmarks);

            if (data.Lakes != null)
            {
                foreach (WorldLake lake in data.Lakes)
                {
                    Vector2 center = (lake.Min + lake.Max) * 0.5f;
                    landmarks.Add(new WorldLandmark { Name = lake.Name, Position = new Vector3(center.x, lake.Level, center.y), Kind = WorldLandmarkKind.Lake });
                }
            }

            if (data.Rivers != null)
            {
                List<string> names = Shuffled(RiverNames, random);
                int used = 0;
                foreach (WorldRiver river in data.Rivers)
                {
                    if (!river.Main || river.Points.Count < 40 || used >= names.Count)
                    {
                        continue;
                    }

                    // Label a stretch that isn't inside a lake, around the middle of the river.
                    int index = river.Points.Count / 2;
                    for (int step = 0; step < river.Points.Count / 2; step++)
                    {
                        int candidate = river.Points.Count / 2 + (step % 2 == 0 ? step / 2 : -(step / 2 + 1));
                        if (candidate >= 0 && candidate < river.Points.Count && !river.InLake[candidate])
                        {
                            index = candidate;
                            break;
                        }
                    }

                    landmarks.Add(new WorldLandmark { Name = names[used++], Position = river.Points[index], Kind = WorldLandmarkKind.River });
                }
            }

            return landmarks;
        }

        private static void AddSnowRegion(WorldData data, System.Func<float, float, float> snowMask, float half, System.Random random, List<WorldLandmark> landmarks)
        {
            Vector2 sum = Vector2.zero;
            int count = 0;
            for (float z = -half; z < half; z += 50f)
            {
                for (float x = -half; x < half; x += 50f)
                {
                    if (snowMask(x, z) > 0.85f && WorldGenerator.SampleHeight(data, x, z) > data.SeaLevel + 3f)
                    {
                        sum += new Vector2(x, z);
                        count++;
                    }
                }
            }

            if (count < 60)
            {
                return;
            }

            Vector2 center = sum / count;
            landmarks.Add(new WorldLandmark
            {
                Name = SnowNames[random.Next(SnowNames.Length)],
                Position = new Vector3(center.x, WorldGenerator.SampleHeight(data, center.x, center.y), center.y),
                Kind = WorldLandmarkKind.Region
            });
        }

        private static void AddPeaks(WorldData data, float half, System.Random random, List<WorldLandmark> landmarks)
        {
            const float step = 16f;
            const float minProminence = 90f;
            List<Vector3> candidates = new List<Vector3>();
            for (float z = -half + 100f; z < half - 100f; z += step)
            {
                for (float x = -half + 100f; x < half - 100f; x += step)
                {
                    float h = WorldGenerator.SampleHeight(data, x, z);
                    if (h < data.SeaLevel + minProminence)
                    {
                        continue;
                    }

                    // Local maximum in a 5x5 window of the sampling grid.
                    bool top = true;
                    for (int dz = -2; dz <= 2 && top; dz++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            if ((dx != 0 || dz != 0) && WorldGenerator.SampleHeight(data, x + dx * step, z + dz * step) > h)
                            {
                                top = false;
                                break;
                            }
                        }
                    }

                    if (top)
                    {
                        candidates.Add(new Vector3(x, h, z));
                    }
                }
            }

            candidates.Sort((a, b) => b.y.CompareTo(a.y));
            List<string> names = Shuffled(PeakNames, random);
            List<Vector3> chosen = new List<Vector3>();
            foreach (Vector3 candidate in candidates)
            {
                if (chosen.Count >= 4)
                {
                    break;
                }

                bool far = true;
                foreach (Vector3 other in chosen)
                {
                    if (new Vector2(other.x - candidate.x, other.z - candidate.z).sqrMagnitude < 700f * 700f)
                    {
                        far = false;
                        break;
                    }
                }

                if (far)
                {
                    chosen.Add(candidate);
                    landmarks.Add(new WorldLandmark { Name = names[chosen.Count - 1], Position = candidate, Kind = WorldLandmarkKind.Peak });
                }
            }
        }

        private static List<string> Shuffled(string[] source, System.Random random)
        {
            List<string> list = new List<string>(source);
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }

            return list;
        }
    }
}
