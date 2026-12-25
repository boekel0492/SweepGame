using System;
using Sweep.Building;
using Sweep.Combat;
using Sweep.Core;
using Sweep.Networking;
using Sweep.WorldGen;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Sweep.Player
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class PlayTestNetwork : MonoBehaviour
    {
        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private GameObject[] networkPrefabs;
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField] private GameObject worldDoorPrefab;
        [SerializeField] private GameObject blackwaterSitePrefab;
        [SerializeField] private GameObject blackwaterDevicePrefab;
        [SerializeField] private GameObject guardPrefab;
        [SerializeField] private UnityEngine.AI.NavMeshData blackwaterNavMesh;

        public static PlayTestNetwork Instance { get; private set; }

        private int nextSpawn;
        private bool leaving;
        private ServerGate gate;

        private void Awake()
        {
            Instance = this;
        }

        private async void Start()
        {
            if (networkManager == null || playerPrefab == null)
            {
                Debug.LogError("[Sweep] PlayTestNetwork mist de NetworkManager of de player prefab.");
                return;
            }

            if (!networkManager.NetworkConfig.Prefabs.Contains(playerPrefab))
            {
                networkManager.AddNetworkPrefab(playerPrefab);
            }

            if (networkPrefabs != null)
            {
                foreach (GameObject prefab in networkPrefabs)
                {
                    if (prefab != null && !networkManager.NetworkConfig.Prefabs.Contains(prefab))
                    {
                        networkManager.AddNetworkPrefab(prefab);
                    }
                }
            }

            networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
            networkManager.NetworkConfig.ConnectionApproval = true;
            networkManager.ConnectionApprovalCallback = Approve;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
            NetworkSession.LastDisconnectReason = "";

            UnityTransport transport = networkManager.GetComponent<UnityTransport>();
            bool started = false;
            try
            {
                if (NetworkSession.Mode == SessionMode.Client)
                {
                    if (NetworkSession.UseRelay)
                    {
                        Debug.Log("[Sweep] Verbinden met servercode " + NetworkSession.JoinCode + "...");
                        await RelayConnector.JoinAsync(transport, NetworkSession.JoinCode);
                    }
                    else
                    {
                        Debug.Log("[Sweep] Verbinden met " + NetworkSession.JoinAddress + ":" + NetworkSession.Port + "...");
                        transport.SetConnectionData(NetworkSession.JoinAddress, NetworkSession.Port);
                    }

                    byte[] ticket = await SteamService.CreateTicketAsync();
                    if (this == null)
                    {
                        return;
                    }

                    networkManager.NetworkConfig.ConnectionData = BuildPayload(ticket);
                    started = networkManager.StartClient();
                    if (started)
                    {
                        NetMessages.Register(networkManager, null);
                        if (NetworkSession.UseRelay)
                        {
                            SteamService.SetJoinCode(NetworkSession.JoinCode, "Sweep play-test");
                        }
                    }
                }
                else
                {
                    if (NetworkSession.UseRelay)
                    {
                        Debug.Log("[Sweep] Server aanmaken via Relay...");
                        string code = await RelayConnector.HostAsync(transport, NetworkSession.MaxPlayers - 1);
                        NetworkSession.HostCode = code;
                    }
                    else
                    {
                        transport.SetConnectionData("127.0.0.1", NetworkSession.Port, "0.0.0.0");
                    }

                    if (this == null)
                    {
                        return;
                    }

                    networkManager.NetworkConfig.ConnectionData = BuildPayload(null);
                    gate = new ServerGate(networkManager, NextSpawnPose);
                    BuildServerWorld();
                    gameObject.AddComponent<ServerBallistics>();
                    started = networkManager.StartHost();
                    if (started)
                    {
                        NetMessages.Register(networkManager, (sender, line) => gate.HandleCommand(sender, line));
                        gate.SyncPresence();
                        if (WorldLoot.Instance != null)
                        {
                            WorldLoot.Instance.ServerStart();
                        }

                        if (SweepWorld.Instance != null)
                        {
                            WorldDoor.ServerSpawnAll(worldDoorPrefab, SweepWorld.Instance.PoiRoot);
                            BlackwaterSite.ServerSpawn(blackwaterSitePrefab, blackwaterDevicePrefab, SweepWorld.Instance.PoiRoot);
                            BlackwaterGuards.ServerStart(guardPrefab, blackwaterNavMesh);
                        }
                    }

                    if (started && !string.IsNullOrEmpty(NetworkSession.HostCode))
                    {
                        GUIUtility.systemCopyBuffer = NetworkSession.HostCode;
                        Debug.Log("[Sweep] Server gestart. Servercode: " + NetworkSession.HostCode + " (gekopieerd naar klembord). Typ 'invite' om Steam-vrienden uit te nodigen.");
                    }
                    else if (started)
                    {
                        Debug.Log("[Sweep] LAN-server gestart op poort " + NetworkSession.Port + ".");
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogError("[Sweep] Verbinden mislukt: " + exception.Message);
                started = false;
            }

            if (!started)
            {
                Debug.LogError("[Sweep] Netwerk starten mislukt.");
                NetworkSession.LastDisconnectReason = "Verbinden met de server is mislukt.";
                Leave();
            }
        }

        private void Update()
        {
            gate?.Tick();
        }

        private void OnDestroy()
        {
            if (networkManager != null)
            {
                networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
                networkManager.ConnectionApprovalCallback = null;
                NetMessages.Unregister(networkManager);
            }

            gate?.Dispose();
            gate = null;
            if (Instance == this)
            {
                Instance = null;
            }
            SteamService.CancelTicket();
            SteamService.ClearPresence();
        }

        private static byte[] BuildPayload(byte[] ticket)
        {
            ConnectionPayload payload = new ConnectionPayload
            {
                version = Application.version,
                steamId = SteamService.LocalSteamId.ToString(),
                ticket = ticket != null ? Convert.ToBase64String(ticket) : "",
                name = SteamService.LocalName
            };
            return payload.ToBytes();
        }

        private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            if (gate == null)
            {
                response.Approved = false;
                response.Reason = "Server is nog niet klaar.";
                response.Pending = false;
                return;
            }

            gate.Approve(request, response);
        }

        private void BuildServerWorld()
        {
            SweepWorld world = SweepWorld.Instance;
            if (world == null)
            {
                return;
            }

            ServerConfigData config = gate.Config.Data;
            if (config.worldSeed == 0)
            {
                config.worldSeed = new System.Random().Next(1, int.MaxValue);
                gate.Config.Save();
            }

            world.Build(config.worldSeed);
            if (world.Ready && WorldLoot.Instance != null)
            {
                WorldLoot.Instance.AddPoints(world.CreateLoot(WorldLoot.Instance.transform));
            }
        }

        public Pose NextSpawnPose()
        {
            if (SweepWorld.Instance != null && SweepWorld.Instance.Ready)
            {
                return SweepWorld.Instance.FindSpawn();
            }

            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                return new Pose(Vector3.up, Quaternion.identity);
            }

            Transform point = spawnPoints[nextSpawn % spawnPoints.Length];
            nextSpawn++;
            return new Pose(point.position, Quaternion.Euler(0f, point.eulerAngles.y, 0f));
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (networkManager.IsServer || networkManager.ShutdownInProgress || leaving)
            {
                return;
            }

            if (clientId == networkManager.LocalClientId || clientId == NetworkManager.ServerClientId)
            {
                if (!string.IsNullOrEmpty(networkManager.DisconnectReason))
                {
                    NetworkSession.LastDisconnectReason = networkManager.DisconnectReason;
                    Debug.LogWarning("[Sweep] Verbinding verbroken: " + networkManager.DisconnectReason);
                }
                else
                {
                    NetworkSession.LastDisconnectReason = "Verbinding met de server verbroken.";
                }

                Leave();
            }
        }

        private void Leave()
        {
            if (leaving)
            {
                return;
            }

            leaving = true;
            if (GameRoot.Instance != null)
            {
                GameRoot.Instance.Connection.Disconnect();
            }
        }
    }
}
