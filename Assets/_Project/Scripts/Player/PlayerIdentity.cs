using System.Collections.Generic;
using Sweep.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Player
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class PlayerIdentity : NetworkBehaviour
    {
        private const float RefreshInterval = 1f;

        private static readonly List<PlayerIdentity> all = new List<PlayerIdentity>();

        private readonly NetworkVariable<ulong> steamId = new NetworkVariable<ulong>();
        private readonly NetworkVariable<FixedString64Bytes> displayName = new NetworkVariable<FixedString64Bytes>();
        private readonly NetworkVariable<ushort> ping = new NetworkVariable<ushort>();
        private readonly NetworkVariable<bool> isAdmin = new NetworkVariable<bool>();

        private float nextRefresh;

        public static IReadOnlyList<PlayerIdentity> All => all;

        public ulong SteamId => steamId.Value;
        public string DisplayName => displayName.Value.ToString();
        public int Ping => ping.Value;
        public bool IsAdmin => isAdmin.Value;

        public override void OnNetworkSpawn()
        {
            all.Add(this);
            if (IsServer)
            {
                Refresh();
            }
        }

        public override void OnNetworkDespawn()
        {
            all.Remove(this);
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + RefreshInterval;
            Refresh();
        }

        private void Refresh()
        {
            ServerGate gate = ServerGate.Current;
            ServerPlayer player = gate != null ? gate.Get(OwnerClientId) : null;
            if (player == null)
            {
                return;
            }

            if (steamId.Value != player.SteamId)
            {
                steamId.Value = player.SteamId;
            }

            FixedString64Bytes name = new FixedString64Bytes(player.Name);
            if (!displayName.Value.Equals(name))
            {
                displayName.Value = name;
            }

            ushort currentPing = (ushort)Mathf.Clamp(gate.GetPing(OwnerClientId), 0, 9999);
            if (ping.Value != currentPing)
            {
                ping.Value = currentPing;
            }

            bool admin = gate.IsAdmin(player);
            if (isAdmin.Value != admin)
            {
                isAdmin.Value = admin;
            }
        }
    }
}
