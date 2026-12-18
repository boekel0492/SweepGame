using System.Collections.Generic;
using Sweep.Combat;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Items
{
    /// <summary>
    /// Optional component next to an ItemContainer that decides who may open it, what it takes and what it says
    /// (building deployables: storage boxes, the territory core). Without one the container is open to all.
    /// </summary>
    public interface IContainerHost
    {
        string ContainerPrompt(ItemContainer container);
        bool ServerAllowOpen(ItemContainer container, PlayerInventory user);
        bool Accepts(ItemContainer container, int slot, ItemStack stack);
    }

#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class ItemContainer : NetworkBehaviour, IItemSlots, IInteractable
    {
        private static readonly List<ItemContainer> all = new List<ItemContainer>();

        public static IReadOnlyList<ItemContainer> All => all;

        [SerializeField] private int size = 12;
        [SerializeField] private string title = "Kist";

        private readonly NetworkVariable<FixedString64Bytes> titleValue = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private NetworkList<ItemStack> slots;
        private List<ItemStack> pending;
        private IContainerHost host;

        public NetworkList<ItemStack> Slots => slots;
        public string Title => titleValue.Value.ToString();
        public int SlotCount => slots != null ? slots.Count : 0;
        public bool IsEmptyContainer
        {
            get
            {
                for (int i = 0; i < SlotCount; i++)
                {
                    if (!slots[i].IsEmpty)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        public bool CanInteract => IsSpawned;
        public string Prompt => host != null ? host.ContainerPrompt(this) : "[E] " + Title + (IsEmptyContainer ? " (leeg)" : " doorzoeken");

        private void Awake()
        {
            host = GetComponent<IContainerHost>();
            slots = new NetworkList<ItemStack>(null, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        }

        public void ServerSetup(string containerTitle, List<ItemStack> contents, int slotCount)
        {
            title = containerTitle;
            size = Mathf.Clamp(slotCount, 1, 48);
            pending = contents;
        }

        public override void OnNetworkSpawn()
        {
            all.Add(this);
            int interactLayer = LayerMask.NameToLayer("Interact");
            if (interactLayer >= 0)
            {
                gameObject.layer = interactLayer;
            }

            if (!IsServer)
            {
                return;
            }

            titleValue.Value = new FixedString64Bytes(title ?? "");
            slots.Clear();
            for (int i = 0; i < size; i++)
            {
                slots.Add(ItemStack.Empty);
            }

            if (pending != null)
            {
                foreach (ItemStack stack in pending)
                {
                    ItemTransfer.Add(this, stack, 0, size);
                }

                pending = null;
            }
        }

        public override void OnNetworkDespawn()
        {
            all.Remove(this);
        }

        public ItemStack GetSlot(int slot)
        {
            return slot >= 0 && slot < SlotCount ? slots[slot] : ItemStack.Empty;
        }

        public void SetSlot(int slot, ItemStack stack)
        {
            if (IsServer && slot >= 0 && slot < SlotCount)
            {
                slots[slot] = stack.IsEmpty ? ItemStack.Empty : stack;
            }
        }

        public bool Accepts(int slot, ItemStack stack)
        {
            return host == null || stack.IsEmpty || host.Accepts(this, slot, stack);
        }

        public void ServerInteract(PlayerInventory user)
        {
            if (IsSpawned && user != null && (host == null || host.ServerAllowOpen(this, user)))
            {
                user.ServerOpenContainer(this);
            }
        }
    }
}
