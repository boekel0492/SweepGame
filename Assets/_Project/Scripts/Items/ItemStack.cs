using System;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Items
{
    /// <summary>
    /// Een stapel items in één slot. Klein en zonder referenties, zodat het goedkoop over het netwerk gaat.
    /// Data = magazijn bij wapens. Condition = slijtage (0-100). Fresh = versheid (0-100, 100 = vers).
    /// </summary>
    [Serializable]
    public struct ItemStack : INetworkSerializeByMemcpy, IEquatable<ItemStack>
    {
        public ushort Id;
        public ushort Amount;
        public byte Data;
        public byte Condition;
        public byte Fresh;
        public byte Reserved;

        public static readonly ItemStack Empty = default;

        public bool IsEmpty => Id == 0 || Amount == 0;
        public ItemDefinition Definition => ItemDatabase.Get(Id);

        public static ItemStack Create(ItemDefinition item, int amount)
        {
            if (item == null || amount <= 0)
            {
                return Empty;
            }

            ItemStack stack = new ItemStack
            {
                Id = item.Id,
                Amount = (ushort)Mathf.Clamp(amount, 1, ushort.MaxValue),
                Condition = 100,
                Fresh = 100
            };

            if (item.Weapon != null)
            {
                stack.Data = (byte)Mathf.Clamp(item.Weapon.MagazineSize, 0, 255);
            }

            return stack;
        }

        public ItemStack WithAmount(int amount)
        {
            ItemStack copy = this;
            copy.Amount = (ushort)Mathf.Clamp(amount, 0, ushort.MaxValue);
            if (copy.Amount == 0)
            {
                return Empty;
            }

            return copy;
        }

        /// <summary>Mogen deze twee stapels samengevoegd worden?</summary>
        public bool CanStackWith(ItemStack other)
        {
            if (IsEmpty || other.IsEmpty || Id != other.Id)
            {
                return false;
            }

            ItemDefinition item = Definition;
            return item != null && item.MaxStack > 1;
        }

        public bool Equals(ItemStack other)
        {
            return Id == other.Id && Amount == other.Amount && Data == other.Data
                && Condition == other.Condition && Fresh == other.Fresh && Reserved == other.Reserved;
        }

        public override bool Equals(object obj)
        {
            return obj is ItemStack other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (Id << 16) ^ Amount ^ (Data << 8) ^ (Condition << 4) ^ Fresh;
        }

        public string Describe()
        {
            ItemDefinition item = Definition;
            string name = item != null ? item.DisplayName : "Item";
            return Amount > 1 ? name + " (" + Amount + ")" : name;
        }
    }
}
