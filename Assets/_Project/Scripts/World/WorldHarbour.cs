using System.Collections.Generic;
using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>De gevonden plek; de wereldgenerator plant er bos en rotsen omheen.</summary>
    public sealed class HarbourSite
    {
        public Vector3 Centre;
        public float Side; // -1 = zee in het westen, 1 = zee in het oosten
    }

    /// <summary>
    /// Zoekt voor Blackwater een plek aan de west- of oostkust en vormt daar het terrein: een vlak haventerrein op kadehoogte,
    /// een rechte kade en een uitgebaggerde ligplaats. Alles in modelmaten (oorsprong = zuidwesthoek van het hoofdgebouw,
    /// x = oost = zee, y = noord). Zonder willekeur, dus elke client vindt dezelfde plek.
    /// </summary>
    public static class WorldHarbour
    {
        public const float West = -34f;
        public const float Quay = 118f;
        public const float South = -80f;
        public const float North = 84f;
        public const float CentreX = 42f;
        public const float CentreY = 2f;
        public const float ShipX = 128.8f;
        public const float QuayHeight = 2.5f;   // kade boven zee, zoals in het model
        public const float GroundGap = 0.06f;   // het terrein ligt net onder asfalt en kadevloer
        private const float BedDepth = 9.4f;    // havenbodem onder de kade (kiel ligt op 8 m)
        private const float GateY = -40.5f;

        /// <summary>Halve breedte van de romp op de waterlijn, van achter naar voor (y, halve breedte).</summary>
        public static readonly Vector2[] Hull =
        {
            new Vector2(-75.95f, 5.44f), new Vector2(-74f, 5.44f), new Vector2(-72f, 6.23f), new Vector2(-70f, 7.05f), new Vector2(-67f, 7.94f),
            new Vector2(-63f, 8.52f), new Vector2(-58f, 8.6f), new Vector2(0f, 8.6f), new Vector2(3f, 8.47f), new Vector2(6f, 8.12f), new Vector2(9f, 7.48f),
            new Vector2(12f, 6.54f), new Vector2(14f, 5.72f), new Vector2(16f, 4.72f), new Vector2(18f, 3.52f), new Vector2(20f, 2.05f), new Vector2(21f, 1.16f), new Vector2(21.95f, 0.1f)
        };

        public static bool TryPlace(WorldData data, out WorldPoi poi)
        {
            poi = null;
            float half = data.Size * 0.5f;
            float ground = data.SeaLevel + QuayHeight;
            float best = float.MaxValue;
            Vector3 bestCentre = Vector3.zero;
            float bestSide = 0f;
            for (int s = -1; s <= 1; s += 2)
            {
                for (float z = -half * 0.8f; z <= half * 0.8f; z += 20f)
                {
                    if (!Coast(data, s, z, half, out float shore))
                    {
                        continue;
                    }

                    for (int push = -1; push <= 3; push++)
                    {
                        float quay = shore + s * push * 15f;
                        Vector3 centre = new Vector3(quay - s * (Quay - CentreX), ground, z);
                        if (Mathf.Abs(quay) + 60f > half)
                        {
                            continue;
                        }

                        float score = Score(data, centre, s, ground);
                        if (score < best)
                        {
                            best = score;
                            bestCentre = centre;
                            bestSide = s;
                        }
                    }
                }
            }

            if (best > 1e6f)
            {
                Debug.LogWarning("[Sweep] Geen kustplek voor Blackwater gevonden: alleen het hoofdgebouw komt landinwaarts.");
                return false;
            }

            // Yaw 0: model-oost (zee) = wereld -x, dus de westkust; 180 = de oostkust.
            poi = new WorldPoi { Kind = PoiKind.PowerPlant, Center = bestCentre, Yaw = bestSide < 0f ? 0f : 180f, Radius = 112f };
            data.Harbour = new HarbourSite { Centre = bestCentre, Side = bestSide };
            Shape(data, bestCentre, bestSide, ground);
            Stamp(data, bestCentre, bestSide);
            PaintAccess(data, bestCentre, bestSide);
            Hills(data, bestCentre);
            return true;
        }

        // Overwoekerde hoeken binnen het hek (modelmaten: x0, y0, x1, y1): gras, struiken en een paar sparren.
        private static readonly Vector4[] Green =
        {
            new Vector4(-33f, 13.5f, -21f, 25f), new Vector4(-33f, 46.5f, -21f, 53f), new Vector4(73.5f, 75.5f, 100f, 83f),
            new Vector4(24f, -34f, 30f, -16f), new Vector4(-12f, -59f, -9f, -46f), new Vector4(-33f, -60f, -20f, -48f), new Vector4(36f, -74f, 43f, -52f),
            new Vector4(-14f, 69f, -9f, 83f), new Vector4(20f, 72f, 36f, 83f), new Vector4(75f, -34f, 86f, -25f), new Vector4(-12f, -34f, 3f, -31.5f)
        };

        /// <summary>Hoe diep dit punt in een overwoekerde hoek ligt (0 = erbuiten).</summary>
        private static float Overgrown(Vector2 m)
        {
            float best = 0f;
            foreach (Vector4 area in Green)
            {
                best = Mathf.Max(best, Mathf.Min(Mathf.Min(m.x - area.x, area.z - m.x), Mathf.Min(m.y - area.y, area.w - m.y)));
            }

            return best;
        }

        /// <summary>0..1: het donkere bos en de rotskust rond Blackwater. Ook binnen het hek, in de overwoekerde hoeken.</summary>
        public static float Wild(WorldData data, float x, float z)
        {
            HarbourSite site = data?.Harbour;
            if (site == null || Mathf.Abs(x - site.Centre.x) > 480f || Mathf.Abs(z - site.Centre.z) > 480f)
            {
                return 0f;
            }

            Vector2 m = ToModel(site.Centre, site.Side, x, z);
            float dx = Mathf.Max(0f, Mathf.Max(West - m.x, m.x - Quay));
            float dy = Mathf.Max(0f, Mathf.Max(South - m.y, m.y - North));
            float away = Mathf.Sqrt(dx * dx + dy * dy);
            if (away <= 0f)
            {
                return Overgrown(m) > 0f ? 0.45f : 0f;
            }

            // Rand met happen eruit, zodat het bos niet als een blok om het hek staat.
            float ragged = Mathf.PerlinNoise(x * 0.021f + 113f, z * 0.021f + 57f) * 70f;
            return Smooth((away - 1.5f) / 7f) * (1f - Smooth((away - 230f - ragged) / 90f));
        }

        /// <summary>0..1: hier is de kust rots en grind in plaats van strand (ook vlak naast het hek).</summary>
        public static float Rocky(WorldData data, float x, float z)
        {
            HarbourSite site = data?.Harbour;
            if (site == null)
            {
                return 0f;
            }

            Vector2 m = ToModel(site.Centre, site.Side, x, z);
            float dx = Mathf.Max(0f, Mathf.Max(West - m.x, m.x - Quay));
            float dy = Mathf.Max(0f, Mathf.Max(South - m.y, m.y - North));
            return 1f - Smooth((Mathf.Sqrt(dx * dx + dy * dy) - 230f) / 90f);
        }

        private static Vector2 ToWorld(Vector3 centre, float side, float modelX, float modelY)
        {
            // side -1: wereld x = centrum + (CentreX - x), z = centrum + (CentreY - y); side +1: een halve slag gedraaid.
            return new Vector2(centre.x + side * (modelX - CentreX), centre.z + side * (modelY - CentreY));
        }

        private static Vector2 ToModel(Vector3 centre, float side, float x, float z)
        {
            return new Vector2(CentreX + side * (x - centre.x), CentreY + side * (z - centre.z));
        }

        // Eerste stuk land vanaf zee dat ook land blijft.
        private static bool Coast(WorldData data, int side, float z, float half, out float shore)
        {
            shore = 0f;
            int dry = 0;
            for (float x = half - 20f; x > half * 0.25f; x -= 5f)
            {
                if (WorldGenerator.SampleHeight(data, side * x, z) > data.SeaLevel + 0.3f)
                {
                    if (dry == 0)
                    {
                        shore = side * x;
                    }

                    if (++dry >= 12)
                    {
                        return true;
                    }
                }
                else
                {
                    dry = 0;
                }
            }

            return false;
        }

        private static float Score(WorldData data, Vector3 centre, int side, float ground)
        {
            float sum = 0f;
            int count = 0;
            for (float x = West - 16f; x <= Quay + 1f; x += 14f)
            {
                for (float y = South - 16f; y <= North + 17f; y += 14f)
                {
                    Vector2 p = ToWorld(centre, side, x, y);
                    if (WorldRoads.EdgeDistance(data, p.x, p.y) < 9f || WorldWater.InWater(data, p.x, p.y, 2f))
                    {
                        return float.MaxValue;
                    }

                    float off = Mathf.Abs(WorldGenerator.SampleHeight(data, p.x, p.y) - ground);
                    sum += off + Mathf.Max(0f, off - 10f) * 3f;
                    count++;
                }
            }

            float shallow = 0f;
            for (float x = Quay + 12f; x <= Quay + 100f; x += 22f)
            {
                for (float y = South; y <= North; y += 27f)
                {
                    Vector2 p = ToWorld(centre, side, x, y);
                    float depth = data.SeaLevel - WorldGenerator.SampleHeight(data, p.x, p.y);
                    shallow = Mathf.Max(shallow, 4f - depth);
                }
            }

            Vector2 gate = ToWorld(centre, side, West, GateY);
            float road = NearestRoad(data, gate, out _);
            return sum / count + Mathf.Max(0f, shallow) * 0.6f + road * 0.004f;
        }

        private static float NearestRoad(WorldData data, Vector2 from, out Vector3 point)
        {
            float best = 4000f;
            point = Vector3.zero;
            foreach (WorldRoad road in data.Roads)
            {
                for (int i = 0; i < road.Points.Count; i += 2)
                {
                    if (road.OnBridge(i))
                    {
                        continue;
                    }

                    float distance = Vector2.Distance(from, new Vector2(road.Points[i].x, road.Points[i].z));
                    if (distance < best)
                    {
                        best = distance;
                        point = road.Points[i];
                    }
                }
            }

            return best;
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static void Shape(WorldData data, Vector3 centre, float side, float ground)
        {
            int resolution = data.HeightResolution;
            float step = data.Size / (resolution - 1);
            float half = data.Size * 0.5f;
            const float reach = 230f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((centre.x - reach + half) / step));
            int x1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((centre.x + reach + half) / step));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((centre.z - reach + half) / step));
            int z1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((centre.z + reach + half) / step));
            float land = ground - GroundGap;
            float bed = ground - BedDepth;
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 m = ToModel(centre, side, x * step - half, z * step - half);
                    float natural = data.Heights[z, x] * data.MaxHeight;
                    float beside = Mathf.Max(0f, Mathf.Max(South - m.y, m.y - North));

                    // Land: vlak binnen het hek, daarbuiten een talud dat langer is naarmate het hoogteverschil groter is.
                    float dx = Mathf.Max(0f, Mathf.Max(West - m.x, m.x - Quay));
                    float away = Mathf.Max(0f, Mathf.Sqrt(dx * dx + beside * beside) - 3f);
                    float slope = Mathf.Clamp(Mathf.Abs(natural - land) * 3.2f, 16f, 70f);
                    float landHeight = Mathf.Lerp(land, natural, Smooth(away / slope));

                    // Zee: uitgebaggerde ligplaats, nooit ondieper dan het al was.
                    float sx = Mathf.Max(0f, m.x - (Quay + 45f));
                    float sea = Mathf.Min(natural, Mathf.Lerp(bed, natural, Smooth(Mathf.Sqrt(sx * sx + beside * beside) / 45f)));

                    // De kade is recht en steil (zit achter de damwand); naast het terrein wordt de oever steeds flauwer.
                    float width = 1.6f + beside * 1.6f;
                    float t = Smooth((m.x - (Quay - 1.2f - width * 0.5f)) / width);
                    data.Heights[z, x] = Mathf.Clamp01(Mathf.Lerp(landHeight, sea, t) / data.MaxHeight);
                }
            }
        }

        /// <summary>
        /// Bosheuvels aan de landkant. Het terrein zelf, wegen, de toegangsweg en water blijven liggen: de heuvels beginnen
        /// pas op afstand daarvan, dus de poort ligt in een dal.
        /// </summary>
        private static void Hills(WorldData data, Vector3 centre)
        {
            const float reach = 340f;
            int resolution = data.HeightResolution;
            float step = data.Size / (resolution - 1);
            float half = data.Size * 0.5f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((centre.x - reach + half) / step));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((centre.z - reach + half) / step));
            int width = Mathf.Min(resolution - 1, Mathf.CeilToInt((centre.x + reach + half) / step)) - x0 + 1;
            int depth = Mathf.Min(resolution - 1, Mathf.CeilToInt((centre.z + reach + half) / step)) - z0 + 1;
            float[] free = new float[width * depth];
            for (int z = 0; z < depth; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    float wx = (x0 + x) * step - half;
                    float wz = (z0 + z) * step - half;
                    bool blocked = data.Heights[z0 + z, x0 + x] * data.MaxHeight < data.SeaLevel + 1.2f
                        || WorldRoads.EdgeDistance(data, wx, wz) < 3f || WorldWater.InWater(data, wx, wz, 1f);
                    free[z * width + x] = blocked ? 0f : 1e6f;
                }
            }

            // Afstand tot het dichtstbijzijnde vaste punt: heen en terug over het raster.
            float diagonal = step * 1.4142f;
            for (int z = 0; z < depth; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = z * width + x;
                    float best = free[i];
                    if (x > 0) best = Mathf.Min(best, free[i - 1] + step);
                    if (z > 0) best = Mathf.Min(best, free[i - width] + step);
                    if (x > 0 && z > 0) best = Mathf.Min(best, free[i - width - 1] + diagonal);
                    if (x < width - 1 && z > 0) best = Mathf.Min(best, free[i - width + 1] + diagonal);
                    free[i] = best;
                }
            }

            for (int z = depth - 1; z >= 0; z--)
            {
                for (int x = width - 1; x >= 0; x--)
                {
                    int i = z * width + x;
                    float best = free[i];
                    if (x < width - 1) best = Mathf.Min(best, free[i + 1] + step);
                    if (z < depth - 1) best = Mathf.Min(best, free[i + width] + step);
                    if (x < width - 1 && z < depth - 1) best = Mathf.Min(best, free[i + width + 1] + diagonal);
                    if (x > 0 && z < depth - 1) best = Mathf.Min(best, free[i + width - 1] + diagonal);
                    free[i] = best;
                }
            }

            for (int z = 0; z < depth; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    float wx = (x0 + x) * step - half;
                    float wz = (z0 + z) * step - half;
                    float away = Vector2.Distance(new Vector2(wx, wz), new Vector2(centre.x, centre.z));
                    float room = Smooth((free[z * width + x] - 8f) / 62f) * (1f - Smooth((away - 235f) / 100f));
                    if (room <= 0f)
                    {
                        continue;
                    }

                    float broad = Mathf.PerlinNoise(wx * 0.0105f + 401f, wz * 0.0105f + 733f);
                    float rough = Mathf.PerlinNoise(wx * 0.037f + 91f, wz * 0.037f + 277f);
                    float lift = room * (4f + 15f * Smooth((broad - 0.25f) / 0.5f) + 4.5f * (rough - 0.35f));
                    data.Heights[z0 + z, x0 + x] = Mathf.Clamp01(data.Heights[z0 + z, x0 + x] + Mathf.Max(0f, lift) / data.MaxHeight);
                }
            }
        }

        // Het terrein als 'zandpad' in het wegraster: geen bomen, rotsen en gras, en de grond wordt kaal geverfd.
        private static void Stamp(WorldData data, Vector3 centre, float side)
        {
            Paint(data, new Vector2(centre.x, centre.z), 130f, (x, z) =>
            {
                Vector2 m = ToModel(centre, side, x, z);
                float dx = Mathf.Max(West - m.x, m.x - Quay);
                float dy = Mathf.Max(South - m.y, m.y - North);
                float green = Overgrown(m);
                if (green > 0f)
                {
                    return Mathf.Min(green, 4.5f);
                }

                return dx > 0f && dy > 0f ? Mathf.Sqrt(dx * dx + dy * dy) : Mathf.Max(dx, dy);
            });
        }

        private static void PaintAccess(WorldData data, Vector3 centre, float side)
        {
            Vector2 gate = ToWorld(centre, side, West + 2f, GateY);
            Vector2 outside = ToWorld(centre, side, West - 24f, GateY);
            if (NearestRoad(data, outside, out Vector3 road) > 900f)
            {
                return;
            }

            List<Vector2> path = new List<Vector2> { gate, outside };
            Vector2 end = new Vector2(road.x, road.z);
            // Flauwe slinger, zodat het geen kaarsrechte streep wordt.
            Vector2 across = new Vector2(-(end - outside).y, (end - outside).x) * 0.12f;
            for (int i = 1; i <= 24; i++)
            {
                float t = i / 24f;
                path.Add(Vector2.Lerp(outside, end, t) + across * (Mathf.Sin(t * Mathf.PI * 2f) * 0.5f));
            }

            for (int i = 0; i + 1 < path.Count; i++)
            {
                Vector2 a = path[i];
                Vector2 b = path[i + 1];
                Paint(data, (a + b) * 0.5f, Vector2.Distance(a, b) * 0.5f + 10f, (x, z) =>
                {
                    Vector2 p = new Vector2(x, z);
                    Vector2 d = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(0.01f, d.sqrMagnitude));
                    return Vector2.Distance(p, a + d * t) - 2.6f;
                });
            }
        }

        private static void Paint(WorldData data, Vector2 middle, float reach, System.Func<float, float, float> edgeAt)
        {
            if (data.RoadEdge == null)
            {
                return;
            }

            const float cell = 2f; // = WorldRoads.EdgeCell
            int n = data.RoadGrid;
            float half = data.Size * 0.5f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((middle.x - reach + half) / cell));
            int x1 = Mathf.Min(n - 1, Mathf.CeilToInt((middle.x + reach + half) / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((middle.y - reach + half) / cell));
            int z1 = Mathf.Min(n - 1, Mathf.CeilToInt((middle.y + reach + half) / cell));
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float edge = edgeAt((x + 0.5f) * cell - half, (z + 0.5f) * cell - half);
                    int index = z * n + x;
                    if (edge < data.RoadEdge[index])
                    {
                        data.RoadEdge[index] = edge;
                        if (data.RoadKind[index] != 1)
                        {
                            data.RoadKind[index] = 2;
                        }
                    }
                }
            }
        }
    }
}
