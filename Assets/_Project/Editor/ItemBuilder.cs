using System.Collections.Generic;
using System.IO;
using Sweep.Combat;
using Sweep.Items;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sweep.EditorTools
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class ItemBuilder
    {
        private const string Root = "Assets/_Project";
        private const string ItemDir = Root + "/Items";
        private const string ModelDir = ItemDir + "/Models";
        private const string PrefabDir = ItemDir + "/Prefabs";
        private const string DataDir = ItemDir + "/Data";
        private const string LootDir = ItemDir + "/Loot";
        private const string PictureDir = ItemDir + "/Pictures";
        private const string MaterialDir = ItemDir + "/Materials";
        private const string DatabasePath = Root + "/Resources/Sweep/ItemDatabase.asset";
        private const int PictureSize = 256;
        private const int PictureLayer = 31;

        public sealed class Result
        {
            public ItemDatabase Database;
            public readonly Dictionary<string, ItemDefinition> Items = new Dictionary<string, ItemDefinition>();
            public readonly Dictionary<string, LootTable> Tables = new Dictionary<string, LootTable>();
        }

        private sealed class Spec
        {
            public string Key;
            public string Name;
            public string Description;
            public ItemCategory Category;
            public string Model;
            public float Size;
            public int Stack = 1;
            public float Weight = 0.2f;
            public Vector3 Rotation = new Vector3(20f, -35f, 0f);
            public WeaponDefinition Weapon;
            public AmmoType Ammo = AmmoType.None;
            public int Uses = 1;
            public float UseTime = 2f;
            public float Energy;
            public float Water;
            public float Heal;
            public int StopBleeding;
            public float Sickness;
            public string Empty;
            public float Fresh;
            public WearSlot Wear = WearSlot.None;
            public int Extra;
            public bool Outfit;
            /// <summary>Magazijn: het wapen waar het model (losse Mag uit het Weapons Pack) vandaan komt.</summary>
            public WeaponDefinition MagazineOf;
            public int MagazineCapacity;
            public AmmoType MagazineAmmo = AmmoType.None;
            public float MagazineStretch = 1f;
            /// <summary>Eigen textuur naast het model (bv. de munitiedoosjes), anders het pallet-materiaal.</summary>
            public string Texture;
            public float GatherPower;
            public float WoodEfficiency = 1f;
            public float StoneEfficiency = 1f;
            public float YieldMultiplier = 1f;
            public float SwingInterval = 1f;
            public int Durability;
            public Color Tint = Color.white;
            public float Metallic;
            public float Smoothness = 0.15f;
            public Vector3 HoldOffset = new Vector3(0f, -0.11f, -0.05f);
            public Vector3 HoldRotation = new Vector3(0f, -90f, -35f);
            /// <summary>Wapen-onderdeel (demper/red dot/camo) en welk camo-patroon.</summary>
            public AttachmentKind Attachment = AttachmentKind.None;
            public int Camo;
            public float WeaponRepair;
        }

        private const string DemperModel = "__demper";
        private const string RedDotModel = "__reddot";
        private const string CamoModel = "__camo";
        private const string ScopeModel = "__scope";
        private const string CardModel = "__kaart";
        private const string AttachmentModelDir = "Assets/_Project/Items/Models/Attachments";

        private static Material pallet;
        private static Material campfire;

        public static Result Build(WeaponBuilder.Result weapons)
        {
            EnsureFolder(PrefabDir);
            EnsureFolder(DataDir);
            EnsureFolder(LootDir);
            EnsureFolder(PictureDir);
            EnsureFolder(MaterialDir);
            EnsureFolder(Root + "/Resources/Sweep");

            pallet = CreateMaterial("Item_Pallet", ModelDir + "/T_Pallet.png");
            campfire = CreateMaterial("Item_Campfire", ModelDir + "/T_Campfire.png");

            List<Spec> specs = CreateSpecs(weapons);
            Result result = new Result();
            ushort id = 1;
            foreach (Spec spec in specs)
            {
                ItemDefinition item = CreateItem(spec, id++);
                result.Items[spec.Key] = item;
            }

            foreach (Spec spec in specs)
            {
                if (!string.IsNullOrEmpty(spec.Empty) && result.Items.TryGetValue(spec.Empty, out ItemDefinition empty))
                {
                    result.Items[spec.Key].EmptyResult = empty;
                    EditorUtility.SetDirty(result.Items[spec.Key]);
                }
            }

            RenderPictures(result);

            ItemDatabase database = AssetDatabase.LoadAssetAtPath<ItemDatabase>(DatabasePath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<ItemDatabase>();
                AssetDatabase.CreateAsset(database, DatabasePath);
            }

            database.Items = new List<ItemDefinition>(result.Items.Values);
            database.Recipes = CreateRecipes(result.Items);
            database.PickupPrefab = weapons.PickupPrefab;
            EditorUtility.SetDirty(database);
            result.Database = database;

            CreateTables(result);
            AssetDatabase.SaveAssets();
            return result;
        }

        private static List<Spec> CreateSpecs(WeaponBuilder.Result weapons)
        {
            List<Spec> specs = new List<Spec>();
            foreach (WeaponDefinition weapon in weapons.Weapons)
            {
                string key = weapon.name.ToLowerInvariant();
                specs.Add(new Spec
                {
                    Key = key,
                    Name = weapon.DisplayName,
                    Description = WeaponText(weapon),
                    Category = ItemCategory.Wapen,
                    Weapon = weapon,
                    Weight = key == "pistol" ? 1f : key == "sniper" ? 5f : 3.5f,
                    Rotation = new Vector3(4f, 90f, 0f)
                });
            }

            specs.Add(Ammo("munitie_9mm", "9mm munitie", "Doosje 9mm kogels voor de M9. Sleep ze op een M9-magazijn.", "AmmoBox_9mm", AmmoType.Pistol9mm, 60));
            specs.Add(Ammo("munitie_762", "7.62mm munitie", "Doosje 7.62 kogels voor de AK-47. Sleep ze op een AK-magazijn.", "AmmoBox_762", AmmoType.Rifle762, 60));
            specs.Add(Ammo("munitie_308", ".308 munitie", "Doosje zware .308 kogels voor de M24.", "AmmoBox_308", AmmoType.Sniper308, 30));

            WeaponDefinition ak = weapons.Weapons.Find(w => w != null && w.name == "AK47");
            WeaponDefinition pistol = weapons.Weapons.Find(w => w != null && w.name == "Pistol");
            if (ak != null)
            {
                specs.Add(Magazine("ak_magazijn", "AK-magazijn", "Magazijn voor de AK-47. Vul het met 7.62 munitie: sleep de kogels erop.", ak, 30, 1f, 0.35f));
                specs.Add(Magazine("ak_magazijn_groot", "Groot AK-magazijn", "Lang magazijn voor de AK-47 (45 kogels). Zwaarder en duurt langer om te vullen.", ak, 45, 1.4f, 0.5f));
            }

            if (pistol != null)
            {
                specs.Add(Magazine("m9_magazijn", "M9-magazijn", "Magazijn voor de M9. Vul het met 9mm munitie: sleep de kogels erop.", pistol, 15, 1f, 0.12f));
            }

            specs.Add(Food("appel", "Appel", "Een rode appel. Vult een beetje en lest een beetje dorst.", "Apple", 0.08f, 5, 12f, 4f, 40f));
            specs.Add(Food("groene_appel", "Groene appel", "Zuur maar sappig.", "AppleGreen", 0.08f, 5, 10f, 5f, 40f));
            Spec can = Food("blik_voedsel", "Blik voedsel", "Bonen in tomatensaus. Bederft niet. Twee happen.", "Foodcan", 0.12f, 3, 22f, 2f, 0f);
            can.Uses = 2;
            can.UseTime = 2.5f;
            specs.Add(can);
            Spec meat = Food("rauw_vlees", "Rauw vlees", "Rauw eten maakt je misselijk. Beter eerst bakken.", "Meat", 0.18f, 5, 8f, 0f, 20f);
            meat.Sickness = 60f;
            specs.Add(meat);
            Spec fish = Food("vis", "Vis", "Een hele vis. Fileer hem met een mes.", "Fish", 0.3f, 3, 6f, 0f, 25f);
            fish.Sickness = 45f;
            fish.Rotation = new Vector3(15f, -60f, 0f);
            specs.Add(fish);
            Spec fillet = Food("visfilet", "Visfilet", "Rauwe visfilet. Bak hem voordat je hem eet.", "FishFile", 0.18f, 5, 6f, 0f, 20f);
            fillet.Sickness = 30f;
            specs.Add(fillet);
            specs.Add(Food("gebakken_visfilet", "Gebakken visfilet", "Goed doorbakken. Vult flink.", "FishFileCoocked", 0.18f, 5, 25f, 0f, 45f));
            specs.Add(Food("paddenstoel", "Paddenstoel", "Een eetbare bospaddenstoel.", "Mushroom001", 0.08f, 10, 5f, 2f, 30f));
            Spec toxic = Food("giftige_paddenstoel", "Rode paddenstoel", "Ziet er lekker uit...", "Mushroom003", 0.08f, 10, 3f, 0f, 30f);
            toxic.Sickness = 120f;
            specs.Add(toxic);

            specs.Add(Drink("fles_water", "Fles water", "Schoon water. Drie slokken.", "PlasticBottle", 0.25f, 1, 3, 15f, 0f, "lege_fles"));
            specs.Add(Drink("veldfles", "Veldfles", "Een volle veldfles. Vijf slokken.", "Canteen", 0.2f, 1, 5, 12f, 0f, null));
            specs.Add(Drink("frisdrank", "Frisdrank", "Zoet en koolzuurhoudend. Geeft ook wat energie.", "Bottle", 0.25f, 3, 2, 10f, 6f, null));
            specs.Add(new Spec { Key = "lege_fles", Name = "Lege fles", Description = "Kan later bijgevuld worden.", Category = ItemCategory.Grondstof, Model = "PlasticBottle", Size = 0.25f, Stack = 3, Weight = 0.05f });

            specs.Add(new Spec { Key = "verband", Name = "Verband", Description = "Stopt één bloeding en geeft een klein beetje health terug.", Category = ItemCategory.Medisch, Model = "Bandage", Size = 0.12f, Stack = 5, Weight = 0.05f, UseTime = 3f, StopBleeding = 1, Heal = 5f });
            specs.Add(new Spec { Key = "verbanddoos", Name = "Verbanddoos", Description = "Stopt alle bloedingen en herstelt flink wat health.", Category = ItemCategory.Medisch, Model = "FirstAid", Size = 0.3f, Stack = 1, Weight = 0.6f, UseTime = 6f, StopBleeding = -1, Heal = 40f });

            specs.Add(Resource("hout", "Hout", "Gehakt hout. Basis voor veel recepten.", "ChopedWood", 0.45f, 1000, 0.02f));
            specs.Add(Resource("tak", "Tak", "Een droge tak.", "Branch001", 0.6f, 20, 0.2f));
            specs.Add(Resource("steen", "Steen", "Een handzame steen.", "Rock001", 0.2f, 1000, 0.03f));
            specs.Add(Resource("ducttape", "Ducttape", "Plakt alles aan elkaar.", "DuckTape", 0.12f, 5, 0.1f));
            specs.Add(Resource("slaapzak", "Slaapzak", "Oude slaapzak. Goede stof voor verband.", "SleepingBag", 0.5f, 1, 1.5f));
            specs.Add(Resource("karabiner", "Karabiner", "Metalen haak.", "Karabiner001", 0.08f, 10, 0.05f));

            Spec hatchet = Tool("bijl", "Bijl", "Een kleine bijl. Hakt bomen veel sneller dan met je handen.", "Hatchet", 0.45f, 1.2f);
            Gather(hatchet, 14f, 1f, 0.3f, 1f, 0.85f, 600);
            hatchet.HoldOffset = new Vector3(-0.02f, 0.1f, 0.02f);
            hatchet.HoldRotation = new Vector3(0f, 0f, -35f);
            specs.Add(hatchet);
            specs.Add(Tool("mes", "Mes", "Nodig om vis te fileren.", "Knife", 0.25f, 0.3f));
            specs.Add(Tool("zaklamp", "Zaklamp", "Een zaklamp.", "Flashlight", 0.22f, 0.4f));
            specs.Add(Tool("aansteker", "Aansteker", "Nodig om eten te bakken.", "Lighter", 0.07f, 0.05f));
            specs.Add(Tool("fakkel", "Fakkel", "Een zelfgemaakte fakkel.", "Torch", 0.5f, 0.6f));
            Spec fire = Tool("kampvuur", "Kampvuur", "Een set om een kampvuur te bouwen.", "Campfire", 0.8f, 4f);
            fire.Category = ItemCategory.Grondstof;
            specs.Add(fire);

            specs.Add(new Spec { Key = "laarzen", Name = "Laarzen", Description = "Stevige wandelschoenen.", Category = ItemCategory.Kleding, Model = "Boots", Size = 0.3f, Weight = 1.2f, Wear = WearSlot.Voeten });
            specs.Add(new Spec { Key = "rugzak", Name = "Rugzak", Description = "Kleine rugzak. Geeft 6 extra vakken.", Category = ItemCategory.Kleding, Model = "Backpack", Size = 0.55f, Weight = 0.8f, Wear = WearSlot.Rug, Extra = 6 });
            specs.Add(new Spec { Key = "voedseltas", Name = "Voedseltas", Description = "Tas met veel ruimte. Geeft 9 extra vakken.", Category = ItemCategory.Kleding, Model = "FoodBackpack", Size = 0.55f, Weight = 1f, Wear = WearSlot.Rug, Extra = 9 });
            specs.Add(new Spec { Key = "grote_rugzak", Name = "Grote rugzak", Description = "Militaire rugzak. Geeft 12 extra vakken.", Category = ItemCategory.Kleding, Model = "Backpack2", Size = 0.7f, Weight = 1.6f, Wear = WearSlot.Rug, Extra = 12 });
            // New items always go at the end: ids follow this order and are stored in player saves.
            Spec pickaxe = Tool("houweel", "Houweel", "Hakt steen en metaalerts uit rotsen.", ToolMeshBuilder.PickaxeModel, 0.75f, 2f);
            pickaxe.Rotation = new Vector3(15f, -30f, -35f);
            Gather(pickaxe, 14f, 0.3f, 1f, 1f, 1f, 600);
            specs.Add(pickaxe);
            Spec ore = Resource("metaalerts", "Metaalerts", "Ruw erts uit een ertsrots. Smelt het om tot metaalfragmenten.", "Rock001", 0.2f, 1000, 0.05f);
            ore.Tint = new Color(0.78f, 0.52f, 0.36f);
            ore.Metallic = 0.25f;
            ore.Smoothness = 0.3f;
            specs.Add(ore);
            Spec fragments = Resource("metaalfragmenten", "Metaalfragmenten", "Gesmolten metaal. Nodig voor metalen bouwdelen en gereedschap.", "Rock001", 0.16f, 1000, 0.03f);
            fragments.Tint = new Color(0.62f, 0.64f, 0.68f);
            fragments.Metallic = 0.85f;
            fragments.Smoothness = 0.55f;
            specs.Add(fragments);
            Spec plan = Tool("bouwplan", "Bouwplan", "Houd vast en druk op de rechtermuisknop om te kiezen wat je bouwt. Linkermuisknop plaatst het.", ToolMeshBuilder.PlanModel, 0.4f, 0.1f);
            plan.Rotation = new Vector3(55f, -20f, 0f);
            plan.HoldOffset = new Vector3(0f, 0f, 0f);
            plan.HoldRotation = new Vector3(-60f, 0f, 0f);
            specs.Add(plan);
            Spec hammer = Tool("hamer", "Hamer", "Slaan repareert een bouwdeel. Rechtermuisknop op een bouwdeel: upgraden, repareren of weghalen.", ToolMeshBuilder.HammerModel, 0.4f, 0.8f);
            hammer.Rotation = new Vector3(15f, -30f, -35f);
            hammer.HoldOffset = new Vector3(0f, -0.06f, 0f);
            hammer.HoldRotation = new Vector3(0f, 0f, -30f);
            specs.Add(hammer);
            Spec advanced = Resource("hoogwaardig_metaal", "Hoogwaardig metaal", "Zuiver, hard staal. Nodig voor gepantserde bouwdelen.", "Rock001", 0.14f, 100, 0.05f);
            advanced.Tint = new Color(0.55f, 0.6f, 0.68f);
            advanced.Metallic = 0.95f;
            advanced.Smoothness = 0.7f;
            specs.Add(advanced);

            // Wapen-onderdelen: sleep ze in de inventory op een wapen.
            specs.Add(Part("demper", "Demper", "Schroef je op de AK, M9 of M24. Veel zachter schot en geen vuurflits. Sleep hem op het wapen.", DemperModel, AttachmentKind.Demper, 0, 0.3f, new Vector3(10f, -60f, 25f)));
            specs.Add(Part("red_dot", "Red dot", "Rood-punt vizier voor de AK. Sneller en makkelijker richten. Sleep hem op het wapen.", RedDotModel, AttachmentKind.RedDot, 0, 0.15f, new Vector3(15f, -40f, 0f)));
            specs.Add(Part("camo_woodland", "Camo: Woodland", "Bos-camo voor een wapen. Sleep het op het wapen (verbruikt).", CamoModel, AttachmentKind.Camo, 1, 0.2f, new Vector3(20f, -35f, 0f)));
            specs.Add(Part("camo_woestijn", "Camo: Woestijn", "Zand-camo voor een wapen. Sleep het op het wapen (verbruikt).", CamoModel, AttachmentKind.Camo, 2, 0.2f, new Vector3(20f, -35f, 0f)));
            specs.Add(Part("camo_winter", "Camo: Winter", "Sneeuw-camo voor een wapen. Sleep het op het wapen (verbruikt).", CamoModel, AttachmentKind.Camo, 3, 0.2f, new Vector3(20f, -35f, 0f)));
            specs.Add(Part("camo_zwart", "Camo: Zwart", "Matzwarte afwerking voor een wapen. Sleep het op het wapen (verbruikt).", CamoModel, AttachmentKind.Camo, 4, 0.2f, new Vector3(20f, -35f, 0f)));
            specs.Add(Part("scope_4x", "4x scope", "Richtkijker voor de AK: 4x inzoomen bij richten. Sleep hem op het wapen (niet samen met een red dot).", ScopeModel, AttachmentKind.Scope, 0, 0.4f, new Vector3(10f, -55f, 0f)));
            Spec kit = Tool("wapenonderhoud", "Wapenonderhoud", "Olie, borstels en reserveveertjes. Sleep het op een wapen: +50% staat. Een versleten wapen klemt vaker.", "FirstAid", 0.25f, 0.5f);
            kit.Tint = new Color(0.32f, 0.36f, 0.26f);
            kit.WeaponRepair = 0.5f;
            kit.Stack = 3;
            specs.Add(kit);
            specs.Add(new Spec { Key = "sleutelkaart", Name = "Sleutelkaart", Description = "Pas van Blackwater. Opent één beveiligde deur, als er stroom is. Daarna is hij op.", Category = ItemCategory.Gereedschap, Model = CardModel, Size = 0.15f, Stack = 1, Weight = 0.02f, Rotation = new Vector3(60f, -20f, 0f) });
            specs.Add(new Spec { Key = "uniform", Name = "Bewakersuniform", Description = "Van een bewaker van Blackwater. Bewakers herkennen je pas van dichtbij, tot je schiet.", Category = ItemCategory.Kleding, Model = UniformModel, Size = 0.36f, Weight = 4f, Wear = WearSlot.Bovenlijf, Outfit = true });
            return specs;
        }

        private static Spec Part(string key, string name, string description, string model, AttachmentKind kind, int camo, float weight, Vector3 rotation)
        {
            return new Spec
            {
                Key = key,
                Name = name,
                Description = description,
                Category = ItemCategory.Grondstof,
                Model = model,
                Size = kind == AttachmentKind.Camo ? 0.14f : kind == AttachmentKind.Demper ? 0.2f : kind == AttachmentKind.Scope ? 0.26f : 0.09f,
                Stack = kind == AttachmentKind.Camo ? 3 : 1,
                Weight = weight,
                Rotation = rotation,
                Attachment = kind,
                Camo = camo
            };
        }

        private static void Gather(Spec spec, float power, float wood, float stone, float yield, float interval, int durability)
        {
            spec.GatherPower = power;
            spec.WoodEfficiency = wood;
            spec.StoneEfficiency = stone;
            spec.YieldMultiplier = yield;
            spec.SwingInterval = interval;
            spec.Durability = durability;
        }

        private static string WeaponText(WeaponDefinition weapon)
        {
            return "Magazijn van " + weapon.MagazineSize + " kogels. Gebruikt " + WeaponDefinition.AmmoName(weapon.Ammo) + ".";
        }

        private static Spec Magazine(string key, string name, string description, WeaponDefinition weapon, int capacity, float stretch, float weight)
        {
            return new Spec
            {
                Key = key,
                Name = name,
                Description = description,
                Category = ItemCategory.Munitie,
                Size = 0.18f * stretch,
                Weight = weight,
                Rotation = new Vector3(10f, 90f, 0f),
                MagazineOf = weapon,
                MagazineCapacity = capacity,
                MagazineAmmo = weapon.Ammo,
                MagazineStretch = stretch
            };
        }

        private static Spec Ammo(string key, string name, string description, string model, AmmoType ammo, int stack)
        {
            return new Spec { Key = key, Name = name, Description = description, Category = ItemCategory.Munitie, Model = model, Texture = model + ".png", Size = 0.16f, Stack = stack, Weight = 0.01f, Ammo = ammo, Rotation = new Vector3(25f, -40f, 0f) };
        }

        private static Spec Food(string key, string name, string description, string model, float size, int stack, float energy, float water, float fresh)
        {
            return new Spec { Key = key, Name = name, Description = description, Category = ItemCategory.Eten, Model = model, Size = size, Stack = stack, Weight = 0.15f, Energy = energy, Water = water, Fresh = fresh, UseTime = 1.5f };
        }

        private static Spec Drink(string key, string name, string description, string model, float size, int stack, int uses, float water, float energy, string empty)
        {
            return new Spec { Key = key, Name = name, Description = description, Category = ItemCategory.Drinken, Model = model, Size = size, Stack = stack, Weight = 0.5f, Uses = uses, Water = water, Energy = energy, Empty = empty, UseTime = 1.5f };
        }

        private static Spec Resource(string key, string name, string description, string model, float size, int stack, float weight)
        {
            return new Spec { Key = key, Name = name, Description = description, Category = ItemCategory.Grondstof, Model = model, Size = size, Stack = stack, Weight = weight };
        }

        private static Spec Tool(string key, string name, string description, string model, float size, float weight)
        {
            return new Spec { Key = key, Name = name, Description = description, Category = ItemCategory.Gereedschap, Model = model, Size = size, Weight = weight, Rotation = new Vector3(20f, -55f, 0f) };
        }

        private static ItemDefinition CreateItem(Spec spec, ushort id)
        {
            string path = DataDir + "/" + spec.Key + ".asset";
            ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemDefinition>();
                AssetDatabase.CreateAsset(item, path);
            }

            item.Id = id;
            item.Key = spec.Key;
            item.DisplayName = spec.Name;
            item.Description = spec.Description;
            item.Category = spec.Category;
            item.MaxStack = spec.Stack;
            item.Weight = spec.Weight;
            item.PictureRotation = spec.Rotation;
            item.Weapon = spec.Weapon;
            item.Ammo = spec.Ammo;
            item.MagazineCapacity = spec.MagazineCapacity;
            item.MagazineAmmo = spec.MagazineAmmo;
            if (spec.MagazineCapacity > 0 && id > 255)
            {
                Debug.LogError("[Sweep] Magazijn-id " + id + " past niet in WeaponLoad (max 255): " + spec.Key);
            }
            item.Uses = spec.Uses;
            item.UseTime = spec.UseTime;
            item.Energy = spec.Energy;
            item.Water = spec.Water;
            item.Heal = spec.Heal;
            item.StopBleeding = spec.StopBleeding;
            item.Sickness = spec.Sickness;
            item.EmptyResult = null;
            item.Spoils = spec.Fresh > 0f;
            item.FreshMinutes = spec.Fresh > 0f ? spec.Fresh : 30f;
            item.Wear = spec.Wear;
            item.ExtraSlots = spec.Extra;
            item.FullOutfit = spec.Outfit;
            if (spec.Outfit)
            {
                item.WearColor = new Color(0.27f, 0.275f, 0.195f);
            }

            item.GatherPower = spec.GatherPower;
            item.WoodEfficiency = spec.WoodEfficiency;
            item.StoneEfficiency = spec.StoneEfficiency;
            item.YieldMultiplier = spec.YieldMultiplier;
            item.SwingInterval = spec.SwingInterval;
            item.ToolDurability = spec.Durability;
            item.HoldOffset = spec.HoldOffset;
            item.HoldRotation = spec.HoldRotation;
            item.Attachment = spec.Attachment;
            item.CamoIndex = spec.Camo;
            item.WeaponRepair = spec.WeaponRepair;
            item.MountModel = BuildMountPrefab(spec);
            if (spec.Wear == WearSlot.Rug)
            {
                item.WearOffset = new Vector3(0f, -0.27f, -0.22f);
                item.WearRotation = new Vector3(0f, -90f, 0f);
            }
            item.Model = spec.Weapon != null ? spec.Weapon.VisualPrefab : spec.MagazineOf != null ? BuildMagazinePrefab(spec) : BuildModelPrefab(spec);
            EditorUtility.SetDirty(item);
            return item;
        }

        private static Material CreateMaterial(string name, string texturePath)
        {
            string path = MaterialDir + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0.15f);
            material.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject BuildModelPrefab(Spec spec)
        {
            if (spec.Model == DemperModel || spec.Model == RedDotModel || spec.Model == CamoModel || spec.Model == ScopeModel)
            {
                return BuildPartPrefab(spec);
            }

            if (spec.Model == UniformModel)
            {
                return BuildUniformPrefab(spec);
            }

            if (spec.Model == CardModel)
            {
                return BuildCardPrefab(spec);
            }

            if (spec.Model == ToolMeshBuilder.PickaxeModel)
            {
                return BuildProceduralPrefab(spec, ToolMeshBuilder.Pickaxe(ModelDir + "/Pickaxe_Mesh.asset"));
            }

            if (spec.Model == ToolMeshBuilder.HammerModel)
            {
                return BuildProceduralPrefab(spec, ToolMeshBuilder.Hammer(ModelDir + "/Hammer_Mesh.asset"));
            }

            if (spec.Model == ToolMeshBuilder.PlanModel)
            {
                return BuildProceduralPrefab(spec, ToolMeshBuilder.Plan(ModelDir + "/Plan_Mesh.asset"));
            }

            string modelPath = ModelDir + "/" + spec.Model + ".fbx";
            ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError("[Sweep] Itemmodel niet gevonden: " + modelPath);
                return null;
            }

            if (importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation || !importer.bakeAxisConversion)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importCameras = false;
                importer.importLights = false;
                importer.addCollider = false;
                importer.bakeAxisConversion = true;
                importer.SaveAndReimport();
            }

            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (asset == null)
            {
                return null;
            }

            GameObject root = new GameObject("Item_" + spec.Key);
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.transform.SetParent(root.transform, false);
            Material material = !string.IsNullOrEmpty(spec.Texture) ? CreateMaterial("Item_" + spec.Model, ModelDir + "/" + spec.Texture)
                : spec.Model == "Campfire" ? campfire : spec.Tint != Color.white || spec.Metallic > 0f ? TintedPallet(spec) : pallet;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
                for (int i = 0; i < shared.Length; i++)
                {
                    shared[i] = material;
                }

                renderer.sharedMaterials = shared;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(collider);
            }

            Bounds bounds = BoundsOf(root);
            float largest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (largest > 0.0001f && spec.Size > 0f)
            {
                model.transform.localScale *= spec.Size / largest;
            }

            bounds = BoundsOf(root);
            model.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

            string path = PrefabDir + "/" + spec.Key + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Itemmodel van een magazijn: de losse Mag uit het wapenmodel (Weapons Pack), met het pack-materiaal.</summary>
        private static GameObject BuildMagazinePrefab(Spec spec)
        {
            GameObject visual = spec.MagazineOf.VisualPrefab;
            WeaponVisual weaponVisual = visual != null ? visual.GetComponent<WeaponVisual>() : null;
            if (weaponVisual == null || weaponVisual.Magazine == null)
            {
                Debug.LogError("[Sweep] Geen los magazijn in het wapenmodel van " + spec.MagazineOf.name + " (" + spec.Key + ")");
                return null;
            }

            GameObject root = new GameObject("Item_" + spec.Key);
            GameObject model = Object.Instantiate(weaponVisual.Magazine.gameObject);
            model.name = "Magazine";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            foreach (MonoBehaviour behaviour in model.GetComponentsInChildren<MonoBehaviour>(true))
            {
                Object.DestroyImmediate(behaviour);
            }

            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(collider);
            }

            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.layer = 0;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            if (spec.MagazineStretch != 1f)
            {
                // Groot magazijn: langer in de richting waarin het magazijn het langst is.
                Bounds local = BoundsOf(root);
                Vector3 size = local.size;
                Vector3 stretch = Vector3.one;
                if (size.y >= size.x && size.y >= size.z)
                {
                    stretch.y = spec.MagazineStretch;
                }
                else if (size.x >= size.z)
                {
                    stretch.x = spec.MagazineStretch;
                }
                else
                {
                    stretch.z = spec.MagazineStretch;
                }

                model.transform.localScale = stretch;
            }

            Bounds bounds = BoundsOf(root);
            float largest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (largest > 0.0001f && spec.Size > 0f)
            {
                model.transform.localScale *= spec.Size / largest;
            }

            bounds = BoundsOf(root);
            model.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

            string path = PrefabDir + "/" + spec.Key + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // Same palette texture, other colour: used for items that share a model (ore, fragments).
        private static Material TintedPallet(Spec spec)
        {
            Material material = CreateMaterial("Item_Pallet_" + spec.Key, ModelDir + "/T_Pallet.png");
            material.SetColor("_BaseColor", spec.Tint);
            material.SetFloat("_Metallic", spec.Metallic);
            material.SetFloat("_Smoothness", spec.Smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Bestandsnaam (zonder .obj) van het model voor een onderdeel, en de grootste maat in meters.</summary>
        private static string AttachmentFile(Spec spec, out float longest)
        {
            switch (spec.Model)
            {
                case DemperModel: longest = 0.17f; return "demper";
                case RedDotModel: longest = 0.0718f; return "red_dot";
                case ScopeModel: longest = 0.24f; return "scope_4x";
                default: longest = 0f; return null;
            }
        }

        /// <summary>Het OBJ-model van een onderdeel neerzetten met onze materialen (metaal / glas), op echte grootte.</summary>
        private static GameObject InstantiateAttachmentModel(Spec spec)
        {
            string file = AttachmentFile(spec, out float longest);
            GameObject source = file != null ? AssetDatabase.LoadAssetAtPath<GameObject>(AttachmentModelDir + "/" + file + ".obj") : null;
            if (source == null)
            {
                return null;
            }

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Material metal = PartMaterial("Part_Metaal", new Color(0.09f, 0.09f, 0.1f), 0.7f, 0.35f);
            Material glass = PartMaterial("Part_Glas", new Color(0.12f, 0.16f, 0.2f), 0.2f, 0.95f);
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = materials[i] != null && materials[i].name.Contains("Glas") ? glass : metal;
                }

                renderer.sharedMaterials = materials;
            }

            // Zeker weten dat het op echte grootte staat (de OBJ-import kan een andere schaal kiezen).
            Bounds bounds = BoundsOf(model);
            float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (size > 0.0001f && longest > 0f && Mathf.Abs(size - longest) > longest * 0.05f)
            {
                model.transform.localScale *= longest / size;
            }

            return model;
        }

        /// <summary>Model op echte grootte dat op het wapen komt (oorsprong: achterkant demper / onderkant voet van het vizier).</summary>
        private static GameObject BuildMountPrefab(Spec spec)
        {
            if (spec.Attachment == AttachmentKind.None || spec.Attachment == AttachmentKind.Camo)
            {
                return null;
            }

            GameObject model = InstantiateAttachmentModel(spec);
            if (model == null)
            {
                Debug.LogWarning("[Sweep] Geen model voor onderdeel " + spec.Key + " in " + AttachmentModelDir);
                return null;
            }

            GameObject root = new GameObject("Mount_" + spec.Key);
            model.transform.SetParent(root.transform, false);
            string path = PrefabDir + "/Mount_" + spec.Key + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Model voor een wapen-onderdeel: het OBJ-model, of anders simpele vormen.</summary>
        private static GameObject BuildPartPrefab(Spec spec)
        {
            GameObject root = new GameObject("Item_" + spec.Key);
            Material metal = PartMaterial("Part_Metaal", new Color(0.09f, 0.09f, 0.1f), 0.7f, 0.35f);
            GameObject objModel = InstantiateAttachmentModel(spec);
            if (objModel != null)
            {
                objModel.transform.SetParent(root.transform, false);
            }
            else if (spec.Model == DemperModel)
            {
                AddPrimitive(root, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.04f, 0.085f, 0.04f), metal);
                AddPrimitive(root, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.088f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.026f, 0.006f, 0.026f), metal);
            }
            else if (spec.Model == RedDotModel)
            {
                Material glass = PartMaterial("Part_Glas", new Color(0.55f, 0.15f, 0.12f), 0.2f, 0.9f);
                AddPrimitive(root, PrimitiveType.Cube, new Vector3(0f, -0.014f, 0f), Quaternion.identity, new Vector3(0.024f, 0.012f, 0.05f), metal);
                AddPrimitive(root, PrimitiveType.Cube, new Vector3(0f, 0.004f, 0f), Quaternion.identity, new Vector3(0.036f, 0.004f, 0.03f), metal);
                AddPrimitive(root, PrimitiveType.Cube, new Vector3(0f, 0.036f, 0f), Quaternion.identity, new Vector3(0.036f, 0.004f, 0.03f), metal);
                AddPrimitive(root, PrimitiveType.Cube, new Vector3(-0.017f, 0.02f, 0f), Quaternion.identity, new Vector3(0.004f, 0.032f, 0.03f), metal);
                AddPrimitive(root, PrimitiveType.Cube, new Vector3(0.017f, 0.02f, 0f), Quaternion.identity, new Vector3(0.004f, 0.032f, 0.03f), metal);
                AddPrimitive(root, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0.012f), Quaternion.identity, new Vector3(0.03f, 0.03f, 0.002f), glass);
            }
            else if (spec.Model != ScopeModel)
            {
                // Camo: spuitbus in de kleur van het patroon.
                Color[] colors = { Color.gray, new Color(0.3f, 0.38f, 0.22f), new Color(0.72f, 0.62f, 0.45f), new Color(0.85f, 0.86f, 0.88f), new Color(0.08f, 0.08f, 0.09f) };
                Material can = PartMaterial("Part_Camo_" + spec.Camo, colors[Mathf.Clamp(spec.Camo, 0, colors.Length - 1)], 0.3f, 0.45f);
                AddPrimitive(root, PrimitiveType.Cylinder, Vector3.zero, Quaternion.identity, new Vector3(0.06f, 0.08f, 0.06f), can);
                AddPrimitive(root, PrimitiveType.Cylinder, new Vector3(0f, 0.088f, 0f), Quaternion.identity, new Vector3(0.04f, 0.01f, 0.04f), metal);
                AddPrimitive(root, PrimitiveType.Cube, new Vector3(0f, 0.104f, 0f), Quaternion.identity, new Vector3(0.012f, 0.012f, 0.012f), metal);
            }

            Bounds bounds = BoundsOf(root);
            float largest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (largest > 0.0001f && spec.Size > 0f)
            {
                foreach (Transform child in root.transform)
                {
                    child.localPosition *= spec.Size / largest;
                    child.localScale *= spec.Size / largest;
                }
            }

            bounds = BoundsOf(root);
            foreach (Transform child in root.transform)
            {
                child.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }

            string path = PrefabDir + "/" + spec.Key + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Sleutelkaart: blauwe pas met streep, chip, pasfoto en een keycord.</summary>
        private const string UniformModel = "Uniform";

        // Opgevouwen jas en broek met de helm en het koppel erbovenop.
        private static GameObject BuildUniformPrefab(Spec spec)
        {
            GameObject root = new GameObject("Item_" + spec.Key);
            Material cloth = GuardOutfit.PartMaterial("stof");
            Material vest = GuardOutfit.PartMaterial("vest");
            Material leather = GuardOutfit.PartMaterial("leer");
            Material helmet = GuardOutfit.PartMaterial("helm");
            void Part(PrimitiveType type, Vector3 position, Vector3 size, Material material, float yaw = 0f)
            {
                AddPrimitive(root, type, position, Quaternion.Euler(0f, yaw, 0f), size, material);
            }

            Part(PrimitiveType.Cube, new Vector3(0f, 0.022f, 0f), new Vector3(0.36f, 0.044f, 0.27f), cloth, 2f);
            Part(PrimitiveType.Cube, new Vector3(0.005f, 0.062f, 0.004f), new Vector3(0.345f, 0.036f, 0.26f), cloth, -3f);
            Part(PrimitiveType.Cube, new Vector3(-0.004f, 0.095f, 0f), new Vector3(0.33f, 0.03f, 0.25f), vest, 1f);
            Part(PrimitiveType.Cube, new Vector3(-0.115f, 0.118f, -0.02f), new Vector3(0.07f, 0.03f, 0.13f), vest, 4f);
            Part(PrimitiveType.Cube, new Vector3(0f, 0.06f, 0f), new Vector3(0.045f, 0.105f, 0.274f), leather, 0f);
            Part(PrimitiveType.Sphere, new Vector3(0.055f, 0.135f, 0.01f), new Vector3(0.22f, 0.21f, 0.25f), helmet, 15f);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + spec.Key + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject BuildCardPrefab(Spec spec)
        {
            GameObject root = new GameObject("Item_" + spec.Key);
            Material blue = PartMaterial("Kaart_Blauw", new Color(0.05f, 0.22f, 0.5f), 0f, 0.55f);
            Material white = PartMaterial("Kaart_Wit", new Color(0.82f, 0.84f, 0.82f), 0f, 0.45f);
            Material dark = PartMaterial("Kaart_Zwart", new Color(0.03f, 0.03f, 0.035f), 0f, 0.35f);
            Material gold = PartMaterial("Kaart_Chip", new Color(0.85f, 0.62f, 0.25f), 0.9f, 0.7f);
            Material cord = PartMaterial("Kaart_Koord", new Color(0.55f, 0.08f, 0.06f), 0f, 0.15f);
            void Part(Vector3 position, Vector3 size, Material material, float yaw = 0f)
            {
                AddPrimitive(root, PrimitiveType.Cube, position, Quaternion.Euler(0f, yaw, 0f), size, material);
            }

            Part(new Vector3(0f, 0.004f, 0f), new Vector3(0.15f, 0.004f, 0.095f), blue);
            Part(new Vector3(0f, 0.0063f, 0.032f), new Vector3(0.15f, 0.001f, 0.018f), dark);
            Part(new Vector3(-0.045f, 0.0063f, -0.012f), new Vector3(0.034f, 0.001f, 0.042f), white);
            Part(new Vector3(-0.045f, 0.0069f, -0.018f), new Vector3(0.02f, 0.001f, 0.022f), dark);
            Part(new Vector3(0.05f, 0.0063f, 0.004f), new Vector3(0.02f, 0.001f, 0.016f), gold);
            Part(new Vector3(0.018f, 0.0063f, -0.02f), new Vector3(0.05f, 0.001f, 0.005f), white);
            Part(new Vector3(0.012f, 0.0063f, -0.032f), new Vector3(0.038f, 0.001f, 0.005f), white);
            Part(new Vector3(-0.078f, 0.006f, 0f), new Vector3(0.014f, 0.006f, 0.02f), gold);
            float angle = 0f;
            Vector3 at = new Vector3(-0.084f, 0.004f, 0f);
            for (int i = 0; i < 16; i++)
            {
                float turn = 200f + i * 21f;
                Vector3 step = Quaternion.Euler(0f, turn, 0f) * Vector3.forward * 0.024f;
                angle = turn;
                Part(at + step * 0.5f, new Vector3(0.007f, 0.002f, 0.026f), cord, angle);
                at += step;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + spec.Key + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void AddPrimitive(GameObject root, PrimitiveType type, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.transform.localScale = scale;
            Renderer renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        private static Material PartMaterial(string name, Color color, float metallic, float smoothness)
        {
            string path = MaterialDir + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject BuildProceduralPrefab(Spec spec, Mesh mesh)
        {
            if (mesh == null)
            {
                return null;
            }

            GameObject root = new GameObject("Item_" + spec.Key);
            GameObject model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = model.AddComponent<MeshRenderer>();
            Material[] toolMaterials = ToolMeshBuilder.Materials(MaterialDir);
            Material[] used = new Material[Mathf.Clamp(mesh.subMeshCount, 1, toolMaterials.Length)];
            System.Array.Copy(toolMaterials, used, used.Length);
            renderer.sharedMaterials = used;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            Bounds bounds = BoundsOf(root);
            float largest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (largest > 0.0001f && spec.Size > 0f)
            {
                model.transform.localScale *= spec.Size / largest;
            }

            bounds = BoundsOf(root);
            model.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            string path = PrefabDir + "/" + spec.Key + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>
        /// Magazijn-plaatje: de platte kant naar de camera en de lange kant omhoog (anders zie je alleen een dun streepje),
        /// daarna iets gedraaid zodat het er 3D uitziet.
        /// </summary>
        private static Quaternion MagazinePictureRotation(GameObject instance)
        {
            instance.transform.rotation = Quaternion.identity;
            Vector3 size = BoundsOf(instance).size;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            float[] lengths = { size.x, size.y, size.z };
            int thin = 0;
            int tall = 0;
            for (int i = 1; i < 3; i++)
            {
                if (lengths[i] < lengths[thin])
                {
                    thin = i;
                }

                if (lengths[i] > lengths[tall])
                {
                    tall = i;
                }
            }

            if (thin == tall)
            {
                return Quaternion.Euler(0f, -30f, 0f);
            }

            Quaternion face = Quaternion.Inverse(Quaternion.LookRotation(axes[thin], axes[tall]));
            return Quaternion.Euler(8f, -28f, -18f) * face;
        }

        private static Bounds BoundsOf(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                return new Bounds(root.transform.position, Vector3.zero);
            }

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return bounds;
        }

        private static void RenderPictures(Result result)
        {
            Scene preview = EditorSceneManager.NewPreviewScene();
            GameObject cameraObject = new GameObject("PictureCamera");
            SceneManager.MoveGameObjectToScene(cameraObject, preview);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.scene = preview;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.orthographic = true;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 50f;
            camera.cullingMask = 1 << PictureLayer;
            camera.allowHDR = false;
            camera.allowMSAA = true;
            camera.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);

            CreateLight(preview, "Key", Quaternion.Euler(35f, -40f, 0f), 1.25f, new Color(1f, 0.96f, 0.9f));
            CreateLight(preview, "Fill", Quaternion.Euler(10f, 150f, 0f), 0.55f, new Color(0.8f, 0.85f, 1f));
            CreateLight(preview, "Rim", Quaternion.Euler(-20f, 20f, 0f), 0.35f, Color.white);

            RenderTexture target = new RenderTexture(PictureSize, PictureSize, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            camera.targetTexture = target;

            Color ambient = RenderSettings.ambientLight;
            UnityEngine.Rendering.AmbientMode ambientMode = RenderSettings.ambientMode;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.42f, 0.44f);
            try
            {
                foreach (ItemDefinition item in result.Items.Values)
                {
                    if (item.Model == null)
                    {
                        continue;
                    }

                    GameObject instance = Object.Instantiate(item.Model);
                    SceneManager.MoveGameObjectToScene(instance, preview);
                    foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
                    {
                        child.gameObject.layer = PictureLayer;
                    }

                    foreach (Behaviour behaviour in instance.GetComponentsInChildren<Behaviour>(true))
                    {
                        behaviour.enabled = false;
                    }

                    foreach (ParticleSystem particles in instance.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        particles.gameObject.SetActive(false);
                    }

                    instance.transform.rotation = item.IsMagazine ? MagazinePictureRotation(instance) : Quaternion.Euler(item.PictureRotation);
                    Bounds bounds = BoundsOf(instance);
                    instance.transform.position -= bounds.center;
                    camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * 1.12f;
                    camera.Render();

                    RenderTexture previous = RenderTexture.active;
                    RenderTexture.active = target;
                    Texture2D texture = new Texture2D(PictureSize, PictureSize, TextureFormat.RGBA32, false);
                    texture.ReadPixels(new Rect(0, 0, PictureSize, PictureSize), 0, 0);
                    texture.Apply();
                    RenderTexture.active = previous;

                    string path = PictureDir + "/" + item.Key + ".png";
                    File.WriteAllBytes(path, texture.EncodeToPNG());
                    Object.DestroyImmediate(texture);
                    Object.DestroyImmediate(instance);
                }
            }
            finally
            {
                RenderSettings.ambientLight = ambient;
                RenderSettings.ambientMode = ambientMode;
                camera.targetTexture = null;
                target.Release();
                Object.DestroyImmediate(target);
                EditorSceneManager.ClosePreviewScene(preview);
            }

            AssetDatabase.Refresh();
            foreach (ItemDefinition item in result.Items.Values)
            {
                string path = PictureDir + "/" + item.Key + ".png";
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                {
                    continue;
                }

                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
                item.Picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                EditorUtility.SetDirty(item);
            }
        }

        private static void CreateLight(Scene scene, string name, Quaternion rotation, float intensity, Color color)
        {
            GameObject lightObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(lightObject, scene);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.color = color;
            light.cullingMask = 1 << PictureLayer;
            light.shadows = LightShadows.None;
            lightObject.transform.rotation = rotation;
        }

        private static List<Recipe> CreateRecipes(Dictionary<string, ItemDefinition> items)
        {
            List<Recipe> recipes = new List<Recipe>();
            recipes.Add(Recipe(items, "verband", 4, 4f, "Medisch", null, ("slaapzak", 1)));
            recipes.Add(Recipe(items, "verbanddoos", 1, 8f, "Medisch", null, ("verband", 3), ("ducttape", 1)));
            recipes.Add(Recipe(items, "hout", 2, 2f, "Grondstoffen", null, ("tak", 3)));
            recipes.Add(Recipe(items, "kampvuur", 1, 10f, "Grondstoffen", null, ("hout", 5), ("steen", 3)));
            recipes.Add(Recipe(items, "fakkel", 1, 3f, "Gereedschap", null, ("tak", 1), ("ducttape", 1)));
            recipes.Add(Recipe(items, "bijl", 1, 10f, "Gereedschap", null, ("hout", 120), ("steen", 60)));
            recipes.Add(Recipe(items, "houweel", 1, 12f, "Gereedschap", null, ("hout", 120), ("steen", 90)));
            recipes.Add(Recipe(items, "bouwplan", 1, 3f, "Gereedschap", null, ("hout", 20)));
            recipes.Add(Recipe(items, "hamer", 1, 6f, "Gereedschap", null, ("hout", 100)));
            recipes.Add(Recipe(items, "visfilet", 2, 3f, "Eten", "mes", ("vis", 1)));
            recipes.Add(Recipe(items, "gebakken_visfilet", 1, 8f, "Eten", "aansteker", ("visfilet", 1), ("hout", 1)));
            recipes.Add(Recipe(items, "rugzak", 1, 20f, "Kleding", null, ("slaapzak", 1), ("ducttape", 2), ("karabiner", 2)));
            // Wapens (WCrafting): metaal uit ertsrotsen omsmelten; wapens vragen hoogwaardig metaal.
            recipes.Add(Recipe(items, "wapenonderhoud", 1, 8f, "Wapens", null, ("metaalfragmenten", 20), ("ducttape", 1)));
            recipes.Add(Recipe(items, "munitie_9mm", 12, 6f, "Wapens", null, ("metaalfragmenten", 10)));
            recipes.Add(Recipe(items, "munitie_762", 10, 8f, "Wapens", null, ("metaalfragmenten", 20)));
            recipes.Add(Recipe(items, "munitie_308", 5, 8f, "Wapens", null, ("metaalfragmenten", 20)));
            recipes.Add(Recipe(items, "m9_magazijn", 1, 10f, "Wapens", null, ("metaalfragmenten", 40)));
            recipes.Add(Recipe(items, "ak_magazijn", 1, 12f, "Wapens", null, ("metaalfragmenten", 75)));
            recipes.Add(Recipe(items, "pistol", 1, 30f, "Wapens", null, ("metaalfragmenten", 150), ("hout", 50)));
            recipes.Add(Recipe(items, "ak47", 1, 45f, "Wapens", null, ("hoogwaardig_metaal", 20), ("metaalfragmenten", 250), ("hout", 100)));
            recipes.Add(Recipe(items, "sniper", 1, 50f, "Wapens", null, ("hoogwaardig_metaal", 30), ("metaalfragmenten", 200), ("hout", 150)));
            recipes.Add(Recipe(items, "demper", 1, 20f, "Wapens", null, ("metaalfragmenten", 60), ("ducttape", 1)));
            recipes.Add(Recipe(items, "red_dot", 1, 20f, "Wapens", null, ("hoogwaardig_metaal", 5), ("metaalfragmenten", 40)));
            recipes.Add(Recipe(items, "scope_4x", 1, 25f, "Wapens", null, ("hoogwaardig_metaal", 10), ("metaalfragmenten", 60)));
            recipes.RemoveAll(r => r == null);
            return recipes;
        }

        private static Recipe Recipe(Dictionary<string, ItemDefinition> items, string result, int amount, float time, string category, string tool, params (string key, int amount)[] ingredients)
        {
            if (!items.TryGetValue(result, out ItemDefinition item))
            {
                return null;
            }

            Recipe recipe = new Recipe { Key = result, Category = category, Result = item, Amount = amount, CraftTime = time };
            if (!string.IsNullOrEmpty(tool) && items.TryGetValue(tool, out ItemDefinition toolItem))
            {
                recipe.Tool = toolItem;
            }

            foreach ((string key, int count) in ingredients)
            {
                if (items.TryGetValue(key, out ItemDefinition ingredient))
                {
                    recipe.Ingredients.Add(new Ingredient { Item = ingredient, Amount = count });
                }
            }

            return recipe;
        }

        private static void CreateTables(Result result)
        {
            result.Tables["militair"] = Table(result.Items, "militair", "Militaire kist",
                ("ak47", 4, 1, 1), ("pistol", 6, 1, 1), ("sniper", 2, 1, 1),
                ("munitie_762", 14, 15, 45), ("munitie_9mm", 14, 12, 36), ("munitie_308", 6, 5, 15),
                ("ak_magazijn", 10, 1, 2), ("ak_magazijn_groot", 2, 1, 1), ("m9_magazijn", 9, 1, 2),
                ("demper", 3, 1, 1), ("red_dot", 3, 1, 1), ("scope_4x", 2, 1, 1), ("camo_woodland", 2, 1, 1), ("camo_woestijn", 2, 1, 1), ("camo_winter", 1, 1, 1), ("camo_zwart", 2, 1, 1), ("wapenonderhoud", 5, 1, 1),
                ("verband", 10, 1, 3), ("blik_voedsel", 8, 1, 2), ("fles_water", 8, 1, 1), ("grote_rugzak", 3, 1, 1), ("laarzen", 4, 1, 1));
            // Huishouden: eten, drinken en spullen die in een huis liggen (geen takken, stenen of rauw vlees).
            // Achter de kaartdeuren van Blackwater: weinig rommel, veel wapens en onderdelen. De titel bevat "Militaire" (kistmodel).
            result.Tables["kluis"] = Table(result.Items, "kluis", "Militaire kluiskist",
                ("ak47", 14, 1, 1), ("sniper", 9, 1, 1), ("munitie_762", 14, 45, 60), ("munitie_308", 10, 15, 30), ("ak_magazijn_groot", 9, 1, 2),
                ("demper", 8, 1, 1), ("scope_4x", 8, 1, 1), ("red_dot", 7, 1, 1), ("camo_zwart", 4, 1, 1), ("hoogwaardig_metaal", 12, 8, 20),
                ("verbanddoos", 9, 1, 1), ("grote_rugzak", 6, 1, 1), ("wapenonderhoud", 6, 1, 1));
            result.Tables["sleutelkaart"] = Table(result.Items, "sleutelkaart", "Sleutelkaart", ("sleutelkaart", 1, 1, 1));
            result.Tables["huis"] = Table(result.Items, "huis", "Houten kist",
                ("appel", 10, 1, 3), ("groene_appel", 8, 1, 3), ("blik_voedsel", 12, 1, 2), ("frisdrank", 10, 1, 2), ("fles_water", 10, 1, 1),
                ("veldfles", 4, 1, 1), ("lege_fles", 6, 1, 1),
                ("ducttape", 6, 1, 2), ("slaapzak", 6, 1, 1), ("karabiner", 4, 1, 3), ("verband", 6, 1, 2), ("fakkel", 3, 1, 1),
                ("mes", 4, 1, 1), ("aansteker", 4, 1, 1), ("zaklamp", 3, 1, 1), ("bijl", 2, 1, 1), ("rugzak", 3, 1, 1), ("voedseltas", 2, 1, 1),
                ("laarzen", 3, 1, 1), ("munitie_9mm", 4, 6, 18), ("m9_magazijn", 3, 1, 1), ("wapenonderhoud", 2, 1, 1));
            result.Tables["natuur"] = Table(result.Items, "natuur", "Wilde natuur",
                ("tak", 12, 1, 4), ("steen", 10, 1, 3), ("paddenstoel", 8, 1, 3), ("giftige_paddenstoel", 4, 1, 2),
                ("appel", 6, 1, 2), ("groene_appel", 5, 1, 2), ("hout", 4, 1, 3));
            // Garages en werkplaatsen: gereedschap, materiaal en wat er in een schuur blijft liggen.
            result.Tables["werkplaats"] = Table(result.Items, "werkplaats", "Gereedschapskist",
                ("metaalfragmenten", 14, 5, 20), ("ducttape", 10, 1, 2), ("hamer", 7, 1, 1), ("zaklamp", 6, 1, 1), ("karabiner", 6, 1, 3),
                ("hout", 6, 2, 6), ("aansteker", 5, 1, 1), ("fakkel", 4, 1, 1), ("bouwplan", 4, 1, 1), ("lege_fles", 5, 1, 1),
                ("houweel", 3, 1, 1), ("bijl", 3, 1, 1), ("mes", 3, 1, 1), ("hoogwaardig_metaal", 2, 1, 3), ("wapenonderhoud", 2, 1, 1),
                ("frisdrank", 3, 1, 1), ("blik_voedsel", 2, 1, 1));
            result.Tables["medisch"] = Table(result.Items, "medisch", "Medische kist",
                ("verband", 20, 1, 4), ("verbanddoos", 6, 1, 1), ("fles_water", 8, 1, 1), ("blik_voedsel", 5, 1, 1), ("slaapzak", 4, 1, 1));
        }

        private static LootTable Table(Dictionary<string, ItemDefinition> items, string key, string title, params (string item, int weight, int min, int max)[] entries)
        {
            string path = LootDir + "/Loot_" + key + ".asset";
            LootTable table = AssetDatabase.LoadAssetAtPath<LootTable>(path);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<LootTable>();
                AssetDatabase.CreateAsset(table, path);
            }

            table.DisplayName = title;
            table.Entries = new List<LootEntry>();
            foreach ((string item, int weight, int min, int max) in entries)
            {
                if (items.TryGetValue(item, out ItemDefinition definition))
                {
                    table.Entries.Add(new LootEntry { Item = definition, Weight = weight, Min = min, Max = max });
                }
            }

            EditorUtility.SetDirty(table);
            return table;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
