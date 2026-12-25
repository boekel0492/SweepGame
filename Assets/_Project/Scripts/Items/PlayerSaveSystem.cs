using System;
using System.Collections.Generic;
using System.IO;
using Sweep.Combat;
using Sweep.Networking;
using Sweep.Player;
using UnityEngine;

namespace Sweep.Items
{
    [Serializable]
    public sealed class SavedStack
    {
        public int slot;
        public string item;
        public int amount;
        public int data;
        public int fresh;
        public int mods;
    }

    [Serializable]
    public sealed class PlayerSave
    {
        public string name;
        public string saved;
        public bool alive;
        public float x;
        public float y;
        public float z;
        public float yaw;
        public int seed;
        public float health;
        public float energy;
        public float water;
        public int bleeds;
        public float sick;
        public List<SavedStack> items = new List<SavedStack>();
    }

    public static class PlayerSaveSystem
    {
        public static string WorldFolder
        {
            get
            {
                ServerGate gate = ServerGate.Current;
                string world = gate != null ? gate.Config.Data.worldId : "playtest";
                if (string.IsNullOrWhiteSpace(world))
                {
                    world = "playtest";
                }

                foreach (char invalid in Path.GetInvalidFileNameChars())
                {
                    world = world.Replace(invalid, '_');
                }

                return Path.Combine(ServerConfig.Folder, "worlds", world, "players");
            }
        }

        private static string PathFor(PlayerInventory inventory)
        {
            if (!string.IsNullOrEmpty(inventory.SavePath))
            {
                return inventory.SavePath;
            }

            ServerGate gate = ServerGate.Current;
            ServerPlayer player = gate != null ? gate.Get(inventory.OwnerClientId) : null;
            if (player == null)
            {
                return null;
            }

            string id = player.SteamId != 0 ? player.SteamId.ToString() : "lokaal";
            inventory.SavePath = Path.Combine(WorldFolder, id + ".json");
            return inventory.SavePath;
        }

        public static void ServerSave(PlayerInventory inventory)
        {
            if (inventory == null || !inventory.IsServer)
            {
                return;
            }

            string path = PathFor(inventory);
            if (path == null)
            {
                return;
            }

            PlayerHealth health = inventory.GetComponent<PlayerHealth>();
            PlayerVitals vitals = inventory.GetComponent<PlayerVitals>();
            PlayerWeapons weapons = inventory.GetComponent<PlayerWeapons>();
            bool alive = health != null && !health.IsDead;

            PlayerSave save = new PlayerSave
            {
                name = weapons != null ? weapons.DisplayName : "",
                saved = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                alive = alive
            };

            if (alive)
            {
                Vector3 position = inventory.transform.position;
                save.x = position.x;
                save.y = position.y;
                save.z = position.z;
                save.yaw = inventory.transform.eulerAngles.y;
                save.seed = Sweep.WorldGen.SweepWorld.Instance != null ? Sweep.WorldGen.SweepWorld.Instance.Seed : 0;
                save.health = health.Current;
                if (vitals != null)
                {
                    VitalsState state = vitals.State;
                    save.energy = state.Energy;
                    save.water = state.Water;
                    save.bleeds = state.Bleeds;
                    save.sick = state.Sick;
                }

                for (int i = 0; i < inventory.SlotCount; i++)
                {
                    ItemStack stack = inventory.GetSlot(i);
                    ItemDefinition definition = stack.Definition;
                    if (definition == null)
                    {
                        continue;
                    }

                    save.items.Add(new SavedStack { slot = i, item = definition.Key, amount = stack.Amount, data = stack.Data, fresh = stack.Fresh, mods = stack.Mods });
                }
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonUtility.ToJson(save, true));
            }
            catch (Exception exception)
            {
                Debug.LogError("[Sweep] Opslaan van speler mislukt: " + exception.Message);
            }
        }

        public static void ServerLoad(PlayerInventory inventory)
        {
            string path = PathFor(inventory);
            if (path == null || !File.Exists(path))
            {
                return;
            }

            PlayerSave save;
            try
            {
                save = JsonUtility.FromJson<PlayerSave>(File.ReadAllText(path));
            }
            catch (Exception exception)
            {
                Debug.LogError("[Sweep] Laden van speler mislukt: " + exception.Message);
                return;
            }

            if (save == null || !save.alive)
            {
                return;
            }

            foreach (SavedStack saved in save.items)
            {
                ItemDefinition definition = ItemDatabase.Find(saved.item);
                if (definition == null || saved.slot < 0 || saved.slot >= inventory.SlotCount)
                {
                    continue;
                }

                inventory.SetSlot(saved.slot, new ItemStack
                {
                    Id = definition.Id,
                    Amount = (ushort)Mathf.Clamp(saved.amount, 1, Mathf.Max(1, definition.MaxStack)),
                    Data = (ushort)Mathf.Clamp(saved.data, 0, ushort.MaxValue),
                    Fresh = (ushort)Mathf.Clamp(saved.fresh, 0, ItemStack.FullFresh),
                    Mods = (ushort)Mathf.Clamp(saved.mods, 0, ushort.MaxValue)
                });
            }

            PlayerVitals vitals = inventory.GetComponent<PlayerVitals>();
            if (vitals != null)
            {
                vitals.ServerLoad(save.energy, save.water, save.bleeds, save.sick);
            }

            PlayerHealth health = inventory.GetComponent<PlayerHealth>();
            if (health != null)
            {
                health.ServerLoadHealth(save.health);
            }

            PlayerController controller = inventory.Controller;
            int seed = Sweep.WorldGen.SweepWorld.Instance != null ? Sweep.WorldGen.SweepWorld.Instance.Seed : 0;
            if (controller != null && save.seed == seed)
            {
                // The terrain can change between versions with the same seed: never put a player back under the ground.
                float y = save.y;
                // (A real basement under a POI is the exception: there the player simply stays where they were.)
                if (Sweep.WorldGen.SweepWorld.Instance != null && !Sweep.WorldGen.SweepWorld.Instance.InBasement(save.x, save.y, save.z))
                {
                    y = Mathf.Max(y, Sweep.WorldGen.SweepWorld.Instance.HeightAt(save.x, save.z) + 0.3f);
                }

                controller.ServerTeleport(new Vector3(save.x, y, save.z));
            }
        }

        public static void ServerSaveAll()
        {
            foreach (PlayerHealth health in PlayerHealth.All)
            {
                PlayerInventory inventory = health != null ? health.GetComponent<PlayerInventory>() : null;
                if (inventory != null && inventory.IsServer)
                {
                    ServerSave(inventory);
                }
            }
        }
    }
}
