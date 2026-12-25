using System.Collections.Generic;
using UnityEngine;

namespace Sweep.WorldGen
{
    public enum PoiKind : byte
    {
        Village,
        GasStation,
        Checkpoint,
        MilitaryBase,
        Factory,
        Garages,
        Ruins,
        Containers,
        LumberCamp,
        CrashSite,
        PowerPlant
    }

    /// <summary>Eén stuk van een POI (gebouw, wrak, kist...) op zijn plek in de wereld.</summary>
    public struct PoiPlacement
    {
        public string Piece;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    /// <summary>Plek voor loot in een POI; Spot = naam van de WorldLootSpot (Militair, Huis, Medisch, MilitairLos, HuisLos, Natuur, Werkplaats).</summary>
    public struct PoiLoot
    {
        public string Spot;
        public Vector3 Position;
        public float Yaw;
    }

    public sealed class WorldPoi
    {
        public string Name;
        public PoiKind Kind;
        public Vector3 Center;
        public float Yaw;
        public float Radius;
        public readonly List<PoiPlacement> Pieces = new List<PoiPlacement>();
        public readonly List<PoiLoot> Loot = new List<PoiLoot>();
    }

    /// <summary>
    /// Plaatst de POIs (dorpen, checkpoints, militaire basis, fabriek, garages, ruïnes, containerterrein,
    /// houthakkerskampen en crash-sites) op seed, zodat elke client dezelfde wereld krijgt. Na de wegen:
    /// het terrein wordt onder een POI vlak gemaakt en de POI wordt in het 'wegraster' gezet, zodat bomen,
    /// rotsen, struiken en gras er wegblijven en de grond er onder als zandpad geverfd wordt.
    /// Stukken komen uit de POI-kit (WorldSettings.PoiKit), op naam.
    /// </summary>
    public static class WorldPois
    {
        private const float EdgeCell = 2f; // = WorldRoads.EdgeCell

        private sealed class Template
        {
            public PoiKind Kind;
            public float Radius;
            public bool OnRoad;     // midden op de weg (checkpoint), anders naast de weg
            public bool Forest;     // in/bij het bos, langs paden
            public bool Unique;     // één per wereld, met kelder: hoger boven zee en recht op het terreinraster
            public int PerKm2x100;  // hoeveel per 100 km²
            public string[] Names;
            public System.Action<Builder> Build;
        }

        /// <summary>Hulpmiddel om stukken en loot in de lokale ruimte van een POI te zetten (+z = naar de weg).</summary>
        private sealed class Builder
        {
            public WorldData Data;
            public WorldPoi Poi;
            public System.Random Random;
            public Quaternion Frame;
            public bool Harbour;   // Blackwater aan zee: hele terrein, haven en schip

            public void Piece(string piece, float x, float z, float yaw = 0f, float sink = 0.05f)
            {
                Vector3 world = Poi.Center + Frame * new Vector3(x, 0f, z);
                world.y = WorldGenerator.SampleHeight(Data, world.x, world.z) - sink;
                Poi.Pieces.Add(new PoiPlacement { Piece = piece, Position = world, Rotation = Frame * Quaternion.Euler(0f, yaw, 0f) });
            }

            /// <summary>Loot op een verdieping: <paramref name="height"/> meter boven de voet van het gebouw dat op
            /// (<paramref name="baseX"/>, <paramref name="baseZ"/>) staat (daar is het terrein gemeten bij het plaatsen).</summary>
            public void LootAt(string spot, float x, float z, float height, float baseX, float baseZ)
            {
                Vector3 world = Poi.Center + Frame * new Vector3(x, 0f, z);
                Vector3 basePoint = Poi.Center + Frame * new Vector3(baseX, 0f, baseZ);
                world.y = WorldGenerator.SampleHeight(Data, basePoint.x, basePoint.z) - 0.05f + height;
                Poi.Loot.Add(new PoiLoot { Spot = spot, Position = world, Yaw = Poi.Yaw });
            }

            public void Loot(string spot, float x, float z, float yaw = 0f)
            {
                Vector3 world = Poi.Center + Frame * new Vector3(x, 0f, z);
                world.y = WorldGenerator.SampleHeight(Data, world.x, world.z) + 0.3f;
                Poi.Loot.Add(new PoiLoot { Spot = spot, Position = world, Yaw = Poi.Yaw + yaw });
            }

            public float Range(float min, float max)
            {
                return min + (float)Random.NextDouble() * (max - min);
            }

            /// <summary>Rechthoek in lokale meters naar de wereld (de POI staat recht, dus blijft het een rechthoek).</summary>
            private Rect Area(float x0, float z0, float x1, float z1)
            {
                Vector3 a = Poi.Center + Frame * new Vector3(x0, 0f, z0);
                Vector3 b = Poi.Center + Frame * new Vector3(x1, 0f, z1);
                return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
            }

            public void Hole(float x0, float z0, float x1, float z1)
            {
                if (Data.TerrainHoles == null) { Data.TerrainHoles = new List<Rect>(); }
                Data.TerrainHoles.Add(Area(x0, z0, x1, z1));
            }

            public void Basement(float x0, float z0, float x1, float z1)
            {
                if (Data.Basements == null) { Data.Basements = new List<Rect>(); }
                Data.Basements.Add(Area(x0, z0, x1, z1));
            }

