using System;
using Unity.Netcode;

namespace Sweep.Items
{
    [Serializable]
    public struct ItemStack : INetworkSerializable, IEquatable<ItemStack>
    {
        public const ushort FullFresh = 1000;

        public ushort Id;
        public ushort Amount;
        public ushort Data;
        public ushort Fresh;
        /// <summary>Wapens: wat erop zit (demper, red dot, camo). Zie Sweep.Combat.WeaponMods.</summary>
        public ushort Mods;

        public bool IsEmpty => Id == 0 || Amount == 0;
        public ItemDefinition Definition => ItemDatabase.Get(Id);
        public bool IsSpoiled => Fresh == 0 && Definition != null && Definition.Spoils;

        public static ItemStack Empty => default;

        public ItemStack WithAmount(int amount)
        {
            ItemStack copy = this;
            copy.Amount = (ushort)Math.Max(0, amount);
            if (copy.Amount == 0)
            {
                return Empty;
            }

            return copy;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Id);
            serializer.SerializeValue(ref Amount);
            serializer.SerializeValue(ref Data);
            serializer.SerializeValue(ref Fresh);
            serializer.SerializeValue(ref Mods);
        }

        public bool Equals(ItemStack other)
        {
            return Id == other.Id && Amount == other.Amount && Data == other.Data && Fresh == other.Fresh && Mods == other.Mods;
        }

        public override bool Equals(object obj)
        {
            return obj is ItemStack other && Equals(other);
        }

        public override int GetHashCode()
        {
            return Id | (Amount << 16);
        }
    }
}
