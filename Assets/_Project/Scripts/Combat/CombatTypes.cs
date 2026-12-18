using Sweep.Items;
using Unity.Netcode;

namespace Sweep.Combat
{
    /// <summary>Waar een kogel raakt. Body = borst, Limb = benen (oude namen behouden voor compatibiliteit).</summary>
    public enum HitZone : byte
    {
        Body = 0,
        Head = 1,
        Limb = 2,
        Arm = 3,
        Stomach = 4
    }

    public struct WeaponState : INetworkSerializeByMemcpy
    {
        public byte Slot;
        public byte WeaponId;
        public byte Magazine;
        public bool Reloading;
        public uint LastShot;
        /// <summary>Onderdelen op het wapen in je hand (WeaponMods), zodat andere spelers ze ook zien.</summary>
        public ushort Mods;
    }

    /// <summary>Magazijn vullen: in welk vak (vak+1, 0 = niet bezig) en wanneer de huidige kogel begon.</summary>
    public struct MagazineFill : INetworkSerializeByMemcpy
    {
        public byte Slot;
        public double RoundStart;
        public float RoundTime;
    }

    public interface IInteractable
    {
        string Prompt { get; }
        bool CanInteract { get; }
        void ServerInteract(PlayerInventory user);
    }
}
