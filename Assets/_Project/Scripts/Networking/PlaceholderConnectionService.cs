using Sweep.Player;
using Sweep.SceneManagement;
using Sweep.UI;
using Unity.Netcode;
using Sweep.WorldGen;
using UnityEngine;

namespace Sweep.Networking
{
    public sealed class PlaceholderConnectionService : IConnectionService
    {
        readonly SceneLoader _loader;

        public PlaceholderConnectionService(SceneLoader loader) => _loader = loader;

        public bool IsConnecting => _loader.IsBusy;

        public ServerInfo CurrentServer { get; private set; }

        public void Connect(ServerInfo server)
        {
            if (server == null || _loader.IsBusy) return;

            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null && manager.IsListening)
            {
                Debug.LogWarning("[Sweep] Je zit al in een server. Typ eerst 'disconnect'.");
                return;
            }

            switch (server.Id)
            {
                case PlaceholderServerListProvider.JoinId:
                    if (string.IsNullOrWhiteSpace(NetworkSession.JoinCode))
                    {
                        DevConsole.Open("join ");
                        Debug.Log("[Sweep] Typ de servercode: join <code>");
                        return;
                    }

                    NetworkSession.Mode = SessionMode.Client;
                    NetworkSession.UseRelay = true;
                    break;
                case PlaceholderServerListProvider.DirectId:
                    NetworkSession.Mode = SessionMode.Client;
                    NetworkSession.UseRelay = false;
                    break;
                case PlaceholderServerListProvider.LanHostId:
                    NetworkSession.Mode = SessionMode.Host;
                    NetworkSession.UseRelay = false;
                    break;
                default:
                    NetworkSession.Mode = SessionMode.Host;
                    NetworkSession.UseRelay = true;
                    break;
            }

            CurrentServer = server;
            _loader.LoadWithLoadingScreen(new LoadingRequest(SceneNames.PlayTest)
            {
                Caption = NetworkSession.Mode == SessionMode.Host ? "SERVER STARTEN" : "VERBINDEN",
                Title = server.Name.ToUpperInvariant(),
                Subtitle = server.Map,
                ReadyCheck = () => PlayerController.Local != null && (SweepWorld.Instance == null || SweepWorld.Instance.Ready)
            });
        }

        public void Disconnect()
        {
            CurrentServer = null;
            NetworkSession.Reset();
            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null)
            {
                if (manager.IsListening)
                {
                    manager.Shutdown();
                }

                Object.Destroy(manager.gameObject);
            }

            _loader.LoadScene(SceneNames.MainMenu);
        }
    }
}
