using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Items
{
    [Serializable]
    public sealed class LootEntry
    {
        public ItemDefinition Item;
        public int Weight = 10;
        public int Min = 1;
        public int Max = 1;
    }

    [CreateAssetMenu(menuName = "Sweep/Loot Table")]
    public sealed class LootTable : ScriptableObject
    {
        public string DisplayName;
        public List<LootEntry> Entries = new List<LootEntry>();

        public ItemStack Roll()
        {
            int total = 0;
            foreach (LootEntry entry in Entries)
            {
                if (entry.Item != null)
                {
                    total += Mathf.Max(0, entry.Weight);
                }
            }

            if (total <= 0)
            {
                return ItemStack.Empty;
            }

            int pick = UnityEngine.Random.Range(0, total);
            foreach (LootEntry entry in Entries)
            {
                if (entry.Item == null || entry.Weight <= 0)
                {
                    continue;
                }

                pick -= entry.Weight;
                if (pick < 0)
                {
                    ItemStack stack = entry.Item.Create(UnityEngine.Random.Range(entry.Min, entry.Max + 1));
                    if (entry.Item.IsWeapon)
                    {
                        // Gevonden wapens zijn gebruikt: 25-90% staat.
                        stack.Fresh = (ushort)UnityEngine.Random.Range(ItemStack.FullFresh / 4, ItemStack.FullFresh * 9 / 10 + 1);
                    }

                    return stack;
                }
            }

            return ItemStack.Empty;
        }
    }
}