            /// <summary>Hier geen zeewater: strook in lokale meters (alleen bij yaw 0 of 180).</summary>
            public void Dry(float z0, float z1, float left0, float right0, float left1, float right1)
            {
                if (Data.SeaHoles == null) { Data.SeaHoles = new List<SeaHole>(); }
                Rect a = Area(left0, z0, right0, z0);
                Rect b = Area(left1, z1, right1, z1);
                if (a.yMin > b.yMin)
                {
                    Rect swap = a;
                    a = b;
                    b = swap;
                }

                Data.SeaHoles.Add(new SeaHole { Z0 = a.yMin, Z1 = b.yMin, Left0 = a.xMin, Right0 = a.xMax, Left1 = b.xMin, Right1 = b.xMax });
            }

            public string Pick(params string[] options)
            {
                return options[Random.Next(options.Length)];
            }
        }

        // Namen van de stukken in de kit (zie Editor/PoiKitBuilder: bestandsnaam zonder .fbx).
        private static readonly string[] Cars =
        {
            "cars_00_car_05", "cars_01_car_03", "cars_02_car_01", "cars_03_car_05_001", "cars_04_car_01_001",
            "cars_05_car_03_002", "cars_06_car_02", "cars_07_car_04", "cars_08_car_02_002", "cars_09_car_04_001"
        };
        // Garageboxen: betreedbaar (dubbele deur, betonvloer, inrichting), 5,5 x 3,7 m. Yaw 90 = deuren naar +z (de weg).
        private static readonly string[] Garages = { "garage00", "garage01", "garage02", "garage03", "garage04" };
        private const float GarageStep = 3.9f;
        private static readonly string[] Crates = { "crates_01_box3_by_jungle_jim", "crates_02_box1_by_jungle_jim", "crates_03_box2_by_jungle_jim", "crates_04_box5_by_jungle_jim", "crates_05_box6_by_jungle_jim", "crates_00_lid" };
        private static readonly string[] LogPiles = { "logs_00_sm_woodlogs_v15", "logs_15_sm_woodlogs_v10", "logs_08_sm_woodlogs_v16", "logs_13_sm_woodlogs_v9" };

        private static readonly Template[] Templates =
        {
            new Template { Kind = PoiKind.PowerPlant, Radius = 54f, Unique = true, Names = new[] { "Blackwater" }, Build = PowerPlant },
            new Template { Kind = PoiKind.Village, Radius = 42f, PerKm2x100 = 9, Names = new[] { "Ravensdal", "Oldwick", "Velden", "Holmbrook", "Marsk", "Grijsveld", "Kreekdorp", "Aldenburg" }, Build = Village },
            new Template { Kind = PoiKind.GasStation, Radius = 18f, PerKm2x100 = 10, Names = new[] { "Tankstation Noord", "Tankstation Zuid", "Pompstation", "Wegrestaurant", "Tankstation Oost", "Tankstation West" }, Build = GasStation },
            new Template { Kind = PoiKind.Checkpoint, Radius = 22f, OnRoad = true, PerKm2x100 = 9, Names = new[] { "Checkpoint Alfa", "Checkpoint Bravo", "Checkpoint Charlie", "Checkpoint Delta", "Checkpoint Echo", "Checkpoint Fox" }, Build = Checkpoint },
            new Template { Kind = PoiKind.MilitaryBase, Radius = 34f, PerKm2x100 = 6, Names = new[] { "Basis Wolfsklauw", "Kamp IJzerberg", "Basis Noordwacht", "Fort Grauwe Heide" }, Build = MilitaryBase },
            new Template { Kind = PoiKind.Factory, Radius = 30f, PerKm2x100 = 5, Names = new[] { "Oude fabriek", "Steenfabriek", "Zagerij", "Staalwerk", "Conservenfabriek" }, Build = Factory },
            new Template { Kind = PoiKind.Garages, Radius = 20f, PerKm2x100 = 8, Names = new[] { "Garageboxen", "Autoplaats", "Sloperij", "Garagepark" }, Build = GarageBlock },
            new Template { Kind = PoiKind.Ruins, Radius = 24f, PerKm2x100 = 5, Names = new[] { "Verwoeste wijk", "Ruïnes", "Oude stad", "Kapotte straat" }, Build = Ruins },
            new Template { Kind = PoiKind.Containers, Radius = 22f, PerKm2x100 = 5, Names = new[] { "Containerterrein", "Opslagterrein", "Overslag", "Depot" }, Build = ContainerYard },
            new Template { Kind = PoiKind.LumberCamp, Radius = 15f, Forest = true, PerKm2x100 = 11, Names = new[] { "Houthakkerskamp", "Jagershut", "Boskamp", "Zagerskamp", "Stroperskamp" }, Build = LumberCamp },
            new Template { Kind = PoiKind.CrashSite, Radius = 16f, PerKm2x100 = 9, Names = new[] { "Kettingbotsing", "Wrakkenveld", "Ongeluk", "Kapotte konvooi" }, Build = CrashSite },
        };

