using System;
using Sweep.UI;
using Sweep.WorldGen;
using Unity.Collections;
using Unity.Netcode;

namespace Sweep.Networking
{
    public static class NetMessages
    {
        private const string PrintMessage = "sweep.print";
        private const string CommandMessage = "sweep.cmd";
        private const string WorldMessage = "sweep.world";
        private const string TimeMessage = "sweep.time";
        private const int MaxCommandLength = 512;

        public static void Register(NetworkManager manager, Action<ulong, string> onCommand)
        {
            CustomMessagingManager messaging = manager.CustomMessagingManager;
            if (manager.IsServer)
            {
                messaging.RegisterNamedMessageHandler(CommandMessage, (sender, reader) =>
                {
                    reader.ReadValueSafe(out string line);
                    if (!string.IsNullOrEmpty(line) && line.Length <= MaxCommandLength)
                    {
                        onCommand(sender, line);
                    }
                });
            }
            else
            {
                messaging.RegisterNamedMessageHandler(PrintMessage, (sender, reader) =>
                {
                    if (sender != NetworkManager.ServerClientId)
                    {
                        return;
                    }

                    reader.ReadValueSafe(out string text);
                    DevConsole.Print(text);
                });
                messaging.RegisterNamedMessageHandler(WorldMessage, (sender, reader) =>
                {
                    if (sender != NetworkManager.ServerClientId)
                    {
                        return;
                    }

                    reader.ReadValueSafe(out int seed);
                    if (SweepWorld.Instance != null)
                    {
                        SweepWorld.Instance.Build(seed);
                    }
                });
                messaging.RegisterNamedMessageHandler(TimeMessage, (sender, reader) =>
                {
                    if (sender != NetworkManager.ServerClientId)
                    {
                        return;
                    }

                    reader.ReadValueSafe(out double referenceTime);
                    reader.ReadValueSafe(out float cycle);
                    WorldClock.Apply(referenceTime, cycle);
                });
            }
        }

        public static void Unregister(NetworkManager manager)
        {
            if (manager == null || manager.CustomMessagingManager == null)
            {
                return;
            }

            manager.CustomMessagingManager.UnregisterNamedMessageHandler(CommandMessage);
            manager.CustomMessagingManager.UnregisterNamedMessageHandler(PrintMessage);
            manager.CustomMessagingManager.UnregisterNamedMessageHandler(WorldMessage);
            manager.CustomMessagingManager.UnregisterNamedMessageHandler(TimeMessage);
        }

        /// <summary>Server: tell a client the time of day (reference point of the shared clock).</summary>
        public static void SendTime(ulong clientId)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer || clientId == manager.LocalClientId)
            {
                return;
            }

            using (FastBufferWriter writer = new FastBufferWriter(16, Allocator.Temp))
            {
                writer.WriteValueSafe(WorldClock.ReferenceTime);
                writer.WriteValueSafe(WorldClock.ReferenceCycle);
                manager.CustomMessagingManager.SendNamedMessage(TimeMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        public static void BroadcastTime()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
            {
                return;
            }

            foreach (ulong clientId in manager.ConnectedClientsIds)
            {
                SendTime(clientId);
            }
        }

        public static void SendWorld(ulong clientId, int seed)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer || seed == 0 || clientId == manager.LocalClientId)
            {
                return;
            }

            using (FastBufferWriter writer = new FastBufferWriter(16, Allocator.Temp))
            {
                writer.WriteValueSafe(seed);
                manager.CustomMessagingManager.SendNamedMessage(WorldMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        public static void SendPrint(ulong clientId, string text)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
            {
                return;
            }

            if (clientId == manager.LocalClientId && manager.IsHost)
            {
                DevConsole.Print(text);
                return;
            }

            using (FastBufferWriter writer = new FastBufferWriter(1024, Allocator.Temp, 65536))
            {
                writer.WriteValueSafe(text);
                manager.CustomMessagingManager.SendNamedMessage(PrintMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        public static void Broadcast(string text)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
            {
                return;
            }

            foreach (ulong clientId in manager.ConnectedClientsIds)
            {
                SendPrint(clientId, text);
            }
        }

        public static void SendCommand(string line)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsListening)
            {
                DevConsole.Print("Niet verbonden met een server.");
                return;
            }

            if (manager.IsServer)
            {
                ServerGate.Current?.HandleCommand(manager.LocalClientId, line);
                return;
            }

            using (FastBufferWriter writer = new FastBufferWriter(1024, Allocator.Temp, 4096))
            {
                writer.WriteValueSafe(line);
                manager.CustomMessagingManager.SendNamedMessage(CommandMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }
    }
}
