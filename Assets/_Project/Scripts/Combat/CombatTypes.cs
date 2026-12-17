using Sweep.Items;
using Unity.Netcode;

namespace Sweep.Combat
{
    public enum HitZone : byte
    {
        Body = 0,
        Head = 1,
        Limb = 2
    }

    public struct WeaponState : INetworkSerializeByMemcpy
    {
        public byte Slot;
        public byte WeaponId;
        public byte Magazine;
        public bool Reloading;
        public uint LastShot;
    }

    public interface IInteractable
    {
        string Prompt { get; }
        bool CanInteract { get; }
        void ServerInteract(PlayerInventory user);
    }
}
