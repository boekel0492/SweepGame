using System;
using System.Collections.Generic;
using System.IO;
using Sweep.Items;
using Sweep.Networking;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.WorldGen
{
    public enum HarvestKind : byte
    {
        Tree = 0,
        Node = 1
    }

    /// <summary>One felled tree or mined-out rock coming back (Down = false) or going away (Down = true).</summary>
    public struct HarvestChange
    {
        public HarvestKind Kind;
        public int Index;
        public bool Down;
        public bool Animate;
        public float FallYaw;
    }

    /// <summary>
    /// Trees and rocks that can be harvested. The server keeps damage and regrowth timers and decides what is
    /// felled or mined out; every machine (host included) mirrors only the down/up state, sent as small
    /// named messages (only changes, plus the full list for players who join later).
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class WorldHarvest : MonoBehaviour
    {
        [Serializable]
        private sealed class SaveData
        {
            public int seed;
            public int treeCount;
            public int nodeCount;
            public List<int> trees = new List<int>();
            public List<long> treeTimes = new List<long>();
            public List<int> nodes = new List<int>();
            public List<long> nodeTimes = new List<long>();
        }

        private sealed class Falling
        {
            public GameObject Tree;
            public Vector3 Pivot;
            public Vector3 Axis;
            public Quaternion StartRotation;
            public Vector3 StartPosition;
            public float Age;
        }

        private const float RegrowCheckInterval = 5f;

        private SweepWorld world;
        private WorldGatherSettings settings;
        private TreeRenderer trees;
        private Terrain terrain;
        private TreeInstance[] originalTrees;
        private int treePrototypes;
        private ResourceNode[] nodes;
        private bool[] treeDown;
        private bool[] nodeDown;

        // Server only.
        private bool serverReady;
        private readonly Dictionary<int, float> treeDamage = new Dictionary<int, float>();
        private readonly Dictionary<int, float> nodeDamage = new Dictionary<int, float>();
        private readonly Dictionary<int, long> treeReturn = new Dictionary<int, long>();
        private readonly Dictionary<int, long> nodeReturn = new Dictionary<int, long>();
        private readonly List<int> scratch = new List<int>();
        private bool dirty;
        private float nextSave;
        private float nextRegrowCheck;

        private readonly List<Falling> falling = new List<Falling>();
        private readonly Dictionary<int, float> shaking = new Dictionary<int, float>();
        private readonly List<int> shakeDone = new List<int>();

        public static WorldHarvest Instance { get; private set; }

        public WorldGatherSettings Settings => settings;
        public int TreePrototypeCount => treePrototypes;
        public TreeRenderer Trees => trees;
        public int DownTrees => treeReturn.Count;
        public int DownNodes => nodeReturn.Count;

        private string SavePath => Path.Combine(PlayerSaveSystem.WorldFolder, "harvest.json");

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (serverReady && dirty)
            {
                Save();
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnApplicationQuit()
        {
            if (serverReady && dirty)
            {
                Save();
            }
        }

        /// <summary>Called by SweepWorld after every build.</summary>
        public void Init(SweepWorld owner, Terrain worldTerrain, TreeRenderer renderer, int prototypeCount, ResourceNode[] worldNodes)
        {
            if (serverReady && dirty)
            {
                Save();
            }

            ClearFalling();
            world = owner;
            settings = owner.Settings.Gather ?? new WorldGatherSettings();
            terrain = worldTerrain;
            trees = renderer;
            treePrototypes = prototypeCount;
            originalTrees = terrain != null ? terrain.terrainData.treeInstances : new TreeInstance[0];
            nodes = worldNodes ?? new ResourceNode[0];
            treeDown = new bool[originalTrees.Length];
            nodeDown = new bool[nodes.Length];
            treeDamage.Clear();
            nodeDamage.Clear();
            treeReturn.Clear();
            nodeReturn.Clear();
            shaking.Clear();
            serverReady = false;
            dirty = false;
        }

        private void Update()
        {
            UpdateFalling(Time.deltaTime);
            UpdateShake(Time.deltaTime);

            NetworkManager manager = NetworkManager.Singleton;
            if (world == null || !world.Ready || treeDown == null || manager == null || !manager.IsServer)
            {
                return;
            }

            if (!serverReady)
            {
                serverReady = true;
                Load();
                nextSave = Time.unscaledTime + settings.SaveIntervalSeconds;
            }

            if (Time.unscaledTime >= nextRegrowCheck)
            {
                nextRegrowCheck = Time.unscaledTime + RegrowCheckInterval;
                Regrow(manager, treeReturn, HarvestKind.Tree);
                Regrow(manager, nodeReturn, HarvestKind.Node);
            }

            if (dirty && Time.unscaledTime >= nextSave)
            {
                nextSave = Time.unscaledTime + settings.SaveIntervalSeconds;
                Save();
            }
        }

        // ---------------------------------------------------------------- server

        public bool IsTree(int index)
        {
            return trees != null && index >= 0 && index < treeDown.Length && trees.PrototypeOf(index) < treePrototypes;
        }

        public bool IsTreeDown(int index) => treeDown != null && index >= 0 && index < treeDown.Length && treeDown[index];
        public bool IsNodeDown(int index) => nodeDown != null && index >= 0 && index < nodeDown.Length && nodeDown[index];
        public ResourceNode Node(int index) => nodes != null && index >= 0 && index < nodes.Length ? nodes[index] : null;
        public float TreeHealth(int index) => settings.TreeHealth * Mathf.Max(0.3f, trees.ScaleOf(index));

        /// <summary>Server: can a player at eye reach this tree?</summary>
        public bool InReach(int index, Vector3 eye)
        {
            Vector3 root = trees.PositionOf(index);
            float trunk = 0.35f * Mathf.Max(0.5f, trees.ScaleOf(index));
            Vector2 flat = new Vector2(eye.x - root.x, eye.z - root.z);
            return flat.magnitude <= settings.Range + trunk + settings.ServerTolerance && eye.y > root.y - 3f && eye.y < root.y + 12f;
        }

        /// <summary>Server: damage a tree. Returns the wood it gives (before tool yield), felled = it fell.</summary>
        public float ServerHitTree(int index, float damage, Vector3 hitter, out bool felled)
        {
            felled = false;
            if (!serverReady || !IsTree(index) || treeDown[index] || damage <= 0f)
            {
                return 0f;
            }

            float health = TreeHealth(index);
            treeDamage.TryGetValue(index, out float done);
            float applied = Mathf.Min(damage, health - done);
            done += applied;
            float wood = applied * settings.WoodPerDamage;
            if (done >= health - 0.01f)
            {
                felled = true;
                wood += health * settings.WoodPerDamage * settings.FellBonus;
                treeDamage.Remove(index);
                treeReturn[index] = DateTime.UtcNow.AddMinutes(settings.TreeRegrowMinutes).Ticks;
                Vector3 away = trees.PositionOf(index) - hitter;
                float yaw = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg;
                ServerChange(new HarvestChange { Kind = HarvestKind.Tree, Index = index, Down = true, Animate = true, FallYaw = yaw });
            }
            else
            {
                treeDamage[index] = done;
            }

            return wood;
        }

        /// <summary>Server: damage a rock. Stone and ore are what it gives (before tool yield).</summary>
        public void ServerHitNode(int index, float damage, out float stone, out float ore, out bool depleted)
        {
            stone = 0f;
            ore = 0f;
            depleted = false;
            ResourceNode node = Node(index);
            if (!serverReady || node == null || nodeDown[index] || damage <= 0f)
            {
                return;
            }

            float health = node.Kind == NodeKind.Ore ? settings.OreNodeHealth : settings.StoneNodeHealth;
            nodeDamage.TryGetValue(index, out float done);
            float applied = Mathf.Min(damage, health - done);
            done += applied;
            if (node.Kind == NodeKind.Ore)
            {
                ore = applied * settings.OrePerDamage;
                stone = applied * settings.StonePerDamage * settings.StoneFromOre;
            }
            else
            {
                stone = applied * settings.StonePerDamage;
            }

            if (done >= health - 0.01f)
            {
                depleted = true;
                nodeDamage.Remove(index);
                nodeReturn[index] = DateTime.UtcNow.AddMinutes(settings.NodeRespawnMinutes).Ticks;
                ServerChange(new HarvestChange { Kind = HarvestKind.Node, Index = index, Down = true, Animate = true });
            }
            else
            {
                nodeDamage[index] = done;
            }
        }

        /// <summary>Server: everything that is down right now, for a player who just joined.</summary>
        public void ServerSendState(ulong clientId)
        {
            if (treeDown == null)
            {
                return;
            }

            List<HarvestChange> changes = new List<HarvestChange>();
            foreach (int index in treeReturn.Keys)
            {
                changes.Add(new HarvestChange { Kind = HarvestKind.Tree, Index = index, Down = true });
            }

            foreach (int index in nodeReturn.Keys)
            {
                changes.Add(new HarvestChange { Kind = HarvestKind.Node, Index = index, Down = true });
            }

            NetMessages.SendHarvest(clientId, changes);
        }

        /// <summary>Server: puts everything back now (admin command).</summary>
        public void ServerRegrowAll()
        {
            foreach (int index in new List<int>(treeReturn.Keys))
            {
                treeReturn.Remove(index);
                ServerChange(new HarvestChange { Kind = HarvestKind.Tree, Index = index, Down = false });
            }

            foreach (int index in new List<int>(nodeReturn.Keys))
            {
                nodeReturn.Remove(index);
                ServerChange(new HarvestChange { Kind = HarvestKind.Node, Index = index, Down = false });
            }
        }

        private void ServerChange(HarvestChange change)
        {
            dirty = true;
            Apply(change);
            NetMessages.BroadcastHarvest(change);
        }

        private void Regrow(NetworkManager manager, Dictionary<int, long> timers, HarvestKind kind)
        {
            if (timers.Count == 0)
            {
                return;
            }

            long now = DateTime.UtcNow.Ticks;
            scratch.Clear();
            foreach (KeyValuePair<int, long> timer in timers)
            {
                if (timer.Value <= now)
                {
                    scratch.Add(timer.Key);
                }
            }

            float clear = settings.RespawnClearRadius * settings.RespawnClearRadius;
            foreach (int index in scratch)
            {
                Vector3 position = kind == HarvestKind.Tree ? trees.PositionOf(index) : nodes[index].transform.position;
                bool watched = false;
                foreach (NetworkClient client in manager.ConnectedClientsList)
                {
                    if (client.PlayerObject != null && (client.PlayerObject.transform.position - position).sqrMagnitude < clear)
                    {
                        watched = true;
                        break;
                    }
                }

                // Nothing pops back in front of a player: try again later.
                if (!watched)
                {
                    timers.Remove(index);
                    ServerChange(new HarvestChange { Kind = kind, Index = index, Down = false });
                }
            }
        }

        private void Save()
        {
            dirty = false;
            if (world == null || !world.Ready)
            {
                return;
            }

            SaveData save = new SaveData { seed = world.Seed, treeCount = treeDown.Length, nodeCount = nodeDown.Length };
            foreach (KeyValuePair<int, long> pair in treeReturn)
            {
                save.trees.Add(pair.Key);
                save.treeTimes.Add(pair.Value);
            }

            foreach (KeyValuePair<int, long> pair in nodeReturn)
            {
                save.nodes.Add(pair.Key);
                save.nodeTimes.Add(pair.Value);
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
                string temp = SavePath + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(save));
                if (File.Exists(SavePath))
                {
                    File.Delete(SavePath);
                }

                File.Move(temp, SavePath);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Sweep] Kon verzamel-status niet opslaan: " + exception.Message);
            }
        }

        private void Load()
        {
            if (!File.Exists(SavePath))
            {
                return;
            }

            try
            {
                SaveData save = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
                // Same seed but another generator version gives other indices: start fresh then.
                if (save == null || save.seed != world.Seed || save.treeCount != treeDown.Length || save.nodeCount != nodeDown.Length)
                {
                    return;
                }

                for (int i = 0; i < save.trees.Count && i < save.treeTimes.Count; i++)
                {
                    int index = save.trees[i];
                    if (IsTree(index))
                    {
                        treeReturn[index] = save.treeTimes[i];
                        Apply(new HarvestChange { Kind = HarvestKind.Tree, Index = index, Down = true });
                    }
                }

                for (int i = 0; i < save.nodes.Count && i < save.nodeTimes.Count; i++)
                {
                    int index = save.nodes[i];
                    if (Node(index) != null)
                    {
                        nodeReturn[index] = save.nodeTimes[i];
                        Apply(new HarvestChange { Kind = HarvestKind.Node, Index = index, Down = true });
                    }
                }

                Debug.Log("[Sweep] Verzamel-status geladen: " + treeReturn.Count + " gekapte bomen, " + nodeReturn.Count + " lege rotsen.");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Sweep] Kon verzamel-status niet laden: " + exception.Message);
            }
        }

        // ---------------------------------------------------------------- every machine

        /// <summary>Mirror a change from the server (also used by the host itself).</summary>
        public void Apply(HarvestChange change)
        {
            if (treeDown == null)
            {
                return;
            }

            if (change.Kind == HarvestKind.Tree)
            {
                if (change.Index < 0 || change.Index >= treeDown.Length || treeDown[change.Index] == change.Down)
                {
                    return;
                }

                treeDown[change.Index] = change.Down;
                shaking.Remove(change.Index);
                trees.SetHidden(change.Index, change.Down);
                SetTreeCollider(change.Index, !change.Down);
                if (change.Down && change.Animate)
                {
                    StartFall(change.Index, change.FallYaw);
                }
            }
            else
            {
                ResourceNode node = Node(change.Index);
                if (node == null || nodeDown[change.Index] == change.Down)
                {
                    return;
                }

                nodeDown[change.Index] = change.Down;
                if (change.Down && change.Animate)
                {
                    // The rock breaks apart: a heavy burst of chips where it stood.
                    Bounds bounds = node.GetComponentInChildren<Renderer>() != null ? node.GetComponentInChildren<Renderer>().bounds : new Bounds(node.transform.position, Vector3.one);
                    Color color = node.Kind == NodeKind.Ore ? new Color(0.5f, 0.38f, 0.3f) : new Color(0.55f, 0.55f, 0.55f);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 point = bounds.center + Vector3.Scale(UnityEngine.Random.insideUnitSphere, bounds.extents * 0.6f);
                        Sweep.Combat.GatherEffects.Chips(point, Vector3.up, color, 14);
                    }

                    Sweep.Core.SweepSounds.PlayAt(Sweep.Core.SweepSounds.GatherBreak, bounds.center, 1f);
                }

                node.gameObject.SetActive(!change.Down);
            }
        }

        /// <summary>Short lean of a tree that was hit.</summary>
        public void Shake(int index)
        {
            if (trees != null && index >= 0 && treeDown != null && index < treeDown.Length && !treeDown[index])
            {
                shaking[index] = 0f;
            }
        }

        // The terrain keeps the trees only for their colliders: a felled tree is shrunk to nothing there.
        private void SetTreeCollider(int index, bool solid)
        {
            if (terrain == null || index >= originalTrees.Length)
            {
                return;
            }

            TreeInstance instance = originalTrees[index];
            if (!solid)
            {
                instance.widthScale = 0.0001f;
                instance.heightScale = 0.0001f;
            }

            terrain.terrainData.SetTreeInstance(index, instance);
        }

        private void UpdateShake(float deltaTime)
        {
            if (shaking.Count == 0)
            {
                return;
            }

            shakeDone.Clear();
            scratch.Clear();
            scratch.AddRange(shaking.Keys);
            foreach (int index in scratch)
            {
                float age = shaking[index] + deltaTime;
                shaking[index] = age;
                const float duration = 0.45f;
                if (age >= duration)
                {
                    trees.SetTilt(index, Quaternion.identity);
                    shakeDone.Add(index);
                    continue;
                }

                float sway = Mathf.Sin(age * 38f) * (1f - age / duration) * 0.9f;
                trees.SetTilt(index, Quaternion.Euler(sway, 0f, sway * 0.6f));
            }

            foreach (int index in shakeDone)
            {
                shaking.Remove(index);
            }
        }

        private void StartFall(int index, float yaw)
        {
            int prototype = trees.PrototypeOf(index);
            TreePrototype[] prototypes = terrain != null ? terrain.terrainData.treePrototypes : null;
            GameObject prefab = prototypes != null && prototype < prototypes.Length ? prototypes[prototype].prefab : null;
            if (prefab == null)
            {
                return;
            }

            Matrix4x4 matrix = trees.MatrixOf(index);
            Vector3 position = matrix.GetColumn(3);
            GameObject tree = Instantiate(prefab, position, matrix.rotation, transform);
            tree.transform.localScale = matrix.lossyScale;
            foreach (Collider collider in tree.GetComponentsInChildren<Collider>())
            {
                collider.enabled = false;
            }

            Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            falling.Add(new Falling
            {
                Tree = tree,
                Pivot = position,
                Axis = Vector3.Cross(Vector3.up, direction).normalized,
                StartRotation = tree.transform.rotation,
                StartPosition = position,
                Age = 0f
            });
        }

        private void UpdateFalling(float deltaTime)
        {
            for (int i = falling.Count - 1; i >= 0; i--)
            {
                Falling fall = falling[i];
                if (fall.Tree == null)
                {
                    falling.RemoveAt(i);
                    continue;
                }

                fall.Age += deltaTime;
                float duration = Mathf.Max(0.5f, settings != null ? settings.FallSeconds : 3f);
                float t = Mathf.Clamp01(fall.Age / duration);
                // Slow start, gravity-like speed-up, a small bounce when it lands.
                float angle = 88f * t * t;
                if (t >= 1f)
                {
                    float after = fall.Age - duration;
                    angle = 88f - Mathf.Sin(Mathf.Min(after, 0.35f) / 0.35f * Mathf.PI) * 3f;
                }

                Quaternion lean = Quaternion.AngleAxis(angle, fall.Axis);
                fall.Tree.transform.SetPositionAndRotation(fall.Pivot + lean * (fall.StartPosition - fall.Pivot), lean * fall.StartRotation);

                // After it lies still for a moment it sinks into the ground and is gone.
                float sinkStart = duration + 2.5f;
                if (fall.Age > sinkStart)
                {
                    float sink = (fall.Age - sinkStart) * 0.8f;
                    fall.Tree.transform.position += Vector3.down * sink;
                    if (sink > 2.5f)
                    {
                        Destroy(fall.Tree);
                        falling.RemoveAt(i);
                    }
                }
            }
        }

        private void ClearFalling()
        {
            foreach (Falling fall in falling)
            {
                if (fall.Tree != null)
                {
                    Destroy(fall.Tree);
                }
            }

            falling.Clear();
        }
    }
}
