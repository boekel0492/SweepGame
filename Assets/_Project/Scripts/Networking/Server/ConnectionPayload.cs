using System;
using System.Text;
using UnityEngine;

namespace Sweep.Networking
{
    [Serializable]
    public sealed class ConnectionPayload
    {
        public string version;
        public string steamId;
        public string ticket;
        public string name;

        public byte[] ToBytes()
        {
            return Encoding.UTF8.GetBytes(JsonUtility.ToJson(this));
        }

        public static ConnectionPayload FromBytes(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 4096)
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<ConnectionPayload>(Encoding.UTF8.GetString(data));
            }
            catch (Exception)
            {
                return null;
            }
        }

        public ulong SteamIdValue => ulong.TryParse(steamId, out ulong value) ? value : 0UL;

        public byte[] TicketBytes
        {
            get
            {
                if (string.IsNullOrEmpty(ticket))
                {
                    return null;
                }

                try
                {
                    return Convert.FromBase64String(ticket);
                }
                catch (FormatException)
                {
                    return null;
                }
            }
        }
    }
}
