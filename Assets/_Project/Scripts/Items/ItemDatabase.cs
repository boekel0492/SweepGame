using System.Collections.Generic;
using Sweep.Combat;
using UnityEngine;

namespace Sweep.Items
{
    /// <summary>Lijst van alle items. Staat in Resources/Sweep/ItemDatabase.asset.</summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [CreateAssetMenu(fileName = "ItemDatabase", menuName = "Sweep/Item Database")]
    public sealed class ItemDatabase : ScriptableObject
    {
        public const string ResourcePath = "Sweep/ItemDatabase";

        public List<ItemDefinition> Items = new List<ItemDefinition>();

        private static ItemDatabase instance;
        private Dictionary<ushort, ItemDefinition> byId;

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

        private void OnEnable()
        {
            byId = null;
        }

        private void BuildIndex()
        {
            byId = new Dictionary<ushort, ItemDefinition>();
            foreach (ItemDefinition item in Items)
            {
                if (item != null && item.Id != 0 && !byId.ContainsKey(item.Id))
                {
                    byId.Add(item.Id, item);
                }
            }
        }

        public static ItemDefinition Get(ushort id)
        {
            ItemDatabase database = Instance;
            if (id == 0 || database == null)
            {
                return null;
            }

            if (database.byId == null)
            {
                database.BuildIndex();
            }

            database.byId.TryGetValue(id, out ItemDefinition item);
            return item;
        }

        public static ItemDefinition ForWeapon(WeaponDefinition weapon)
        {
            if (weapon == null || Instance == null)
            {
                return null;
            }

            foreach (ItemDefinition item in Instance.Items)
            {
                if (item != null && item.Weapon == weapon)
                {
                    return item;
                }
            }

            return null;
        }

        public static ItemDefinition ForWeaponId(byte weaponId)
        {
            return ForWeapon(WeaponDatabase.Get(weaponId));
        }

        public static ItemDefinition ForAmmo(AmmoType ammo)
        {
            if (ammo == AmmoType.None || Instance == null)
            {
                return null;
            }

            foreach (ItemDefinition item in Instance.Items)
            {
                if (item != null && item.IsAmmo && item.Ammo == ammo)
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>Zoekt een item op naam (voor console-commando's).</summary>
        public static ItemDefinition Find(string query)
        {
            if (Instance == null || string.IsNullOrEmpty(query))
            {
                return null;
            }

            string lower = query.ToLowerInvariant();
            foreach (ItemDefinition item in Instance.Items)
            {
                if (item != null && item.name.ToLowerInvariant() == lower)
                {
                    return item;
                }
            }

            foreach (ItemDefinition item in Instance.Items)
            {
                if (item != null && (item.name.ToLowerInvariant().Contains(lower) || item.DisplayName.ToLowerInvariant().Contains(lower)))
                {
                    return item;
                }
            }

            return null;
        }
    }
}
