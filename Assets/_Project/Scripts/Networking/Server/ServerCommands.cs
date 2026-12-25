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
        public static readonly string[] Names = { "players", "kick", "ban", "unban", "bans", "tp", "noclip", "whitelist", "admin", "give", "heal", "kill", "items", "world", "seed", "save", "time", "harvest", "deur", "bw" };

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
                case "items": Items(sender); break;
                case "world": World(gate, sender, args); break;
                case "seed": Seed(gate, sender, args); break;
                case "save": PlayerSaveSystem.ServerSaveAll(); Reply(sender, "Alle spelers opgeslagen."); break;
                case "time": SetTime(sender, args); break;
                case "harvest": Harvest(sender, args); break;
                case "deur": Door(sender, args); break;
                case "bw": Blackwater(sender, args); break;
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
                Reply(sender, "Gebruik: give <item> [aantal] [speler]. Typ 'items' voor alle items.");
                return;
            }

            int amount = 1;
            int playerArg = 1;
            if (args.Length > 1 && int.TryParse(args[1], out int parsed))
            {
                amount = Mathf.Clamp(parsed, 1, 1000);
                playerArg = 2;
            }

            ServerPlayer target = args.Length > playerArg ? Find(gate, sender, args[playerArg]) : sender;
            PlayerController controller = target != null ? ControllerOf(target) : null;
            if (controller == null)
            {
                return;
            }

            PlayerInventory inventory = controller.GetComponent<PlayerInventory>();
            PlayerWeapons weapons = controller.GetComponent<PlayerWeapons>();
            if (item.Weapon != null)
            {
                for (int i = 0; i < amount; i++)
                {
                    weapons.ServerGive(item.Weapon, item.Weapon.MagazineSize, i == 0);
                }

                weapons.ServerAddAmmo(item.Weapon.Ammo, item.Weapon.MagazineSize * 3);
            }
            else
            {
                int left = amount;
                while (left > 0)
                {
                    int part = Mathf.Min(left, Mathf.Max(1, item.MaxStack));
                    inventory.ServerAddOrDrop(item.Create(part));
                    left -= part;
                }
            }

            Reply(sender, item.DisplayName + (amount > 1 ? " x" + amount : "") + " gegeven aan " + target.Name + ".");
        }

        private static void Items(ServerPlayer sender)
        {
            ItemDatabase database = ItemDatabase.Instance;
            if (database == null)
            {
                return;
            }

            StringBuilder names = new StringBuilder();
            foreach (ItemDefinition item in database.Items)
            {
                if (item != null)
                {
                    names.Append(names.Length > 0 ? ", " : "").Append(item.Key);
                }
            }

            Reply(sender, "Items: " + names);
        }

        private static void World(ServerGate gate, ServerPlayer sender, string[] args)
        {
            if (args.Length == 0)
            {
                Reply(sender, "Wereld: " + gate.Config.Data.worldId + ". Spelers worden opgeslagen in " + PlayerSaveSystem.WorldFolder);
                return;
            }

            PlayerSaveSystem.ServerSaveAll();
            gate.Config.Data.worldId = args[0].ToLowerInvariant();
            gate.Config.Save();
            Reply(sender, "Wereld is nu '" + gate.Config.Data.worldId + "'. Geldt voor spelers die opnieuw verbinden.");
        }

        private static void Blackwater(ServerPlayer sender, string[] args)
        {
            PlayerController self = ControllerOf(sender);
            Sweep.WorldGen.BlackwaterSite site = Sweep.WorldGen.BlackwaterSite.Instance;
            if (self == null || site == null)
            {
                Reply(sender, "Blackwater staat niet in deze wereld.");
                return;
            }

            Reply(sender, site.ServerCommand(self, args, text => Reply(sender, text)));
        }

        // Test aid: go to the nearest stone/ore rock or tree, or let everything grow back.
        // Test: wereld-deuren tellen, ernaartoe teleporteren, of in de buurt allemaal open/dicht zetten.
        private static void Door(ServerPlayer sender, string[] args)
        {
            PlayerController self = ControllerOf(sender);
            List<Sweep.Building.WorldDoor> doors = Sweep.Building.WorldDoor.ServerAll();
            if (self == null)
            {
                return;
            }

            if (args.Length == 0)
            {
                Dictionary<string, int> counts = new Dictionary<string, int>();
                foreach (Sweep.Building.WorldDoor door in doors)
                {
                    counts.TryGetValue(door.Style, out int n);
                    counts[door.Style] = n + 1;
                }

                StringBuilder builder = new StringBuilder(doors.Count + " wereld-deuren:");
                foreach (KeyValuePair<string, int> pair in counts)
                {
                    builder.Append("\n  ").Append(pair.Key).Append(": ").Append(pair.Value);
                }

                Reply(sender, builder.Append("\nGebruik: deur <nummer> | deur open | deur dicht | deur test <nummer> [open|dicht]").ToString());
                return;
            }

            if (args[0] == "zoek" && args.Length > 1)
            {
                // Nummers van de deuren waarvan de soort de tekst bevat, gesorteerd op afstand tot de speler.
                List<int> found = new List<int>();
                for (int i = 0; i < doors.Count; i++)
                {
                    if (doors[i].Style.Contains(args[1]))
                    {
                        found.Add(i);
                    }
                }

                found.Sort((a, c) => (doors[a].transform.position - self.transform.position).sqrMagnitude.CompareTo((doors[c].transform.position - self.transform.position).sqrMagnitude));
                StringBuilder list = new StringBuilder(found.Count + " deuren met '" + args[1] + "':");
                for (int k = 0; k < Mathf.Min(found.Count, 12); k++)
                {
                    int i = found[k];
                    list.Append("\n  ").Append(i + 1).Append(" ").Append(doors[i].Style).Append(" (")
                        .Append(Mathf.RoundToInt(Vector3.Distance(doors[i].transform.position, self.transform.position))).Append(" m)");
                }

                Reply(sender, list.ToString());
                return;
            }

            if (args[0] == "test")
            {
                DoorTest(sender, self, doors, args);
                return;
            }

            if (args[0] == "open" || args[0] == "dicht")
            {
                int changed = 0;
                foreach (Sweep.Building.WorldDoor door in doors)
                {
                    if ((door.transform.position - self.transform.position).sqrMagnitude < 40f * 40f)
                    {
                        door.ServerSetOpen(args[0] == "open");
                        changed++;
                    }
                }

                Reply(sender, changed + " deuren " + args[0] + ".");
                return;
            }

            if (!int.TryParse(args[0], out int index) || index < 1 || index > doors.Count)
            {
                Reply(sender, "Gebruik: deur <1-" + doors.Count + ">");
                return;
            }

            Sweep.Building.WorldDoor target = doors[index - 1];
            if (!target.TryGetOutsideSpot(out Vector3 stand, out float yaw))
            {
                Reply(sender, "Geen vrije plek voor deur " + index + ".");
                return;
            }

            self.ServerTeleport(stand);
            Reply(sender, "Deur " + index + "/" + doors.Count + " (" + target.Style + "). Kijk ernaar: look 5 " + yaw.ToString("0", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Automatische deurtest: zet de speler in de baan van het blad en laat de deur bewegen
        /// ("open": speler staat waar het blad naartoe draait; "dicht": speler staat in de deuropening
        /// terwijl de deur dichtgaat). Meldt hoe ver en hoe snel de speler verschoven werd.
        /// </summary>
        private static void DoorTest(ServerPlayer sender, PlayerController self, List<Sweep.Building.WorldDoor> doors, string[] args)
        {
            if (args.Length >= 2 && args[1] == "alle")
            {
                if (doors.Count > 0)
                {
                    doors[0].StartCoroutine(RunAllDoorTests(sender, self, doors, args.Length > 2 ? args[2] : null));
                }

                return;
            }

            if (args.Length < 2 || !int.TryParse(args[1], out int index) || index < 1 || index > doors.Count)
            {
                Reply(sender, "Gebruik: deur test <1-" + doors.Count + "> [open|dicht] | deur test alle [soort]");
                return;
            }

            Sweep.Building.WorldDoor door = doors[index - 1];
            bool closing = args.Length > 2 && args[2] == "dicht";
            door.StartCoroutine(RunDoorTest(sender, self, door, index, closing, false, null));
        }

        private static System.Collections.IEnumerator RunAllDoorTests(ServerPlayer sender, PlayerController self, List<Sweep.Building.WorldDoor> doors, string filter)
        {
            List<string> failures = new List<string>();
            List<int> skipped = new List<int>();
            int count = 0;
            foreach (Sweep.Building.WorldDoor door in doors)
            {
                count += filter == null || door.Style.Contains(filter) ? 1 : 0;
            }

            Reply(sender, count + " deuren testen (open + dicht met speler in de weg)...");
            for (int i = 0; i < doors.Count; i++)
            {
                if (filter != null && !doors[i].Style.Contains(filter))
                {
                    continue;
                }

                // De test duurt minuten: speler gezond houden (honger/dorst), anders telt een dode speler mee.
                self.GetComponent<PlayerVitals>()?.ServerReset(PlayerVitals.Max, PlayerVitals.Max);
                yield return RunDoorTest(sender, self, doors[i], i + 1, false, true, failures, skipped);
                yield return RunDoorTest(sender, self, doors[i], i + 1, true, true, failures, skipped);
                doors[i].ServerSetOpen(false);
            }

            int tested = count * 2 - skipped.Count;
            Reply(sender, "Deurtest klaar: " + (tested - failures.Count) + "/" + tested + " OK, " + skipped.Count + " niet staand bereikbaar (overgeslagen)"
                + (failures.Count > 0 ? "\n" + string.Join("\n", failures) : ""));
        }

        // Vrije plek met vloer rond een deur, buiten het bereik van het blad (ook binnenshuis).
        private static bool TryStandAside(Vector3 hinge, BoxCollider leafBox, out Vector3 spot)
        {
            float floorLevel = leafBox.bounds.min.y;
            foreach (float distance in new[] { 2.4f, 3.2f, 1.9f })
            {
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * 30f * Mathf.Deg2Rad;
                    spot = new Vector3(hinge.x + Mathf.Cos(angle) * distance, floorLevel + 0.1f, hinge.z + Mathf.Sin(angle) * distance);
                    if (Physics.CheckCapsule(spot + Vector3.up * 0.5f, spot + Vector3.up * 1.5f, 0.4f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }

                    if (Physics.Raycast(spot + Vector3.up * 0.5f, Vector3.down, 1.2f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        return true;
                    }
                }
            }

            spot = hinge;
            return false;
        }

        /// <summary>
        /// Automatische deurtest: zet de speler in de baan van het blad en laat de deur bewegen
        /// ("open": speler staat waar het blad naartoe draait; "dicht": speler staat in de deuropening
        /// terwijl de deur dichtgaat). OK = de speler wordt niet verschoven (de deur wacht).
        /// </summary>
        private static System.Collections.IEnumerator RunDoorTest(ServerPlayer sender, PlayerController self, Sweep.Building.WorldDoor door, int index, bool closing, bool quiet, List<string> failures, List<int> skipped = null)
        {
            Sweep.Building.DoorLeaf leaf = door.Leaf;
            BoxCollider box = leaf != null ? leaf.GetComponentInChildren<BoxCollider>() : null;
            if (box == null)
            {
                failures?.Add("  " + index + " " + door.Style + ": geen blad/collider");
                yield break;
            }

            Transform hinge = leaf.transform;
            bool roll = leaf.Mode == Sweep.Building.DoorLeaf.Motion.Roll;

            // Eerst de speler uit de baan: staat hij er nog van de vorige test, dan blijft het blad halverwege steken
            // en klopt de gemeten open of gesloten stand niet.
            if (TryStandAside(hinge.position, box, out Vector3 aside))
            {
                self.ServerTeleport(aside);
                yield return new WaitForSeconds(0.3f);
            }

            // Middelpunt van het blad in gesloten stand vastleggen.
            door.ServerSetOpen(false);
            yield return new WaitForSeconds(quiet ? 0.8f : 1.5f);
            Vector3 closedCentre = box.transform.TransformPoint(box.center);
            door.ServerSetOpen(true);
            yield return new WaitForSeconds(quiet ? 0.8f : 1.5f);
            Vector3 openCentre = box.transform.TransformPoint(box.center);
            if (!closing)
            {
                door.ServerSetOpen(false);
                yield return new WaitForSeconds(quiet ? 0.8f : 1.5f);
            }

            Vector3 target;
            if (roll)
            {
                // Roldeur: in de opening, waar hij naar beneden komt.
                target = closedCentre;
            }
            else
            {
                // Halverwege de zwaai (bissectrice van dicht en open): daar komt het blad bij openen én sluiten langs.
                Vector3 a = closedCentre - hinge.position;
                Vector3 c = openCentre - hinge.position;
                a.y = 0f;
                c.y = 0f;
                // 80% van de bladbreedte vanaf het scharnier: niet tegen de stijl/hoek van het gebouw aan.
                target = hinge.position + (a + c).normalized * a.magnitude * 1.6f;
                target.y = closedCentre.y;
            }

            // Voeten op de onderkant van het (gesloten) blad = de drempel (bij een roldeur zit het scharnier bovenin).
            Vector3 extents = box.transform.TransformVector(box.size * 0.5f);
            target.y = closedCentre.y - Mathf.Abs(extents.y) + 0.05f;
            if (roll && !closing)
            {
                // Roldeur opendoen raakt niemand; alleen dichtdoen testen.
                yield break;
            }

            // Een deur die je niet staand kunt bereiken (bovenste container van een stapel) is hier niet te testen.
            if (!Physics.Raycast(target + Vector3.up * 0.5f, Vector3.down, out RaycastHit floor, 3f, ~0, QueryTriggerInteraction.Ignore) || floor.point.y < target.y - 0.6f)
            {
                skipped?.Add(index);
                yield break;
            }

            self.ServerTeleport(target);
            yield return new WaitForSeconds(0.3f);
            Vector3 settle = self.transform.position;
            yield return new WaitForSeconds(quiet ? 0.4f : 1.2f);
            Vector3 drift = self.transform.position - settle;
            drift.y = 0f;

            Vector3 start = self.transform.position;
            Vector3 previous = start;
            float maxSpeed = 0f;
            door.ServerSetOpen(!closing);
            float until = Time.time + (quiet ? 1.2f : 2.5f);
            bool blocked = false;
            while (Time.time < until)
            {
                yield return null;
                Vector3 now = self.transform.position;
                Vector3 step = now - previous;
                step.y = 0f;
                maxSpeed = Mathf.Max(maxSpeed, step.magnitude / Mathf.Max(Time.deltaTime, 0.001f));
                previous = now;
                blocked |= leaf.IsBlocked;
            }

            Vector3 moved = self.transform.position - start;
            moved.y = 0f;
            bool ok = moved.magnitude < 0.15f && maxSpeed < 2f && blocked;
            string line = "Deurtest " + index + " (" + door.Style + ", " + (closing ? "dicht, speler in de opening" : "open, speler in de baan") + "): "
                + "verschoven " + moved.magnitude.ToString("0.00", CultureInfo.InvariantCulture) + " m, max " + maxSpeed.ToString("0.0", CultureInfo.InvariantCulture) + " m/s, "
                + (blocked ? "blad wachtte op de speler" : "blad werd niet tegengehouden") + ", stand " + leaf.Progress.ToString("0.00", CultureInfo.InvariantCulture)
                + " (zonder deur al " + drift.magnitude.ToString("0.00", CultureInfo.InvariantCulture) + " m) => " + (ok ? "OK" : "FOUT");
            if (!ok)
            {
                failures?.Add("  " + line);
            }

            if (!quiet)
            {
                Reply(sender, line);
            }
        }

        private static void Harvest(ServerPlayer sender, string[] args)
        {
            Sweep.WorldGen.WorldHarvest harvest = Sweep.WorldGen.WorldHarvest.Instance;
            PlayerController self = ControllerOf(sender);
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (harvest == null || self == null)
            {
                return;
            }

            if (mode == "regrow")
            {
                harvest.ServerRegrowAll();
                Reply(sender, "Alle bomen en rotsen zijn terug.");
                return;
            }

            if (mode != "stone" && mode != "ore" && mode != "tree")
            {
                Reply(sender, "Gebruik: harvest stone|ore|tree|regrow");
                return;
            }

            Vector3 here = self.transform.position;
            Vector3 best = Vector3.zero;
            float bestSqr = float.MaxValue;
            if (mode == "tree")
            {
                int tree = harvest.Trees != null ? harvest.Trees.FindNearest(here, 400f, harvest.TreePrototypeCount) : -1;
                if (tree >= 0)
                {
                    best = harvest.Trees.PositionOf(tree);
                    bestSqr = 0f;
                }
            }
            else
            {
                Sweep.WorldGen.NodeKind kind = mode == "ore" ? Sweep.WorldGen.NodeKind.Ore : Sweep.WorldGen.NodeKind.Stone;
                for (int i = 0; harvest.Node(i) != null; i++)
                {
                    Sweep.WorldGen.ResourceNode node = harvest.Node(i);
                    float sqr = (node.transform.position - here).sqrMagnitude;
                    if (node.Kind == kind && !harvest.IsNodeDown(i) && sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = node.transform.position;
                    }
                }
            }

            if (bestSqr == float.MaxValue)
            {
                Reply(sender, "Niets gevonden.");
                return;
            }

            // Put the player in front of it, looking at it.
            Vector3 forward = self.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
            Vector3 target = best - forward * (mode == "tree" ? 1.6f : 2.4f);
            target.y = Sweep.WorldGen.SweepWorld.Instance.HeightAt(target.x, target.z) + 0.5f;
            self.ServerTeleport(target);
            Reply(sender, "Geteleporteerd naar " + mode + " (recht voor je).");
        }

        private static void SetTime(ServerPlayer sender, string[] args)
        {
            if (args.Length == 0)
            {
                Reply(sender, "Tijd: " + Sweep.WorldGen.WorldClock.Format(Sweep.WorldGen.WorldClock.Hour) + ".");
                return;
            }

            if (!float.TryParse(args[0].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float hour) || hour < 0f || hour >= 24f)
            {
                Reply(sender, "Gebruik: time <uur 0-24>, bijvoorbeeld time 21.5");
                return;
            }

            Sweep.WorldGen.WorldClock.ServerSetHour(hour);
            NetMessages.BroadcastTime();
            Reply(sender, "Tijd gezet op " + Sweep.WorldGen.WorldClock.Format(hour) + ".");
        }

        private static void Seed(ServerGate gate, ServerPlayer sender, string[] args)
        {
            int current = Sweep.WorldGen.SweepWorld.Instance != null ? Sweep.WorldGen.SweepWorld.Instance.Seed : 0;
            if (args.Length == 0)
            {
                Reply(sender, "Wereld-seed: " + current + ". Na herstart: " + gate.Config.Data.worldSeed + ".");
                return;
            }

            int seed;
            if (args[0].ToLowerInvariant() == "random")
            {
                seed = new System.Random().Next(1, int.MaxValue);
            }
            else if (!int.TryParse(args[0], out seed) || seed <= 0)
            {
                Reply(sender, "Gebruik: seed <getal> of seed random");
                return;
            }

            gate.Config.Data.worldSeed = seed;
            gate.Config.Save();
            Reply(sender, "Nieuwe seed " + seed + " opgeslagen. De wereld verandert na een herstart van de server.");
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
                PlayerVitals vitals = controller.GetComponent<PlayerVitals>();
                if (vitals != null)
                {
                    vitals.ServerReset(PlayerVitals.Max, PlayerVitals.Max);
                }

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
