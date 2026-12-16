using System;
using System.Collections.Generic;
using Sweep.Combat;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sweep.Items
{
    /// <summary>
    /// De inventory van een speler. De server is de baas: clients vragen alleen of iets mag
    /// (verplaatsen, laten vallen, hotbar kiezen) en de server controleert alles.
    /// Alleen de eigenaar krijgt de inhoud binnen, andere spelers kunnen je inventory niet zien.
    ///
    /// Indeling (42 slots):
    ///   0-5   hotbar (toetsen 1-6)
    ///   6-29  zakken (24)
    ///   30-35 rugzak (alleen bruikbaar met een rugzak op je rug)
    ///   36-41 kleding: hoofd, torso, handen, benen, voeten, rug
    /// </summary>
    [RequireComponent(typeof(PlayerWeapons))]
    public sealed class PlayerInventory : NetworkBehaviour
    {
        public const int HotbarSize = 6;
        public const int PocketSize = 24;
        public const int BackpackSize = 6;
        public const int WearSize = 6;

        public const int HotbarStart = 0;
        public const int PocketStart = HotbarStart + HotbarSize;
        public const int BackpackStart = PocketStart + PocketSize;
        public const int WearStart = BackpackStart + BackpackSize;
        public const int Total = WearStart + WearSize;

        public const byte NoSelection = 255;

        private NetworkList<ItemStack> slots;

        private readonly NetworkVariable<byte> activeHotbar = new NetworkVariable<byte>(
            NoSelection, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private PlayerWeapons weapons;
        private PlayerController controller;

        /// <summary>Wordt aangeroepen (bij de eigenaar en de server) als er iets in de inventory verandert.</summary>
        public event Action Changed;

        public int ActiveHotbar => activeHotbar.Value == NoSelection ? -1 : activeHotbar.Value;
        public int Count => slots != null ? slots.Count : 0;

        /// <summary>Hoeveel rugzak-slots er nu bruikbaar zijn.</summary>
        public int BackpackCapacity
        {
            get
            {
                ItemDefinition back = Get(WearStart + (int)WearSlot.Back - 1).Definition;
                return back != null ? Mathf.Clamp(back.BackpackSlots, 0, BackpackSize) : 0;
            }
        }

        public ItemStack ActiveStack => ActiveHotbar >= 0 ? Get(ActiveHotbar) : ItemStack.Empty;

        private void Awake()
        {
            slots = new NetworkList<ItemStack>(null, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);
            weapons = GetComponent<PlayerWeapons>();
            controller = GetComponent<PlayerController>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                while (slots.Count < Total)
                {
                    slots.Add(ItemStack.Empty);
                }
            }

            slots.OnListChanged += OnSlotsChanged;
            activeHotbar.OnValueChanged += OnActiveChanged;
        }

        public override void OnNetworkDespawn()
        {
            slots.OnListChanged -= OnSlotsChanged;
            activeHotbar.OnValueChanged -= OnActiveChanged;
        }

        private void OnSlotsChanged(NetworkListEvent<ItemStack> change)
        {
            if (IsServer)
            {
                weapons.ServerSyncEquip();
            }

            Changed?.Invoke();
        }

        private void OnActiveChanged(byte previous, byte current)
        {
            if (IsServer)
            {
                weapons.ServerSyncEquip();
            }

            Changed?.Invoke();
        }

        public ItemStack Get(int index)
        {
            if (slots == null || index < 0 || index >= slots.Count)
            {
                return ItemStack.Empty;
            }

            return slots[index];
        }

        public static bool IsHotbar(int index) => index >= HotbarStart && index < HotbarStart + HotbarSize;
        public static bool IsPocket(int index) => index >= PocketStart && index < PocketStart + PocketSize;
        public static bool IsBackpack(int index) => index >= BackpackStart && index < BackpackStart + BackpackSize;
        public static bool IsWear(int index) => index >= WearStart && index < WearStart + WearSize;
        public static WearSlot WearSlotOf(int index) => IsWear(index) ? (WearSlot)(index - WearStart + 1) : WearSlot.None;

        /// <summary>Kan dit slot nu gebruikt worden? (rugzak-slots alleen met rugzak)</summary>
        public bool IsUsable(int index)
        {
            if (index < 0 || index >= Total)
            {
                return false;
            }

            return !IsBackpack(index) || index - BackpackStart < BackpackCapacity;
        }

        /// <summary>Mag dit item in dit slot liggen?</summary>
        public bool Accepts(int index, ItemStack stack)
        {
            if (!IsUsable(index))
            {
                return false;
            }

            if (stack.IsEmpty)
            {
                return true;
            }

            ItemDefinition item = stack.Definition;
            if (item == null)
            {
                return false;
            }

            if (IsWear(index))
            {
                return item.Wear != WearSlot.None && item.Wear == WearSlotOf(index);
            }

            return true;
        }

        public int CountOf(ushort id)
        {
            int total = 0;
            for (int i = 0; i < Count; i++)
            {
                ItemStack stack = slots[i];
                if (stack.Id == id && !IsWear(i))
                {
                    total += stack.Amount;
                }
            }

            return total;
        }

        public int CountAmmo(AmmoType type)
        {
            ItemDefinition ammo = ItemDatabase.ForAmmo(type);
            return ammo != null ? CountOf(ammo.Id) : 0;
        }

        // ------------------------------------------------------------------ eigenaar: toetsen

        private void Update()
        {
            if (!IsSpawned || !IsOwner)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || controller.InputBlocked || weapons.Health.IsDead || Cursor.lockState != CursorLockMode.Locked)
            {
                return;
            }

            for (int i = 0; i < HotbarSize; i++)
            {
                if (keyboard[Key.Digit1 + i].wasPressedThisFrame)
                {
                    SelectHotbar(i);
                }
            }

            if (keyboard.gKey.wasPressedThisFrame && ActiveHotbar >= 0 && !Get(ActiveHotbar).IsEmpty)
            {
                RequestDrop(ActiveHotbar, Get(ActiveHotbar).Amount);
            }
        }

        // ------------------------------------------------------------------ eigenaar: verzoeken

        /// <summary>Kies een hotbar-slot. Nog een keer hetzelfde = wegdoen.</summary>
        public void SelectHotbar(int index)
        {
            if (index < 0 || index >= HotbarSize)
            {
                return;
            }

            SelectRpc((byte)(ActiveHotbar == index ? NoSelection : index));
        }

        public void RequestMove(int from, int to, int amount)
        {
            MoveRpc((byte)from, (byte)to, (ushort)Mathf.Clamp(amount, 0, ushort.MaxValue));
        }

        public void RequestQuickMove(int from)
        {
            QuickMoveRpc((byte)from);
        }

        public void RequestDrop(int slot, int amount)
        {
            DropRpc((byte)slot, (ushort)Mathf.Clamp(amount, 0, ushort.MaxValue));
        }

        public void RequestSplit(int slot)
        {
            ItemStack stack = Get(slot);
            if (stack.Amount < 2)
            {
                return;
            }

            int free = FindFree(stack, slot, false);
            if (free >= 0)
            {
                RequestMove(slot, free, stack.Amount / 2);
            }
        }

        // ------------------------------------------------------------------ server: RPC's

        [Rpc(SendTo.Server)]
        private void SelectRpc(byte index, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapons.Health.IsDead)
            {
                return;
            }

            if (index != NoSelection && index >= HotbarSize)
            {
                return;
            }

            activeHotbar.Value = index;
        }

        [Rpc(SendTo.Server)]
        private void MoveRpc(byte from, byte to, ushort amount, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapons.Health.IsDead)
            {
                return;
            }

            ServerMove(from, to, amount);
        }

        [Rpc(SendTo.Server)]
        private void QuickMoveRpc(byte from, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapons.Health.IsDead || from >= Total)
            {
                return;
            }

            ItemStack stack = slots[from];
            if (stack.IsEmpty)
            {
                return;
            }

            ItemDefinition item = stack.Definition;
            int target = -1;
            if (IsWear(from))
            {
                target = FindFree(stack, from, false);
            }
            else if (item != null && item.Wear != WearSlot.None && Get(WearStart + (int)item.Wear - 1).IsEmpty)
            {
                target = WearStart + (int)item.Wear - 1;
            }
            else if (IsHotbar(from))
            {
                target = FindIn(stack, PocketStart, PocketSize + BackpackCapacity);
            }
            else
            {
                target = FindIn(stack, HotbarStart, HotbarSize);
            }

            if (target >= 0)
            {
                ServerMove(from, target, stack.Amount);
            }
        }

        [Rpc(SendTo.Server)]
        private void DropRpc(byte slot, ushort amount, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapons.Health.IsDead || slot >= Total)
            {
                return;
            }

            ItemStack stack = slots[slot];
            if (stack.IsEmpty || amount == 0)
            {
                return;
            }

            if (IsWear(slot) && WearSlotOf(slot) == WearSlot.Back && HasBackpackItems())
            {
                return;
            }

            int count = Mathf.Min(amount, stack.Amount);
            slots[slot] = stack.WithAmount(stack.Amount - count);
            ServerDropInWorld(stack.WithAmount(count));
        }

        // ------------------------------------------------------------------ server: logica

        /// <summary>Verplaats (een deel van) een stapel. Ruilt als het doel vol is met iets anders.</summary>
        public bool ServerMove(int from, int to, int amount)
        {
            if (!IsServer || from == to || from < 0 || to < 0 || from >= Total || to >= Total)
            {
                return false;
            }

            ItemStack source = slots[from];
            ItemStack target = slots[to];
            if (source.IsEmpty)
            {
                return false;
            }

            int count = amount <= 0 ? source.Amount : Mathf.Min(amount, source.Amount);
            if (!Accepts(to, source))
            {
                return false;
            }

            // Rugzak niet afdoen als er nog spullen in zitten.
            if (WearSlotOf(from) == WearSlot.Back && HasBackpackItems())
            {
                return false;
            }

            if (target.IsEmpty)
            {
                slots[to] = source.WithAmount(count);
                slots[from] = source.WithAmount(source.Amount - count);
                return true;
            }

            if (source.CanStackWith(target))
            {
                int max = target.Definition.MaxStack;
                int moved = Mathf.Min(count, max - target.Amount);
                if (moved <= 0)
                {
                    return false;
                }

                slots[to] = target.WithAmount(target.Amount + moved);
                slots[from] = source.WithAmount(source.Amount - moved);
                return true;
            }

            // Ruilen kan alleen met de hele stapel en als het andere item terug mag.
            if (count != source.Amount || !Accepts(from, target))
            {
                return false;
            }

            slots[to] = source;
            slots[from] = target;
            return true;
        }

        /// <summary>Voeg items toe. Geeft terug wat niet meer paste.</summary>
        public ItemStack ServerAdd(ItemStack stack)
        {
            if (!IsServer || stack.IsEmpty)
            {
                return stack;
            }

            ItemDefinition item = stack.Definition;
            if (item == null)
            {
                return ItemStack.Empty;
            }

            int remaining = stack.Amount;

            // Eerst bijvullen op bestaande stapels.
            if (item.MaxStack > 1)
            {
                for (int i = 0; i < WearStart && remaining > 0; i++)
                {
                    ItemStack current = slots[i];
                    if (!IsUsable(i) || current.Id != stack.Id || current.Amount >= item.MaxStack)
                    {
                        continue;
                    }

                    int moved = Mathf.Min(remaining, item.MaxStack - current.Amount);
                    slots[i] = current.WithAmount(current.Amount + moved);
                    remaining -= moved;
                }
            }

            // Daarna lege plekken: wapens en gereedschap eerst in de hotbar, de rest eerst in je zakken.
            bool hotbarFirst = item.Category == ItemCategory.Weapon || item.Category == ItemCategory.Tool;
            int[] order = hotbarFirst
                ? new[] { HotbarStart, HotbarSize, PocketStart, PocketSize + BackpackCapacity }
                : new[] { PocketStart, PocketSize + BackpackCapacity, HotbarStart, HotbarSize };

            for (int pass = 0; pass < 2 && remaining > 0; pass++)
            {
                int start = order[pass * 2];
                int length = order[pass * 2 + 1];
                for (int i = start; i < start + length && remaining > 0; i++)
                {
                    if (!IsUsable(i) || !slots[i].IsEmpty)
                    {
                        continue;
                    }

                    int put = Mathf.Min(remaining, item.MaxStack);
                    slots[i] = stack.WithAmount(put);
                    remaining -= put;
                }
            }

            return stack.WithAmount(remaining);
        }

        /// <summary>Haal een aantal van een item weg (bv. munitie bij herladen). Geeft terug hoeveel er weg is.</summary>
        public int ServerConsume(ushort id, int amount)
        {
            if (!IsServer || id == 0 || amount <= 0)
            {
                return 0;
            }

            int taken = 0;
            // Eerst uit de zakken, dan de rugzak, dan de hotbar.
            int[] ranges = { PocketStart, PocketSize, BackpackStart, BackpackSize, HotbarStart, HotbarSize };
            for (int r = 0; r < ranges.Length && taken < amount; r += 2)
            {
                for (int i = ranges[r]; i < ranges[r] + ranges[r + 1] && taken < amount; i++)
                {
                    ItemStack current = slots[i];
                    if (current.Id != id || current.IsEmpty)
                    {
                        continue;
                    }

                    int take = Mathf.Min(amount - taken, current.Amount);
                    slots[i] = current.WithAmount(current.Amount - take);
                    taken += take;
                }
            }

            return taken;
        }

        public int ServerConsumeAmmo(AmmoType type, int amount)
        {
            ItemDefinition ammo = ItemDatabase.ForAmmo(type);
            return ammo != null ? ServerConsume(ammo.Id, amount) : 0;
        }

        public void ServerSetSlot(int index, ItemStack stack)
        {
            if (IsServer && index >= 0 && index < Total && !slots[index].Equals(stack))
            {
                slots[index] = stack;
            }
        }

        /// <summary>Pakt zoveel mogelijk uit een lijst (lichaam, kist). Geeft terug wat er over is.</summary>
        public List<ItemStack> ServerTakeAll(List<ItemStack> items)
        {
            List<ItemStack> remaining = new List<ItemStack>();
            foreach (ItemStack stack in items)
            {
                ItemStack left = ServerAdd(stack);
                if (!left.IsEmpty)
                {
                    remaining.Add(left);
                }
            }

            return remaining;
        }

        /// <summary>Alles eruit (bij doodgaan). De spullen gaan naar het lichaam.</summary>
        public List<ItemStack> ServerStripAll()
        {
            List<ItemStack> items = new List<ItemStack>();
            if (!IsServer)
            {
                return items;
            }

            for (int i = 0; i < slots.Count; i++)
            {
                if (!slots[i].IsEmpty)
                {
                    items.Add(slots[i]);
                    slots[i] = ItemStack.Empty;
                }
            }

            activeHotbar.Value = NoSelection;
            return items;
        }

        public void ServerSelect(int index)
        {
            if (IsServer)
            {
                activeHotbar.Value = index >= 0 && index < HotbarSize ? (byte)index : NoSelection;
            }
        }

        /// <summary>Hotbar-index van een slot, of -1.</summary>
        public int IndexOf(ItemStack stack)
        {
            for (int i = 0; i < Count; i++)
            {
                if (slots[i].Equals(stack))
                {
                    return i;
                }
            }

            return -1;
        }

        private void ServerDropInWorld(ItemStack stack)
        {
            if (WorldLoot.Instance == null || stack.IsEmpty)
            {
                return;
            }

            Vector3 position = transform.position + transform.forward * 0.8f + Vector3.up * 0.5f;
            WorldLoot.Instance.SpawnDropped(stack, position, transform.rotation);
        }

        private bool HasBackpackItems()
        {
            for (int i = BackpackStart; i < BackpackStart + BackpackSize; i++)
            {
                if (!Get(i).IsEmpty)
                {
                    return true;
                }
            }

            return false;
        }

        private int FindIn(ItemStack stack, int start, int length)
        {
            for (int i = start; i < start + length; i++)
            {
                if (IsUsable(i) && Get(i).CanStackWith(stack) && Get(i).Amount < Get(i).Definition.MaxStack)
                {
                    return i;
                }
            }

            for (int i = start; i < start + length; i++)
            {
                if (IsUsable(i) && Get(i).IsEmpty)
                {
                    return i;
                }
            }

            return -1;
        }

        private int FindFree(ItemStack stack, int except, bool allowStack)
        {
            int[] ranges = { PocketStart, PocketSize + BackpackCapacity, HotbarStart, HotbarSize };
            for (int r = 0; r < ranges.Length; r += 2)
            {
                for (int i = ranges[r]; i < ranges[r] + ranges[r + 1]; i++)
                {
                    if (i != except && IsUsable(i) && Get(i).IsEmpty)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }
    }
}
