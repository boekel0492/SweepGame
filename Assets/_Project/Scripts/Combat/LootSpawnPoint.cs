using UnityEngine;

namespace Sweep.Combat
{
    public sealed class LootSpawnPoint : MonoBehaviour
    {
        public WeaponDefinition Weapon;
        public AmmoType Ammo = AmmoType.None;
        public int Amount = 30;
        public float RespawnSeconds = 60f;

        [System.NonSerialized] public ItemPickup Current;
        [System.NonSerialized] public float RespawnAt;

        public LootItem CreateItem()
        {
            if (Weapon != null)
            {
                LootItem item = LootItem.ForWeapon(Weapon.Id, Weapon.MagazineSize);
                item.Ammo = Weapon.Ammo;
                item.Amount = (ushort)Mathf.Max(0, Amount);
                return item;
            }

            return LootItem.ForAmmo(Ammo, Amount);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Weapon != null ? new Color(1f, 0.42f, 0f) : new Color(0.9f, 0.8f, 0.2f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.1f, new Vector3(0.4f, 0.2f, 0.4f));
        }
    }
}
