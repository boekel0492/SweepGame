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
    /// <summary>
    /// Sweep/Build Item Database: maakt of werkt de item-assets bij (Assets/_Project/Items/Data),
    /// zet ze in Resources/Sweep/ItemDatabase.asset, voegt PlayerInventory toe aan de Player prefab
    /// en legt wat test-loot neer in de PlayTest scène. Waarden die je in de Inspector aanpast blijven staan,
    /// behalve naam, categorie en plaatje.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class ItemDatabaseBuilder
    {
        private const string Root = "Assets/_Project";
        private const string DataDir = Root + "/Items/Data";
        private const string IconDir = Root + "/Items/Icons";
        private const string DatabasePath = Root + "/Resources/Sweep/ItemDatabase.asset";
        private const string WeaponDataDir = Root + "/Weapons/Data";
        private const string PlayerPrefabPath = Root + "/Prefabs/Player/Player.prefab";
        private const string ScenePath = Root + "/Scenes/PlayTest/PlayTest.unity";

        private sealed class Spec
        {
            public ushort Id;
            public string Key;
            public string Name;
            public string Description;
            public ItemCategory Category;
            public int Stack = 1;
            public string Weapon;
            public AmmoType Ammo = AmmoType.None;
            public bool Condition;
            public WearSlot Wear = WearSlot.None;
            public int BackpackSlots;
            public float Food;
            public float Water;
            public float Digest = 60f;
            public float Spoil;
            public float Sickness;
            public int StopsBleeds;
            public float BleedDelay;
            public float Heal;
        }

        // Ids nooit hergebruiken of veranderen: ze worden straks per server opgeslagen.
        private static readonly Spec[] Specs =
        {
            new Spec { Id = 1, Key = "ak47", Name = "AK-47", Description = "Automatisch geweer, 7.62. Moeilijk onder controle, maar doet veel schade.", Category = ItemCategory.Weapon, Weapon = "AK47", Condition = true },
            new Spec { Id = 2, Key = "pistol", Name = "M9 pistool", Description = "Semi-automatisch pistool, 9mm.", Category = ItemCategory.Weapon, Weapon = "Pistol", Condition = true },
            new Spec { Id = 3, Key = "sniper", Name = "M24 geweer", Description = "Bolt-action geweer met scope, .308. Eén schot, dan herladen.", Category = ItemCategory.Weapon, Weapon = "Sniper", Condition = true },

            new Spec { Id = 10, Key = "ammo_762", Name = "7.62 munitie", Description = "Voor de AK-47.", Category = ItemCategory.Ammo, Stack = 120, Ammo = AmmoType.Rifle762 },
            new Spec { Id = 11, Key = "ammo_9mm", Name = "9mm munitie", Description = "Voor het pistool.", Category = ItemCategory.Ammo, Stack = 120, Ammo = AmmoType.Pistol9mm },
            new Spec { Id = 12, Key = "ammo_308", Name = ".308 munitie", Description = "Voor het M24 geweer.", Category = ItemCategory.Ammo, Stack = 60, Ammo = AmmoType.Sniper308 },

            new Spec { Id = 20, Key = "bandage", Name = "Verband", Description = "Stopt één bloeding direct.", Category = ItemCategory.Medical, Stack = 5, StopsBleeds = 1 },
            new Spec { Id = 21, Key = "canned_beans", Name = "Blik bonen", Description = "Vult je langzaam. Bederft nooit.", Category = ItemCategory.Food, Stack = 5, Food = 30f, Water = 5f, Digest = 90f },
            new Spec { Id = 22, Key = "water_bottle", Name = "Fles water", Description = "Schoon water. Veilig om te drinken.", Category = ItemCategory.Drink, Stack = 3, Water = 40f, Digest = 20f },
            new Spec { Id = 23, Key = "matches", Name = "Lucifers", Description = "Om een kampvuur aan te steken.", Category = ItemCategory.Tool },
            new Spec { Id = 24, Key = "knife", Name = "Mes", Description = "Snijdt stof en vlees. Snel melee-wapen.", Category = ItemCategory.Tool, Condition = true },
            new Spec { Id = 25, Key = "hatchet", Name = "Bijl", Description = "Hakt hout. Doet flink pijn als melee-wapen.", Category = ItemCategory.Tool, Condition = true },
            new Spec { Id = 26, Key = "flashlight", Name = "Zaklamp", Description = "Licht in het donker. Gebruikt batterijen.", Category = ItemCategory.Tool, Condition = true },
            new Spec { Id = 27, Key = "battery", Name = "Batterij", Description = "Voor de zaklamp.", Category = ItemCategory.Resource, Stack = 10 },

            new Spec { Id = 30, Key = "wood", Name = "Hout", Description = "Om te bouwen en te craften.", Category = ItemCategory.Resource, Stack = 1000 },
            new Spec { Id = 31, Key = "stone", Name = "Steen", Description = "Voor gereedschap en bouwen.", Category = ItemCategory.Resource, Stack = 1000 },
            new Spec { Id = 32, Key = "scrap", Name = "Schroot", Description = "Voor gereedschap, filters en munitie.", Category = ItemCategory.Resource, Stack = 500 },

            new Spec { Id = 40, Key = "backpack", Name = "Rugzak", Description = "Geeft je 6 extra plekken.", Category = ItemCategory.Clothing, Wear = WearSlot.Back, BackpackSlots = 6, Condition = true },
        };

        [MenuItem("Sweep/Build Item Database", priority = 41)]
        public static void Build()
        {
            EnsureFolder(DataDir);
            EnsureFolder(IconDir);
            EnsureFolder(Root + "/Resources/Sweep");

            ItemDatabase database = AssetDatabase.LoadAssetAtPath<ItemDatabase>(DatabasePath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<ItemDatabase>();
                AssetDatabase.CreateAsset(database, DatabasePath);
            }

            List<ItemDefinition> items = new List<ItemDefinition>();
            foreach (Spec spec in Specs)
            {
                items.Add(BuildItem(spec));
            }

            // Items die iemand zelf in de map heeft gezet blijven ook in de database.
            foreach (string guid in AssetDatabase.FindAssets("t:ItemDefinition", new[] { DataDir }))
            {
                ItemDefinition extra = AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (extra != null && !items.Contains(extra))
                {
                    items.Add(extra);
                }
            }

            database.Items = items;
            EditorUtility.SetDirty(database);
            CheckDuplicateIds(items);

            PatchPlayerPrefab();
            AssetDatabase.SaveAssets();
            PatchScene();

            Debug.Log("[Sweep] Item database gebouwd: " + items.Count + " items.");
        }

        private static ItemDefinition BuildItem(Spec spec)
        {
            string path = DataDir + "/" + spec.Key + ".asset";
            ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            bool created = item == null;
            if (created)
            {
                item = ScriptableObject.CreateInstance<ItemDefinition>();
                AssetDatabase.CreateAsset(item, path);
            }

            item.Id = spec.Id;
            item.DisplayName = spec.Name;
            item.Category = spec.Category;
            item.Icon = LoadIcon(spec.Key);

            if (created)
            {
                item.Description = spec.Description;
                item.MaxStack = spec.Stack;
                item.Ammo = spec.Ammo;
                item.HasCondition = spec.Condition;
                item.Wear = spec.Wear;
                item.BackpackSlots = spec.BackpackSlots;
                item.Food = spec.Food;
                item.Water = spec.Water;
                item.DigestSeconds = spec.Digest;
                item.SpoilSeconds = spec.Spoil;
                item.SicknessChance = spec.Sickness;
                item.StopsBleeds = spec.StopsBleeds;
                item.BleedStopDelay = spec.BleedDelay;
                item.Heal = spec.Heal;
            }

            if (!string.IsNullOrEmpty(spec.Weapon))
            {
                item.Weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(WeaponDataDir + "/" + spec.Weapon + ".asset");
                item.Ammo = item.Weapon != null ? item.Weapon.Ammo : AmmoType.None;
                item.MaxStack = 1;
                if (item.Weapon == null)
                {
                    Debug.LogWarning("[Sweep] Wapen " + spec.Weapon + " niet gevonden in " + WeaponDataDir + ". Draai eerst Build Play-Test Map.");
                }
            }

            EditorUtility.SetDirty(item);
            return item;
        }

        private static Texture2D LoadIcon(string key)
        {
            string path = IconDir + "/Icon_" + key + ".png";
            if (!File.Exists(path))
            {
                return null;
            }

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                bool dirty = importer.textureType != TextureImporterType.Default || importer.mipmapEnabled || !importer.alphaIsTransparency
                    || importer.textureCompression != TextureImporterCompression.Uncompressed;
                if (dirty)
                {
                    importer.textureType = TextureImporterType.Default;
                    importer.mipmapEnabled = false;
                    importer.alphaIsTransparency = true;
                    importer.sRGBTexture = true;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.maxTextureSize = 256;
                    importer.SaveAndReimport();
                }
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void CheckDuplicateIds(List<ItemDefinition> items)
        {
            HashSet<ushort> seen = new HashSet<ushort>();
            foreach (ItemDefinition item in items)
            {
                if (item.Id == 0)
                {
                    Debug.LogError("[Sweep] Item " + item.name + " heeft Id 0. Geef het een uniek nummer.", item);
                }
                else if (!seen.Add(item.Id))
                {
                    Debug.LogError("[Sweep] Item-Id " + item.Id + " komt dubbel voor (" + item.name + ").", item);
                }
            }
        }

        private static void PatchPlayerPrefab()
        {
            if (!File.Exists(PlayerPrefabPath))
            {
                Debug.LogWarning("[Sweep] Geen Player prefab gevonden. Draai eerst Build Play-Test Map.");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                if (root.GetComponent<PlayerInventory>() == null)
                {
                    root.AddComponent<PlayerInventory>();
                    PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                    Debug.Log("[Sweep] PlayerInventory toegevoegd aan de Player prefab.");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Legt test-loot voor de nieuwe items neer bij de spawn (alleen als die er nog niet ligt).</summary>
        private static void PatchScene()
        {
            if (!File.Exists(ScenePath))
            {
                return;
            }

            Scene active = SceneManager.GetActiveScene();
            bool wasOpen = active.path == ScenePath;
            if (!wasOpen && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            Scene scene = wasOpen ? active : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            WorldLoot loot = Object.FindAnyObjectByType<WorldLoot>();
            if (loot == null)
            {
                return;
            }

            string[] keys = { "bandage", "canned_beans", "water_bottle", "backpack", "wood", "stone", "scrap", "knife", "hatchet", "flashlight", "battery", "matches" };
            int[] amounts = { 2, 2, 1, 1, 200, 150, 40, 1, 1, 1, 2, 1 };
            bool changed = false;
            for (int i = 0; i < keys.Length; i++)
            {
                string name = "Loot_Item_" + keys[i];
                if (loot.transform.Find(name) != null)
                {
                    continue;
                }

                // Opnieuw laden: na het openen van de scène zijn oude referenties soms weg.
                ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(DataDir + "/" + keys[i] + ".asset");
                if (item == null)
                {
                    continue;
                }

                GameObject point = new GameObject(name);
                point.transform.SetParent(loot.transform, false);
                float angle = i * Mathf.PI * 2f / keys.Length;
                point.transform.position = new Vector3(Mathf.Sin(angle) * 7f, 0f, -8f + Mathf.Cos(angle) * 7f);
                point.transform.rotation = Quaternion.Euler(0f, i * 37f, 0f);
                LootSpawnPoint spawn = point.AddComponent<LootSpawnPoint>();
                spawn.Item = item;
                spawn.Amount = amounts[i];
                spawn.RespawnSeconds = 60f;
                changed = true;
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[Sweep] Test-loot voor items toegevoegd aan de PlayTest scène.");
            }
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
