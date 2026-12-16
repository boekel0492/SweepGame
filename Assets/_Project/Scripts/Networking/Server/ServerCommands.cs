using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Sweep.Combat;
using Sweep.Items;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Networking
{
    public static class ServerCommands
    {
        public static readonly string[] Names = { "players", "kick", "ban", "unban", "bans", "tp", "noclip", "whitelist", "admin", "give", "heal", "kill" };

        public static void Execute(ServerGate gate, ServerPlayer sender, string line)
        {
            string[] parts = line.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return;
            }

            string name = parts[0].ToLowerInvariant();
            if (Array.IndexOf(Names, name) < 0)
            {
                return;
            }

            if (!gate.IsAdmin(sender))
            {
                Reply(sender, "Dit commando is alleen voor admins.");
                return;
            }

            Debug.Log("[Sweep] Admin " + sender.Name + ": " + line.Trim());
            string[] args = new string[parts.Length - 1];
            Array.Copy(parts, 1, args, 0, args.Length);

            switch (name)
            {
                case "players": Players(gate, sender); break;
                case "kick": Kick(gate, sender, args); break;
                case "ban": Ban(gate, sender, args); break;
                case "unban": Unban(gate, sender, args); break;
                case "bans": Bans(gate, sender); break;
                case "tp": Teleport(gate, sender, args); break;
                case "noclip": Noclip(gate, sender, args); break;
                case "whitelist": Whitelist(gate, sender, args); break;
                case "admin": Admin(gate, sender, args); break;
                case "give": Give(gate, sender, args); break;
                case "heal": HealOrKill(gate, sender, args, true); break;
                case "kill": HealOrKill(gate, sender, args, false); break;
            }
        }

        private static void Players(ServerGate gate, ServerPlayer sender)
        {
            StringBuilder builder = new StringBuilder("Spelers " + gate.Count + "/" + NetworkSession.MaxPlayers + ":");
            foreach (ServerPlayer player in gate.Players)
            {
                builder.Append("\n  #").Append(player.ClientId)
                    .Append("  ").Append(player.Name)
                    .Append("  ·  ").Append(player.SteamId == 0 ? "geen Steam" : player.SteamId.ToString())
                    .Append("  ·  ").Append(gate.GetPing(player.ClientId)).Append(" ms");
                if (gate.IsAdmin(player))
                {
                    builder.Append("  ·  ADMIN");
                }

                if (!player.Verified)
                {
                    builder.Append("  ·  niet geverifieerd");
                }
            }

            Reply(sender, builder.ToString());
        }

        private static void Kick(ServerGate gate, ServerPlayer sender, string[] args)
        {
            if (args.Length == 0)
            {
                Reply(sender, "Gebruik: kick <speler> [reden]");
                return;
            }

            ServerPlayer target = Find(gate, sender, args[0]);
            if (target == null)
            {
                return;
            }

            if (target.IsHost)
            {
                Reply(sender, "Je kunt de host niet kicken.");
                return;
            }

            string reason = Rest(args, 1, "Geen reden opgegeven.");
            gate.Kick(target, reason);
            NetMessages.Broadcast(target.Name + " is gekickt: " + reason);
        }

        private static void Ban(ServerGate gate, ServerPlayer sender, string[] args)
        {
            if (args.Length == 0)
            {
                Reply(sender, "Gebruik: ban <speler of steamid> [reden]");
                return;
            }

            string reason = Rest(args, 1, "Geen reden opgegeven.");
            if (ulong.TryParse(args[0], out ulong rawId) && rawId > 76561190000000000UL)
            {
                if (rawId == SteamService.LocalSteamId && sender.IsHost)
                {
                    Reply(sender, "Je kunt jezelf niet bannen.");
                    return;
                }

                gate.Ban(rawId, rawId.ToString(), reason, sender.Name);
                Reply(sender, "SteamID " + rawId + " is verbannen.");
                return;
            }

            ServerPlayer target = Find(gate, sender, args[0]);
            if (target == null)
            {
                return;
            }

            if (target.IsHost || target.SteamId == 0)
            {
                Reply(sender, target.IsHost ? "Je kunt de host niet bannen." : "Deze speler heeft geen SteamID. Gebruik kick.");
                return;
            }

            NetMessages.Broadcast(target.Name + " is verbannen: " + reason);
            gate.Ban(target.SteamId, target.Name, reason, sender.Name);
        }

        private static void Unban(ServerGate gate, ServerPlayer sender, string[] args)
        {
            if (args.Length == 0 || !ulong.TryParse(args[0], out ulong steamId))
            {
                Reply(sender, "Gebruik: unban <steamid>");
                return;
            }

            Reply(sender, gate.Config.RemoveBan(steamId) ? "SteamID " + steamId + " is niet meer verbannen." : "Die SteamID staat niet op de banlijst.");
        }

        private static void Bans(ServerGate gate, ServerPlayer sender)
        {
            List<BanEntry> bans = gate.Config.Bans.bans;
            if (bans.Count == 0)
            {
                Reply(sender, "Er staan geen spelers op de banlijst.");
                return;
            }

            StringBuilder builder = new StringBuilder("Banlijst:");
            foreach (BanEntry ban in bans)
            {
                builder.Append("\n  ").Append(ban.steamId).Append("  ").Append(ban.name)
                    .Append("  ·  ").Append(ban.reason).Append("  ·  door ").Append(ban.bannedBy).Append(" op ").Append(ban.date);
            }

            Reply(sender, builder.ToString());
        }

        private static void Teleport(ServerGate gate, ServerPlayer sender, string[] args)
        {
            if (args.Length == 3 && TryFloat(args[0], out float x) && TryFloat(args[1], out float y) && TryFloat(args[2], out float z))
            {
                PlayerController self = ControllerOf(sender);
                if (self != null)
                {
                    self.ServerTeleport(new Vector3(x, y, z));
                    Reply(sender, "Geteleporteerd naar " + x + " " + y + " " + z + ".");
                }

                return;
            }

            if (args.Length == 0 || args.Length > 2)
            {
                Reply(sender, "Gebruik: tp <speler>  ·  tp <speler> <naar speler>  ·  tp <x> <y> <z>");
                return;
            }

            ServerPlayer mover = args.Length == 2 ? Find(gate, sender, args[0]) : sender;
            ServerPlayer target = Find(gate, sender, args[args.Length - 1]);
            if (mover == null || target == null)
            {
                return;
            }

            PlayerController moverController = ControllerOf(mover);
            PlayerController targetController = ControllerOf(target);
            if (moverController == null || targetController == null)
            {
                Reply(sender, "Speler is nog niet gespawned.");
                return;
            }

            Vector3 offset = -targetController.transform.forward * 1.5f;
            moverController.ServerTeleport(targetController.transform.position + offset);
            Reply(sender, mover.Name + " is geteleporteerd naar " + target.Name + ".");
        }

        private static void Noclip(ServerGate gate, ServerPlayer sender, string[] args)
        {
            ServerPlayer target = args.Length > 0 ? Find(gate, sender, args[0]) : sender;
            if (target == null)
            {
                return;
            }

            PlayerController controller = ControllerOf(target);
            if (controller == null)
            {
                Reply(sender, "Speler is nog niet gespawned.");
                return;
            }

            controller.ServerSetNoclip(!controller.IsNoclip);
            Reply(sender, "Noclip voor " + target.Name + ": " + (controller.IsNoclip ? "aan" : "uit"));
            if (target != sender)
            {
                Reply(target, "Noclip " + (controller.IsNoclip ? "aangezet" : "uitgezet") + " door " + sender.Name + ".");
            }
        }

        private static void Whitelist(ServerGate gate, ServerPlayer sender, string[] args)
        {
            ServerConfigData data = gate.Config.Data;
            string action = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            switch (action)
            {
                case "on":
                case "off":
                    data.whitelistEnabled = action == "on";
                    if (data.whitelistEnabled)
                    {
                        foreach (ServerPlayer player in gate.Players)
                        {
                            AddUnique(data.whitelist, player.SteamId);
                        }
                    }

                    gate.Config.Save();
                    Reply(sender, data.whitelistEnabled ? "Whitelist staat aan. Iedereen die nu online is staat erop." : "Whitelist staat uit.");
                    break;
                case "add":
                case "remove":
                    ulong steamId = args.Length > 1 ? ResolveSteamId(gate, sender, args[1]) : 0UL;
                    if (steamId == 0)
                    {
                        if (args.Length < 2)
                        {
                            Reply(sender, "Gebruik: whitelist " + action + " <speler of steamid>");
                        }

                        return;
                    }

                    if (action == "add")
                    {
                        AddUnique(data.whitelist, steamId);
                    }
                    else
                    {
                        data.whitelist.Remove(steamId.ToString());
                    }

                    gate.Config.Save();
                    Reply(sender, "SteamID " + steamId + (action == "add" ? " staat op de whitelist." : " is van de whitelist gehaald."));
                    break;
                case "list":
                    Reply(sender, "Whitelist (" + (data.whitelistEnabled ? "aan" : "uit") + "): " + (data.whitelist.Count == 0 ? "leeg" : string.Join(", ", data.whitelist)));
                    break;
                default:
                    Reply(sender, "Gebruik: whitelist on|off|add <speler/steamid>|remove <steamid>|list");
                    break;
            }
        }

        private static void Admin(ServerGate gate, ServerPlayer sender, string[] args)
        {
            ServerConfigData data = gate.Config.Data;
            string action = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (action == "list")
            {
                Reply(sender, "Admins: " + (data.admins.Count == 0 ? "alleen de host" : string.Join(", ", data.admins)));
                return;
            }

            if (action != "add" && action != "remove")
            {
                Reply(sender, "Gebruik: admin add <speler/steamid>|remove <steamid>|list");
                return;
            }

            if (!sender.IsHost)
            {
                Reply(sender, "Alleen de host kan admins toevoegen of verwijderen.");
                return;
            }

            ulong steamId = args.Length > 1 ? ResolveSteamId(gate, sender, args[1]) : 0UL;
            if (steamId == 0)
            {
                if (args.Length < 2)
                {
                    Reply(sender, "Gebruik: admin " + action + " <speler of steamid>");
                }

                return;
            }

            if (action == "add")
            {
                AddUnique(data.admins, steamId);
            }
            else
            {
                data.admins.Remove(steamId.ToString());
            }

            gate.Config.Save();
            Reply(sender, "SteamID " + steamId + (action == "add" ? " is nu admin." : " is geen admin meer."));
        }

        private static void Give(ServerGate gate, ServerPlayer sender, string[] args)
        {
            ItemDefinition item = args.Length > 0 ? ItemDatabase.Find(args[0]) : null;
            if (item == null)
            {
                StringBuilder names = new StringBuilder();
                if (ItemDatabase.Instance != null)
                {
                    foreach (ItemDefinition entry in ItemDatabase.Instance.Items)
                    {
                        if (entry != null)
                        {
                            names.Append(names.Length > 0 ? ", " : "").Append(entry.name.ToLowerInvariant());
                        }
                    }
                }

                Reply(sender, "Gebruik: give <item> [aantal] [speler]. Items: " + names);
                return;
            }

            int amount = 0;
            int next = 1;
            if (args.Length > 1 && int.TryParse(args[1], out int parsed))
            {
                amount = Mathf.Clamp(parsed, 1, 10000);
                next = 2;
            }

            ServerPlayer target = args.Length > next ? Find(gate, sender, args[next]) : sender;
            PlayerController controller = target != null ? ControllerOf(target) : null;
            if (controller == null)
            {
                return;
            }

            PlayerWeapons weapons = controller.GetComponent<PlayerWeapons>();
            if (item.Weapon != null)
            {
                // Wapen met vol magazijn + 3 magazijnen munitie (zoals in fase 3).
                weapons.ServerGive(item.Weapon, item.Weapon.MagazineSize, true);
                if (amount == 0)
                {
                    weapons.ServerAddAmmo(item.Weapon.Ammo, item.Weapon.MagazineSize * 3);
                }

                Reply(sender, item.DisplayName + " gegeven aan " + target.Name + ".");
                return;
            }

            if (amount == 0)
            {
                amount = item.MaxStack > 1 ? Mathf.Min(item.MaxStack, 10) : 1;
            }

            PlayerInventory inventory = controller.GetComponent<PlayerInventory>();
            ItemStack left = inventory != null ? inventory.ServerAdd(ItemStack.Create(item, amount)) : ItemStack.Empty;
            if (!left.IsEmpty && WorldLoot.Instance != null)
            {
                WorldLoot.Instance.SpawnDropped(left, controller.transform.position + controller.transform.forward, controller.transform.rotation);
            }

            Reply(sender, amount + "x " + item.DisplayName + " gegeven aan " + target.Name + (left.IsEmpty ? "." : " (inventory vol, rest ligt op de grond)."));
        }

        private static void HealOrKill(ServerGate gate, ServerPlayer sender, string[] args, bool heal)
        {
            ServerPlayer target = args.Length > 0 ? Find(gate, sender, args[0]) : sender;
            PlayerController controller = target != null ? ControllerOf(target) : null;
            if (controller == null)
            {
                return;
            }

            PlayerHealth health = controller.GetComponent<PlayerHealth>();
            if (heal)
            {
                health.ServerHeal();
                Reply(sender, target.Name + " is genezen.");
            }
            else
            {
                health.ServerKill();
                Reply(sender, target.Name + " is gedood.");
            }
        }

        private static ServerPlayer Find(ServerGate gate, ServerPlayer sender, string query)
        {
            if (query.StartsWith("#") && ulong.TryParse(query.Substring(1), out ulong clientId))
            {
                ServerPlayer byClient = gate.Get(clientId);
                if (byClient == null)
                {
                    Reply(sender, "Geen speler met #" + clientId + ".");
                }

                return byClient;
            }

            List<ServerPlayer> matches = new List<ServerPlayer>();
            foreach (ServerPlayer player in gate.Players)
            {
                if (player.SteamId.ToString() == query || string.Equals(player.Name, query, StringComparison.OrdinalIgnoreCase))
                {
                    return player;
                }

                if (player.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    matches.Add(player);
                }
            }

            if (matches.Count == 1)
            {
                return matches[0];
            }

            if (matches.Count == 0)
            {
                Reply(sender, "Geen speler gevonden met '" + query + "'. Typ 'players' voor de lijst.");
            }
            else
            {
                StringBuilder builder = new StringBuilder("Meerdere spelers gevonden, gebruik #nummer:");
                foreach (ServerPlayer match in matches)
                {
                    builder.Append("\n  #").Append(match.ClientId).Append("  ").Append(match.Name);
                }

                Reply(sender, builder.ToString());
            }

            return null;
        }

        private static ulong ResolveSteamId(ServerGate gate, ServerPlayer sender, string query)
        {
            if (ulong.TryParse(query, out ulong steamId) && steamId > 76561190000000000UL)
            {
                return steamId;
            }

            ServerPlayer player = Find(gate, sender, query);
            if (player == null)
            {
                return 0UL;
            }

            if (player.SteamId == 0)
            {
                Reply(sender, player.Name + " heeft geen SteamID.");
            }

            return player.SteamId;
        }

        private static PlayerController ControllerOf(ServerPlayer player)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.ConnectedClients.TryGetValue(player.ClientId, out NetworkClient client) || client.PlayerObject == null)
            {
                return null;
            }

            return client.PlayerObject.GetComponent<PlayerController>();
        }

        private static void AddUnique(List<string> list, ulong steamId)
        {
            if (steamId != 0 && !list.Contains(steamId.ToString()))
            {
                list.Add(steamId.ToString());
            }
        }

        private static string Rest(string[] args, int start, string fallback)
        {
            if (args.Length <= start)
            {
                return fallback;
            }

            string text = string.Join(" ", args, start, args.Length - start);
            return text.Length > 120 ? text.Substring(0, 120) : text;
        }

        private static bool TryFloat(string text, out float value)
        {
            return float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !float.IsNaN(value) && !float.IsInfinity(value) && Mathf.Abs(value) < 100000f;
        }

        private static void Reply(ServerPlayer player, string text)
        {
            NetMessages.SendPrint(player.ClientId, text);
        }
    }
}