        public static void Generate(WorldData data, int seed, System.Func<float, float, float> forestMask)
        {
            data.Pois = new List<WorldPoi>();
            if (data.Roads == null || data.Roads.Count == 0)
            {
                return;
            }

            System.Random random = new System.Random(seed * 131 + 977);
            float areaFactor = data.Size * data.Size / 100_000_000f; // per 100 km²
            List<Vector3> paved = new List<Vector3>();
            List<Vector3> trails = new List<Vector3>();
            List<Vector3> pavedDirection = new List<Vector3>();
            List<Vector3> trailDirection = new List<Vector3>();
            foreach (WorldRoad road in data.Roads)
            {
                for (int i = 2; i < road.Points.Count - 2; i += 3)
                {
                    if (road.OnBridge(i))
                    {
                        continue;
                    }

                    Vector3 direction = (road.Points[i + 1] - road.Points[i - 1]);
                    direction.y = 0f;
                    (road.Paved ? paved : trails).Add(road.Points[i]);
                    (road.Paved ? pavedDirection : trailDirection).Add(direction.normalized);
                }
            }

            // Eerst de grote POIs, dan de kleine (die passen er tussen).
            System.Random sharedRandom = random;
            foreach (Template template in Templates)
            {
                // De centrale heeft een eigen reeks, zodat hij de keuzes voor de andere POIs niet opschuift.
                if (template.Unique && WorldHarbour.TryPlace(data, out WorldPoi harbour))
                {
                    Builder site = new Builder { Data = data, Poi = harbour, Random = new System.Random(seed * 17), Frame = Quaternion.Euler(0f, harbour.Yaw, 0f), Harbour = true };
                    template.Build(site);
                    harbour.Name = template.Names[0];
                    data.Pois.Add(harbour);
                    continue;
                }

                random = template.Unique ? new System.Random(seed * 53 + 4099) : sharedRandom;
                int wanted = template.Unique ? 1 : Mathf.Max(1, Mathf.RoundToInt(template.PerKm2x100 * areaFactor));
                List<string> names = new List<string>(template.Names);
                int placed = 0;
                for (int attempt = 0; attempt < (template.Unique ? 1500 : wanted * 60) && placed < wanted; attempt++)
                {
                    bool useTrail = template.Forest && trails.Count > 0;
                    List<Vector3> points = useTrail ? trails : paved;
                    List<Vector3> directions = useTrail ? trailDirection : pavedDirection;
                    if (points.Count == 0)
                    {
                        break;
                    }

                    int index = random.Next(points.Count);
                    Vector3 roadPoint = points[index];
                    Vector3 along = directions[index];
                    if (along.sqrMagnitude < 0.5f)
                    {
                        continue;
                    }

                    Vector3 side = new Vector3(along.z, 0f, -along.x) * (random.NextDouble() < 0.5 ? 1f : -1f);
                    Vector3 center;
                    float yaw;
                    if (template.OnRoad)
                    {
                        center = roadPoint;
                        yaw = Quaternion.LookRotation(along).eulerAngles.y;
                    }
                    else
                    {
                        float offset = (useTrail ? 4f : WorldRoads.PavedWidth * 0.5f) + template.Radius + 4f;
                        center = roadPoint + side * offset;
                        // +z van de POI wijst naar de weg.
                        yaw = Quaternion.LookRotation(-side).eulerAngles.y;
                    }

                    if (template.Unique)
                    {
                        yaw = Mathf.Round(yaw / 90f) * 90f;   // recht op het raster: de keldergaten zijn rechthoeken
                    }

                    if (!SiteOk(data, template, center, forestMask))
                    {
                        continue;
                    }

                    WorldPoi poi = new WorldPoi
                    {
                        Kind = template.Kind,
                        Center = new Vector3(center.x, template.OnRoad ? roadPoint.y : WorldGenerator.SampleHeight(data, center.x, center.z), center.z),
                        Yaw = yaw,
                        Radius = template.Radius
                    };
                    int nameIndex = names.Count > 0 ? random.Next(names.Count) : -1;
                    poi.Name = nameIndex >= 0 ? names[nameIndex] : template.Names[0] + " " + (placed + 1);
                    if (nameIndex >= 0)
                    {
                        names.RemoveAt(nameIndex);
                    }

                    if (!template.OnRoad)
                    {
                        Flatten(data, poi);
                    }

                    Builder builder = new Builder { Data = data, Poi = poi, Random = new System.Random(seed * 17 + data.Pois.Count * 7919), Frame = Quaternion.Euler(0f, yaw, 0f) };
                    template.Build(builder);
                    Stamp(data, poi);
                    data.Pois.Add(poi);
                    placed++;
                }
            }
        }

        private static bool SiteOk(WorldData data, Template template, Vector3 center, System.Func<float, float, float> forestMask)
        {
            float half = data.Size * 0.5f - template.Radius - 40f;
            if (Mathf.Abs(center.x) > half || Mathf.Abs(center.z) > half)
            {
                return false;
            }

            foreach (WorldPoi other in data.Pois)
            {
                float minimum = other.Radius + template.Radius + (other.Kind == template.Kind ? 600f : 90f);
                if (Vector2.Distance(new Vector2(other.Center.x, other.Center.z), new Vector2(center.x, center.z)) < minimum)
                {
                    return false;
                }
            }

            // Plat genoeg, droog en boven zee op een ring van punten.
            float baseHeight = WorldGenerator.SampleHeight(data, center.x, center.z);
            if (baseHeight - data.SeaLevel < (template.Unique ? 9f : 4f))
            {
                return false;
            }

            for (int ring = 0; ring <= 2; ring++)
            {
                float r = template.Radius * ring * 0.5f;
                int count = ring == 0 ? 1 : 8 * ring;
                for (int i = 0; i < count; i++)
                {
                    float angle = i * Mathf.PI * 2f / count;
                    float x = center.x + Mathf.Cos(angle) * r;
                    float z = center.z + Mathf.Sin(angle) * r;
                    if (WorldWater.InWater(data, x, z, 3f))
                    {
                        return false;
                    }

                    float height = WorldGenerator.SampleHeight(data, x, z);
                    if (height - data.SeaLevel < 3f || Mathf.Abs(height - baseHeight) > (template.OnRoad ? 4f : template.Unique ? 14f : 9f))
                    {
                        return false;
                    }

                    // Naast-de-weg-POIs mogen niet óp een andere weg liggen (behalve hun eigen rand).
                    if (!template.OnRoad && ring == 1 && WorldRoads.EdgeDistance(data, x, z) < 1f)
                    {
                        return false;
                    }
                }
            }

            if (template.Forest && forestMask(center.x, center.z) < 0.35f)
            {
                return false;
            }

            return true;
        }

