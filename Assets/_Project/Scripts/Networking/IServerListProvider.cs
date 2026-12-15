using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Sweep.Networking
{
    /// <summary>
    /// Source of the server list. Phase 1 uses <see cref="PlaceholderServerListProvider"/>;
    /// later a master-server / relay implementation replaces it without touching the UI.
    /// </summary>
    public interface IServerListProvider
    {
        Task<IReadOnlyList<ServerInfo>> FetchServersAsync(CancellationToken cancellationToken);
    }
}
