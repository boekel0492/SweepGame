using System;
using System.Collections.Generic;
using Sweep.Combat;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Items
{
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerInventory : NetworkBehaviour, IItemSlots
    {
        public const int HotbarSize = 6;
        public const int MainStart = 6;
        public const int MainSize = 24;
        public const int BaseMainSlots = 12;
        public const int WearStart = 30;
        public const int WearSize = 6;
        public const int Size = 36;
        public const byte SideSelf = 0;
        public const byte SideContainer = 1;

        private const float ContainerRange = 4f;

        private NetworkList<ItemStack> slots;
        private PlayerController controller;
        private PlayerHealth health;
        private PlayerWeapons weapons;
        private ItemContainer openContainer;
        private float spoilTimer;
        private float saveTimer;
        private bool loadPending;

        public event Action ServerChanged;
        public event Action ClientChanged;

        public NetworkList<ItemStack> Slots => slots;
        public int SlotCount => slots != null ? slots.Count : 0;
        public ItemContainer OpenContainer { get; private set; }
        public float LastPickupTime { get; private set; } = -10f;
        public string LastMessage { get; private set; } = "";
        public float LastMessageTime { get; private set; } = -10f;
        public PlayerController Controller => controller;
        public string SavePath { get; set; }

        public int UnlockedMainSlots
        {
            get
            {
                ItemDefinition back = GetSlot(WearIndex(WearSlot.Rug)).Definition;
                int extra = back != null ? back.ExtraSlots : 0;
                return Mathf.Clamp(BaseMainSlots + extra, BaseMainSlots, MainSize);
            }
        }

        public float TotalWeight
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < SlotCount; i++)
                {
                    ItemStack stack = slots[i];
                    ItemDefinition definition = stack.Definition;
                    if (definition != null)
                    {
                        total += definition.Weight * stack.Amount;
                    }
                }

                return total;
            }
        }

        public static int WearIndex(WearSlot wear)
        {
            return WearStart + Mathf.Clamp((int)wear - 1, 0, WearSize - 1);
        }

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            health = GetComponent<PlayerHealth>();
            weapons = GetComponent<PlayerWeapons>();
            slots = new NetworkList<ItemStack>(null, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);
        }

        public override void OnNetworkSpawn()
        {
            slots.OnListChanged += OnListChanged;
            if (!IsServer)
            {
                return;
            }

            slots.Clear();
            for (int i = 0; i < Size; i++)
            {
                slots.Add(ItemStack.Empty);
            }

            loadPending = true;
        }

        public override void OnNetworkDespawn()
        {
            slots.OnListChanged -= OnListChanged;
            if (IsServer)
            {
                PlayerSaveSystem.ServerSave(this);
            }
        }

        private void OnListChanged(NetworkListEvent<ItemStack> change)
        {
            ClientChanged?.Invoke();
            if (IsServer)
            {
                ServerChanged?.Invoke();
            }
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }

            if (loadPending)
            {
                loadPending = false;
                PlayerSaveSystem.ServerLoad(this);
            }

            saveTimer += Time.deltaTime;
            if (saveTimer >= 60f)
            {
                saveTimer = 0f;
                PlayerSaveSystem.ServerSave(this);
            }

            spoilTimer += Time.deltaTime;
            if (spoilTimer >= ItemSpoilage.Interval)
            {
                ItemSpoilage.Tick(this, spoilTimer);
                spoilTimer = 0f;
            }

            if (openContainer != null && (!openContainer.IsSpawned || !InRange(openContainer)))
            {
                ServerCloseContainer();
            }
        }

        public ItemStack GetSlot(int slot)
        {
            return slots != null && slot >= 0 && slot < slots.Count ? slots[slot] : ItemStack.Empty;
        }

        public void SetSlot(int slot, ItemStack stack)
        {
            if (IsServer && slot >= 0 && slot < SlotCount)
            {
                slots[slot] = stack.IsEmpty ? ItemStack.Empty : stack;
            }
        }

        public bool IsUnlocked(int slot)
        {
            if (slot >= MainStart && slot < MainStart + MainSize)
            {
                return slot - MainStart < UnlockedMainSlots;
            }

            return slot >= 0 && slot < Size;
        }

        public bool Accepts(int slot, ItemStack stack)
        {
            if (stack.IsEmpty)
            {
                if (slot == WearIndex(WearSlot.Rug))
                {
                    for (int i = MainStart + BaseMainSlots; i < MainStart + MainSize; i++)
                    {
                        if (!GetSlot(i).IsEmpty)
                        {
                            ServerMessage("Maak je rugzak eerst leeg.");
                            return false;
                        }
                    }
                }

                return true;
            }

            if (!IsUnlocked(slot))
            {
                return false;
            }

            ItemDefinition definition = stack.Definition;
            if (definition == null)
            {
                return false;
            }

            if (slot >= WearStart)
            {
                return definition.Wear != WearSlot.None && WearIndex(definition.Wear) == slot && stack.Amount == 1;
            }

            if (definition.Wear == WearSlot.Rug && slot >= MainStart + BaseMainSlots && slot < MainStart + MainSize)
            {
                return false;
            }

            return true;
        }

        public int CountItem(ushort id)
        {
            int total = 0;
            for (int i = 0; i < SlotCount; i++)
            {
                ItemStack stack = GetSlot(i);
                if (stack.Id == id && i < WearStart)
                {
                    total += stack.Amount;
                }
            }

            return total;
        }

        public int ServerAdd(ItemStack stack)
        {
            if (!IsServer || stack.IsEmpty)
            {
                return 0;
            }

            ItemDefinition definition = stack.Definition;
            if (definition == null)
            {
                return stack.Amount;
            }

            bool hotbarFirst = definition.Category != ItemCategory.Grondstof && definition.Category != ItemCategory.Munitie && definition.Category != ItemCategory.Kleding;
            int remaining;
            if (hotbarFirst)
            {
                remaining = ItemTransfer.Add(this, stack, 0, HotbarSize);
                remaining = ItemTransfer.Add(this, stack.WithAmount(remaining), MainStart, UnlockedMainSlots);
            }
            else
            {
                remaining = ItemTransfer.Add(this, stack, MainStart, UnlockedMainSlots);
                remaining = ItemTransfer.Add(this, stack.WithAmount(remaining), 0, HotbarSize);
            }

            return remaining;
        }

        public void ServerAddOrDrop(ItemStack stack)
        {
            int remaining = ServerAdd(stack);
            if (remaining > 0)
            {
                ServerDrop(stack.WithAmount(remaining));
            }

            if (remaining < stack.Amount)
            {
                PickupFeedbackRpc(stack.Id, stack.Amount - remaining);
            }
        }

        public bool ServerRemove(ushort id, int amount)
        {
            if (!IsServer || CountItem(id) < amount)
            {
                return false;
            }

            for (int i = WearStart - 1; i >= 0 && amount > 0; i--)
            {
                ItemStack stack = GetSlot(i);
                if (stack.Id != id)
                {
                    continue;
                }

                int taken = Mathf.Min(stack.Amount, amount);
                SetSlot(i, stack.WithAmount(stack.Amount - taken));
                amount -= taken;
            }

            return true;
        }

        public List<ItemStack> ServerTakeAll()
        {
            List<ItemStack> items = new List<ItemStack>();
            for (int i = 0; i < SlotCount; i++)
            {
                if (!GetSlot(i).IsEmpty)
                {
                    items.Add(GetSlot(i));
                    SetSlot(i, ItemStack.Empty);
                }
            }

            return items;
        }

        public void ServerClear()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                SetSlot(i, ItemStack.Empty);
            }
        }

        public void ServerDrop(ItemStack stack)
        {
            if (!IsServer || stack.IsEmpty || WorldLoot.Instance == null)
            {
                return;
            }

            Vector3 position = transform.position + transform.forward * 0.8f + Vector3.up * 0.5f;
            WorldLoot.Instance.SpawnDropped(stack, position, transform.rotation);
        }

        public void ServerOpenContainer(ItemContainer container)
        {
            if (!IsServer || container == null || !InRange(container))
            {
                return;
            }

            openContainer = container;
            OpenContainerRpc(new NetworkObjectReference(container.NetworkObject));
        }

        private void ServerCloseContainer()
        {
            openContainer = null;
            CloseContainerRpc();
        }

        private bool InRange(ItemContainer container)
        {
            Vector3 eye = controller.ServerEyePosition;
            Collider target = container.GetComponentInChildren<Collider>();
            Vector3 closest = target != null ? target.ClosestPoint(eye) : container.transform.position;
            return Vector3.Distance(eye, closest) <= ContainerRange;
        }

        private IItemSlots Side(byte side)
        {
            if (side == SideSelf)
            {
                return this;
            }

            if (side == SideContainer && openContainer != null && openContainer.IsSpawned && InRange(openContainer))
            {
                return openContainer;
            }

            return null;
        }

        private bool CanAct(RpcParams rpcParams)
        {
            return rpcParams.Receive.SenderClientId == OwnerClientId && (health == null || !health.IsDead);
        }

        public void RequestMove(byte fromSide, int fromSlot, byte toSide, int toSlot, int amount)
        {
            MoveRpc(fromSide, (byte)fromSlot, toSide, (byte)toSlot, (ushort)Mathf.Clamp(amount, 0, ushort.MaxValue));
        }

        [Rpc(SendTo.Server)]
        private void MoveRpc(byte fromSide, byte fromSlot, byte toSide, byte toSlot, ushort amount, RpcParams rpcParams = default)
        {
            if (!CanAct(rpcParams))
            {
                return;
            }

            // Kogels op een magazijn slepen = vullen; magazijn op kogels = leeghalen.
            if (fromSide == SideSelf && toSide == SideSelf && weapons != null && weapons.ServerHandleDrop(fromSlot, toSlot))
            {
                return;
            }

            ItemTransfer.Move(Side(fromSide), fromSlot, Side(toSide), toSlot, amount);
        }

        public void RequestQuickMove(byte side, int slot)
        {
            QuickMoveRpc(side, (byte)slot);
        }

        [Rpc(SendTo.Server)]
        private void QuickMoveRpc(byte side, byte slot, RpcParams rpcParams = default)
        {
            if (!CanAct(rpcParams))
            {
                return;
            }

            IItemSlots from = Side(side);
            if (from == null)
            {
                return;
            }

            ItemStack stack = from.GetSlot(slot);
            if (stack.IsEmpty)
            {
                return;
            }

            if (side == SideContainer)
            {
                int left = ServerAdd(stack);
                from.SetSlot(slot, stack.WithAmount(left));
                if (left < stack.Amount)
                {
                    PickupFeedbackRpc(stack.Id, stack.Amount - left);
                }

                return;
            }

            IItemSlots container = Side(SideContainer);
            // Wat je aanhebt gaat naar je eigen inventory, niet in het lichaam of de kist die toevallig openstaat.
            if (container != null && slot < WearStart)
            {
                int left = ItemTransfer.Add(container, stack, 0, container.SlotCount);
                SetSlot(slot, stack.WithAmount(left));
                return;
            }

            ItemDefinition definition = stack.Definition;
            if (slot >= WearStart)
            {
                for (int i = 0; i < MainStart + BaseMainSlots; i++)
                {
                    int target = (i + MainStart) % (MainStart + BaseMainSlots);
                    if (GetSlot(target).IsEmpty && ItemTransfer.Move(this, slot, this, target, 0))
                    {
                        return;
                    }
                }

                return;
            }

            if (definition != null && definition.Wear != WearSlot.None)
            {
                int wear = WearIndex(definition.Wear);
                if (ItemTransfer.Move(this, slot, this, wear, 1))
                {
                    return;
                }
            }

            bool inHotbar = slot < HotbarSize;
            int left2 = inHotbar
                ? ItemTransfer.Add(this, stack, MainStart, UnlockedMainSlots)
                : ItemTransfer.Add(this, stack, 0, HotbarSize);
            SetSlot(slot, stack.WithAmount(left2));
        }

        public void RequestSplit(byte side, int slot)
        {
            SplitRpc(side, (byte)slot);
        }

        [Rpc(SendTo.Server)]
        private void SplitRpc(byte side, byte slot, RpcParams rpcParams = default)
        {
            if (!CanAct(rpcParams))
            {
                return;
            }

            IItemSlots target = Side(side);
            if (target == null)
            {
                return;
            }

            ItemStack stack = target.GetSlot(slot);
            if (stack.IsEmpty || stack.Amount < 2)
            {
                return;
            }

            int start = side == SideSelf ? MainStart : 0;
            int end = side == SideSelf ? MainStart + UnlockedMainSlots : target.SlotCount;
            for (int i = start; i < end; i++)
            {
                if (target.GetSlot(i).IsEmpty)
                {
                    ItemTransfer.Move(target, slot, target, i, stack.Amount / 2);
                    return;
                }
            }

            if (side == SideSelf)
            {
                for (int i = 0; i < HotbarSize; i++)
                {
                    if (GetSlot(i).IsEmpty)
                    {
                        ItemTransfer.Move(this, slot, this, i, stack.Amount / 2);
                        return;
                    }
                }
            }
        }

        public void RequestDrop(byte side, int slot, int amount)
        {
            DropRpc(side, (byte)slot, (ushort)Mathf.Clamp(amount, 0, ushort.MaxValue));
        }

        [Rpc(SendTo.Server)]
        private void DropRpc(byte side, byte slot, ushort amount, RpcParams rpcParams = default)
        {
            if (!CanAct(rpcParams))
            {
                return;
            }

            IItemSlots target = Side(side);
            if (target == null)
            {
                return;
            }

            ItemStack stack = target.GetSlot(slot);
            if (stack.IsEmpty)
            {
                return;
            }

            int dropping = amount == 0 ? stack.Amount : Mathf.Min(amount, stack.Amount);
            ItemStack remaining = stack.WithAmount(stack.Amount - dropping);
            if (!target.Accepts(slot, remaining))
            {
                return;
            }

            target.SetSlot(slot, remaining);
            ServerDrop(stack.WithAmount(dropping));
        }

        public void RequestCloseContainer()
        {
            CloseRpc();
        }

        [Rpc(SendTo.Server)]
        private void CloseRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId == OwnerClientId)
            {
                openContainer = null;
            }
        }

        [Rpc(SendTo.Owner)]
        private void OpenContainerRpc(NetworkObjectReference target)
        {
            if (target.TryGet(out NetworkObject networkObject))
            {
                OpenContainer = networkObject.GetComponent<ItemContainer>();
            }
        }

        [Rpc(SendTo.Owner)]
        private void CloseContainerRpc()
        {
            OpenContainer = null;
        }

        public void ClearOpenContainer()
        {
            OpenContainer = null;
        }

        public struct PickupNotice
        {
            public ushort Id;
            public int Amount;
            public float Time;
        }

        public readonly List<PickupNotice> Pickups = new List<PickupNotice>();

        [Rpc(SendTo.Owner)]
        public void PickupFeedbackRpc(ushort id, int amount)
        {
            LastPickupTime = Time.time;
            for (int i = 0; i < Pickups.Count; i++)
            {
                if (Pickups[i].Id == id && Time.time - Pickups[i].Time < 3f)
                {
                    PickupNotice merged = Pickups[i];
                    merged.Amount += amount;
                    merged.Time = Time.time;
                    Pickups[i] = merged;
                    Sweep.Core.SweepSounds.Play(Sweep.Core.SweepSounds.ItemPickup);
                    return;
                }
            }

            Pickups.Add(new PickupNotice { Id = id, Amount = amount, Time = Time.time });
            if (Pickups.Count > 6)
            {
                Pickups.RemoveAt(0);
            }

            Sweep.Core.SweepSounds.Play(Sweep.Core.SweepSounds.ItemPickup);
        }

        public void ServerMessage(string message)
        {
            if (IsServer)
            {
                MessageRpc(message);
            }
        }

        [Rpc(SendTo.Owner)]
        private void MessageRpc(string message)
        {
            LastMessage = message;
            LastMessageTime = Time.time;
        }
    }
}