        /// <summary>Terrein onder de POI vlak (gemiddelde hoogte), zacht aflopend naar de rand.</summary>
        private static void Flatten(WorldData data, WorldPoi poi)
        {
            int resolution = data.HeightResolution;
            float step = data.Size / (resolution - 1);
            float half = data.Size * 0.5f;
            float reach = poi.Radius + 12f;
            float sum = 0f;
            int samples = 0;
            for (int i = 0; i < 24; i++)
            {
                float angle = i * Mathf.PI * 2f / 24f;
                for (int r = 0; r < 3; r++)
                {
                    float d = poi.Radius * r / 3f;
                    sum += WorldGenerator.SampleHeight(data, poi.Center.x + Mathf.Cos(angle) * d, poi.Center.z + Mathf.Sin(angle) * d);
                    samples++;
                }
            }

            float target = sum / samples;
            poi.Center.y = target;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((poi.Center.x - reach + half) / step));
            int x1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((poi.Center.x + reach + half) / step));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((poi.Center.z - reach + half) / step));
            int z1 = Mathf.Min(resolution - 1, Mathf.CeilToInt((poi.Center.z + reach + half) / step));
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float d = Vector2.Distance(new Vector2(x * step - half, z * step - half), new Vector2(poi.Center.x, poi.Center.z));
                    if (d > reach)
                    {
                        continue;
                    }

