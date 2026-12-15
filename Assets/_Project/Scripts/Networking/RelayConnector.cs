using System.Diagnostics;
using System.Threading.Tasks;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

namespace Sweep.Networking
{
    public static class RelayConnector
    {
        private const string ConnectionType = "dtls";

        public static async Task SignInAsync()
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                InitializationOptions options = new InitializationOptions();
                options.SetProfile("p" + Process.GetCurrentProcess().Id);
                await UnityServices.InitializeAsync(options);
            }

            while (UnityServices.State == ServicesInitializationState.Initializing)
            {
                await Task.Yield();
            }

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
        }

        public static async Task<string> HostAsync(UnityTransport transport, int maxClients)
        {
            await SignInAsync();
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxClients);
            string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, ConnectionType));
            return code;
        }

        public static async Task JoinAsync(UnityTransport transport, string code)
        {
            await SignInAsync();
            JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(code);
            transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, ConnectionType));
        }
    }
}
