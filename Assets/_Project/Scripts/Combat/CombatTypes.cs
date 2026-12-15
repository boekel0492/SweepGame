using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
    public enum HitZone : byte
    {
        Body = 0,
        Head = 1,
        Limb = 2
    }

    public enum LootKind : byte
    {
        Weapon = 0,
        Ammo = 1
    }

    public struct LootItem : INetworkSerializeByMemcpy
    {
        public LootKind Kind;
        public byte WeaponId;
        public byte Magazine;
        public AmmoType Ammo;
        public ushort Amount;

        public static LootItem ForWeapon(byte weaponId, int magazine)
        {
            return new LootItem { Kind = LootKind.Weapon, WeaponId = weaponId, Magazine = (byte)Mathf.Clamp(magazine, 0, 255) };
        }

        public static LootItem ForAmmo(AmmoType ammo, int amount)
        {
            return new LootItem { Kind = LootKind.Ammo, Ammo = ammo, Amount = (ushort)Mathf.Clamp(amount, 0, 9999) };
        }

        public string Describe()
        {
            if (Kind == LootKind.Weapon)
            {
                WeaponDefinition weapon = WeaponDatabase.Get(WeaponId);
                return weapon != null ? weapon.DisplayName : "Wapen";
            }

            return WeaponDefinition.AmmoName(Ammo) + " (" + Amount + ")";
        }
    }

    public struct WeaponLoadout : INetworkSerializeByMemcpy
    {
        public byte PrimaryId;
        public byte SecondaryId;
        public byte ActiveSlot;
        public byte PrimaryMagazine;
        public byte SecondaryMagazine;
        public ushort RifleAmmo;
        public ushort PistolAmmo;
        public ushort SniperAmmo;
        public bool Reloading;
        public uint LastShot;

        public byte ActiveId => GetId(ActiveSlot);

        public byte GetId(int slot)
        {
            return slot == 1 ? PrimaryId : slot == 2 ? SecondaryId : (byte)0;
        }

        public void SetId(int slot, byte id)
        {
            if (slot == 1)
            {
                PrimaryId = id;
            }
            else if (slot == 2)
            {
                SecondaryId = id;
            }
        }

        public int GetMagazine(int slot)
        {
            return slot == 1 ? PrimaryMagazine : slot == 2 ? SecondaryMagazine : 0;
        }

        public void SetMagazine(int slot, int value)
        {
            byte clamped = (byte)Mathf.Clamp(value, 0, 255);
            if (slot == 1)
            {
                PrimaryMagazine = clamped;
            }
            else if (slot == 2)
            {
                SecondaryMagazine = clamped;
            }
        }

        public int GetAmmo(AmmoType type)
        {
            switch (type)
            {
                case AmmoType.Rifle762: return RifleAmmo;
                case AmmoType.Pistol9mm: return PistolAmmo;
                case AmmoType.Sniper308: return SniperAmmo;
                default: return 0;
            }
        }

        public void SetAmmo(AmmoType type, int value)
        {
            ushort clamped = (ushort)Mathf.Clamp(value, 0, 999);
            switch (type)
            {
                case AmmoType.Rifle762: RifleAmmo = clamped; break;
                case AmmoType.Pistol9mm: PistolAmmo = clamped; break;
                case AmmoType.Sniper308: SniperAmmo = clamped; break;
            }
        }
    }

    public interface IInteractable
    {
        string Prompt { get; }
        bool CanInteract { get; }
        void ServerInteract(PlayerWeapons user);
    }
}