                    float blend = d <= poi.Radius ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - poi.Radius) / 12f);
                    data.Heights[z, x] = Mathf.Lerp(data.Heights[z, x], target / data.MaxHeight, blend);
                }
            }
        }

        /// <summary>
        /// Zet de POI in het wegraster als 'zandpad' (soort 3): bomen, rotsen, struiken en gras blijven weg
        /// en de grond wordt als pad geverfd.
        /// </summary>
        private static void Stamp(WorldData data, WorldPoi poi)
        {
            if (data.RoadEdge == null)
            {
                return;
            }

            int n = data.RoadGrid;
            float half = data.Size * 0.5f;
            float reach = poi.Radius + 6f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((poi.Center.x - reach + half) / EdgeCell));
            int x1 = Mathf.Min(n - 1, Mathf.CeilToInt((poi.Center.x + reach + half) / EdgeCell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((poi.Center.z - reach + half) / EdgeCell));
            int z1 = Mathf.Min(n - 1, Mathf.CeilToInt((poi.Center.z + reach + half) / EdgeCell));
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float d = Vector2.Distance(new Vector2((x + 0.5f) * EdgeCell - half, (z + 0.5f) * EdgeCell - half), new Vector2(poi.Center.x, poi.Center.z));
                    float edge = d - poi.Radius;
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

        /// <summary>Ligt dit punt in een POI (met marge)? Voor spelers-bouwen, loot enz.</summary>
        public static WorldPoi At(WorldData data, Vector3 position, float margin = 0f)
        {
            if (data?.Pois == null)
            {
                return null;
            }

            foreach (WorldPoi poi in data.Pois)
            {
                float dx = position.x - poi.Center.x;
                float dz = position.z - poi.Center.z;
                float r = poi.Radius + margin;
                if (dx * dx + dz * dz < r * r)
                {
                    return poi;
                }
            }

            return null;
        }

        // ------------------------------------------------------------------ indelingen (lokaal, +z = naar de weg)

        /// <summary>
        /// Blackwater, stap 1: het hoofdgebouw met kelder en bunker. Alle maten hieronder zijn die van het Blender-model
        /// (oorsprong = zuidwesthoek, x = oost, y = noord); X en Y zetten ze om naar de POI. De hoofdingang wijst naar de weg.
        /// </summary>
        private static void PowerPlant(Builder b)
        {
            float X(float modelX) => (b.Harbour ? WorldHarbour.CentreX : 29f) - modelX;
            float Y(float modelY) => (b.Harbour ? WorldHarbour.CentreY : 1.5f) - modelY;
            float sink = b.Harbour ? -WorldHarbour.GroundGap : 0f;
            b.Piece("bw_hoofdgebouw", X(0f), Y(0f), 0f, sink);
            b.Piece("bw_inrichting", X(0f), Y(0f), 0f, sink);
            b.Piece("bw_inrichting2", X(0f), Y(0f), 0f, sink);  // magazijn, onderhoud en schip

            b.Hole(X(-0.2f), Y(-0.2f), X(60.2f), Y(36.2f));       // kelder en trappenhuizen
            b.Hole(X(60f), Y(29.8f), X(69.2f), Y(32.2f));         // keldertrap buiten
            b.Hole(X(-9.7f), Y(-26.8f), X(-0.4f), Y(-24.2f));     // trap van de bunker
            b.Basement(X(-0.4f), Y(-0.4f), X(70f), Y(36.4f));
            b.Basement(X(-10.5f), Y(-36.5f), X(45.5f), Y(0f));

            void Spot(string spot, float x, float y, float floor)
            {
                b.LootAt(spot, X(x), Y(y), floor + 0.45f, X(30f), Y(18f));
            }

            const float b1 = -4.5f;
            const float f2 = 5f;
            const float f3 = 9.5f;
            const float f4 = 14f;
            const float f5 = 18.5f;
            // Bunker en kelder: het beste spul ligt onder de grond.
            Spot("Kluis", 31.5f, -20f, b1);       // wapenkamer (kaartdeur)
            Spot("MilitairLos", 33.5f, -18.5f, b1);
            Spot("Medisch", 18.5f, -20f, b1);
            Spot("HuisLos", 7f, -20f, b1);
            Spot("Werkplaats", 8f, -31f, b1);
            Spot("Kluis", 54.5f, 25.5f, b1);      // kluis (kaartdeur)
            Spot("Kluis", 51.6f, 25.6f, b1);
            Spot("MilitairLos", 56f, 21.5f, b1);
            Spot("Werkplaats", 5f, 19f, b1);
            // Begane grond en onderhoud
            Spot("Werkplaats", 15f, 6f, 0f);
            Spot("Werkplaats", 53f, 23.5f, 0f);
            Spot("HuisLos", 4f, 6f, 0f);
            Spot("Werkplaats", 30f, 20f, 0f);
            Spot("HuisLos", 6f, 18f, 0f);
            Spot("Werkplaats", 24f, 6.5f, f2);
            Spot("Werkplaats", 53f, 6f, f2);
            Spot("Huis", 7f, 7f, f2);
            // Elektra, controlecentrum, techniek
            Spot("Werkplaats", 11f, 5.3f, f3);
            Spot("Werkplaats", 54.5f, 28f, f3);
            Spot("Kluis", 56f, 6.5f, f4);         // beveiliging (kaartdeur)
            Spot("Sleutelkaart", 14.5f, 3.5f, f4); // kantoor van de directeur
            Spot("Huis", 13f, 7.5f, f4);
            Spot("Medisch", 6f, 31f, f4);
            Spot("HuisLos", 30f, 7.5f, f4);
            Spot("Werkplaats", 9f, 6f, f5);

            if (!b.Harbour)
            {
                return;
            }

            b.Piece("bw_terrein", X(0f), Y(0f), 0f, sink);
            b.Piece("bw_haven", X(0f), Y(0f), 0f, sink);
            b.Piece("bw_schip", X(0f), Y(0f), 0f, sink);

            // De kelder, de bunker en het ruim liggen onder zeeniveau: daar geen wateroppervlak.
            b.Dry(Y(36.4f), Y(-0.4f), X(70f), X(-0.4f), X(70f), X(-0.4f));
            b.Dry(Y(-0.4f), Y(-36.5f), X(45.5f), X(-10.5f), X(45.5f), X(-10.5f));
            for (int i = 0; i + 1 < WorldHarbour.Hull.Length; i++)
            {
                Vector2 p = WorldHarbour.Hull[i];
                Vector2 q = WorldHarbour.Hull[i + 1];
                float half0 = Mathf.Max(0.02f, p.y - 0.05f);
                float half1 = Mathf.Max(0.02f, q.y - 0.05f);
                float middle = X(WorldHarbour.ShipX);
                b.Dry(Y(p.x), Y(q.x), middle - half0, middle + half0, middle - half1, middle + half1);
            }

            // Achtergelaten auto's
            void Wreck(int car, float mx, float my, float yaw) => b.Piece(Cars[car], X(mx), Y(my), yaw, -0.07f);
            Wreck(0, 38.5f, -16.5f, 78f);
            Wreck(3, 41.5f, -20.5f, 200f);
            Wreck(5, 66f, -29f, 4f);
            Wreck(7, 69.3f, 9f, 183f);
            Wreck(2, -17.5f, -11f, 12f);
            Wreck(8, 90f, -6.5f, 95f);
            Wreck(1, 50f, -41.8f, 84f);
            Wreck(6, -7f, -39.4f, 262f);
            Wreck(4, 26f, -39f, 100f);
            Wreck(9, -26f, 60f, 20f);
            Wreck(0, 93f, 52f, 310f);

            // Hallen, kade en schip
            Spot("Werkplaats", 8.0f, -64.0f, 0.03f); // magazijn
            Spot("Werkplaats", 24.1f, -56.4f, 0.03f); // magazijn2
            Spot("Militair", 5.0f, -72.6f, 0.03f); // magazijn3
            Spot("Werkplaats", 52.0f, -56.0f, 0.03f); // onderhoud
            Spot("Werkplaats", 67.0f, -54.0f, 0.03f); // onderhoud2
            Spot("Werkplaats", 64.0f, -70.0f, 4.05f); // entresol
            Spot("HuisLos", 88.0f, -41.0f, 0.00f); // containers
            Spot("MilitairLos", 104.0f, -30.0f, 0.02f); // kade
            Spot("Militair", 128.8f, -36.0f, -6.50f); // ruim achter
            Spot("MilitairLos", 129.8f, -28.5f, -6.50f); // ruim achter2
            Spot("Militair", 127.8f, -8.0f, -6.50f); // ruim voor
            Spot("Werkplaats", 125.8f, -52.0f, -6.50f); // machinekamer
            Spot("Werkplaats", 126.7f, -63.3f, 0.60f); // werkplaats schip
            Spot("Huis", 125.8f, -69.0f, 3.51f); // kombuis
            Spot("HuisLos", 130.8f, -60.0f, 3.51f); // mess
            Spot("Huis", 131.4f, -69.0f, 6.20f); // hut
            Spot("Medisch", 126.2f, -60.0f, 8.90f); // hut2
            Spot("Militair", 131.3f, -60.0f, 11.60f); // kapitein
            Spot("Militair", 130.8f, -64.0f, 14.31f); // brug
            Spot("Sleutelkaart", 127.6f, -66.0f, 14.31f); // brug: de kapitein had er ook een
        }

        private static void Village(Builder b)
        {
            // Proefhuis: het schoolhuis is betreedbaar (deuren via WorldDoor). Per dorp heel of beschadigd.
            b.Piece(b.Random.Next(2) == 0 ? "schoolhouse_intact" : "schoolhouse_damaged", -15f, 12f, 180f);
            b.Piece("townnet_garage", 14f, 12f, 180f);
            // Atelier: betreedbaar (trap naar het plateau, glazen deuren, twee verdiepingen ingericht).
            b.Piece("atelier_open", 0f, -10f, 180f);
            b.LootAt("Huis", 0.6f, -6.5f, 1.6f, 0f, -10f);        // op de toonbank
            b.LootAt("HuisLos", 1.0f, -10.5f, 1.6f, 0f, -10f);    // winkelvloer
            b.LootAt("Huis", -0.6f, -8.0f, 5.3f, 0f, -10f);       // werktafel boven
            b.LootAt("Medisch", 3.0f, -7.0f, 5.3f, 0f, -10f);     // boven bij de kast
            // (het 'soviet'-stuk was een plat, niet betreedbaar blok garages: vervangen door echte garageboxen)
            b.Piece(Garages[b.Random.Next(Garages.Length)], -26f, -14f, 90f);
            b.Piece(Garages[b.Random.Next(Garages.Length)], -26f + GarageStep, -14f, 90f);
            for (int i = 0; i < 3; i++)
            {
                b.Piece(Garages[b.Random.Next(Garages.Length)], 14f + i * GarageStep, -17f, 90f);
            }

            b.Loot("Werkplaats", 14f + GarageStep, -17.5f);

            b.Piece(b.Pick(Cars), 4f, 26f, b.Range(60f, 120f), 0.25f);
            b.Piece(b.Pick(Cars), -6f, 4f, b.Range(-20f, 20f), 0.25f);
            b.Piece(b.Pick(Cars), 25f, -2f, b.Range(0f, 360f), 0.25f);
            b.Piece(b.Pick(Crates), -8f, 15f, b.Range(0f, 90f));
            b.Piece(b.Pick(LogPiles), 30f, 8f, b.Range(0f, 360f));
            b.LootAt("Huis", -17f, 12f, 0.85f, -15f, 12f);      // schoolhuis: klaslokaal (vloer 0,52 m hoog)
            b.LootAt("HuisLos", -11.5f, 10.5f, 0.85f, -15f, 12f); // schoolhuis: keuken
            b.LootAt("Huis", -11.5f, 13.8f, 0.85f, -15f, 12f);  // schoolhuis: slaapkamer
            b.LootAt("Werkplaats", 14f, 11f, 0.45f, 14f, 12f);  // werkplaats in de bakstenen garage
            b.LootAt("HuisLos", 10f, 11.5f, 0.45f, 14f, 12f);   // kantoortje

            // ---- dorpsleven: achtertuin met hek, schuurtje en moestuin achter het schoolhuis
            for (int i = 0; i < 6; i++)
            {
                b.Piece(b.Random.Next(5) == 0 ? "fence_wood_broken" : "fence_wood", -20f + i * 2f, 1.5f, 0f, 0.02f);
            }

            for (int i = 0; i < 3; i++)
            {
                b.Piece("fence_wood", -21f, 2.5f + i * 2f, 90f, 0.02f);
                if (i != 1)
                {
                    b.Piece(b.Random.Next(4) == 0 ? "fence_wood_broken" : "fence_wood", -9f, 2.5f + i * 2f, 90f, 0.02f);   // midden: hekopening
                }
            }

            b.Piece("garden_shed", -19.6f, 4.5f, 270f, 0.02f);
            b.Loot("Werkplaats", -19.6f, 4.5f);
            b.Piece("garden_bed", -14.5f, 3.2f, 0f, 0.02f);
            b.Piece("garden_bed", -14.5f, 5.6f, 0f, 0.02f);

            // ---- werkplaatserf voor de bakstenen garage (roldeur blijft vrij), rommel bij het atelier en de garages
            b.Piece("pallets", 10.5f, 7f, b.Range(-10f, 10f), 0.02f);
            b.Piece("tyre_stack", 18.5f, 7.5f, b.Range(0f, 360f), 0.02f);
            b.Piece("trash_bags", 9.2f, 8.6f, b.Range(0f, 360f), 0.02f);
            b.Piece("debris_pile", 17.5f, 4.5f, b.Range(0f, 360f), 0.02f);
            b.Piece("debris_pile", -8.5f, -9f, b.Range(0f, 360f), 0.02f);
            b.Piece("trash_bags", 7.5f, -4f, b.Range(0f, 360f), 0.02f);
            b.Piece("trash_bags", 12f, -14.5f, b.Range(0f, 360f), 0.02f);
            b.Piece("pallets", 22.5f, -13.5f, b.Range(0f, 360f), 0.02f);
            b.Loot("Huis", 14f, 5f);
            b.Loot("Huis", 6.5f, -1f);
            b.Loot("Huis", 22f, -10f);
            b.Loot("Medisch", -9f, -6f);
            b.Loot("HuisLos", -20f, 18f);
            b.Loot("HuisLos", 8f, 20f);
            b.Loot("HuisLos", -24f, -4f);
            b.Loot("HuisLos", 28f, -20f);
        }

        private static void GasStation(Builder b)
        {
            b.Piece("gasstation_shop", 0f, -4f, 180f);
            b.Piece(b.Pick(Cars), 7f, 6f, b.Range(-30f, 30f), 0.25f);
            b.Piece(b.Pick(Cars), -8f, 8f, b.Range(150f, 210f), 0.25f);
            b.Piece(b.Pick(Crates), 9f, -6f, b.Range(0f, 90f));
            b.Piece(b.Pick(Crates), 10f, -4.5f, b.Range(0f, 90f));
            b.Loot("Huis", -3f, 2f);
            b.Loot("HuisLos", 4f, 2f);
            b.Loot("HuisLos", -10f, -6f);
        }

        private static void Checkpoint(Builder b)
        {
            // Midden op de weg: +z = langs de weg. Versperringen om en om, zodat je moet slingeren.
            b.Piece("military_07_cube", -2.6f, 14f, 0f, 0f);
            b.Piece("military_07_cube", 2.2f, 9f, 0f, 0f);
            b.Piece("military_07_cube", -2.2f, -9f, 0f, 0f);
            b.Piece("military_07_cube", 2.6f, -14f, 0f, 0f);
            b.Piece("military_03_plane", 10f, 0f, 0f);
            b.Piece("military_12_plane_013", -9f, 6f, b.Random.Next(2) * 90f);
            b.Piece("military_10_plane_010", -8f, -5f, 90f, 0f);
            b.Piece("military_00_circle_020", 13f, -14f, 90f);
            b.Piece("military_09_circle_041", 7f, 9f, 0f, 0f);
            b.Piece(b.Pick(Cars), -9f, 16f, b.Range(0f, 360f), 0.25f);
            b.Loot("Militair", 10f, 7f);
            b.Loot("Militair", -9f, 0f);
            b.Loot("MilitairLos", 12f, -8f);
            b.Loot("MilitairLos", -7f, -10f);
        }

        private static void MilitaryBase(Builder b)
        {
            b.Piece("quonset_long", -12f, -6f, 90f);       // betreedbare Nissenhut (deuren aan beide kopse kanten)
            b.Piece("military_04_circle_029", 4f, -10f, 180f);
            b.Piece("military_00_circle_020", 18f, -8f, 180f);
            b.Piece("military_01_circle_022", 18f, -18f, 0f);
            b.Piece("military_03_plane", -16f, 12f, 90f);
            b.Piece("military_05_circle_031", 22f, 14f, 0f);
            b.Piece("military_12_plane_013", -26f, -24f, 45f);
            b.Piece("military_06_plane_004", 2f, 6f, 15f);
            b.Piece("military_10_plane_010", -4f, 20f, 0f, 0f);
            b.Piece("military_08_circle_035", 10f, 4f, 0f, 0f);
            b.Piece("military_09_circle_041", -2f, 10f, 0f, 0f);
            // Muur aan de voorkant met een poort in het midden.
            for (int i = 0; i < 9; i++)
            {
                float x = -28f + i * 3.06f;
                if (x > -5f && x < 5f)
                {
                    continue;
                }

                b.Piece(i % 2 == 0 ? "military_11_plane_011" : "military_13_plane_012", x, 28f, 0f, 0.05f);
            }

            for (int i = 0; i < 9; i++)
            {
                b.Piece(i % 2 == 0 ? "military_11_plane_011" : "military_13_plane_012", 4.5f + i * 3.06f, 28f, 0f, 0.05f);
            }

            b.Piece("military_07_cube", -3f, 32f, 0f, 0f);
            b.Piece("military_07_cube", 3f, 34f, 0f, 0f);
            b.Loot("Militair", -12f, -6f);                 // in de Nissenhut
            b.Loot("MilitairLos", -12f, -4f);
            b.Loot("Medisch", -12f, -8f);
            b.Loot("Militair", 4f, -3f);
            b.Loot("Militair", -16f, 20f);
            b.Loot("Militair", 22f, 6f);
            b.Loot("Medisch", 18f, -2f);
            b.Loot("MilitairLos", -6f, -18f);
            b.Loot("MilitairLos", 10f, 16f);
            b.Loot("MilitairLos", -22f, 4f);
            b.Loot("MilitairLos", 26f, -24f);
        }

        private static void Factory(Builder b)
        {
            // De fabrieksvloer ligt in het model 2,2 m boven de oorsprong (alleen leidingpoten eronder): zakken tot
            // de vloer op het (vlakke) POI-terrein ligt, anders zweeft de hal en kom je er niet in. Open kant = +x.
            b.Piece("factory", 0f, -2f, 90f, 2.17f);
            b.Piece(b.Pick(Cars), 20f, 14f, b.Range(0f, 360f), 0.25f);
            b.Piece(b.Pick(Cars), -22f, 16f, b.Range(0f, 360f), 0.25f);
            for (int i = 0; i < 4; i++)
            {
                b.Piece(b.Pick(Crates), 18f + (i % 2) * 1.3f, -10f + (i / 2) * 1.3f, b.Range(0f, 90f));
            }

            b.Piece(b.Pick(LogPiles), -20f, -14f, b.Range(0f, 360f));
            b.Loot("Werkplaats", 0f, 0f);       // in de hal
            b.Loot("Werkplaats", 8f, -4f);
            b.Loot("MilitairLos", -8f, 2f);
            b.Loot("Werkplaats", 12f, -1f);
            b.Loot("HuisLos", 3f, 6f);
            b.Loot("HuisLos", -4f, -6f);
            b.Loot("HuisLos", 20f, -6f);
        }

        private static void GarageBlock(Builder b)
        {
            // Eén lange rij van zes garageboxen (vroeger: het platte 'soviet'-blok + vier boxen).
            int first = b.Random.Next(Garages.Length);
            for (int i = -2; i < 4; i++)
            {
                b.Piece(Garages[(first + i + 5) % Garages.Length], 2f + i * GarageStep, -9f, 90f);
            }

            b.Piece(b.Pick(Cars), 6f, 6f, b.Range(60f, 120f), 0.25f);
            b.Piece(b.Pick(Cars), -12f, 10f, b.Range(0f, 360f), 0.25f);
            b.Piece(b.Pick(Crates), 14f, 2f, b.Range(0f, 90f));
            for (int i = -2; i < 4; i++)
            {
                b.Loot("Werkplaats", 2f + i * GarageStep, -9.5f);   // in elke garagebox (gereedschap, materiaal)
            }
            b.Loot("Huis", -8f, 6f);
            b.Loot("HuisLos", 12f, -1f);
            b.Loot("HuisLos", -3f, 4f);
        }

        private static void Ruins(Builder b)
        {
            b.Piece("city", 0f, 0f, b.Range(0f, 360f));
            b.Piece(b.Pick(Cars), 16f, 14f, b.Range(0f, 360f), 0.25f);
            b.Piece(b.Pick(Cars), -18f, -8f, b.Range(0f, 360f), 0.25f);
            b.Loot("Huis", 3f, 2f);
            b.Loot("Huis", -5f, -6f);
            b.Loot("Huis", 6f, -9f);
            b.Loot("Medisch", -2f, 8f);
            b.Loot("HuisLos", 10f, 6f);
            b.Loot("HuisLos", -9f, 4f);
            b.Loot("MilitairLos", 0f, -2f);
        }

        // Containerterrein: twee rijen echte 20ft-containers (betreedbaar, twee deuren) met de deuren naar een
        // middenpad, hier en daar een tweede laag erbovenop. Kleur per container (SweepWorld.TintFacade).
        private const float ContainerHeight = 2.59f;

        private static void ContainerYard(Builder b)
        {
            int loot = 0;
            for (int row = 0; row < 2; row++)
            {
                float z = row == 0 ? 4.6f : -4.6f;
                float yaw = row == 0 ? 270f : 90f;          // deuren naar het middenpad (z = 0)
                float x = -13f;
                for (int i = 0; i < 6; i++)
                {
                    if (b.Random.Next(5) == 0)
                    {
                        x += 2.9f;                          // af en toe een gat in de rij
                        continue;
                    }

                    b.Piece("container20", x, z, yaw + (b.Random.Next(2) == 0 ? 0f : b.Range(-2f, 2f)));
                    if (b.Random.Next(3) == 0)
                    {
                        b.Piece("container20", x, z, yaw + b.Range(-3f, 3f), 0.05f - ContainerHeight);   // tweede laag
                    }

                    if (b.Random.Next(2) == 0)
                    {
                        b.Loot(loot % 3 == 2 ? "MilitairLos" : (loot % 3 == 1 ? "Huis" : "Werkplaats"), x, z + (row == 0 ? 1.2f : -1.2f));
                        loot++;
                    }

                    x += 2.9f;
                }
            }

            b.Piece("military_03_plane", 16f, 8f, 0f);
            b.Piece(b.Pick(Cars), -16f, 14f, b.Range(0f, 360f), 0.25f);
            for (int i = 0; i < 3; i++)
            {
                b.Piece(b.Pick(Crates), -14f + i * 1.4f, -15f, b.Range(0f, 90f));
            }

            b.Loot("MilitairLos", 16f, 2f);
            b.Loot("HuisLos", 8f, -12f);
        }

        private static void LumberCamp(Builder b)
        {
            b.Piece(b.Pick(Garages), -6f, -7f, 90f);
            b.Loot("Werkplaats", -6f, -7.5f);
            b.Piece("camp_11_bonfire", 1f, 1f, 0f, 0f);
            b.Piece("camp_35_sleeping_bag", 3f, 3f, b.Range(0f, 360f), 0f);
            b.Piece("camp_36_sleeping_bag_01", -1.5f, 3.5f, b.Range(0f, 360f), 0f);
            b.Piece("camp_01_backpack", 3.5f, -1f, b.Range(0f, 360f), 0f);
            b.Piece("camp_26_casserole", 1.6f, 1.8f, 0f, 0f);
            b.Piece("camp_03_farol", -1f, -1f, 0f, 0f);
            b.Piece("camp_12_axe", 6f, -4f, b.Range(0f, 360f), 0f);
            b.Piece(LogPiles[0], 6f, -6f, b.Range(0f, 360f));
            b.Piece(LogPiles[1], 8f, -3f, b.Range(0f, 360f));
            b.Piece(LogPiles[2], 8f, 2f, b.Range(0f, 360f));
            b.Piece(LogPiles[3], -9f, 5f, 0f);
            b.Piece(b.Pick(Crates), -2f, -7f, b.Range(0f, 90f));
            b.Loot("Huis", -3f, -3f);
            b.Loot("Natuur", 5f, 4f);
            b.Loot("HuisLos", 2f, -3f);
        }

        private static void CrashSite(Builder b)
        {
            // Kettingbotsing: auto's scheef over elkaar, wat kisten verspreid.
            int cars = 4 + b.Random.Next(3);
            for (int i = 0; i < cars; i++)
            {
                b.Piece(Cars[b.Random.Next(Cars.Length)], b.Range(-10f, 10f), b.Range(-8f, 8f), b.Range(0f, 360f), 0.25f);
            }

            b.Piece(b.Pick(Crates), b.Range(-8f, 8f), b.Range(-10f, -6f), b.Range(0f, 90f));
            b.Piece(b.Pick(Crates), b.Range(-8f, 8f), b.Range(6f, 10f), b.Range(0f, 90f));
            b.Loot("Huis", 0f, 0f);
            b.Loot("HuisLos", 6f, 4f);
            b.Loot("HuisLos", -6f, -4f);
            b.Loot("MilitairLos", 2f, -7f);
        }
    }
}
