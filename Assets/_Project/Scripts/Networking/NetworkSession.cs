using System;
using UnityEngine;

namespace Sweep.Networking
{
    public enum SessionMode
    {
        None,
        Host,
        Client
    }

#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class NetworkSession
    {
        public const ushort Port = 7777;
        public const int MaxPlayers = 16;
        private const string AddressKey = "Sweep.JoinAddress";

        public static SessionMode Mode { get; set; }
        public static bool UseRelay { get; set; } = true;
        public static string JoinCode { get; set; } = "";
        public static string HostCode { get; set; } = "";
        public static string LastDisconnectReason { get; set; } = "";

        public static string JoinAddress
        {
            get
            {
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "-connect")
                    {
                        return args[i + 1];
                    }
                }

                return PlayerPrefs.GetString(AddressKey, "127.0.0.1");
            }
            set
            {
                PlayerPrefs.SetString(AddressKey, value);
                PlayerPrefs.Save();
            }
        }

        public static void Reset()
        {
            Mode = SessionMode.None;
            HostCode = "";
        }
    }
}
