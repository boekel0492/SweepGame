using System;

namespace Sweep.Networking
{
    /// <summary>One entry in the server browser. Filled by an <see cref="IServerListProvider"/>.</summary>
    [Serializable]
    public sealed class ServerInfo
    {
        public string Id;
        public string Name;
        public string Map;
        public string Region;
        public string Mode;
        public int Players;
        public int MaxPlayers;
        public int PingMs;
        public bool Official;

        public bool IsFull => Players >= MaxPlayers;
    }
}
