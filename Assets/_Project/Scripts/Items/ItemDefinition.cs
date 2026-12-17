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

        public bool IsWeapon => Weapon != null;
        public bool IsUsable => Energy != 0f || Water != 0f || Heal != 0f || StopBleeding != 0 || Sickness != 0f;
        public int StartData => IsWeapon ? Weapon.MagazineSize : Mathf.Max(1, Uses);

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
