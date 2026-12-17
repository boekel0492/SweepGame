using System.Collections.Generic;
using UnityEngine;

namespace Sweep.WorldGen
{
    public enum PropKind : byte
    {
        Sign,
        Wreck,
        Pole
    }

    public struct PropSpot
    {
        public PropKind Kind;
        public int Prefab;
        public Vector3 Position;
        public Quaternion Rotation;
        public int Link; // poles: index of the previous pole the wires run to, or -1
    }

    /// <summary>
    /// Seeded roadside dressing in the Rust/DayZ style: warning signs before sharp bends, speed and stop
    /// signs, rusted pickup wrecks along the roads (sometimes a small pile-up) and bushes at forest edges,
    /// along the roads and scattered over the meadows. Bushes become terrain tree instances.
    /// </summary>
    public static class WorldProps
    {
        // Indices into WorldSettings.SignPrefabs (same order as PropBuilder.SignNames).
        private const int SharpLeft = 0;
        private const int SharpRight = 1;
        private const int ChevronLeft = 2;
        private const int ChevronRight = 3;
        private const int SlightLeft = 4;
        private const int SlightRight = 5;
        private const int Speed55 = 6;
        private const int Speed40 = 7;
        private const int Hill = 8;
        private const int Stop = 9;
        private const int Crossroad = 10;
        private const int Yield = 11;

        public static void Generate(WorldData data, WorldSettings settings, int seed, System.Func<float, float, float> forestMask, System.Func<float, float, float> snowMask)
        {
            data.Props = new List<PropSpot>();
            System.Random random = new System.Random(seed ^ 0x51A7);
            if (data.Roads != null)
            {
                for (int r = 0; r < data.Roads.Count; r++)
                {
                    WorldRoad road = data.Roads[r];
                    if (road.Points.Count < 12)
                    {
                        continue;
                    }

                    if (road.Paved && Has(settings.SignPrefabs))
                    {
                        AddSigns(data, settings, road, random);
                    }

                    if (Has(settings.WreckPrefabs))
                    {
                        AddWrecks(data, settings, road, random);
                    }
                }
            }

            if (settings.PolePrefab != null && data.Roads != null)
            {
                foreach (WorldRoad road in data.Roads)
                {
                    if (road.Paved && road.Points.Count > 12)
                    {
                        AddPoles(data, road, random);
                    }
                }

                ClearTreesUnderWires(data, settings);
            }

            if (Has(settings.BushPrefabs))
            {
                AddBushes(data, settings, seed, forestMask, snowMask);
            }
        }

