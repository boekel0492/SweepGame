using Sweep.Combat;
using UnityEngine;

namespace Sweep.Items
{
    public enum ItemCategory : byte
    {
        Weapon = 0,
        Ammo = 1,
        Food = 2,
        Drink = 3,
        Medical = 4,
        Resource = 5,
        Tool = 6,
        Clothing = 7
    }

    /// <summary>Kledingplek op je lichaam. None = kan niet gedragen worden.</summary>
    public enum WearSlot : byte
    {
        None = 0,
        Head = 1,
        Torso = 2,
        Hands = 3,
        Legs = 4,
        Feet = 5,
        Back = 6
    }

    /// <summary>
    /// Eén soort item (data, geen gedrag). Alle items staan in de <see cref="ItemDatabase"/>.
    /// Maak nieuwe items via Sweep/Build Item Database of rechtsklik > Create > Sweep > Item.
    /// </summary>
    [CreateAssetMenu(fileName = "Item", menuName = "Sweep/Item Definition")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [Header("Algemeen")]
        [Tooltip("Uniek nummer. 0 = leeg. Nooit veranderen nadat spelers dit item hebben opgeslagen.")]
        public ushort Id;
        public string DisplayName = "Item";
        [TextArea(2, 4)] public string Description = "";
        public ItemCategory Category = ItemCategory.Resource;
        [Min(1)] public int MaxStack = 1;

        [Header("Uiterlijk")]
        [Tooltip("Plaatje in de inventory (render van het 3D-model).")]
        public Texture2D Icon;
        [Tooltip("Model als het item op de grond ligt. Leeg = het wapenmodel of een doosje.")]
        public GameObject WorldPrefab;

        [Header("Wapen / munitie")]
        public WeaponDefinition Weapon;
        public AmmoType Ammo = AmmoType.None;

        [Header("Slijtage")]
        [Tooltip("Heeft dit item een conditie (0-100%)?")]
        public bool HasCondition;

        [Header("Kleding")]
        public WearSlot Wear = WearSlot.None;
        [Tooltip("Extra inventory-plekken als je dit draagt (rugzak).")]
        public int BackpackSlots;

        [Header("Eten en drinken (fase 4, stap 3)")]
        public float Food;
        public float Water;
        [Tooltip("Hoe lang het verteren duurt (seconden speltijd).")]
        public float DigestSeconds = 60f;
        [Tooltip("Hoe lang tot het bedorven is. 0 = bederft nooit.")]
        public float SpoilSeconds;
        [Tooltip("Kans (0-1) dat je misselijk wordt, bv. vies water.")]
        [Range(0f, 1f)] public float SicknessChance;

        [Header("Medisch (fase 4, stap 3)")]
        [Tooltip("Aantal bloedingen dat direct stopt.")]
        public int StopsBleeds;
        [Tooltip("Seconden voordat de bloeding stopt (vod). 0 = direct.")]
        public float BleedStopDelay;
        public float Heal;

        public bool IsWeapon => Weapon != null;
        public bool IsAmmo => Ammo != AmmoType.None && Weapon == null;
        public bool Stackable => MaxStack > 1;
    }
}
