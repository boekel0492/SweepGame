using Sweep.Items;
using UnityEngine;

namespace Sweep.Combat
{
    /// <summary>
    /// Plek waar loot verschijnt (en na RespawnSeconds terugkomt).
    /// Zet een Item neer, of (oude manier) een Weapon of Ammo.
    /// </summary>
    public sealed class LootSpawnPoint : MonoBehaviour
    {
        public ItemDefinition Item;
        public WeaponDefinition Weapon;
        public AmmoType Ammo = AmmoType.None;
        public int Amount = 30;
        public float RespawnSeconds = 60f;

        [System.NonSerialized] public ItemPickup Current;
        [System.NonSerialized] public float RespawnAt;

        public ItemStack CreateItem()
        {
            if (Item != null)
            {
                return ItemStack.Create(Item, Item.MaxStack > 1 ? Mathf.Max(1, Amount) : 1);
            }

            if (Weapon != null)
            {
                return ItemStack.Create(ItemDatabase.ForWeapon(Weapon), 1);
            }

            return ItemStack.Create(ItemDatabase.ForAmmo(Ammo), Amount);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Weapon != null ? new Color(1f, 0.42f, 0f) : new Color(0.9f, 0.8f, 0.2f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.1f, new Vector3(0.4f, 0.2f, 0.4f));
        }
    }
}
