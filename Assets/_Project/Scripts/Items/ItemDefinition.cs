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

        [Header("Wapen-onderdeel")]
        [Tooltip("Demper, red dot of camo: sleep het in de inventory op een wapen.")]
        public AttachmentKind Attachment = AttachmentKind.None;
        [Tooltip("Camo: welk patroon (1-4).")]
        public int CamoIndex;
        /// <summary>Wapenonderhoud: hoeveel staat (0..1) dit item teruggeeft als je het op een wapen sleept.</summary>
        public float WeaponRepair;
        [Tooltip("Model op echte grootte dat op het wapen komt (demper, red dot, scope).")]
        public GameObject MountModel;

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

        [Header("Verzamelen")]
        [Tooltip("Schade per slag op bomen en steen/erts. 0 = geen verzamelgereedschap.")]
        public float GatherPower;
        [Tooltip("Hoe goed het gereedschap op hout werkt (vermenigvuldigt schade en opbrengst).")]
        public float WoodEfficiency = 1f;
        [Tooltip("Hoe goed het gereedschap op steen en erts werkt.")]
        public float StoneEfficiency = 1f;
        [Tooltip("Extra opbrengst per slag (1 = normaal).")]
        public float YieldMultiplier = 1f;
        [Tooltip("Seconden tussen twee slagen.")]
        public float SwingInterval = 1f;
        [Tooltip("Aantal slagen voordat het gereedschap breekt. 0 = onbreekbaar.")]
        public int ToolDurability;
        [Tooltip("Plek en draaiing van het model in de first-person hand.")]
        public Vector3 HoldOffset;
        public Vector3 HoldRotation;

        [Header("Dragen")]
        public WearSlot Wear = WearSlot.None;
        public int ExtraSlots;
        public Vector3 WearOffset = new Vector3(0f, -0.3f, -0.15f);
        public Vector3 WearRotation;
        [Tooltip("Kleur van de mouwen in first-person als dit op je bovenlijf zit.")]
        public Color WearColor = new Color(0.3f, 0.33f, 0.25f);

        [Tooltip("Bedekt het hele lichaam (OutfitSwitch), zoals het uniform van de bewakers.")]
        public bool FullOutfit;

        public bool IsWeapon => Weapon != null;
        public bool IsUsable => Energy != 0f || Water != 0f || Heal != 0f || StopBleeding != 0 || Sickness != 0f;
        public bool IsMagazine => MagazineCapacity > 0;
        public bool IsAttachment => Attachment != AttachmentKind.None;

        /// <summary>Past dit onderdeel op dit wapen?</summary>
        public bool FitsAttachment(WeaponDefinition weapon)
        {
            if (weapon == null)
            {
                return false;
            }

            switch (Attachment)
            {
                case AttachmentKind.Demper: return weapon.AllowSuppressor;
                case AttachmentKind.RedDot: return weapon.AllowRedDot;
                case AttachmentKind.Scope: return weapon.AllowScope;
                case AttachmentKind.Camo: return true;
                default: return false;
            }
        }
        public bool IsGatherTool => GatherPower > 0f;
        public bool HasDurability => ToolDurability > 0;
        // Wapens en magazijnen beginnen leeg: kogels moet je zelf in een magazijn stoppen.
        // Tools store their wear (slagen gebruikt) in ItemStack.Data, so 0 means brand new.
        public int StartData => IsWeapon || IsMagazine || HasDurability ? 0 : Mathf.Max(1, Uses);

        /// <summary>Condition 0..1 of a tool stack (1 = new).</summary>
        public float Condition(ItemStack stack)
        {
            return HasDurability ? Mathf.Clamp01(1f - stack.Data / (float)ToolDurability) : 1f;
        }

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
