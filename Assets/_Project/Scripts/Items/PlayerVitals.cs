using Sweep.Combat;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Items
{
    public struct VitalsState : INetworkSerializeByMemcpy
    {
        public float Energy;
        public float Water;
        public byte Bleeds;
        public float Sick;
        public byte UseSlot;
        public ushort UseItem;
        public double UseStart;
        public float UseDuration;
    }

    [RequireComponent(typeof(PlayerInventory))]
    public sealed class PlayerVitals : NetworkBehaviour
    {
        public const float Max = 100f;
        public const float LowThreshold = 25f;
        public const float FedThreshold = 80f;
        public const int MaxBleeds = 5;

        private const float EnergyMinutes = 45f;
        private const float WaterMinutes = 30f;
        private const float BleedDamage = 0.6f;
        private const float StarveDamage = 0.3f;
        private const float DehydrateDamage = 0.5f;
        private const float FedRegen = 0.25f;
        private const float SickWaterLoss = 0.15f;
        private const float SpoiledSickness = 90f;

        private readonly NetworkVariable<VitalsState> state = new NetworkVariable<VitalsState>(
            new VitalsState { Energy = 80f, Water = 80f }, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

        private PlayerInventory inventory;
        private PlayerHealth health;
        private PlayerController controller;
        private float tickTimer;
        private bool pendingLoaded;
        private VitalsState pendingState;

        public VitalsState State => state.Value;
        public bool IsHungry => state.Value.Energy < LowThreshold;
        public bool IsThirsty => state.Value.Water < LowThreshold;
        public bool IsFed => state.Value.Energy >= FedThreshold && state.Value.Water >= FedThreshold;
        public bool IsBleeding => state.Value.Bleeds > 0;
        public bool IsUsing => state.Value.UseSlot > 0;

        public float UseProgress
        {
            get
            {
                VitalsState current = state.Value;
                if (current.UseSlot == 0 || current.UseDuration <= 0f || NetworkManager == null)
                {
                    return 0f;
                }

                double now = IsServer ? NetworkManager.ServerTime.Time : NetworkManager.ServerTime.Time;
                return Mathf.Clamp01((float)((now - current.UseStart) / current.UseDuration));
            }
        }

        public float AimShake => IsHungry ? 1.7f : 1f;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            health = GetComponent<PlayerHealth>();
            controller = GetComponent<PlayerController>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && pendingLoaded)
            {
                state.Value = pendingState;
            }
        }

        public void ServerLoad(float energy, float water, int bleeds, float sick)
        {
            VitalsState loaded = new VitalsState
            {
                Energy = Mathf.Clamp(energy, 0f, Max),
                Water = Mathf.Clamp(water, 0f, Max),
                Bleeds = (byte)Mathf.Clamp(bleeds, 0, MaxBleeds),
                Sick = Mathf.Max(0f, sick)
            };

            if (IsSpawned)
            {
                state.Value = loaded;
            }
            else
            {
                pendingState = loaded;
                pendingLoaded = true;
            }
        }

        private void Update()
        {
            if (!IsSpawned)
            {
                return;
            }

            if (controller != null && controller.Motor != null && (IsOwner || IsServer))
            {
                controller.Motor.SpeedScale = IsHungry ? 0.9f : 1f;
            }

            if (!IsServer || health == null || health.IsDead)
            {
                return;
            }

            ServerUseTick();
            tickTimer += Time.deltaTime;
            if (tickTimer >= 1f)
            {
                ServerTick(tickTimer);
                tickTimer = 0f;
            }
        }

        private void ServerTick(float seconds)
        {
            VitalsState current = state.Value;
            bool sprinting = controller != null && controller.Motor != null && controller.Motor.IsSprinting;
            current.Energy = Mathf.Max(0f, current.Energy - seconds * (Max / (EnergyMinutes * 60f)) * (sprinting ? 1.8f : 1f));
            current.Water = Mathf.Max(0f, current.Water - seconds * (Max / (WaterMinutes * 60f)) * (sprinting ? 1.5f : 1f) - (current.Sick > 0f ? SickWaterLoss * seconds : 0f));
            current.Sick = Mathf.Max(0f, current.Sick - seconds);

            bool fed = current.Energy >= FedThreshold && current.Water >= FedThreshold;
            if (current.Bleeds > 0)
            {
                float stopChance = seconds / (fed ? 30f : 90f);
                int bleeds = current.Bleeds;
                for (int i = 0; i < current.Bleeds; i++)
                {
                    if (Random.value < stopChance)
                    {
                        bleeds--;
                    }
                }

                current.Bleeds = (byte)Mathf.Max(0, bleeds);
            }

            float damage = current.Bleeds * BleedDamage + (current.Energy <= 0f ? StarveDamage : 0f) + (current.Water <= 0f ? DehydrateDamage : 0f);
            state.Value = current;

            if (damage > 0f)
            {
                string cause = current.Bleeds > 0 ? "is doodgebloed" : current.Water <= 0f ? "is uitgedroogd" : "is verhongerd";
                health.ServerDamageOverTime(damage * seconds, cause);
            }
            else if (fed)
            {
                health.ServerAddHealth(FedRegen * seconds);
            }
        }

        public void ServerOnHit(float damage)
        {
            if (!IsServer || damage <= 0f)
            {
                return;
            }

            float chance = Mathf.Clamp(damage / 50f, 0.2f, 0.9f);
            if (Random.value < chance)
            {
                VitalsState current = state.Value;
                current.Bleeds = (byte)Mathf.Min(MaxBleeds, current.Bleeds + 1);
                state.Value = current;
            }
        }

        public void ServerAddBleed()
        {
            VitalsState current = state.Value;
            current.Bleeds = (byte)Mathf.Min(MaxBleeds, current.Bleeds + 1);
            state.Value = current;
        }

        public void ServerReset(float energy, float water)
        {
            if (!IsServer)
            {
                return;
            }

            state.Value = new VitalsState { Energy = energy, Water = water };
        }

        public void ServerSet(float energy, float water)
        {
            if (!IsServer)
            {
                return;
            }

            VitalsState current = state.Value;
            current.Energy = Mathf.Clamp(energy, 0f, Max);
            current.Water = Mathf.Clamp(water, 0f, Max);
            state.Value = current;
        }

        public void RequestUse(int slot)
        {
            if (IsOwner)
            {
                UseRpc((byte)slot);
            }
        }

        public void RequestCancel()
        {
            if (IsOwner && IsUsing)
            {
                CancelRpc();
            }
        }

        [Rpc(SendTo.Server)]
        private void UseRpc(byte slot, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || health.IsDead || slot >= PlayerInventory.WearStart)
            {
                return;
            }

            VitalsState current = state.Value;
            if (current.UseSlot != 0)
            {
                return;
            }

            ItemStack stack = inventory.GetSlot(slot);
            ItemDefinition definition = stack.Definition;
            if (definition == null || !definition.IsUsable)
            {
                return;
            }

            if (definition.StopBleeding != 0 && current.Bleeds == 0 && definition.Heal <= 0f)
            {
                inventory.ServerMessage("Je bloedt niet.");
                return;
            }

            current.UseSlot = (byte)(slot + 1);
            current.UseItem = stack.Id;
            current.UseStart = NetworkManager.ServerTime.Time;
            current.UseDuration = Mathf.Max(0.2f, definition.UseTime);
            state.Value = current;
        }

        [Rpc(SendTo.Server)]
        private void CancelRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId == OwnerClientId)
            {
                StopUse();
            }
        }

        private void StopUse()
        {
            VitalsState current = state.Value;
            if (current.UseSlot == 0)
            {
                return;
            }

            current.UseSlot = 0;
            current.UseItem = 0;
            state.Value = current;
        }

        private void ServerUseTick()
        {
            VitalsState current = state.Value;
            if (current.UseSlot == 0)
            {
                return;
            }

            int slot = current.UseSlot - 1;
            ItemStack stack = inventory.GetSlot(slot);
            if (stack.Id != current.UseItem || stack.IsEmpty)
            {
                StopUse();
                return;
            }

            if (NetworkManager.ServerTime.Time < current.UseStart + current.UseDuration)
            {
                return;
            }

            ItemDefinition definition = stack.Definition;
            bool spoiled = stack.IsSpoiled;
            current.UseSlot = 0;
            current.UseItem = 0;
            current.Energy = Mathf.Clamp(current.Energy + definition.Energy * (spoiled ? 0.4f : 1f), 0f, Max);
            current.Water = Mathf.Clamp(current.Water + definition.Water, 0f, Max);
            if (definition.Sickness > 0f || spoiled)
            {
                current.Sick += definition.Sickness > 0f ? definition.Sickness : SpoiledSickness;
                inventory.ServerMessage("Je voelt je misselijk.");
            }

            if (definition.StopBleeding < 0)
            {
                current.Bleeds = 0;
            }
            else if (definition.StopBleeding > 0)
            {
                current.Bleeds = (byte)Mathf.Max(0, current.Bleeds - definition.StopBleeding);
            }

            state.Value = current;
            if (definition.Heal > 0f)
            {
                health.ServerAddHealth(definition.Heal);
            }

            int usesLeft = stack.Data - 1;
            if (usesLeft > 0)
            {
                stack.Data = (ushort)usesLeft;
                inventory.SetSlot(slot, stack);
            }
            else
            {
                ItemStack rest = stack.WithAmount(stack.Amount - 1);
                if (!rest.IsEmpty)
                {
                    rest.Data = (ushort)Mathf.Max(1, definition.Uses);
                }

                inventory.SetSlot(slot, rest);
                if (definition.EmptyResult != null)
                {
                    ItemStack empty = definition.EmptyResult.Create(1);
                    if (rest.IsEmpty)
                    {
                        inventory.SetSlot(slot, empty);
                    }
                    else
                    {
                        inventory.ServerAddOrDrop(empty);
                    }
                }
            }
        }
    }
}
