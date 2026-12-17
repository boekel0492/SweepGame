using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Sweep.Networking
{
    [Serializable]
    public sealed class BanEntry
    {
        public string steamId;
        public string name;
        public string reason;
        public string bannedBy;
        public string date;
    }

    [Serializable]
    public sealed class ServerConfigData
    {
        public string worldId = "playtest";
        public int worldSeed;
        public bool whitelistEnabled;
        public List<string> whitelist = new List<string>();
        public List<string> admins = new List<string>();
    }

    [Serializable]
    public sealed class BanList
    {
        public List<BanEntry> bans = new List<BanEntry>();
    }

    public sealed class ServerConfig
    {
        public ServerConfigData Data { get; private set; } = new ServerConfigData();
        public BanList Bans { get; private set; } = new BanList();

        public static string Folder => Path.Combine(Application.persistentDataPath, "server");
        private static string ConfigPath => Path.Combine(Folder, "serverconfig.json");
        private static string BansPath => Path.Combine(Folder, "bans.json");

        public void Load()
        {
            Directory.CreateDirectory(Folder);
            bool missing = !File.Exists(ConfigPath) || !File.Exists(BansPath);
            Data = Read(ConfigPath, new ServerConfigData());
            Bans = Read(BansPath, new BanList());
            if (missing)
            {
                Save();
            }
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ConfigPath, JsonUtility.ToJson(Data, true));
            File.WriteAllText(BansPath, JsonUtility.ToJson(Bans, true));
        }

        public bool IsAdmin(ulong steamId)
        {
            return steamId != 0 && Data.admins.Contains(steamId.ToString());
        }

        public bool IsWhitelisted(ulong steamId)
        {
            return steamId != 0 && Data.whitelist.Contains(steamId.ToString());
        }

        public BanEntry FindBan(ulong steamId)
        {
            string id = steamId.ToString();
            return Bans.bans.Find(b => b.steamId == id);
        }

        public void AddBan(ulong steamId, string name, string reason, string bannedBy)
        {
            RemoveBan(steamId);
            Bans.bans.Add(new BanEntry
            {
                steamId = steamId.ToString(),
                name = name,
                reason = reason,
                bannedBy = bannedBy,
                date = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            });
            Save();
        }

        public bool RemoveBan(ulong steamId)
        {
            string id = steamId.ToString();
            bool removed = Bans.bans.RemoveAll(b => b.steamId == id) > 0;
            if (removed)
            {
                Save();
            }

            return removed;
        }

        private static T Read<T>(string path, T fallback) where T : class
        {
            if (!File.Exists(path))
            {
                return fallback;
            }

            try
            {
                T value = JsonUtility.FromJson<T>(File.ReadAllText(path));
                return value ?? fallback;
            }
            catch (Exception exception)
            {
                Debug.LogError("[Sweep] Kon " + path + " niet lezen: " + exception.Message);
                return fallback;
            }
        }
    }
}
