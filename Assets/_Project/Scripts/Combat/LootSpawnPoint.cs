using System.Collections.Generic;
using Sweep.Items;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
    public sealed class LootSpawnPoint : MonoBehaviour
    {
        public LootTable Table;
        public ItemDefinition Item;
        public int Amount = 1;
        public bool Crate;
        public int CrateRolls = 4;
        public float RespawnSeconds = 90f;

        [System.NonSerialized] public NetworkObject Current;
        [System.NonSerialized] public float RespawnAt;

        public ItemStack CreateItem()
        {
            if (Table != null)
            {
                return Table.Roll();
            }

            return Item != null ? Item.Create(Amount) : ItemStack.Empty;
        }

        public List<ItemStack> CreateCrateContents()
        {
            List<ItemStack> contents = new List<ItemStack>();
            for (int i = 0; i < CrateRolls; i++)
            {
                ItemStack stack = CreateItem();
                if (!stack.IsEmpty)
                {
                    contents.Add(stack);
                }
            }

            return contents;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Crate ? new Color(0.6f, 0.4f, 0.2f) : new Color(1f, 0.42f, 0f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.1f, Crate ? new Vector3(0.8f, 0.5f, 0.5f) : new Vector3(0.4f, 0.2f, 0.4f));
        }
    }
}
