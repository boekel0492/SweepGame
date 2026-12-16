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

        private PlayerController controller;
        private PlayerWeapons weapons;
        private CharacterController characterController;
        private float serverDeathTime;

        public float Current => health.Value;
        public bool IsDead => dead.Value;
        public float LastDamageTime { get; private set; } = -10f;
        public float DeathTime { get; private set; }
        public string KillerName { get; private set; } = "";
        public string KillerWeapon { get; private set; } = "";
        public int KillDistance { get; private set; }
        public bool KilledByHeadshot { get; private set; }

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

        public bool ServerDamage(float amount, PlayerWeapons attacker, WeaponDefinition weapon, HitZone zone, float distance)
        {
            if (!IsServer || dead.Value || amount <= 0f)
            {
                return false;
            }

            float remaining = Mathf.Max(0f, health.Value - amount);
            health.Value = remaining;
            if (remaining > 0f)
            {
                return false;
            }

            ServerDie(attacker, weapon, zone == HitZone.Head, distance);
            return true;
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

            List<ItemStack> items = weapons != null ? weapons.ServerStripAll() : new List<ItemStack>();
            string victimName = weapons != null ? weapons.DisplayName : "Speler";
            if (WorldLoot.Instance != null)
            {
                WorldLoot.Instance.SpawnCorpse(transform.position, transform.rotation, victimName, items);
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
                NetMessages.Broadcast(victimName + " is doodgegaan.");
            }

            DeathInfoRpc(killerName, weaponName, meters, headshot);
        }

        [Rpc(SendTo.Owner)]
        private void DeathInfoRpc(FixedString64Bytes killer, FixedString64Bytes weapon, int distance, bool headshot)
        {
            KillerName = killer.ToString();
            KillerWeapon = weapon.ToString();
            KillDistance = distance;
            KilledByHeadshot = headshot;
            DeathTime = Time.time;
        }

        public void RequestRespawn()
        {
            if (IsOwner && dead.Value)
            {
                RespawnRpc();
            }
        }

        [Rpc(SendTo.Server)]
        private void RespawnRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || !dead.Value || Time.time - serverDeathTime < RespawnDelay)
            {
                return;
            }

            ServerRespawn();
        }

        public void ServerRespawn()
        {
            if (!IsServer)
            {
                return;
            }

            Pose pose = PlayTestNetwork.Instance != null ? PlayTestNetwork.Instance.NextSpawnPose() : new Pose(Vector3.up, Quaternion.identity);
            health.Value = MaxHealth;
            dead.Value = false;
            if (characterController != null)
            {
                characterController.enabled = true;
            }

            controller.ServerTeleport(pose.position);
        }
    }
}