        private static bool Has(List<GameObject> list)
        {
            if (list == null)
            {
                return false;
            }

            foreach (GameObject item in list)
            {
                if (item != null)
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- signs
        private static void AddSigns(WorldData data, WorldSettings settings, WorldRoad road, System.Random random)
        {
            List<Vector3> p = road.Points;
            int n = p.Count;
            const int Span = 8; // 32 m either side
            float lastSign = -1000f;
            float distance = 0f;
            float nextSpeed = 150f + (float)random.NextDouble() * 250f;
            for (int i = Span; i < n - Span; i++)
            {
                distance += Flat(p[i] - p[i - 1]).magnitude;
                Vector3 before = Flat(p[i] - p[i - Span]).normalized;
                Vector3 after = Flat(p[i + Span] - p[i]).normalized;
                float turn = Vector3.SignedAngle(before, after, Vector3.up); // > 0 = right turn going forward
                float absTurn = Mathf.Abs(turn);
                if (absTurn > 28f && distance - lastSign > 130f)
                {
                    bool sharp = absTurn > 45f;
                    // Warn traffic from both sides, ~11 points (44 m) before the bend.
                    int forward = Mathf.Max(1, i - 11);
                    int backward = Mathf.Min(n - 2, i + 11);
                    bool right = turn > 0f;
                    int ahead = sharp ? (right ? SharpRight : SharpLeft) : (right ? SlightRight : SlightLeft);
                    int back = sharp ? (right ? SharpLeft : SharpRight) : (right ? SlightLeft : SlightRight);
                    TrySign(data, settings, road, forward, true, ahead, random);
                    TrySign(data, settings, road, backward, false, back, random);
                    if (sharp && random.NextDouble() < 0.6)
                    {
                        // Chevron on the outside of the bend, facing the traffic heading into it.
                        int outside = right ? ChevronRight : ChevronLeft;
                        TrySign(data, settings, road, i, true, outside, random, right);
                    }

                    lastSign = distance;
                }
                else if (distance > nextSpeed && distance - lastSign > 60f)
                {
                    float rise = p[Mathf.Min(n - 1, i + 15)].y - p[i].y;
                    int sign = Mathf.Abs(rise) > 4.5f ? Hill : (random.NextDouble() < 0.5 ? Speed55 : Speed40);
                    TrySign(data, settings, road, i, random.NextDouble() < 0.5, sign, random);
                    nextSpeed = distance + 350f + (float)random.NextDouble() * 450f;
                    lastSign = distance;
                }
            }

            // Junction ends: stop / yield, sometimes a crossroad warning further back.
            for (int end = 0; end < 2; end++)
            {
                if (random.NextDouble() > 0.7)
                {
                    continue;
                }

                bool forward = end == 1;
                int index = forward ? n - 6 : 5;
                int kind = random.NextDouble() < 0.65 ? Stop : Yield;
                TrySign(data, settings, road, index, forward, kind, random);
                if (random.NextDouble() < 0.4)
                {
                    TrySign(data, settings, road, forward ? n - 30 : 29, forward, Crossroad, random);
                }
            }
        }

        // Places a sign at point index on the right-hand side of the given travel direction,
        // its face towards the traffic that approaches it (or on the left side when leftSide is set).
        private static void TrySign(WorldData data, WorldSettings settings, WorldRoad road, int index, bool forward, int kind, System.Random random, bool leftSide = false)
        {
            if (kind >= settings.SignPrefabs.Count || settings.SignPrefabs[kind] == null)
            {
                return;
            }

            List<Vector3> p = road.Points;
            index = Mathf.Clamp(index, 1, p.Count - 2);
            Vector3 travel = Flat(p[index + 1] - p[index - 1]).normalized;
            if (!forward)
            {
                travel = -travel;
            }

            Vector3 rightSide = new Vector3(travel.z, 0f, -travel.x);
            if (leftSide)
            {
                rightSide = -rightSide;
            }

            float offset = road.Width * 0.5f + 1.4f + (float)random.NextDouble() * 0.6f;
            Vector3 position = p[index] + rightSide * offset;
            if (WorldRoads.EdgeDistance(data, position.x, position.z) < 0.8f || WorldWater.InWater(data, position.x, position.z, 0.6f) || road.OnBridge(index))
            {
                return;
            }

            position.y = WorldGenerator.SampleHeight(data, position.x, position.z) - 0.05f;
            float yaw = Quaternion.LookRotation(-travel).eulerAngles.y + settings.SignYawOffset + (float)(random.NextDouble() - 0.5) * 14f;
            float roll = (float)(random.NextDouble() - 0.5) * 9f;
            float pitch = (float)(random.NextDouble() - 0.5) * 6f;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, roll);
            if (random.NextDouble() < 0.07)
            {
                // Knocked over, lying in the grass.
                rotation = Quaternion.Euler(0f, yaw + (float)random.NextDouble() * 60f, 82f + (float)random.NextDouble() * 6f);
                position.y += 0.08f;
            }

            data.Props.Add(new PropSpot { Kind = PropKind.Sign, Prefab = kind, Position = position, Rotation = rotation, Link = -1 });
        }

        // ---------------------------------------------------------------- wrecks
        private static void AddWrecks(WorldData data, WorldSettings settings, WorldRoad road, System.Random random)
        {
            List<Vector3> p = road.Points;
            float spacing = road.Paved ? 210f : 420f;
            float chance = road.Paved ? 0.45f : 0.3f;
            float distance = 0f;
            float next = spacing * (0.3f + (float)random.NextDouble());
            for (int i = 3; i < p.Count - 3; i++)
            {
                distance += Flat(p[i] - p[i - 1]).magnitude;
                if (distance < next)
                {
                    continue;
                }

                next = distance + spacing * (0.6f + (float)random.NextDouble() * 0.8f);
                if (random.NextDouble() > chance)
                {
                    continue;
                }

                int count = random.NextDouble() < 0.18 ? 2 + random.Next(2) : 1;
                for (int c = 0; c < count; c++)
                {
                    int index = Mathf.Clamp(i + c * (2 + random.Next(2)), 1, p.Count - 2);
                    AddWreck(data, settings, road, index, random);
                }
            }
        }

        private static void AddWreck(WorldData data, WorldSettings settings, WorldRoad road, int index, System.Random random)
        {
            List<Vector3> p = road.Points;
            Vector3 along = Flat(p[index + 1] - p[index - 1]).normalized;
            Vector3 side = new Vector3(along.z, 0f, -along.x) * (random.NextDouble() < 0.5 ? 1f : -1f);
            double roll = random.NextDouble();
            float offset;
            float yaw;
            if (roll < 0.25)
            {
                // Abandoned on the shoulder, half on the road.
                offset = road.Width * 0.5f - 0.6f;
                yaw = (float)(random.NextDouble() - 0.5) * 20f;
            }
            else if (roll < 0.85)
            {
                // Pulled off / slid into the verge.
                offset = road.Width * 0.5f + 2.2f + (float)random.NextDouble() * 3f;
                yaw = (float)(random.NextDouble() - 0.5) * 60f;
            }
            else
            {
                // Crashed sideways.
                offset = road.Width * 0.5f + 1.5f + (float)random.NextDouble() * 2f;
                yaw = 65f + (float)random.NextDouble() * 50f;
            }

            Vector3 centre = p[index] + side * offset;
            if (road.OnBridge(index) || road.OnBridge(index - 1) || road.OnBridge(index + 1) || WorldWater.ShoreAt(data, centre.x, centre.z) > float.MinValue)
            {
                return;
            }

            if (WorldGenerator.SampleSlope(data, centre.x, centre.z) > 20f || WorldGenerator.SampleHeight(data, centre.x, centre.z) - data.SeaLevel < 1.5f)
            {
                return;
            }

            foreach (PropSpot other in data.Props)
            {
                if (other.Kind == PropKind.Wreck && (other.Position - centre).sqrMagnitude < 36f)
                {
                    return;
                }
            }

            float baseYaw = Quaternion.LookRotation(random.NextDouble() < 0.5 ? along : -along).eulerAngles.y;
            Quaternion heading = Quaternion.Euler(0f, baseYaw + yaw, 0f);
            Vector3 forward = heading * Vector3.forward;
            Vector3 right = heading * Vector3.right;
            float front = WorldGenerator.SampleHeight(data, centre.x + forward.x * 2.4f, centre.z + forward.z * 2.4f);
            float rear = WorldGenerator.SampleHeight(data, centre.x - forward.x * 2.4f, centre.z - forward.z * 2.4f);
            float left = WorldGenerator.SampleHeight(data, centre.x - right.x * 1f, centre.z - right.z * 1f);
            float rightH = WorldGenerator.SampleHeight(data, centre.x + right.x * 1f, centre.z + right.z * 1f);
            float pitch = -Mathf.Atan2(front - rear, 4.8f) * Mathf.Rad2Deg;
            float bank = Mathf.Atan2(left - rightH, 2f) * Mathf.Rad2Deg;
            centre.y = Mathf.Min(Mathf.Min(front, rear), Mathf.Min(left, rightH)) + 0.02f;
            int prefab = random.Next(settings.WreckPrefabs.Count);
            if (settings.WreckPrefabs[prefab] == null)
            {
                return;
            }

            data.Props.Add(new PropSpot
            {
                Kind = PropKind.Wreck,
                Prefab = prefab,
                Position = centre,
                Rotation = heading * Quaternion.Euler(pitch, 0f, bank),
                Link = -1
            });
        }

        // ---------------------------------------------------------------- power poles
        // A pole line along one side of every paved road, ~45 m apart, wires sagging between them.
        // A few poles lean badly and have lost their wires.
        private static void AddPoles(WorldData data, WorldRoad road, System.Random random)
        {
            List<Vector3> p = road.Points;
            float sideSign = random.NextDouble() < 0.5 ? 1f : -1f;
            float distance = 0f;
            float next = 10f + (float)random.NextDouble() * 20f;
            int previous = -1;
            for (int i = 1; i < p.Count - 1; i++)
            {
                distance += Flat(p[i] - p[i - 1]).magnitude;
                if (distance < next)
                {
                    continue;
                }

                next = distance + 42f + (float)random.NextDouble() * 6f;
                Vector3 along = Flat(p[i + 1] - p[i - 1]).normalized;
                Vector3 side = new Vector3(along.z, 0f, -along.x) * sideSign;
                Vector3 position = p[i] + side * (road.Width * 0.5f + 4.2f);
                float height = WorldGenerator.SampleHeight(data, position.x, position.z);
                if (WorldWater.InWater(data, position.x, position.z, 1f) || road.OnBridge(i))
                {
                    // Skip this pole but keep the line going: the wires span the river.
                    next = distance + 6f;
                    continue;
                }

                if (height - data.SeaLevel < 1f || WorldGenerator.SampleSlope(data, position.x, position.z) > 28f
                    || WorldRoads.EdgeDistance(data, position.x, position.z) < 2.5f || NearProp(data, position, 3.5f))
                {
                    previous = -1;
                    continue;
                }

                position.y = height - 0.05f;
                bool broken = random.NextDouble() < 0.05;
                float lean = broken ? 9f + (float)random.NextDouble() * 8f : (float)(random.NextDouble() - 0.5) * 4f;
                float yaw = Quaternion.LookRotation(along).eulerAngles.y + (float)(random.NextDouble() - 0.5) * 4f;
                Quaternion rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler((float)(random.NextDouble() - 0.5) * 3f, 0f, lean * (random.NextDouble() < 0.5 ? 1f : -1f));
                int link = previous >= 0 && !broken && (data.Props[previous].Position - position).magnitude < 70f ? previous : -1;
                data.Props.Add(new PropSpot { Kind = PropKind.Pole, Prefab = 0, Position = position, Rotation = rotation, Link = link });
                previous = broken ? -1 : data.Props.Count - 1;
            }
        }

        private static bool NearProp(WorldData data, Vector3 position, float radius)
        {
            foreach (PropSpot other in data.Props)
            {
                if (other.Kind != PropKind.Pole && (other.Position - position).sqrMagnitude < radius * radius * 4f)
                {
                    return true;
                }
            }

            return false;
        }

        // Real trees (not bushes) don't grow through the wires.
        private static void ClearTreesUnderWires(WorldData data, WorldSettings settings)
        {
            List<Vector4> spans = new List<Vector4>();
            foreach (PropSpot pole in data.Props)
            {
                if (pole.Kind == PropKind.Pole && pole.Link >= 0)
                {
                    Vector3 a = data.Props[pole.Link].Position;
                    spans.Add(new Vector4(a.x, a.z, pole.Position.x, pole.Position.z));
                }
            }

            if (spans.Count == 0)
            {
                return;
            }

            int treeKinds = settings.Trees.Count;
            const float Clearance = 4.5f;
            data.Trees.RemoveAll(tree =>
            {
                if (tree.prototypeIndex >= treeKinds)
                {
                    return false;
                }

                float x = (tree.position.x - 0.5f) * data.Size;
                float z = (tree.position.z - 0.5f) * data.Size;
                foreach (Vector4 span in spans)
                {
                    if (x < Mathf.Min(span.x, span.z) - Clearance || x > Mathf.Max(span.x, span.z) + Clearance
                        || z < Mathf.Min(span.y, span.w) - Clearance || z > Mathf.Max(span.y, span.w) + Clearance)
                    {
                        continue;
                    }

                    Vector2 a = new Vector2(span.x, span.y);
                    Vector2 ab = new Vector2(span.z, span.w) - a;
                    Vector2 ap = new Vector2(x, z) - a;
                    float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
                    if ((ap - ab * t).sqrMagnitude < Clearance * Clearance)
                    {
                        return true;
                    }
                }

                return false;
            });
        }

        // ---------------------------------------------------------------- bushes
        private static void AddBushes(WorldData data, WorldSettings settings, int seed, System.Func<float, float, float> forestMask, System.Func<float, float, float> snowMask)
        {
            int first = settings.Trees.Count;
            int kinds = settings.BushPrefabs.Count;
            float size = data.Size;
            float half = size * 0.5f;
            const float Spacing = 4.5f;
            int cells = Mathf.FloorToInt(size / Spacing);
            System.Random random = new System.Random(seed ^ 0xB054);
            for (int iz = 0; iz < cells; iz++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    double r0 = random.NextDouble();
                    double r1 = random.NextDouble();
                    double r2 = random.NextDouble();
                    double r3 = random.NextDouble();
                    double r4 = random.NextDouble();
                    float x = (ix + 0.1f + (float)r0 * 0.8f) * Spacing - half;
                    float z = (iz + 0.1f + (float)r1 * 0.8f) * Spacing - half;
                    float height = WorldGenerator.SampleHeight(data, x, z);
                    float above = height - data.SeaLevel;
                    if (above < 2.5f || above > 150f || WorldGenerator.SampleSlope(data, x, z) > 30f)
                    {
                        continue;
                    }

                    float edge = WorldRoads.EdgeDistance(data, x, z);
                    if (edge < 2.2f || WorldWater.InWater(data, x, z, 0.8f))
                    {
                        continue;
                    }

                    float forest = forestMask(x, z);
                    float forestEdge = 1f - Mathf.Abs(forest - 0.42f) / 0.3f;
                    float density = 0.012f + Mathf.Clamp01(forestEdge) * 0.22f + forest * 0.04f;
                    if (edge < 10f)
                    {
                        density += 0.09f * (1f - (edge - 2.2f) / 7.8f);
                    }

                    density *= 1f - Mathf.Clamp01((above - 110f) / 40f);
                    density *= 1f - Mathf.Clamp01((snowMask(x, z) - 0.1f) / 0.4f); // leafy green bushes don't belong in the snow
                    if (r2 >= density)
                    {
                        continue;
                    }

                    int prototype = Mathf.Min(kinds - 1, (int)(r3 * kinds));
                    if (settings.BushPrefabs[prototype] == null)
                    {
                        continue;
                    }

                    float scale = 0.75f + (float)r4 * 0.6f;
                    data.Trees.Add(new TreeInstance
                    {
                        position = new Vector3(x / size + 0.5f, height / data.MaxHeight, z / size + 0.5f),
                        prototypeIndex = first + prototype,
                        widthScale = scale * (0.9f + (float)r0 * 0.2f),
                        heightScale = scale,
                        rotation = (float)r1 * Mathf.PI * 2f,
                        color = Color.white,
                        lightmapColor = Color.white
                    });
                }
            }
        }

        private static Vector3 Flat(Vector3 v)
        {
            return new Vector3(v.x, 0f, v.z);
        }
    }
}
