using System;
using System.Collections.Generic;
using Sweep.Building;
using UnityEditor;
using UnityEngine;
using static Sweep.EditorTools.BuildingGeometry;
using static Sweep.EditorTools.BuildingShapes;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Builds every building piece: tier materials from the CC0 textures, a mesh per piece and tier, collision
    /// meshes, door prefabs with moving leaves, the technical line drawings for the blueprint screen and the
    /// BuildingDatabase asset (Resources/Sweep/BuildingDatabase). All numbers that matter for play live here.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class BuildingBuilder
    {
        private const string Root = "Assets/_Project/Building";
        private const string TextureDir = Root + "/Textures";
        private const string MaterialDir = Root + "/Materials";
        private const string MeshDir = Root + "/Meshes";
        private const string PrefabDir = Root + "/Prefabs";
        private const string PieceDir = Root + "/Pieces";
        private const string GhostShaderPath = Root + "/Shaders/BuildGhost.shader";
        private const string DatabasePath = "Assets/_Project/Resources/Sweep/BuildingDatabase.asset";
        public const string LogicPrefabPath = PrefabDir + "/BuildingLogic.prefab";

        private static readonly Style[] Tiers = { Style.Twig, Style.Wood, Style.Stone, Style.Metal, Style.Armored };

        private sealed class PieceSpec
        {
            public string Key;
            public string Name;
            public string Description;
            public BuildCategory Category;
            public BuildKind Kind;
            public BuildShape Shape;
            public float Height = 3f;
            public BuildOpening Opening;
            public float CostScale = 1f;
            public BuildCost[] Cost;
            public bool Upgradeable = true;
            public BuildTier FixedTier;
            public Func<Style, List<Panel>> Panels;
            public Func<Style, MeshData> Collision;   // null: the panels themselves
            public Vector3 BoundsCenter = new Vector3(0f, 1.5f, 0f);
            public Vector3 BoundsSize = new Vector3(3f, 3f, 3f);
            public DoorSpec Door;
            public Func<bool, MeshData> Model;        // deployables: one fixed model (detailed / drawing)
            public DeployLogic Logic;
            public int StorageSlots;
            public bool AllowGround;
            public bool NeedsWorkbench;
            public bool Lockable;
            public Func<Material[]> Materials;        // deployables: submesh materials when not wood/dark wood/steel
            public Action<GameObject> Decorate;       // deployables: extra children (lights, fire)
        }

        private sealed class DoorSpec
        {
            public Style Look;
            public bool Straps;
            public float Width;
            public float Height;
            public float Bottom;
            public bool Double;
            public bool Garage;
            public bool Bars;
            public bool MetalBars;
        }

        private static readonly Rect2 DoorwayHole = new Rect2(-0.6f, 0f, 0.6f, 2.3f);
        private static readonly Rect2 WindowHole = new Rect2(-0.6f, 1.1f, 0.6f, 2.1f);
        private static readonly Rect2 FrameHole = new Rect2(-1.35f, 0f, 1.35f, 2.7f);

        [MenuItem("Sweep/Build Building Pieces", priority = 45)]
        public static void BuildMenu()
        {
            Build();
            AssetDatabase.SaveAssets();
            Debug.Log("[Sweep] Bouwdelen gebouwd.");
        }

        public static BuildingDatabase Build()
        {
            EnsureFolder(MaterialDir);
            EnsureFolder(MeshDir);
            EnsureFolder(PrefabDir);
            EnsureFolder(PieceDir);
            EnsureFolder("Assets/_Project/Resources/Sweep");

            Material[][] tierMaterials = CreateTierMaterials();
            Material steel = CreateMaterial("Build_Steel", "metal_plate_02", new Color(0.36f, 0.37f, 0.39f), 0.8f, 0.45f);

            BuildingDatabase database = AssetDatabase.LoadAssetAtPath<BuildingDatabase>(DatabasePath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<BuildingDatabase>();
                AssetDatabase.CreateAsset(database, DatabasePath);
            }

            database.Pieces.Clear();
            database.Tiers = CreateTiers();
            database.Rules = new BuildingRules();
            database.GhostMaterial = CreateGhostMaterial();
            database.LogicPrefab = BuildLogicPrefab();

            List<PieceSpec> specs = CreateSpecs();
            for (int i = 0; i < specs.Count; i++)
            {
                BuildingPieceDefinition piece = CreatePiece(specs[i], (ushort)(i + 1), tierMaterials, steel);
                database.Pieces.Add(piece);
            }

            EditorUtility.SetDirty(database);
            return database;
        }

        // ------------------------------------------------------------------ data

        private static List<BuildingTierDefinition> CreateTiers()
        {
            List<BuildingTierDefinition> tiers = new List<BuildingTierDefinition>
            {
                Tier(BuildTier.Twig, "Twijgen", "Een wankel frame van takken. Snel neer te zetten, valt bij de eerste klap om.", 10f, null, 0.004f, 1f, new Color(0.75f, 0.8f, 0.85f)),
                Tier(BuildTier.Wood, "Hout", "Planken op balken. Houdt handen en kleine wapens tegen.", 250f, new[] { new BuildCost("hout", 200) }, 0.004f, 3f, new Color(0.95f, 0.8f, 0.55f)),
                Tier(BuildTier.Stone, "Steen", "Gemetselde muur. Sterk tegen bijna alles behalve explosieven.", 500f, new[] { new BuildCost("steen", 300) }, 0.004f, 5f, new Color(0.82f, 0.86f, 0.9f)),
                Tier(BuildTier.Metal, "Metaal", "Plaatstaal in een stalen frame.", 1000f, new[] { new BuildCost("metaalfragmenten", 200) }, 0.004f, 8f, new Color(0.9f, 0.62f, 0.45f)),
                Tier(BuildTier.Armored, "Gepantserd", "Dikke stalen platen op een kern van staal. Het sterkste dat je kunt bouwen.", 2000f, new[] { new BuildCost("hoogwaardig_metaal", 25) }, 0.004f, 12f, new Color(0.65f, 0.85f, 1f))
            };
            tiers[(int)BuildTier.Metal].NeedsWorkbench = true;
            tiers[(int)BuildTier.Armored].NeedsWorkbench = true;
            return tiers;
        }

        private static BuildingTierDefinition Tier(BuildTier tier, string name, string description, float health, BuildCost[] cost, float upkeep, float decayHours, Color tint)
        {
            BuildingTierDefinition definition = new BuildingTierDefinition
            {
                Tier = tier,
                DisplayName = name,
                Description = description,
                Health = health,
                RepairCostFraction = 0.25f,
                UpkeepPerHour = upkeep,
                DecayHours = decayHours,
                BlueprintTint = tint
            };
            if (cost != null)
            {
                definition.UpgradeCost.AddRange(cost);
            }

            return definition;
        }

        private static BuildCost[] Wood(int amount) => new[] { new BuildCost("hout", amount) };

        private static List<PieceSpec> CreateSpecs()
        {
            List<PieceSpec> specs = new List<PieceSpec>();

            // Foundations
            specs.Add(new PieceSpec
            {
                Key = "foundation", Name = "Fundering", Description = "Vierkante basis van 3 bij 3 meter. Elk gebouw begint hier; zet hem op vlakke grond.",
                Category = BuildCategory.Foundations, Kind = BuildKind.Foundation, Shape = BuildShape.Square, Cost = Wood(50),
                Panels = s => Foundation(false, s), Collision = s => FoundationSolid(false),
                BoundsCenter = new Vector3(0f, -0.5f, 0f), BoundsSize = new Vector3(3f, 1f, 3f)
            });
            specs.Add(new PieceSpec
            {
                Key = "foundation_triangle", Name = "Driehoekige fundering", Description = "Driehoekige basis voor schuine hoeken en ronde vormen.",
                Category = BuildCategory.Foundations, Kind = BuildKind.Foundation, Shape = BuildShape.Triangle, Cost = Wood(25), CostScale = 0.5f,
                Panels = s => Foundation(true, s), Collision = s => FoundationSolid(true),
                BoundsCenter = new Vector3(0f, -0.5f, 0f), BoundsSize = new Vector3(3f, 1f, 2.6f)
            });
            specs.Add(new PieceSpec
            {
                Key = "foundation_steps", Name = "Funderingstrap", Description = "Drie treden tegen de buitenkant van een fundering, zodat je er makkelijk op stapt.",
                Category = BuildCategory.Foundations, Kind = BuildKind.FoundationSteps, Shape = BuildShape.Square, Cost = Wood(25), CostScale = 0.5f,
                Panels = FoundationSteps, Collision = s => StepsSolid(),
                BoundsCenter = new Vector3(0f, -0.6f, 0.6f), BoundsSize = new Vector3(3f, 1.2f, 1.2f)
            });

            // Floors
            specs.Add(new PieceSpec
            {
                Key = "floor", Name = "Vloer", Description = "Vloer op de bovenkant van muren: de basis voor een volgende verdieping.",
                Category = BuildCategory.Floors, Kind = BuildKind.Floor, Shape = BuildShape.Square, Cost = Wood(25), CostScale = 0.5f,
                Panels = s => Floor(false, null, s), BoundsCenter = new Vector3(0f, -0.1f, 0f), BoundsSize = new Vector3(3f, 0.2f, 3f)
            });
            specs.Add(new PieceSpec
            {
                Key = "floor_triangle", Name = "Driehoekige vloer", Description = "Driehoekige vloer voor schuine hoeken.",
                Category = BuildCategory.Floors, Kind = BuildKind.Floor, Shape = BuildShape.Triangle, Cost = Wood(13), CostScale = 0.25f,
                Panels = s => Floor(true, null, s), BoundsCenter = new Vector3(0f, -0.1f, 0f), BoundsSize = new Vector3(3f, 0.2f, 2.6f)
            });
            specs.Add(new PieceSpec
            {
                Key = "floor_frame", Name = "Vloerframe", Description = "Alleen de rand van een vloer. Laat ruimte voor een trap of een luik.",
                Category = BuildCategory.Floors, Kind = BuildKind.Floor, Shape = BuildShape.Square, Cost = Wood(13), CostScale = 0.25f,
                Panels = s => Floor(false, new Rect2(-1.22f, -1.22f, 1.22f, 1.22f), s), BoundsCenter = new Vector3(0f, -0.1f, 0f), BoundsSize = new Vector3(3f, 0.2f, 3f)
            });
            specs.Add(new PieceSpec
            {
                Key = "floor_opening", Name = "Vloer met trapgat", Description = "Vloer met een opening die precies boven de bovenste trap uitkomt.",
                Category = BuildCategory.Floors, Kind = BuildKind.Floor, Shape = BuildShape.Square, Cost = Wood(20), CostScale = 0.4f,
                Panels = s => Floor(false, new Rect2(-1.45f, -1.5f, -0.05f, 0.5f), s), BoundsCenter = new Vector3(0f, -0.1f, 0f), BoundsSize = new Vector3(3f, 0.2f, 3f)
            });

            // Walls
            specs.Add(WallSpec("wall", "Muur", "Volle muur van 3 meter hoog. Vloeren en daken rusten op de bovenkant.", BuildCategory.Walls, 3f, BuildOpening.None, null, 50, 1f));
            specs.Add(WallSpec("wall_half", "Halve muur", "Muur van anderhalve meter: dekking om achter te staan.", BuildCategory.Walls, 1.5f, BuildOpening.None, null, 25, 0.5f));
            specs.Add(WallSpec("wall_low", "Lage muur", "Muur tot heuphoogte. Goed als borstwering op een dak.", BuildCategory.Walls, 1f, BuildOpening.None, null, 20, 0.4f));
            specs.Add(WallSpec("wall_doorway", "Deuropening", "Muur met een opening voor een enkele deur.", BuildCategory.Doorways, 3f, BuildOpening.Doorway, DoorwayHole, 35, 0.7f));
            specs.Add(WallSpec("wall_frame", "Muurframe", "Brede opening voor een dubbele deur of een garagedeur.", BuildCategory.Doorways, 3f, BuildOpening.Frame, FrameHole, 25, 0.5f));
            specs.Add(WallSpec("wall_window", "Raamopening", "Muur met een raam op ooghoogte. Er passen tralies in.", BuildCategory.Windows, 3f, BuildOpening.Window, WindowHole, 35, 0.7f));

            // Roofs
            specs.Add(new PieceSpec
            {
                Key = "roof_flat", Name = "Plat dak", Description = "Plat dak met een lage rand. Je kunt erop lopen.",
                Category = BuildCategory.Roofs, Kind = BuildKind.Roof, Shape = BuildShape.Square, Cost = Wood(50),
                Panels = RoofFlat, BoundsCenter = new Vector3(0f, 0.1f, 0f), BoundsSize = new Vector3(3f, 0.4f, 3f)
            });
            specs.Add(new PieceSpec
            {
                Key = "roof_sloped", Name = "Schuin dak", Description = "Dak dat anderhalve meter oploopt vanaf de muur waar het op rust.",
                Category = BuildCategory.Roofs, Kind = BuildKind.Roof, Shape = BuildShape.Square, Cost = Wood(50),
                Panels = RoofSloped, BoundsCenter = new Vector3(0f, 0.75f, 0f), BoundsSize = new Vector3(3f, 1.5f, 3f)
            });
            specs.Add(new PieceSpec
            {
                Key = "roof_triangle", Name = "Driehoekig dak", Description = "Driehoekig schuin dak, past op een driehoekige vloer.",
                Category = BuildCategory.Roofs, Kind = BuildKind.Roof, Shape = BuildShape.Triangle, Cost = Wood(25), CostScale = 0.5f,
                Panels = RoofTriangle, BoundsCenter = new Vector3(0f, 0.75f, 0f), BoundsSize = new Vector3(3f, 1.5f, 2.6f)
            });
            specs.Add(new PieceSpec
            {
                Key = "roof_corner", Name = "Hoekdak", Description = "Hoekstuk dat aan twee kanten oploopt, voor de buitenhoek van een schuin dak.",
                Category = BuildCategory.Roofs, Kind = BuildKind.Roof, Shape = BuildShape.Square, Cost = Wood(50),
                Panels = RoofCorner, BoundsCenter = new Vector3(0f, 0.75f, 0f), BoundsSize = new Vector3(3f, 1.5f, 3f)
            });

            // Stairs, ramps, supports
            specs.Add(new PieceSpec
            {
                Key = "stairs", Name = "Trap", Description = "U-vormige trap naar de volgende verdieping. Laat de vloer erboven open of gebruik een vloer met trapgat.",
                Category = BuildCategory.Stairs, Kind = BuildKind.Stairs, Shape = BuildShape.Square, Cost = Wood(50),
                Panels = Stairs, Collision = s => StairsSolid(), BoundsCenter = new Vector3(0f, 1.5f, 0f), BoundsSize = new Vector3(2.9f, 2.9f, 2.9f)
            });
            specs.Add(new PieceSpec
            {
                Key = "ramp", Name = "Helling", Description = "Loopt anderhalve meter af vanaf de rand van een fundering of vloer.",
                Category = BuildCategory.Ramps, Kind = BuildKind.Ramp, Shape = BuildShape.Square, Cost = Wood(50),
                Panels = Ramp, BoundsCenter = new Vector3(0f, -0.75f, 0f), BoundsSize = new Vector3(3f, 1.5f, 3f)
            });
            specs.Add(new PieceSpec
            {
                Key = "pillar", Name = "Pilaar", Description = "Staander op de hoek van een fundering of vloer.",
                Category = BuildCategory.Supports, Kind = BuildKind.Pillar, Shape = BuildShape.Square, Cost = Wood(13), CostScale = 0.25f,
                Panels = Pillar, BoundsCenter = new Vector3(0f, 1.5f, 0f), BoundsSize = new Vector3(0.3f, 3f, 0.3f)
            });

            // Doors and window bars: fixed tier, they sit in a wall opening.
            specs.Add(DoorSpecOf("door_wood", "Houten deur", "Eenvoudige deur van planken. Open en dicht met de interactietoets.", BuildOpening.Doorway, BuildTier.Wood, Wood(300), 0.8f,
                new DoorSpec { Look = Style.Wood, Width = 1.18f, Height = 2.28f }));
            specs.Add(DoorSpecOf("door_reinforced", "Versterkte deur", "Houten deur met stalen banden. Veel sterker dan een gewone houten deur.", BuildOpening.Doorway, BuildTier.Metal,
                new[] { new BuildCost("hout", 200), new BuildCost("metaalfragmenten", 100) }, 0.5f, new DoorSpec { Look = Style.Wood, Straps = true, Width = 1.18f, Height = 2.28f }));
            specs.Add(DoorSpecOf("door_metal", "Metalen deur", "Deur van plaatstaal in een stalen frame.", BuildOpening.Doorway, BuildTier.Metal,
                new[] { new BuildCost("metaalfragmenten", 150) }, 0.8f, new DoorSpec { Look = Style.Metal, Width = 1.18f, Height = 2.28f }));
            specs.Add(DoorSpecOf("door_double", "Dubbele deur", "Twee houten deuren met stalen banden voor een muurframe.", BuildOpening.Frame, BuildTier.Wood,
                new[] { new BuildCost("hout", 350), new BuildCost("metaalfragmenten", 50) }, 1.2f, new DoorSpec { Look = Style.Wood, Straps = true, Double = true, Width = 2.68f, Height = 2.68f }));
            specs.Add(DoorSpecOf("door_garage", "Garagedeur", "Brede stalen roldeur voor een muurframe.", BuildOpening.Frame, BuildTier.Metal,
                new[] { new BuildCost("metaalfragmenten", 300) }, 0.6f, new DoorSpec { Look = Style.Metal, Garage = true, Width = 2.68f, Height = 2.68f }));
            specs.Add(DoorSpecOf("bars_wood", "Houten tralies", "Houten spijlen voor een raamopening.", BuildOpening.Window, BuildTier.Wood, Wood(50), 0.3f,
                new DoorSpec { Look = Style.Wood, Bars = true, Width = 1.2f, Height = 1f, Bottom = 1.1f }));
            specs.Add(DoorSpecOf("bars_metal", "Metalen tralies", "Stalen spijlen voor een raamopening. Je kunt er nog door schieten.", BuildOpening.Window, BuildTier.Metal,
                new[] { new BuildCost("metaalfragmenten", 25) }, 0.3f, new DoorSpec { Look = Style.Metal, Bars = true, MetalBars = true, Width = 1.2f, Height = 1f, Bottom = 1.1f }));
            specs[specs.Count - 1].Category = BuildCategory.Windows;
            specs[specs.Count - 2].Category = BuildCategory.Windows;

            // Deployables: they stand on a foundation or floor and keep their own (wooden) tier. New pieces go
            // at the end: ids are their position in this list.
            specs.Add(new PieceSpec
            {
                Key = "territory_core", Name = "Territory Core",
                Description = "Kast die het land eromheen claimt: binnen de straal bouwen alleen geautoriseerde spelers. Leg grondstoffen erin om het onderhoud te betalen, anders vervalt je gebouw.",
                Category = BuildCategory.Utility, Kind = BuildKind.Deployable, Cost = Wood(1000), CostScale = 0.5f, Upgradeable = false, FixedTier = BuildTier.Wood,
                Model = DeployableShapes.TerritoryCore, Logic = DeployLogic.TerritoryCore, StorageSlots = 24,
                BoundsCenter = new Vector3(0f, 0.675f, 0f), BoundsSize = new Vector3(0.96f, 1.35f, 0.6f)
            });
            specs.Add(new PieceSpec
            {
                Key = "box_small", Name = "Kleine houten kist", Description = "Kist van planken met stalen hoeken. Twaalf vakken opslag.",
                Category = BuildCategory.Storage, Kind = BuildKind.Deployable, Cost = Wood(100), CostScale = 0.4f, Upgradeable = false, FixedTier = BuildTier.Wood,
                Model = detailed => DeployableShapes.StorageBox(0.9f, 0.55f, 0.6f, false, detailed), Logic = DeployLogic.Storage, StorageSlots = 12, AllowGround = true,
                BoundsCenter = new Vector3(0f, 0.28f, 0f), BoundsSize = new Vector3(0.94f, 0.56f, 0.64f)
            });
            specs.Add(new PieceSpec
            {
                Key = "box_large", Name = "Grote houten kist", Description = "Grote kist met stalen banden. Dertig vakken opslag.",
                Category = BuildCategory.Storage, Kind = BuildKind.Deployable, Cost = new[] { new BuildCost("hout", 250), new BuildCost("metaalfragmenten", 50) }, CostScale = 0.8f,
                Upgradeable = false, FixedTier = BuildTier.Wood,
                Model = detailed => DeployableShapes.StorageBox(1.5f, 0.8f, 0.85f, true, detailed), Logic = DeployLogic.Storage, StorageSlots = 30, AllowGround = true,
                BoundsCenter = new Vector3(0f, 0.4f, 0f), BoundsSize = new Vector3(1.56f, 0.82f, 0.9f)
            });
            specs.Add(new PieceSpec
            {
                Key = "workbench", Name = "Werkbank", Description = "Zware werkbank met bankschroef en gereedschap. Binnen 30 m ervan kun je metalen en gepantserde bouwdelen maken.",
                Category = BuildCategory.Utility, Kind = BuildKind.Deployable, Cost = new[] { new BuildCost("hout", 500), new BuildCost("metaalfragmenten", 100) }, CostScale = 0.8f,
                Upgradeable = false, FixedTier = BuildTier.Wood, AllowGround = true,
                Model = DeployableShapes.Workbench,
                BoundsCenter = new Vector3(0f, 0.85f, 0f), BoundsSize = new Vector3(1.74f, 1.7f, 0.86f)
            });
            specs.Add(new PieceSpec
            {
                Key = "furnace", Name = "Oven", Description = "Stenen smeltoven. Leg hout als brandstof en metaalerts erin en zet hem aan: erts wordt metaalfragmenten, daarna worden fragmenten hoogwaardig metaal.",
                Category = BuildCategory.Utility, Kind = BuildKind.Deployable, Cost = new[] { new BuildCost("steen", 300), new BuildCost("hout", 100) }, CostScale = 0.8f,
                Upgradeable = false, FixedTier = BuildTier.Stone, AllowGround = true, Logic = DeployLogic.Smelter, StorageSlots = 6,
                Model = DeployableShapes.Furnace, Materials = FurnaceMaterials, Decorate = AddFurnaceFire,
                BoundsCenter = new Vector3(0f, 0.65f, 0f), BoundsSize = new Vector3(1.16f, 1.3f, 1.06f)
            });
            specs.Add(new PieceSpec
            {
                Key = "lantern", Name = "Lantaarnpaal", Description = "Houten paal met een lantaarn. Gaat vanzelf aan als het donker wordt.",
                Category = BuildCategory.Utility, Kind = BuildKind.Deployable, Cost = new[] { new BuildCost("hout", 75), new BuildCost("metaalfragmenten", 25) }, CostScale = 0.3f,
                Upgradeable = false, FixedTier = BuildTier.Wood, AllowGround = true,
                Model = DeployableShapes.LanternPost, Materials = LanternMaterials, Decorate = AddLanternLight,
                BoundsCenter = new Vector3(0f, 0.85f, 0.1f), BoundsSize = new Vector3(0.6f, 1.7f, 0.8f)
            });
            specs.Add(new PieceSpec
            {
                Key = "sleeping_bag", Name = "Slaapzak", Description = "Leg je slaapzak neer: na je dood kun je hier opnieuw beginnen (met een wachttijd tussen twee keer).",
                Category = BuildCategory.Utility, Kind = BuildKind.Deployable, Cost = new[] { new BuildCost("slaapzak", 1) }, CostScale = 0.2f,
                Upgradeable = false, FixedTier = BuildTier.Wood, AllowGround = true,
                Model = DeployableShapes.SleepingBag, Materials = BagMaterials,
                BoundsCenter = new Vector3(0f, 0.09f, 0.05f), BoundsSize = new Vector3(0.8f, 0.18f, 2.1f)
            });

            foreach (PieceSpec spec in specs)
            {
                if (spec.Door != null && !spec.Door.Bars || spec.Key == "box_small" || spec.Key == "box_large" || spec.Key == "territory_core")
                {
                    spec.Lockable = true;
                }

                if (spec.Key == "door_reinforced" || spec.Key == "door_metal" || spec.Key == "door_garage" || spec.Key == "bars_metal")
                {
                    spec.NeedsWorkbench = true;
                }
            }

            return specs;
        }

        // ------------------------------------------------------------------ deployable looks

        private static Material steelMaterial;
        private static Material[][] tierMaterialSet;

        private static Material[] FurnaceMaterials()
        {
            Material soot = CreateMaterial("Build_Soot", "rock_wall_10", new Color(0.09f, 0.085f, 0.08f), 0f, 0.05f);
            return new[] { tierMaterialSet[2][1], soot, steelMaterial, tierMaterialSet[2][0] };
        }

        private static Material[] LanternMaterials()
        {
            Material glass = CreateMaterial("Build_LanternGlass", "metal_plate_02", new Color(0.95f, 0.78f, 0.45f), 0f, 0.85f);
            glass.SetTexture("_BumpMap", null);
            glass.SetTexture("_BaseMap", null);
            glass.DisableKeyword("_NORMALMAP");
            glass.EnableKeyword("_EMISSION");
            glass.SetColor("_EmissionColor", Color.black);
            glass.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return new[] { tierMaterialSet[1][0], tierMaterialSet[1][1], steelMaterial, glass };
        }

        private static Material[] BagMaterials()
        {
            Material fabric = CreateMaterial("Build_BagFabric", "rough_linen", new Color(0.36f, 0.39f, 0.27f), 0f, 0.08f);
            return new[] { fabric, fabric, steelMaterial, fabric };
        }

        private static Material FireMaterial()
        {
            Material fire = CreateMaterial("Build_Fire", "rock_wall_10", new Color(0.05f, 0.02f, 0.01f), 0f, 0.2f);
            fire.SetTexture("_BumpMap", null);
            fire.SetTexture("_BaseMap", null);
            fire.DisableKeyword("_NORMALMAP");
            fire.EnableKeyword("_EMISSION");
            fire.SetColor("_EmissionColor", new Color(1f, 0.42f, 0.12f) * 6f);
            fire.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(fire);
            return fire;
        }

        private static void AddFurnaceFire(GameObject root)
        {
            GameObject fire = new GameObject("Fire");
            fire.transform.SetParent(root.transform, false);
            Mesh mesh = SaveMesh(DeployableShapes.FurnaceFire(), MeshDir + "/furnace_fire.asset", "furnace_fire");
            fire.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = fire.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = FireMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObject lightObject = new GameObject("FireLight");
            lightObject.transform.SetParent(fire.transform, false);
            lightObject.transform.localPosition = new Vector3(0f, 0.32f, 0.62f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.25f);
            light.range = 4.5f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;
            fire.AddComponent<FireFlicker>().Setup(light, 1.6f, 4.5f);
            fire.SetActive(false);
        }

        private static void AddLanternLight(GameObject root)
        {
            GameObject lightObject = new GameObject("Light");
            lightObject.transform.SetParent(root.transform, false);
            lightObject.transform.localPosition = DeployableShapes.LanternLight;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.72f, 0.42f);
            light.range = 10f;
            light.intensity = 3f;
            // No shadows: the lantern's own glass and frame would shadow the light inside it, and many lanterns
            // with point shadows overflow URP's shadow atlas.
            light.shadows = LightShadows.None;
            light.enabled = false;
            Renderer glass = root.transform.Find("Model").GetComponent<Renderer>();
            root.AddComponent<BuildingLight>().Setup(light, glass, 3f);
        }

        private static PieceSpec WallSpec(string key, string name, string description, BuildCategory category, float height, BuildOpening opening, Rect2? hole, int wood, float scale)
        {
            return new PieceSpec
            {
                Key = key, Name = name, Description = description, Category = category, Kind = BuildKind.Wall, Shape = BuildShape.Square,
                Height = height, Opening = opening, Cost = Wood(wood), CostScale = scale,
                Panels = s => Wall(height, hole, s), BoundsCenter = new Vector3(0f, height * 0.5f, 0f), BoundsSize = new Vector3(2.9f, height - 0.1f, 0.3f)
            };
        }

        private static PieceSpec DoorSpecOf(string key, string name, string description, BuildOpening opening, BuildTier tier, BuildCost[] cost, float healthScale, DoorSpec door)
        {
            return new PieceSpec
            {
                Key = key, Name = name, Description = description, Category = BuildCategory.Doors, Kind = BuildKind.Door, Shape = BuildShape.Square,
                Opening = opening, Cost = cost, CostScale = healthScale, Upgradeable = false, FixedTier = tier, Door = door,
                BoundsCenter = new Vector3(0f, door.Bottom + door.Height * 0.5f, 0f), BoundsSize = new Vector3(door.Width, door.Height, 0.2f)
            };
        }

        // ------------------------------------------------------------------ collision shapes

        private static MeshData FoundationSolid(bool triangle)
        {
            MeshData mesh = new MeshData();
            Prism(mesh, 0, Cell(triangle), new Frame(Vector3.zero, Vector3.right, Vector3.forward, Vector3.up), -FoundationDepth, 0f, new UvMap(Vector3.right, 1f, Vector2.zero));
            return mesh;
        }

        private static MeshData StepsSolid()
        {
            MeshData mesh = new MeshData();
            for (int k = 0; k < 3; k++)
            {
                float top = -0.3f * (k + 1);
                Box(mesh, 0, new Vector3(0f, (top - FoundationDepth) * 0.5f, 0.4f * k + 0.2f), new Vector3(3f, top + FoundationDepth, 0.4f), new UvMap(Vector3.right, 1f, Vector2.zero));
            }

            return mesh;
        }

        private static MeshData StairsSolid()
        {
            MeshData mesh = new MeshData();
            RampSolid(mesh, 0.05f, 1.45f, new Vector2(-1.5f, 0f), new Vector2(0.5f, 1.5f), 0.15f);
            RampSolid(mesh, -1.45f, -0.05f, new Vector2(0.5f, 1.5f), new Vector2(-1.5f, 3f), 0.15f);
            Box(mesh, 0, new Vector3(0f, 1.42f, 1f), new Vector3(2.9f, 0.16f, 1f), new UvMap(Vector3.right, 1f, Vector2.zero));
            return mesh;
        }

        // ------------------------------------------------------------------ pieces

        private static BuildingPieceDefinition CreatePiece(PieceSpec spec, ushort id, Material[][] tierMaterials, Material steel)
        {
            string path = PieceDir + "/" + spec.Key + ".asset";
            BuildingPieceDefinition piece = AssetDatabase.LoadAssetAtPath<BuildingPieceDefinition>(path);
            if (piece == null)
            {
                AssetDatabase.DeleteAsset(path); // an older broken asset of the same name
                piece = ScriptableObject.CreateInstance<BuildingPieceDefinition>();
                AssetDatabase.CreateAsset(piece, path);
            }

            piece.Id = id;
            piece.Key = spec.Key;
            piece.DisplayName = spec.Name;
            piece.Description = spec.Description;
            piece.Category = spec.Category;
            piece.Kind = spec.Kind;
            piece.Shape = spec.Shape;
            piece.Height = spec.Height;
            piece.Opening = spec.Opening;
            piece.BoundsCenter = spec.BoundsCenter;
            piece.BoundsSize = spec.BoundsSize;
            piece.Cost = new List<BuildCost>(spec.Cost);
            piece.CostScale = spec.CostScale;
            piece.HealthScale = spec.Door != null ? spec.CostScale : Mathf.Max(0.4f, spec.CostScale);
            piece.Upgradeable = spec.Upgradeable;
            piece.FixedTier = spec.FixedTier;
            piece.TierPrefabs = new GameObject[5];
            piece.Logic = spec.Logic;
            piece.StorageSlots = spec.StorageSlots;
            piece.AllowGround = spec.AllowGround;
            piece.NeedsWorkbench = spec.NeedsWorkbench;
            piece.Lockable = spec.Lockable;

            MeshData drawing;
            if (spec.Model != null)
            {
                tierMaterialSet = tierMaterials;
                steelMaterial = steel;
                Material[] materials = spec.Materials != null ? spec.Materials() : new[] { tierMaterials[1][0], tierMaterials[1][1], steel };
                piece.TierPrefabs[(int)spec.FixedTier] = BuildModelPrefab(spec, materials);
                drawing = spec.Model(false);
            }
            else if (spec.Door != null)
            {
                int tier = (int)spec.FixedTier;
                Material[] materials = DoorMaterials(spec.Door, tierMaterials, steel);
                piece.TierPrefabs[tier] = BuildDoorPrefab(spec, materials, out drawing);
            }
            else
            {
                for (int t = 0; t < Tiers.Length; t++)
                {
                    piece.TierPrefabs[t] = BuildPiecePrefab(spec, Tiers[t], tierMaterials[t]);
                }

                drawing = new MeshData();
                System.Random random = new System.Random(1);
                foreach (Panel panel in spec.Panels(Style.Drawing))
                {
                    Render(drawing, panel, Style.Drawing, random);
                }
            }

            List<Vector3> lines = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            FeatureEdges(drawing, 25f, lines, normals);
            piece.DrawingLines = lines.ToArray();
            piece.DrawingNormals = normals.ToArray();
            piece.DrawingSize = SizeOf(drawing);
            EditorUtility.SetDirty(piece);
            return piece;
        }

        private static GameObject BuildPiecePrefab(PieceSpec spec, Style style, Material[] materials)
        {
            MeshData render = new MeshData();
            System.Random random = new System.Random(spec.Key.GetHashCode() ^ ((int)style * 7919));
            List<Panel> panels = spec.Panels(style);
            foreach (Panel panel in panels)
            {
                Render(render, panel, style, random);
            }

            MeshData collision = spec.Collision != null ? spec.Collision(style) : null;
            if (collision == null)
            {
                collision = new MeshData();
                foreach (Panel panel in panels)
                {
                    Solid(collision, panel);
                }
            }

            string name = spec.Key + "_" + style;
            Mesh mesh = SaveMesh(render, MeshDir + "/" + name + ".asset", name);
            Mesh collider = SaveMesh(collision, MeshDir + "/" + name + "_col.asset", name + "_col");

            GameObject root = new GameObject(name);
            GameObject model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = model.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = Slice(materials, mesh.subMeshCount);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            root.AddComponent<MeshCollider>().sharedMesh = collider;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + name + ".prefab");
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ deployables

        private static GameObject BuildModelPrefab(PieceSpec spec, Material[] materials)
        {
            Mesh mesh = SaveMesh(spec.Model(true), MeshDir + "/" + spec.Key + ".asset", spec.Key);
            GameObject root = new GameObject(spec.Key);
            GameObject model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = model.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = Slice(materials, mesh.subMeshCount);
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = spec.BoundsCenter;
            box.size = spec.BoundsSize;
            spec.Decorate?.Invoke(root);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + spec.Key + ".prefab");
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>The networked object every storage box / territory core gets on top of its piece.</summary>
        private static GameObject BuildLogicPrefab()
        {
            GameObject root = new GameObject("BuildingLogic");
            root.AddComponent<Unity.Netcode.NetworkObject>();
            BoxCollider trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = Vector3.one;
            root.AddComponent<Sweep.Items.ItemContainer>();
            root.AddComponent<BuildingLogic>();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, LogicPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ doors

        private static Material[] DoorMaterials(DoorSpec door, Material[][] tierMaterials, Material steel)
        {
            Material[] look = tierMaterials[door.Look == Style.Metal ? 3 : 1];
            return new[] { look[0], look[1], steel };
        }

        private static GameObject BuildDoorPrefab(PieceSpec spec, Material[] materials, out MeshData drawing)
        {
            DoorSpec door = spec.Door;
            drawing = new MeshData();
            GameObject root = new GameObject(spec.Key);
            System.Random random = new System.Random(spec.Key.GetHashCode());

            if (door.Bars)
            {
                MeshData bars = new MeshData();
                BuildBars(bars, door, random);
                BuildBars(drawing, door, new System.Random(1));
                Mesh mesh = SaveMesh(bars, MeshDir + "/" + spec.Key + ".asset", spec.Key);
                AddModel(root.transform, mesh, materials);
                BoxCollider box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, door.Bottom + door.Height * 0.5f, 0f);
                box.size = new Vector3(door.Width, door.Height, 0.08f);
            }
            else if (door.Double)
            {
                float leaf = door.Width * 0.5f - 0.01f;
                for (int side = 0; side < 2; side++)
                {
                    float hinge = side == 0 ? -door.Width * 0.5f : door.Width * 0.5f;
                    MeshData leafMesh = new MeshData();
                    BuildLeaf(leafMesh, door, leaf, side == 1, random, true);
                    BuildLeaf(drawing, door, leaf, side == 1, new System.Random(1), false, new Vector3(hinge, 0f, 0f));
                    Mesh mesh = SaveMesh(leafMesh, MeshDir + "/" + spec.Key + "_" + side + ".asset", spec.Key + "_" + side);
                    AddLeaf(root.transform, mesh, materials, new Vector3(hinge, 0f, 0f), DoorLeaf.Motion.Swing, side == 0 ? -95f : 95f, leaf, door.Height, side == 1);
                }
            }
            else if (door.Garage)
            {
                MeshData leafMesh = new MeshData();
                BuildGarage(leafMesh, door, random);
                BuildGarage(drawing, door, new System.Random(1), new Vector3(0f, door.Height + 0.01f, 0f));
                Mesh mesh = SaveMesh(leafMesh, MeshDir + "/" + spec.Key + ".asset", spec.Key);
                AddLeaf(root.transform, mesh, materials, new Vector3(0f, door.Height + 0.01f, 0f), DoorLeaf.Motion.Roll, 0f, door.Width, door.Height, false);
            }
            else
            {
                float hinge = -door.Width * 0.5f;
                MeshData leafMesh = new MeshData();
                BuildLeaf(leafMesh, door, door.Width - 0.01f, false, random, true);
                BuildLeaf(drawing, door, door.Width - 0.01f, false, new System.Random(1), false, new Vector3(hinge, 0f, 0f));
                Mesh mesh = SaveMesh(leafMesh, MeshDir + "/" + spec.Key + ".asset", spec.Key);
                AddLeaf(root.transform, mesh, materials, new Vector3(hinge, 0f, 0f), DoorLeaf.Motion.Swing, -95f, door.Width - 0.01f, door.Height, false);
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + spec.Key + ".prefab");
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        // A leaf in hinge space: x from 0 to width (or to -width when mirrored), y up, centred on z = 0.
        private static void BuildLeaf(MeshData mesh, DoorSpec door, float width, bool mirrored, System.Random random, bool detailed, Vector3 offset = default)
        {
            Vector3 u = mirrored ? Vector3.left : Vector3.right;
            Frame frame = new Frame(offset, u, Vector3.up, mirrored ? Vector3.back : Vector3.forward);
            Panel panel = new Panel { Outline = RectPolygon(0.01f, 0.02f, width - 0.01f, door.Height), Frame = frame, W0 = -0.035f, W1 = 0.035f, AlongV = true };
            Style style = detailed ? door.Look : Style.Drawing;
            if (door.Look == Style.Metal && !detailed)
            {
                style = Style.Metal;
            }

            Render(mesh, panel, style, random);
            UvMap steelMap = new UvMap(u, 1f, Vector2.zero);
            if (door.Straps)
            {
                foreach (float y in new[] { 0.3f, door.Height * 0.5f, door.Height - 0.3f })
                {
                    List<Vector2> strap = RectPolygon(0.03f, y - 0.05f, width - 0.03f, y + 0.05f);
                    Prism(mesh, 2, strap, frame, 0.035f, 0.045f, steelMap, detailed ? 0.003f : 0f);
                    Prism(mesh, 2, strap, frame, -0.045f, -0.035f, steelMap, detailed ? 0.003f : 0f);
                    if (detailed)
                    {
                        for (float x = 0.12f; x < width - 0.05f; x += 0.32f)
                        {
                            Prism(mesh, 2, RectPolygon(x - 0.015f, y - 0.015f, x + 0.015f, y + 0.015f), frame, 0.045f, 0.055f, steelMap);
                        }
                    }
                }
            }

            // Handle on both faces.
            float hx = width - 0.12f;
            foreach (float side in new[] { 1f, -1f })
            {
                float w0 = side > 0f ? 0.035f : -0.095f;
                Prism(mesh, 2, RectPolygon(hx - 0.02f, 0.95f, hx + 0.02f, 1.13f), frame, w0, w0 + 0.06f, steelMap, detailed ? 0.006f : 0f);
            }
        }

        private static void BuildGarage(MeshData mesh, DoorSpec door, System.Random random, Vector3 offset = default)
        {
            Frame frame = new Frame(offset, Vector3.right, Vector3.up, Vector3.forward);
            Panel panel = new Panel { Outline = RectPolygon(-door.Width * 0.5f, -door.Height, door.Width * 0.5f, -0.02f), Frame = frame, W0 = -0.04f, W1 = 0.04f, AlongV = true };
            Render(mesh, panel, Style.Metal, random);
            UvMap steelMap = new UvMap(Vector3.right, 1f, Vector2.zero);
            Prism(mesh, 2, RectPolygon(-0.25f, -door.Height + 0.1f, 0.25f, -door.Height + 0.16f), frame, 0.04f, 0.07f, steelMap);
        }

        private static void BuildBars(MeshData mesh, DoorSpec door, System.Random random)
        {
            float top = door.Bottom + door.Height;
            float half = door.Width * 0.5f;
            if (door.MetalBars)
            {
                for (int i = 0; i < 6; i++)
                {
                    float x = -half + 0.1f + i * (door.Width - 0.2f) / 5f;
                    Rod(mesh, 2, new Vector3(x, door.Bottom, 0f), new Vector3(x, top, 0f), 0.018f, 8, new UvMap(Vector3.up, 1f, Vector2.zero), random);
                }

                foreach (float y in new[] { door.Bottom + 0.3f, top - 0.3f })
                {
                    Box(mesh, 1, new Vector3(0f, y, 0f), new Vector3(door.Width, 0.05f, 0.025f), new UvMap(Vector3.right, 1f, Vector2.zero));
                }
            }
            else
            {
                UvMap map = new UvMap(Vector3.up, 1.5f, Vector2.zero);
                for (int i = 0; i < 5; i++)
                {
                    float x = -half + 0.12f + i * (door.Width - 0.24f) / 4f;
                    Box(mesh, 0, new Vector3(x, door.Bottom + door.Height * 0.5f, 0f), new Vector3(0.07f, door.Height, 0.07f), map, 0.01f);
                }

                foreach (float y in new[] { door.Bottom + 0.28f, top - 0.28f })
                {
                    Box(mesh, 1, new Vector3(0f, y, -0.06f), new Vector3(door.Width, 0.1f, 0.05f), new UvMap(Vector3.right, 1.5f, Vector2.zero), 0.008f);
                }
            }
        }

        private static void AddLeaf(Transform root, Mesh mesh, Material[] materials, Vector3 hinge, DoorLeaf.Motion motion, float angle, float width, float height, bool mirrored)
        {
            GameObject leaf = new GameObject("Leaf");
            leaf.transform.SetParent(root, false);
            leaf.transform.localPosition = hinge;
            DoorLeaf door = leaf.AddComponent<DoorLeaf>();
            door.Mode = motion;
            door.OpenAngle = angle;
            AddModel(leaf.transform, mesh, materials);
            BoxCollider box = leaf.AddComponent<BoxCollider>();
            if (motion == DoorLeaf.Motion.Roll)
            {
                box.center = new Vector3(0f, -height * 0.5f, 0f);
                box.size = new Vector3(width, height, 0.08f);
            }
            else
            {
                box.center = new Vector3((mirrored ? -1f : 1f) * width * 0.5f, height * 0.5f + 0.01f, 0f);
                box.size = new Vector3(width, height, 0.08f);
            }
        }

        private static void AddModel(Transform parent, Mesh mesh, Material[] materials)
        {
            GameObject model = new GameObject("Model");
            model.transform.SetParent(parent, false);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = model.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = Slice(materials, mesh.subMeshCount);
        }

        // ------------------------------------------------------------------ assets

        private static Material[] Slice(Material[] materials, int count)
        {
            Material[] output = new Material[Mathf.Max(1, count)];
            for (int i = 0; i < output.Length; i++)
            {
                output[i] = materials[Mathf.Min(i, materials.Length - 1)];
            }

            return output;
        }

        private static Vector3 SizeOf(MeshData data)
        {
            if (data.Vertices.Count == 0)
            {
                return Vector3.one;
            }

            Bounds bounds = new Bounds(data.Vertices[0], Vector3.zero);
            foreach (Vector3 v in data.Vertices)
            {
                bounds.Encapsulate(v);
            }

            return bounds.size;
        }

        private static Mesh SaveMesh(MeshData data, string path, string name)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool created = mesh == null;
            if (created)
            {
                mesh = new Mesh();
            }

            mesh.Clear();
            mesh.name = name;
            mesh.indexFormat = data.Vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(data.Vertices);
            mesh.SetNormals(data.Normals);
            mesh.SetUVs(0, data.Uvs);
            int count = data.SubmeshCount;
            mesh.subMeshCount = count;
            for (int i = 0; i < count; i++)
            {
                mesh.SetTriangles(data.Triangles[i], i);
            }

            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(false);
            if (created)
            {
                AssetDatabase.CreateAsset(mesh, path);
            }

            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static Material[][] CreateTierMaterials()
        {
            return new[]
            {
                new[]
                {
                    CreateMaterial("Build_Twig", "pine_bark", new Color(0.85f, 0.78f, 0.7f), 0f, 0.12f),
                    CreateMaterial("Build_Twig_Dark", "pine_bark", new Color(0.62f, 0.55f, 0.48f), 0f, 0.1f)
                },
                new[]
                {
                    CreateMaterial("Build_Wood", "rough_wood", new Color(0.82f, 0.74f, 0.66f), 0f, 0.18f),
                    CreateMaterial("Build_Wood_Dark", "rough_wood", new Color(0.55f, 0.46f, 0.39f), 0f, 0.15f)
                },
                new[]
                {
                    CreateMaterial("Build_Stone", "rock_wall_10", new Color(0.86f, 0.85f, 0.83f), 0f, 0.12f),
                    CreateMaterial("Build_Stone_Trim", "rock_wall_10", new Color(0.66f, 0.65f, 0.63f), 0f, 0.14f)
                },
                new[]
                {
                    CreateMaterial("Build_Metal", "rusty_metal_sheet", new Color(0.9f, 0.86f, 0.82f), 0.45f, 0.3f),
                    CreateMaterial("Build_Metal_Frame", "metal_plate_02", new Color(0.42f, 0.42f, 0.43f), 0.75f, 0.38f)
                },
                new[]
                {
                    CreateMaterial("Build_Armored", "metal_plate_02", new Color(0.62f, 0.64f, 0.67f), 0.85f, 0.42f),
                    CreateMaterial("Build_Armored_Core", "rusty_metal_sheet", new Color(0.45f, 0.42f, 0.4f), 0.6f, 0.3f)
                }
            };
        }

        private static Material CreateMaterial(string name, string texture, Color tint, float metallic, float smoothness)
        {
            string path = MaterialDir + "/" + name + ".mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureDir + "/" + texture + "_diff.jpg");
            Texture2D normal = LoadNormalMap(TextureDir + "/" + texture + "_nor.jpg");
            material.SetTexture("_BaseMap", albedo);
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", 1f);
                material.EnableKeyword("_NORMALMAP");
            }

            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Texture2D LoadNormalMap(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                return null;
            }

            if (importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material CreateGhostMaterial()
        {
            string path = MaterialDir + "/Build_Ghost.mat";
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(GhostShaderPath);
            if (shader == null)
            {
                shader = Shader.Find("Sweep/BuildGhost");
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
