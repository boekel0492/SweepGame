using System.Collections.Generic;
using Sweep.Combat;
using UnityEngine;

namespace Sweep.Items
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class ItemDatabase : ScriptableObject
    {
        public const string ResourcePath = "Sweep/ItemDatabase";

        public List<ItemDefinition> Items = new List<ItemDefinition>();
        public List<Recipe> Recipes = new List<Recipe>();
        public GameObject PickupPrefab;

        private static ItemDatabase instance;
        private Dictionary<ushort, ItemDefinition> byId;
        private Dictionary<string, ItemDefinition> byKey;

        public static ItemDatabase Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Resources.Load<ItemDatabase>(ResourcePath);
                }

                return instance;
            }
        }

        public static ItemDefinition Get(ushort id)
        {
            ItemDatabase database = Instance;
            if (database == null || id == 0)
            {
                return null;
            }

            database.Index();
            database.byId.TryGetValue(id, out ItemDefinition item);
            return item;
        }

        public static ItemDefinition Find(string key)
        {
            ItemDatabase database = Instance;
            if (database == null || string.IsNullOrEmpty(key))
            {
                return null;
            }

            database.Index();
            database.byKey.TryGetValue(key.ToLowerInvariant(), out ItemDefinition item);
            return item;
        }

        public static ItemDefinition ForWeapon(WeaponDefinition weapon)
        {
            ItemDatabase database = Instance;
            if (database == null || weapon == null)
            {
                return null;
            }

            return database.Items.Find(i => i != null && i.Weapon == weapon);
        }

        public static ItemDefinition ForAmmo(AmmoType ammo)
        {
            ItemDatabase database = Instance;
            if (database == null || ammo == AmmoType.None)
            {
                return null;
            }

            return database.Items.Find(i => i != null && i.Category == ItemCategory.Munitie && i.Ammo == ammo);
        }

        /// <summary>Het standaard magazijn voor een wapen (het kleinste dat past).</summary>
        public static ItemDefinition DefaultMagazine(WeaponDefinition weapon)
        {
            ItemDatabase database = Instance;
            if (database == null || weapon == null)
            {
                return null;
            }

            ItemDefinition best = null;
            foreach (ItemDefinition item in database.Items)
            {
                if (item != null && item.FitsWeapon(weapon) && (best == null || item.MagazineCapacity < best.MagazineCapacity))
                {
                    best = item;
                }
            }

            return best;
        }

        /// <summary>Het item voor een wapen-onderdeel (demper/red dot, of camo met patroon).</summary>
        public static ItemDefinition FindAttachment(Sweep.Combat.AttachmentKind kind, int camo)
        {
            ItemDatabase database = Instance;
            if (database == null || kind == Sweep.Combat.AttachmentKind.None)
            {
                return null;
            }

            return database.Items.Find(i => i != null && i.Attachment == kind && (kind != Sweep.Combat.AttachmentKind.Camo || i.CamoIndex == camo));
        }

        public static Recipe GetRecipe(int index)
        {
            ItemDatabase database = Instance;
            return database != null && index >= 0 && index < database.Recipes.Count ? database.Recipes[index] : null;
        }

        private void Index()
        {
            if (byId != null && byId.Count == Items.Count)
            {
                return;
            }

            byId = new Dictionary<ushort, ItemDefinition>();
            byKey = new Dictionary<string, ItemDefinition>();
            foreach (ItemDefinition item in Items)
            {
                if (item == null)
                {
                    continue;
                }

                byId[item.Id] = item;
                if (!string.IsNullOrEmpty(item.Key))
                {
                    byKey[item.Key.ToLowerInvariant()] = item;
                }
            }
        }

        private void OnEnable()
        {
            byId = null;
        }
    }
}
