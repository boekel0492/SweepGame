using System;
using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Networking
{
    public sealed class ServerPlayer
    {
        public ulong ClientId;
        public ulong SteamId;
        public ulong OwnerSteamId;
        public string Name;
        public bool Verified;
        public bool IsHost;
    }

#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class ServerGate
    {
        private const float AuthTimeout = 8f;
        private const int MaxNameLength = 24;

        private sealed class PendingAuth
        {
            public ulong ClientId;
            public ulong SteamId;
            public string Name;
            public float Deadline;
            public NetworkManager.ConnectionApprovalResponse Response;
        }

        private readonly NetworkManager manager;
        private readonly Func<Pose> nextSpawn;
        private readonly Dictionary<ulong, ServerPlayer> players = new Dictionary<ulong, ServerPlayer>();
        private readonly List<PendingAuth> pending = new List<PendingAuth>();

        public static ServerGate Current { get; private set; }

        public ServerConfig Config { get; } = new ServerConfig();

        public IEnumerable<ServerPlayer> Players => players.Values;

        public int Count => players.Count;

        public ServerGate(NetworkManager manager, Func<Pose> nextSpawn)
        {
            this.manager = manager;
            this.nextSpawn = nextSpawn;
            Config.Load();
            Current = this;

            manager.OnClientConnectedCallback += OnClientConnected;
            manager.OnClientDisconnectCallback += OnClientDisconnected;
            manager.OnServerStarted += OnServerStarted;
            if (manager.IsListening)
            {
                OnServerStarted();
            }

            SteamService.AuthValidated += OnAuthValidated;
            SteamService.PersonaChanged += OnPersonaChanged;
            Debug.Log("[Sweep] Serverinstellingen: " + ServerConfig.Folder);
        }

        public void Dispose()
        {
            manager.OnClientConnectedCallback -= OnClientConnected;
            manager.OnClientDisconnectCallback -= OnClientDisconnected;
            manager.OnServerStarted -= OnServerStarted;
            SteamService.AuthValidated -= OnAuthValidated;
            SteamService.PersonaChanged -= OnPersonaChanged;

            foreach (PendingAuth auth in pending)
            {
                SteamService.EndAuth(auth.SteamId);
            }

            foreach (ServerPlayer player in players.Values)
            {
                if (player.Verified)
                {
                    SteamService.EndAuth(player.SteamId);
                }
            }

            pending.Clear();
            players.Clear();
            if (Current == this)
            {
                Current = null;
            }
        }

        public ServerPlayer Get(ulong clientId)
        {
            players.TryGetValue(clientId, out ServerPlayer player);
            return player;
        }

        public bool IsAdmin(ServerPlayer player)
        {
            return player != null && (player.IsHost || Config.IsAdmin(player.SteamId));
        }

        public int GetPing(ulong clientId)
        {
            if (clientId == manager.LocalClientId)
            {
                return 0;
            }

            try
            {
                return (int)manager.NetworkConfig.NetworkTransport.GetCurrentRtt(clientId);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        public void Tick()
        {
            float now = Time.realtimeSinceStartup;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (now < pending[i].Deadline)
                {
                    continue;
                }

                PendingAuth auth = pending[i];
                pending.RemoveAt(i);
                SteamService.EndAuth(auth.SteamId);
                Reject(auth.Response, "Steam-verificatie duurde te lang. Probeer opnieuw.");
            }
        }

        public void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            ulong clientId = request.ClientNetworkId;
            if (players.Count + pending.Count >= NetworkSession.MaxPlayers)
            {
                Reject(response, "Server is vol.");
                return;
            }

            ConnectionPayload payload = ConnectionPayload.FromBytes(request.Payload);
            if (payload == null)
            {
                Reject(response, "Ongeldige verbinding.");
                return;
            }

            if (payload.version != Application.version)
            {
                Reject(response, "Andere game-versie. Server: " + Application.version + ", jij: " + payload.version + ".");
                return;
            }

            string sentName = Sanitize(payload.name);

            if (clientId == NetworkManager.ServerClientId)
            {
                ulong hostId = SteamService.LocalSteamId;
                Accept(clientId, hostId, hostId, SteamService.IsReady ? SteamService.LocalName : sentName, SteamService.IsReady, true, response);
                return;
            }

            ulong steamId = payload.SteamIdValue;
            if (steamId == 0)
            {
                if (!Debug.isDebugBuild)
                {
                    Reject(response, "Steam moet aanstaan om te kunnen spelen.");
                    return;
                }

                if (Config.Data.whitelistEnabled)
                {
                    Reject(response, "Whitelist staat aan: speel met Steam aan.");
                    return;
                }

                Accept(clientId, 0, 0, sentName + " (offline)", false, false, response);
                return;
            }

            string denied = CheckAccess(steamId);
            if (denied != null)
            {
                Reject(response, denied);
                return;
            }

            if (Debug.isDebugBuild && steamId == SteamService.LocalSteamId)
            {
                Accept(clientId, steamId, steamId, sentName, false, false, response);
                return;
            }

            if (!SteamService.IsReady)
            {
                if (Debug.isDebugBuild)
                {
                    Accept(clientId, steamId, steamId, sentName, false, false, response);
                    return;
                }

                Reject(response, "Server kan Steam niet controleren.");
                return;
            }

            if (pending.Exists(p => p.SteamId == steamId))
            {
                Reject(response, "Je bent al aan het verbinden.");
                return;
            }

            if (!SteamService.BeginAuth(payload.TicketBytes, steamId))
            {
                Reject(response, "Steam-verificatie mislukt.");
                return;
            }

            response.Pending = true;
            pending.Add(new PendingAuth
            {
                ClientId = clientId,
                SteamId = steamId,
                Name = sentName,
                Deadline = Time.realtimeSinceStartup + AuthTimeout,
                Response = response
            });
        }

        public void Kick(ServerPlayer player, string reason)
        {
            Debug.Log("[Sweep] " + player.Name + " gekickt: " + reason);
            manager.DisconnectClient(player.ClientId, "Gekickt: " + reason);
        }

        public void Ban(ulong steamId, string name, string reason, string bannedBy)
        {
            Config.AddBan(steamId, name, reason, bannedBy);
            foreach (ServerPlayer player in new List<ServerPlayer>(players.Values))
            {
                if (player.SteamId == steamId || player.OwnerSteamId == steamId)
                {
                    manager.DisconnectClient(player.ClientId, "Je bent verbannen: " + reason);
                }
            }
        }

        public void HandleCommand(ulong clientId, string line)
        {
            ServerPlayer sender = Get(clientId);
            if (sender == null)
            {
                return;
            }

            ServerCommands.Execute(this, sender, line);
        }

        public void SyncPresence()
        {
            SteamService.SetJoinCode(NetworkSession.HostCode, "Sweep play-test (" + players.Count + "/" + NetworkSession.MaxPlayers + ")");
        }

        private string CheckAccess(ulong steamId)
        {
            BanEntry ban = Config.FindBan(steamId);
            if (ban != null)
            {
                return "Je bent verbannen van deze server: " + ban.reason;
            }

            if (Config.Data.whitelistEnabled && !Config.IsWhitelisted(steamId) && !Config.IsAdmin(steamId))
            {
                return "Je staat niet op de whitelist van deze server.";
            }

            return null;
        }

        private void Accept(ulong clientId, ulong steamId, ulong ownerId, string fallbackName, bool verified, bool isHost, NetworkManager.ConnectionApprovalResponse response)
        {
            if (!Debug.isDebugBuild && steamId != 0)
            {
                foreach (ServerPlayer existing in new List<ServerPlayer>(players.Values))
                {
                    if (existing.SteamId == steamId)
                    {
                        manager.DisconnectClient(existing.ClientId, "Je bent ergens anders ingelogd.");
                    }
                }
            }

            string steamName = SteamService.GetName(steamId);
            players[clientId] = new ServerPlayer
            {
                ClientId = clientId,
                SteamId = steamId,
                OwnerSteamId = ownerId,
                Name = Sanitize(string.IsNullOrEmpty(steamName) ? fallbackName : steamName),
                Verified = verified,
                IsHost = isHost
            };

            Pose spawn = nextSpawn();
            response.Approved = true;
            response.CreatePlayerObject = true;
            response.Position = spawn.position;
            response.Rotation = spawn.rotation;
            response.Pending = false;
        }

        private static void Reject(NetworkManager.ConnectionApprovalResponse response, string reason)
        {
            Debug.Log("[Sweep] Verbinding geweigerd: " + reason);
            response.Approved = false;
            response.Reason = reason;
            response.Pending = false;
        }

        private void OnAuthValidated(ulong steamId, ulong ownerId, bool ok)
        {
            PendingAuth auth = pending.Find(p => p.SteamId == steamId);
            if (auth != null)
            {
                pending.Remove(auth);
                if (!ok)
                {
                    SteamService.EndAuth(steamId);
                    Reject(auth.Response, "Steam kon je account niet bevestigen.");
                    return;
                }

                string denied = ownerId != steamId ? CheckAccess(ownerId) : null;
                if (denied != null)
                {
                    SteamService.EndAuth(steamId);
                    Reject(auth.Response, denied);
                    return;
                }

                Accept(auth.ClientId, steamId, ownerId, auth.Name, true, false, auth.Response);
                return;
            }

            if (ok)
            {
                return;
            }

            foreach (ServerPlayer player in new List<ServerPlayer>(players.Values))
            {
                if (player.SteamId == steamId && player.Verified)
                {
                    Kick(player, "Steam-sessie is niet meer geldig.");
                }
            }
        }

        private void OnPersonaChanged(ulong steamId)
        {
            foreach (ServerPlayer player in players.Values)
            {
                if (player.SteamId == steamId)
                {
                    string name = SteamService.GetName(steamId);
                    if (!string.IsNullOrEmpty(name))
                    {
                        player.Name = Sanitize(name);
                    }
                }
            }
        }

        private static void OnServerStarted()
        {
            // Every server session starts in the morning; the clock then runs on the network server time.
            Sweep.WorldGen.WorldClock.ServerSetHour(Sweep.WorldGen.WorldClock.StartHour);
        }

        private void OnClientConnected(ulong clientId)
        {
            ServerPlayer player = Get(clientId);
            if (player == null)
            {
                return;
            }

            Debug.Log("[Sweep] " + player.Name + " (" + player.SteamId + ") is verbonden.");
            if (Sweep.WorldGen.SweepWorld.Instance != null)
            {
                NetMessages.SendWorld(clientId, Sweep.WorldGen.SweepWorld.Instance.Seed);
            }

            NetMessages.SendTime(clientId);
            if (Sweep.WorldGen.WorldHarvest.Instance != null)
            {
                Sweep.WorldGen.WorldHarvest.Instance.ServerSendState(clientId);
            }

            if (Sweep.Building.BuildingManager.Instance != null)
            {
                Sweep.Building.BuildingManager.Instance.ServerSendAll(clientId);
            }

            NetMessages.Broadcast(player.Name + " is de server binnengekomen.");
            SyncPresence();
        }

        private void OnClientDisconnected(ulong clientId)
        {
            PendingAuth auth = pending.Find(p => p.ClientId == clientId);
            if (auth != null)
            {
                pending.Remove(auth);
                SteamService.EndAuth(auth.SteamId);
            }

            if (!players.TryGetValue(clientId, out ServerPlayer player))
            {
                return;
            }

            players.Remove(clientId);
            if (player.Verified)
            {
                SteamService.EndAuth(player.SteamId);
            }

            Debug.Log("[Sweep] " + player.Name + " heeft de server verlaten.");
            NetMessages.Broadcast(player.Name + " heeft de server verlaten.");
            SyncPresence();
        }

        public static string Sanitize(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Speler";
            }

            StringBuilder builder = new StringBuilder();
            foreach (char c in name.Trim())
            {
                if (char.IsControl(c) || c == '<' || c == '>')
                {
                    continue;
                }

                builder.Append(c);
                if (builder.Length >= MaxNameLength)
                {
                    break;
                }
            }

            while (builder.Length > 0 && Encoding.UTF8.GetByteCount(builder.ToString()) > 60)
            {
                builder.Length--;
            }

            string result = builder.ToString().Trim();
            return result.Length == 0 ? "Speler" : result;
        }
    }
}
