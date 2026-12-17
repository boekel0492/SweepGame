using Sweep.Combat;
using UnityEngine;

namespace Sweep.Items
{
    public enum ItemCategory : byte
    {
        Wapen = 0,
        Munitie = 1,
        Eten = 2,
        Drinken = 3,
        Medisch = 4,
        Grondstof = 5,
        Kleding = 6,
        Gereedschap = 7
    }

    public enum WearSlot : byte
    {
        None = 0,
        Hoofd = 1,
        Bovenlijf = 2,
        Handen = 3,
        Benen = 4,
        Voeten = 5,
        Rug = 6
    }

    /// <summary>
    /// Wat er in een wapen zit, opgeslagen in ItemStack.Data van het wapen:
    /// lage byte = kogels in het wapen (magazijn + kamer), hoge byte = item-id van het magazijn erin (0 = geen).
    /// </summary>
    public static class WeaponLoad
    {
        public static int Rounds(ushort data)
        {
            return data & 0xFF;
        }

        public static ushort MagazineId(ushort data)
        {
            return (ushort)(data >> 8);
        }

        public static ushort Pack(ushort magazineId, int rounds)
        {
            return (ushort)(((magazineId & 0xFF) << 8) | Mathf.Clamp(rounds, 0, 255));
        }
    }

    [CreateAssetMenu(menuName = "Sweep/Item")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [Header("Basis")]
        public ushort Id;
        public string Key;
        public string DisplayName;
        [TextArea] public string Description;
        public ItemCategory Category;
        public int MaxStack = 1;
        public float Weight = 0.1f;
        public GameObject Model;
        public Texture2D Picture;
        public Vector3 PictureRotation = new Vector3(20f, -35f, 0f);

        [Header("Wapen en munitie")]
        public WeaponDefinition Weapon;
        public AmmoType Ammo = AmmoType.None;

        [Header("Magazijn")]
        [Tooltip("Aantal kogels dat in dit magazijn past. 0 = geen magazijn.")]
        public int MagazineCapacity;
        [Tooltip("Welke munitie in dit magazijn past.")]
        public AmmoType MagazineAmmo = AmmoType.None;

        [Header("Gebruiken")]
        public int Uses = 1;
        public float UseTime = 2f;
        public float Energy;
        public float Water;
        public float Heal;
        public int StopBleeding;
        public float Sickness;
        public ItemDefinition EmptyResult;

        [Header("Bederf")]
        public bool Spoils;
        public float FreshMinutes = 30f;

        [Header("Dragen")]
        public WearSlot Wear = WearSlot.None;
        public int ExtraSlots;
        public Vector3 WearOffset = new Vector3(0f, -0.3f, -0.15f);
        public Vector3 WearRotation;
        [Tooltip("Kleur van de mouwen in first-person als dit op je bovenlijf zit.")]
        public Color WearColor = new Color(0.3f, 0.33f, 0.25f);

        public bool IsWeapon => Weapon != null;
        public bool IsUsable => Energy != 0f || Water != 0f || Heal != 0f || StopBleeding != 0 || Sickness != 0f;
        public bool IsMagazine => MagazineCapacity > 0;
        // Wapens en magazijnen beginnen leeg: kogels moet je zelf in een magazijn stoppen.
        public int StartData => IsWeapon || IsMagazine ? 0 : Mathf.Max(1, Uses);

        /// <summary>Past dit magazijn in dit wapen?</summary>
        public bool FitsWeapon(WeaponDefinition weapon)
        {
            return IsMagazine && weapon != null && weapon.Reload == ReloadStyle.Magazine && MagazineAmmo == weapon.Ammo;
        }

        public ItemStack Create(int amount)
        {
            return new ItemStack
            {
                Id = Id,
                Amount = (ushort)Mathf.Clamp(amount, 1, Mathf.Max(1, MaxStack)),
                Data = (ushort)StartData,
                Fresh = ItemStack.FullFresh
            };
        }
    }
}
