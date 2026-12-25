using System.Collections.Generic;
using Sweep.Items;
using Sweep.Networking;
using Sweep.Player;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerHealth : NetworkBehaviour
    {
        private static readonly List<PlayerHealth> all = new List<PlayerHealth>();

        public static IReadOnlyList<PlayerHealth> All => all;

        public const float MaxHealth = 100f;
        public const float RespawnDelay = 3f;

        [SerializeField] private GameObject bodyRoot;
        [SerializeField] private GameObject viewmodelRoot;

        private readonly NetworkVariable<float> health = new NetworkVariable<float>(
            MaxHealth, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> dead = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // Server time from which this player may respawn at their sleeping bag again.
        private readonly NetworkVariable<double> bagReadyAt = new NetworkVariable<double>(
            0d, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

        private PlayerController controller;
        private PlayerWeapons weapons;
        private CharacterController characterController;
        private float serverDeathTime;
        private string deathCause = "";

        public float Current => health.Value;
        public bool IsDead => dead.Value;
        public float LastDamageTime { get; private set; } = -10f;
        public float DeathTime { get; private set; }
        public string KillerName { get; private set; } = "";
        public string KillerWeapon { get; private set; } = "";
        public int KillDistance { get; private set; }
        public bool KilledByHeadshot { get; private set; }
        public string DeathCause { get; private set; } = "";

        /// <summary>Owner: seconds until the sleeping bag can be used again (0 when ready).</summary>
        public float BagCooldownLeft => NetworkManager != null ? Mathf.Max(0f, (float)(bagReadyAt.Value - NetworkManager.ServerTime.Time)) : 0f;

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            weapons = GetComponent<PlayerWeapons>();
            characterController = GetComponent<CharacterController>();
        }

        public override void OnNetworkSpawn()
        {
            all.Add(this);
            health.OnValueChanged += OnHealthChanged;
            dead.OnValueChanged += OnDeadChanged;
            ApplyDeadState(dead.Value);
        }

        public override void OnNetworkDespawn()
        {
            all.Remove(this);
            health.OnValueChanged -= OnHealthChanged;
            dead.OnValueChanged -= OnDeadChanged;
        }

        private void OnHealthChanged(float previous, float current)
        {
            if (current < previous)
            {
                LastDamageTime = Time.time;
            }
        }

        private void OnDeadChanged(bool previous, bool current)
        {
            ApplyDeadState(current);
            if (current)
            {
                DeathTime = Time.time;
            }
        }

        private void ApplyDeadState(bool isDead)
        {
            if (bodyRoot != null)
            {
                bodyRoot.SetActive(!isDead);
            }

            if (viewmodelRoot != null && IsOwner)
            {
                viewmodelRoot.SetActive(!isDead);
            }

            if (characterController != null)
            {
                characterController.enabled = !isDead;
            }
        }

        public bool ServerDamage(float amount, PlayerWeapons attacker, WeaponDefinition weapon, HitZone zone, float distance, string cause = "")
        {
            if (!IsServer || dead.Value || amount <= 0f)
            {
                return false;
            }

            float remaining = Mathf.Max(0f, health.Value - amount);
            health.Value = remaining;
            if (remaining > 0f)
            {
                PlayerVitals vitals = GetComponent<PlayerVitals>();
                if (vitals != null && weapon != null)
                {
                    vitals.ServerOnHit(amount);
                }

                return false;
            }

            deathCause = cause;
            ServerDie(attacker, weapon, zone == HitZone.Head, distance);
            return true;
        }

        public void ServerDamageOverTime(float amount, string cause)
        {
            if (!IsServer || dead.Value || amount <= 0f)
            {
                return;
            }

            float remaining = Mathf.Max(0f, health.Value - amount);
            health.Value = remaining;
            if (remaining <= 0f)
            {
                deathCause = cause;
                ServerDie(null, null, false, 0f);
            }
        }

        public void ServerAddHealth(float amount)
        {
            if (IsServer && !dead.Value && amount > 0f)
            {
                health.Value = Mathf.Min(MaxHealth, health.Value + amount);
            }
        }

        public void ServerLoadHealth(float value)
        {
            if (IsServer && !dead.Value)
            {
                health.Value = Mathf.Clamp(value, 1f, MaxHealth);
            }
        }

        public void ServerHeal()
        {
            if (IsServer && !dead.Value)
            {
                health.Value = MaxHealth;
            }
        }

        public void ServerKill()
        {
            if (IsServer && !dead.Value)
            {
                health.Value = 0f;
                ServerDie(null, null, false, 0f);
            }
        }

        private void ServerDie(PlayerWeapons attacker, WeaponDefinition weapon, bool headshot, float distance)
        {
            dead.Value = true;
            serverDeathTime = Time.time;

            PlayerInventory inventory = GetComponent<PlayerInventory>();
            PlayerAppearance appearance = GetComponent<PlayerAppearance>();
            bool uniform = appearance != null && appearance.WearsUniform;
            List<ItemStack> items = inventory != null ? inventory.ServerTakeAll() : new List<ItemStack>();
            PlayerCrafting crafting = GetComponent<PlayerCrafting>();
            if (crafting != null)
            {
                crafting.ServerClear();
            }

            if (weapons != null)
            {
                weapons.ServerResetState();
            }
            string victimName = weapons != null ? weapons.DisplayName : "Speler";
            if (WorldLoot.Instance != null)
            {
                WorldLoot.Instance.SpawnCorpse(transform.position, transform.rotation, victimName, items, uniform);
            }

            string killerName = attacker != null ? attacker.DisplayName : "";
            string weaponName = weapon != null ? weapon.DisplayName : "";
            int meters = Mathf.RoundToInt(distance);
            if (attacker != null && attacker != weapons)
            {
                NetMessages.Broadcast(killerName + " heeft " + victimName + " gedood met " + weaponName + " (" + meters + " m" + (headshot ? ", headshot" : "") + ")");
            }
            else
            {
                NetMessages.Broadcast(victimName + " " + (string.IsNullOrEmpty(deathCause) ? "is doodgegaan" : deathCause) + ".");
            }

            DeathInfoRpc(killerName, weaponName, meters, headshot, deathCause);
            deathCause = "";
            if (inventory != null)
            {
                PlayerSaveSystem.ServerSave(inventory);
            }
        }

        [Rpc(SendTo.Owner)]
        private void DeathInfoRpc(FixedString64Bytes killer, FixedString64Bytes weapon, int distance, bool headshot, FixedString64Bytes cause)
        {
            DeathCause = cause.ToString();
            KillerName = killer.ToString();
            KillerWeapon = weapon.ToString();
            KillDistance = distance;
            KilledByHeadshot = headshot;
            DeathTime = Time.time;
        }

        public void RequestRespawn(bool atSleepingBag = false)
        {
            if (IsOwner && dead.Value)
            {
                RespawnRpc(atSleepingBag);
            }
        }

        [Rpc(SendTo.Server)]
        private void RespawnRpc(bool atSleepingBag, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || !dead.Value || Time.time - serverDeathTime < RespawnDelay)
            {
                return;
            }

            if (atSleepingBag)
            {
                Sweep.Building.BuildingManager manager = Sweep.Building.BuildingManager.Instance;
                ulong key = Sweep.Building.PlayerBuilding.KeyFor(OwnerClientId);
                double now = NetworkManager.ServerTime.Time;
                if (manager == null || !manager.FindSleepingBag(key, out Sweep.Building.BuildingRecord bag) || now < bagReadyAt.Value)
                {
                    return;
                }

                bagReadyAt.Value = now + Sweep.Building.BuildingDatabase.RulesOrDefault.SleepingBagCooldown;
                ServerRespawn(bag.Position + Vector3.up * 0.6f);
                return;
            }

            ServerRespawn();
        }

        public void ServerRespawn()
        {
            Pose pose = PlayTestNetwork.Instance != null ? PlayTestNetwork.Instance.NextSpawnPose() : new Pose(Vector3.up, Quaternion.identity);
            ServerRespawn(pose.position);
        }

        public void ServerRespawn(Vector3 position)
        {
            if (!IsServer)
            {
                return;
            }

            health.Value = MaxHealth;
            dead.Value = false;
            if (characterController != null)
            {
                characterController.enabled = true;
            }

            controller.ServerTeleport(position);
            PlayerVitals vitals = GetComponent<PlayerVitals>();
            if (vitals != null)
            {
                vitals.ServerReset(70f, 70f);
            }
        }
    }
}
