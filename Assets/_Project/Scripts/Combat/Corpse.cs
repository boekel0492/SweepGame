using System.Collections.Generic;
using Sweep.Items;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
    [RequireComponent(typeof(ItemContainer))]
    public sealed class Corpse : NetworkBehaviour
    {
        private const float Lifetime = 300f;
        private const float EmptyLifetime = 30f;

        private ItemContainer container;
        private float despawnAt = float.MaxValue;
        private bool pendingUniform;
        private readonly NetworkVariable<bool> uniform = new NetworkVariable<bool>();

        private void Awake()
        {
            container = GetComponent<ItemContainer>();
        }

        public void ServerSetup(string name, List<ItemStack> loot, bool wearsUniform = false)
        {
            pendingUniform = wearsUniform;
            List<ItemStack> items = loot ?? new List<ItemStack>();
            container.ServerSetup("Lichaam van " + (string.IsNullOrEmpty(name) ? "speler" : name), items, PlayerInventory.Size);
            despawnAt = Time.time + (items.Count > 0 ? Lifetime : EmptyLifetime);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                uniform.Value = pendingUniform;
            }

            OutfitSwitch outfit = uniform.Value ? GetComponentInChildren<OutfitSwitch>(true) : null;
            if (outfit != null)
            {
                outfit.Wear();
            }
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }

            if (container.IsEmptyContainer)
            {
                despawnAt = Mathf.Min(despawnAt, Time.time + EmptyLifetime);
            }

            if (Time.time >= despawnAt)
            {
                NetworkObject.Despawn(true);
            }
        }
    }
}
