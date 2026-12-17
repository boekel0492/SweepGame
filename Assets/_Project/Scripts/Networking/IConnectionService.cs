namespace Sweep.Networking
{
    /// <summary>
    /// Joins a server. Phase 1 only shows the loading screen and a placeholder scene;
    /// the networking layer (Netcode / Fish-Net / Mirror, still to be chosen) implements this later.
    /// </summary>
    public interface IConnectionService
    {
        bool IsConnecting { get; }
        ServerInfo CurrentServer { get; }
        void Connect(ServerInfo server);
        void Disconnect();
    }
}
