using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Sweep.Networking
{
    public sealed class PlaceholderServerListProvider : IServerListProvider
    {
        public const string HostId = "playtest-host";
        public const string JoinId = "playtest-join";
        public const string LanHostId = "playtest-lan-host";
        public const string DirectId = "playtest-direct";

        public async Task<IReadOnlyList<ServerInfo>> FetchServersAsync(CancellationToken cancellationToken)
        {
            await Task.Delay(300, cancellationToken);
            return new List<ServerInfo>
            {
                new ServerInfo { Id = HostId, Name = "Sweep Play-test · Host (servercode)", Map = "Play-test map", Region = "Relay", Mode = "Host", Players = 0, MaxPlayers = NetworkSession.MaxPlayers, PingMs = 1, Official = true },
                new ServerInfo { Id = JoinId, Name = "Join met servercode (console: ` of F1)", Map = "Play-test map", Region = "Relay", Mode = "Join", Players = 0, MaxPlayers = NetworkSession.MaxPlayers, PingMs = 1, Official = true }
            };
        }
    }
}
