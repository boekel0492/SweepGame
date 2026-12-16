using System.Collections.Generic;
using Sweep.Items;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
    public sealed class Corpse : NetworkBehaviour, IInteractable
    {
        private const float Lifetime = 300f;
        private const float EmptyLifetime = 30f;

        private readonly NetworkVariable<FixedString64Bytes> ownerName = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<byte> itemCount = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private List<ItemStack> items = new List<ItemStack>();
        private float despawnAt = float.MaxValue;
        private string pendingName = "";

        public bool CanInteract => IsSpawned && itemCount.Value > 0;

        public string Prompt => itemCount.Value > 0
            ? "[E] Lichaam van " + ownerName.Value + " doorzoeken"
            : "Lichaam van " + ownerName.Value + " (leeg)";

        public override void OnNetworkSpawn()
        {
            int interactLayer = LayerMask.NameToLayer("Interact");
            if (interactLayer >= 0)
            {
                gameObject.layer = interactLayer;
            }

            if (IsServer)
            {
                ownerName.Value = new FixedString64Bytes(pendingName);
                itemCount.Value = (byte)Mathf.Min(items.Count, 255);
            }
        }

        public IReadOnlyList<ItemStack> Items => items;

        public void ServerSetup(string name, List<ItemStack> loot)
        {
            pendingName = name ?? "";
            items = loot ?? new List<ItemStack>();
            despawnAt = Time.time + (items.Count > 0 ? Lifetime : EmptyLifetime);
        }

        private void Update()
        {
            if (IsSpawned && IsServer && Time.time >= despawnAt)
            {
                NetworkObject.Despawn(true);
            }
        }

        public void ServerInteract(PlayerWeapons user)
        {
            if (!IsSpawned || items.Count == 0)
            {
                return;
            }

            if (user.Inventory == null)
            {
                return;
            }

            int before = items.Count;
            items = user.Inventory.ServerTakeAll(items);
            itemCount.Value = (byte)Mathf.Min(items.Count, 255);
            if (items.Count < before)
            {
                user.PickupFeedbackRpc();
            }
            else
            {
                user.InventoryFullRpc();
            }

            if (items.Count == 0)
            {
                despawnAt = Mathf.Min(despawnAt, Time.time + EmptyLifetime);
            }
        }
    }
}
