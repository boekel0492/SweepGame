using System;
using System.Collections.Generic;
using System.IO;
using Sweep.Items;
using Sweep.WorldGen;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Building
{
    /// <summary>One placed building piece. The server owns the list; clients mirror it.</summary>
    public struct BuildingRecord
    {
        public uint Id;
        public ushort Piece;
        public BuildTier Tier;
        public Vector3 Position;
        public float Yaw;
        public float Health;
        public uint Parent;
        public byte State;   // bit 0: door open, bit 1: locked
        public ulong Owner;
        public long Placed;  // UTC ticks

        public bool DoorOpen => (State & 1) != 0;
        public bool Locked => (State & 2) != 0;
    }

    /// <summary>Put on every spawned piece so raycasts can find which record they hit.</summary>
    public sealed class BuildingPieceView : MonoBehaviour
    {
        public uint Id;
    }

    /// <summary>
    /// All placed building pieces. Server authoritative: players ask (PlayerBuilding RPCs), the server checks and
    /// changes the list, then sends only the change to every client ("sweep.build"); joining players get the full
    /// list once. Pieces are plain GameObjects (no NetworkObject per piece) and are saved to buildings.json.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class BuildingManager : MonoBehaviour
    {
        public const string MessageName = "sweep.build";
        private const byte OpAdd = 0;
        private const byte OpRemove = 1;
        private const byte OpUpdate = 2;
        private const float QueryCell = 8f;

        [Serializable]
        private sealed class SaveData
        {
            public int seed;
            public uint nextId;
            public List<SavedPiece> pieces = new List<SavedPiece>();
        }

        [Serializable]
        private struct SavedPiece
        {
            public uint id;
            public string piece;
            public int tier;
            public float x, y, z, yaw, health;
            public uint parent;
            public int state;
            public ulong owner;
            public long placed;
            public List<SavedStack> items;   // deployables: container contents
            public List<ulong> authorized;   // territory core
        }

        private sealed class PendingLogic
        {
            public List<ItemStack> Items;
            public List<ulong> Authorized;
        }

        private readonly Dictionary<uint, BuildingRecord> records = new Dictionary<uint, BuildingRecord>();
        private readonly Dictionary<uint, GameObject> views = new Dictionary<uint, GameObject>();
        private readonly Dictionary<long, List<uint>> grid = new Dictionary<long, List<uint>>();
        private readonly Dictionary<string, uint> slots = new Dictionary<string, uint>();
        private readonly Dictionary<uint, float> lastDamage = new Dictionary<uint, float>();
        private readonly List<uint> queryScratch = new List<uint>();
        private readonly List<BuildCandidate> candidateScratch = new List<BuildCandidate>();
        private readonly List<Vector2> polygonA = new List<Vector2>();
        private readonly List<Vector2> polygonB = new List<Vector2>();
        private readonly Dictionary<uint, BuildingLogic> logics = new Dictionary<uint, BuildingLogic>();
        private readonly HashSet<uint> needLogic = new HashSet<uint>();
        private readonly Dictionary<uint, PendingLogic> pendingLogic = new Dictionary<uint, PendingLogic>();
        private BuildingUpkeep upkeep;

        // Grass under pieces on the ground: terrain detail cleared locally, originals kept to put back.
        private sealed class GrassPatch
        {
            public int X;
            public int Y;
            public int[][,] Layers;
        }

        private readonly Dictionary<uint, GrassPatch> grassPatches = new Dictionary<uint, GrassPatch>();
        private readonly HashSet<uint> grassPending = new HashSet<uint>();

        private SweepWorld world;
        private int worldSeed;
        private Transform root;
        private uint nextId = 1;
        private bool serverReady;
        private bool dirty;
        private float nextSave;

        public static BuildingManager Instance { get; private set; }
        public int Count => records.Count;
        public event Action<uint> Changed;

        private static string SavePath => Path.Combine(PlayerSaveSystem.WorldFolder, "buildings.json");

        private void Awake()
        {
            Instance = this;
            upkeep = new BuildingUpkeep(this);
        }

        public void MarkDirty() => dirty = true;

        /// <summary>Server: a logic object is going away while its piece stays (shutdown); keep what it held for saving and respawning.</summary>
        public void StashLogic(uint id, List<ItemStack> items, List<ulong> authorized)
        {
            if (id == 0 || !records.ContainsKey(id))
            {
                return;
            }

            logics.Remove(id);
            pendingLogic[id] = new PendingLogic { Items = items, Authorized = authorized };
            needLogic.Add(id);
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

        /// <summary>The manager, created on first use (clients can get the building list before the world exists).</summary>
        public static BuildingManager Ensure()
        {
            if (Instance == null)
            {
                Instance = new GameObject("Buildings").AddComponent<BuildingManager>();
            }

            return Instance;
        }

        /// <summary>Called when the world is (re)built. Pieces stay unless the island changed.</summary>
        public void Init(SweepWorld owner)
        {
            if (root == null)
            {
                root = new GameObject("Pieces").transform;
                root.SetParent(transform, false);
            }

            bool sameWorld = world == null || (owner != null && owner.Seed == worldSeed);
            if (!sameWorld)
            {
                if (serverReady && dirty)
                {
                    Save();
                }

                ClearAll();
                serverReady = false;
            }

            world = owner;
            worldSeed = owner != null ? owner.Seed : 0;
        }

        private void ClearAll()
        {
            foreach (GameObject view in views.Values)
            {
                if (view != null)
                {
                    Destroy(view);
                }
            }

            foreach (BuildingLogic logic in logics.Values)
            {
                if (logic != null && logic.IsSpawned && logic.IsServer)
                {
                    logic.NetworkObject.Despawn(true);
                }
            }

            logics.Clear();
            needLogic.Clear();
            grassPatches.Clear();
            grassPending.Clear();
            pendingLogic.Clear();
            records.Clear();
            views.Clear();
            grid.Clear();
            slots.Clear();
            lastDamage.Clear();
            nextId = 1;
            dirty = false;
        }

        private void Update()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (world != null && world.Ready && grassPending.Count > 0)
            {
                foreach (uint id in grassPending)
                {
                    ClearGrass(id);
                }

                grassPending.Clear();
            }

            if (world == null || !world.Ready || manager == null || !manager.IsServer)
            {
                return;
            }

            if (!serverReady)
            {
                serverReady = true;
                Load();
                nextSave = Time.unscaledTime + BuildingDatabase.RulesOrDefault.SaveIntervalSeconds;
            }

            if (needLogic.Count > 0)
            {
                SpawnLogics();
            }

            upkeep.Tick();

            if (dirty && Time.unscaledTime >= nextSave)
            {
                nextSave = Time.unscaledTime + BuildingDatabase.RulesOrDefault.SaveIntervalSeconds;
                Save();
            }
        }

        // ---------------------------------------------------------------- queries (client and server)

        public bool TryGet(uint id, out BuildingRecord record) => records.TryGetValue(id, out record);

        public IEnumerable<BuildingRecord> All => records.Values;

        /// <summary>Ids of pieces whose pivot is within radius of the point.</summary>
        public List<uint> Query(Vector3 point, float radius, List<uint> output)
        {
            output.Clear();
            int minX = Mathf.FloorToInt((point.x - radius) / QueryCell);
            int maxX = Mathf.FloorToInt((point.x + radius) / QueryCell);
            int minZ = Mathf.FloorToInt((point.z - radius) / QueryCell);
            int maxZ = Mathf.FloorToInt((point.z + radius) / QueryCell);
            float sqr = radius * radius;
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (!grid.TryGetValue(Key(x, z), out List<uint> ids))
                    {
                        continue;
                    }

                    foreach (uint id in ids)
                    {
                        if ((records[id].Position - point).sqrMagnitude <= sqr)
                        {
                            output.Add(id);
                        }
                    }
                }
            }

            return output;
        }

        /// <summary>Ids of pieces whose pivot is within radius of the point, measured horizontally (territory).</summary>
        public List<uint> QueryColumn(Vector3 point, float radius, List<uint> output)
        {
            output.Clear();
            int minX = Mathf.FloorToInt((point.x - radius) / QueryCell);
            int maxX = Mathf.FloorToInt((point.x + radius) / QueryCell);
            int minZ = Mathf.FloorToInt((point.z - radius) / QueryCell);
            int maxZ = Mathf.FloorToInt((point.z + radius) / QueryCell);
            float sqr = radius * radius;
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (!grid.TryGetValue(Key(x, z), out List<uint> found))
                    {
                        continue;
                    }

                    foreach (uint id in found)
                    {
                        Vector3 offset = records[id].Position - point;
                        if (offset.x * offset.x + offset.z * offset.z <= sqr)
                        {
                            output.Add(id);
                        }
                    }
                }
            }

            return output;
        }

        /// <summary>
        /// May this player use a locked door/box/core? Unlocked: everyone. Locked: whoever is authorised on the
        /// territory there, or the owner when the piece stands outside any territory.
        /// </summary>
        public static bool HasAccess(BuildingRecord record, ulong key)
        {
            if (!record.Locked)
            {
                return true;
            }

            Territory.IClaim claim = Territory.ClaimAt(record.Position);
            return claim != null ? claim.IsAuthorized(key) : record.Owner == key;
        }

        /// <summary>Is there a workbench within BuildingRules.WorkbenchRange of this point?</summary>
        public bool WorkbenchNear(Vector3 point)
        {
            BuildingRules rules = BuildingDatabase.RulesOrDefault;
            foreach (uint id in QueryColumn(point, rules.WorkbenchRange, queryScratch))
            {
                BuildingPieceDefinition piece = BuildingDatabase.Get(records[id].Piece);
                if (piece != null && piece.Key == rules.WorkbenchKey)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The newest sleeping bag this player placed, or false.</summary>
        public bool FindSleepingBag(ulong owner, out BuildingRecord bag)
        {
            bag = default;
            bool found = false;
            string key = BuildingDatabase.RulesOrDefault.SleepingBagKey;
            foreach (BuildingRecord record in records.Values)
            {
                BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
                if (piece != null && piece.Key == key && record.Owner == owner && owner != 0 && (!found || record.Placed > bag.Placed))
                {
                    bag = record;
                    found = true;
                }
            }

            return found;
        }

        public GameObject ViewFor(uint id) => views.TryGetValue(id, out GameObject view) ? view : null;

        public static uint IdOf(Collider collider)
        {
            BuildingPieceView view = collider != null ? collider.GetComponentInParent<BuildingPieceView>() : null;
            return view != null ? view.Id : 0;
        }

        /// <summary>Distance from a point to a piece's collider bounds (its pivot when it has no view).</summary>
        public float Distance(uint id, Vector3 point)
        {
            if (views.TryGetValue(id, out GameObject view) && view != null)
            {
                Collider[] colliders = view.GetComponentsInChildren<Collider>();
                if (colliders.Length > 0)
                {
                    float best = float.MaxValue;
                    foreach (Collider collider in colliders)
                    {
                        best = Mathf.Min(best, Vector3.Distance(point, collider.bounds.ClosestPoint(point)));
                    }

                    return best;
                }
            }

            return records.TryGetValue(id, out BuildingRecord record) ? Vector3.Distance(point, record.Position) : float.MaxValue;
        }

        public bool SlotTaken(BuildingPieceDefinition piece, Vector3 position, float yaw) => slots.ContainsKey(SlotKey(piece, position, yaw));

        /// <summary>Why this pose can't be built (Dutch source text for Loc), or null when it can.</summary>
        public string Check(BuildingPieceDefinition piece, BuildCandidate pose, uint parentId, ulong steamId)
        {
            BuildingRules rules = BuildingDatabase.RulesOrDefault;
            if (piece == null)
            {
                return "Onbekend bouwdeel.";
            }

            if (parentId == 0 && piece.Kind != BuildKind.Foundation && !(piece.IsDeployable && piece.AllowGround))
            {
                return piece.IsDeployable ? "Zet dit op een fundering of vloer." : "Moet vastzitten aan een ander bouwdeel.";
            }

            if (piece.NeedsWorkbench && !WorkbenchNear(pose.Position))
            {
                return "Je hebt een werkbank in de buurt nodig.";
            }

            if (piece.IsDeployable)
            {
                string deploy = CheckDeployable(piece, pose, parentId);
                if (deploy != null)
                {
                    return deploy;
                }
            }

            if (slots.ContainsKey(SlotKey(piece, pose.Position, pose.Yaw)))
            {
                return "Hier staat al iets.";
            }

            if (piece.IsCell)
            {
                BuildingSnap.WorldPolygon(piece.Shape, pose.Position, pose.Yaw, 0.94f, polygonA);
                foreach (uint id in Query(pose.Position, 5f, queryScratch))
                {
                    BuildingRecord other = records[id];
                    BuildingPieceDefinition otherPiece = BuildingDatabase.Get(other.Piece);
                    if (otherPiece == null || !otherPiece.IsCell || Mathf.Abs(other.Position.y - pose.Position.y) > 0.6f)
                    {
                        continue;
                    }

                    BuildingSnap.WorldPolygon(otherPiece.Shape, other.Position, other.Yaw, 0.94f, polygonB);
                    if (BuildingSnap.Overlap(polygonA, polygonB))
                    {
                        return "Hier staat al iets.";
                    }
                }
            }

            if (piece.Kind == BuildKind.Foundation)
            {
                string ground = CheckGround(piece, pose, rules);
                if (ground != null)
                {
                    return ground;
                }
            }

            if (piece.Kind == BuildKind.Wall || piece.Kind == BuildKind.Door || piece.Kind == BuildKind.Stairs)
            {
                // Don't build a wall through someone standing there.
                Vector3 center = pose.Position + BuildingSnap.Rotation(pose.Yaw) * piece.BoundsCenter;
                Collider[] hits = Physics.OverlapBox(center, piece.BoundsSize * 0.45f, BuildingSnap.Rotation(pose.Yaw), ~0, QueryTriggerInteraction.Ignore);
                foreach (Collider hit in hits)
                {
                    if (hit is CharacterController)
                    {
                        return "Er staat iemand in de weg.";
                    }
                }
            }

            if (!Territory.CanBuild(pose.Position, steamId, out string territoryReason))
            {
                return territoryReason;
            }

            return null;
        }

        private string CheckDeployable(BuildingPieceDefinition piece, BuildCandidate pose, uint parentId)
        {
            Quaternion rotation = BuildingSnap.Rotation(pose.Yaw);
            Vector3 center = pose.Position + rotation * piece.BoundsCenter + Vector3.up * 0.03f;
            Vector3 half = piece.BoundsSize * 0.46f;
            views.TryGetValue(parentId, out GameObject parentView);
            Collider[] hits = Physics.OverlapBox(center, half, rotation, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in hits)
            {
                if (hit is TerrainCollider || (parentView != null && hit.transform.IsChildOf(parentView.transform)))
                {
                    continue;
                }

                return hit is CharacterController ? "Er staat iemand in de weg." : "Hier staat al iets.";
            }

            if (parentId == 0 && world != null && world.Data != null && WorldWater.InWater(world.Data, pose.Position.x, pose.Position.z, 0.2f))
            {
                return "Kan niet in het water bouwen.";
            }

            if (piece.Logic == DeployLogic.TerritoryCore)
            {
                float radius = BuildingDatabase.RulesOrDefault.TerritoryRadius;
                foreach (Territory.IClaim claim in Territory.Claims)
                {
                    Vector3 offset = claim.Center - pose.Position;
                    offset.y = 0f;
                    if (offset.magnitude < claim.Radius + radius)
                    {
                        return "Te dicht bij een ander territorium.";
                    }
                }
            }

            return null;
        }

        /// <summary>Pose of a deployable on top of a foundation/floor (parentId) or on the ground (0), or false.</summary>
        public bool DeployPose(BuildingPieceDefinition piece, uint parentId, Vector3 point, float yaw, out BuildCandidate pose)
        {
            pose = new BuildCandidate { Position = point, Yaw = yaw, Anchor = point, Socket = -1 };
            if (parentId == 0)
            {
                if (!piece.AllowGround || world == null || !world.Ready)
                {
                    return false;
                }

                pose.Position.y = world.HeightAt(point.x, point.z);
                pose.Anchor = pose.Position;
                return true;
            }

            if (!records.TryGetValue(parentId, out BuildingRecord parent))
            {
                return false;
            }

            BuildingPieceDefinition parentPiece = BuildingDatabase.Get(parent.Piece);
            if (parentPiece == null || (parentPiece.Kind != BuildKind.Foundation && parentPiece.Kind != BuildKind.Floor))
            {
                return false;
            }

            pose.Position.y = parent.Position.y;
            pose.Anchor = pose.Position;
            return StandsOn(parent, parentPiece, pose.Position);
        }

        private bool StandsOn(BuildingRecord cell, BuildingPieceDefinition cellPiece, Vector3 position)
        {
            if (Mathf.Abs(position.y - cell.Position.y) > 0.05f)
            {
                return false;
            }

            BuildingSnap.WorldPolygon(cellPiece.Shape, cell.Position, cell.Yaw, 1f, polygonB);
            polygonA.Clear();
            polygonA.Add(new Vector2(position.x - 0.01f, position.z - 0.01f));
            polygonA.Add(new Vector2(position.x + 0.01f, position.z - 0.01f));
            polygonA.Add(new Vector2(position.x + 0.01f, position.z + 0.01f));
            polygonA.Add(new Vector2(position.x - 0.01f, position.z + 0.01f));
            return BuildingSnap.Overlap(polygonA, polygonB);
        }

        private string CheckGround(BuildingPieceDefinition piece, BuildCandidate pose, BuildingRules rules)
        {
            WorldData data = world != null ? world.Data : null;
            if (data == null)
            {
                return "De wereld is nog niet klaar.";
            }

            BuildingSnap.WorldPolygon(piece.Shape, pose.Position, pose.Yaw, 1f, polygonA);
            float highest = float.MinValue;
            float lowest = float.MaxValue;
            polygonA.Add(new Vector2(pose.Position.x, pose.Position.z));
            foreach (Vector2 corner in polygonA)
            {
                if (WorldWater.InWater(data, corner.x, corner.y, 0.2f))
                {
                    return "Kan niet in het water bouwen.";
                }

                float height = world.HeightAt(corner.x, corner.y);
                highest = Mathf.Max(highest, height);
                lowest = Mathf.Min(lowest, height);
            }

            if (highest > pose.Position.y + 0.6f)
            {
                return "Te diep in de grond.";
            }

            if (lowest < pose.Position.y - rules.FoundationMaxGap)
            {
                return "Te steil of te hoog boven de grond.";
            }

            // Trees and rocks in the way.
            WorldHarvest harvest = WorldHarvest.Instance;
            if (harvest != null && harvest.Trees != null && harvest.Trees.FindNearest(pose.Position, piece.Shape == BuildShape.Square ? 2.1f : 1.6f, harvest.TreePrototypeCount) >= 0)
            {
                return "Er staat een boom in de weg.";
            }

            Vector3 center = pose.Position + Vector3.down * 0.4f;
            Collider[] hits = Physics.OverlapBox(center, new Vector3(1.35f, 0.35f, 1.35f), BuildingSnap.Rotation(pose.Yaw), ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in hits)
            {
                if (hit is TerrainCollider || hit.GetComponentInParent<BuildingPieceView>() != null || hit is CharacterController)
                {
                    continue;
                }

                return "Er ligt iets in de weg.";
            }

            return null;
        }

        /// <summary>Free foundation pose on the ground: lifted just above the highest corner.</summary>
        public BuildCandidate GroundPose(BuildingPieceDefinition piece, Vector3 aim, float yaw)
        {
            BuildCandidate pose = BuildingSnap.FreeFoundation(aim, yaw);
            if (world == null || !world.Ready)
            {
                return pose;
            }

            BuildingSnap.WorldPolygon(piece.Shape, pose.Position, pose.Yaw, 1f, polygonB);
            float highest = world.HeightAt(aim.x, aim.z);
            foreach (Vector2 corner in polygonB)
            {
                highest = Mathf.Max(highest, world.HeightAt(corner.x, corner.y));
            }

            pose.Position.y = highest + BuildingDatabase.RulesOrDefault.FoundationMinLift;
            pose.Anchor = pose.Position;
            return pose;
        }

        /// <summary>Pose for a socket of a parent (same rules the client used), or false.</summary>
        public bool SocketPose(uint parentId, BuildingPieceDefinition piece, int socket, int variant, out BuildCandidate pose)
        {
            pose = default;
            if (!records.TryGetValue(parentId, out BuildingRecord parent))
            {
                return false;
            }

            BuildingSnap.Enumerate(BuildingDatabase.Get(parent.Piece), parent.Position, parent.Yaw, piece, variant, candidateScratch);
            foreach (BuildCandidate candidate in candidateScratch)
            {
                if (candidate.Socket == socket)
                {
                    pose = candidate;
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- server changes

        public uint ServerPlace(BuildingPieceDefinition piece, BuildCandidate pose, uint parentId, ulong owner)
        {
            BuildingRecord record = new BuildingRecord
            {
                Id = nextId++,
                Piece = piece.Id,
                Tier = piece.Upgradeable ? BuildTier.Twig : piece.FixedTier,
                Position = pose.Position,
                Yaw = pose.Yaw,
                Parent = parentId,
                Owner = owner,
                Placed = DateTime.UtcNow.Ticks
            };
            record.Health = BuildingDatabase.MaxHealth(piece, record.Tier);
            Apply(record);
            Broadcast(OpAdd, record);
            dirty = true;
            return record.Id;
        }

        public void ServerSetTier(uint id, BuildTier tier)
        {
            if (!records.TryGetValue(id, out BuildingRecord record))
            {
                return;
            }

            BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
            record.Tier = tier;
            record.Health = BuildingDatabase.MaxHealth(piece, tier);
            Apply(record);
            Broadcast(OpUpdate, record);
            dirty = true;
        }

        public void ServerSetHealth(uint id, float health)
        {
            if (!records.TryGetValue(id, out BuildingRecord record))
            {
                return;
            }

            BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
            float max = BuildingDatabase.MaxHealth(piece, record.Tier);
            if (health < record.Health)
            {
                lastDamage[id] = Time.time;
            }

            record.Health = Mathf.Clamp(health, 0f, max);
            if (record.Health <= 0f)
            {
                ServerRemove(id);
                return;
            }

            records[id] = record;
            Broadcast(OpUpdate, record);
            dirty = true;
        }

        /// <summary>Server: upkeep decay. Like damage, but it doesn't block repairs.</summary>
        public void ServerDecay(uint id, float amount)
        {
            if (!records.TryGetValue(id, out BuildingRecord record) || amount <= 0f)
            {
                return;
            }

            record.Health -= amount;
            if (record.Health <= 0f)
            {
                ServerRemove(id);
                return;
            }

            records[id] = record;
            Broadcast(OpUpdate, record);
            dirty = true;
        }

        public float SecondsSinceDamage(uint id) => lastDamage.TryGetValue(id, out float time) ? Time.time - time : float.MaxValue;

        public void ServerSetState(uint id, byte state)
        {
            if (!records.TryGetValue(id, out BuildingRecord record) || record.State == state)
            {
                return;
            }

            record.State = state;
            Apply(record);
            Broadcast(OpUpdate, record);
            dirty = true;
        }

        /// <summary>Removes a piece and everything that loses its support because of it.</summary>
        public void ServerRemove(uint id)
        {
            if (!records.TryGetValue(id, out BuildingRecord removed))
            {
                return;
            }

            Vector3 around = removed.Position;
            RemoveOne(id);
            RemoveUnsupported(around);
            dirty = true;
        }

        private void RemoveOne(uint id)
        {
            if (!records.TryGetValue(id, out BuildingRecord record))
            {
                return;
            }

            Unindex(record);
            records.Remove(id);
            RestoreGrass(id, record.Position);
            lastDamage.Remove(id);
            needLogic.Remove(id);
            pendingLogic.Remove(id);
            if (logics.TryGetValue(id, out BuildingLogic logic))
            {
                logics.Remove(id);
                DropAndDespawn(logic, record.Position);
            }
            if (views.TryGetValue(id, out GameObject view))
            {
                if (view != null)
                {
                    Destroy(view);
                }

                views.Remove(id);
            }

            Broadcast(OpRemove, record);
            Changed?.Invoke(id);
        }

        // A piece stands when it is a foundation or another standing piece could carry it (same socket rules
        // as placing). Everything near the removed piece that no longer stands falls away.
        private void RemoveUnsupported(Vector3 around)
        {
            List<uint> nearby = new List<uint>(Query(around, 40f, queryScratch));
            HashSet<uint> standing = new HashSet<uint>();
            foreach (uint id in nearby)
            {
                BuildingPieceDefinition piece = BuildingDatabase.Get(records[id].Piece);
                if (piece != null && (piece.Kind == BuildKind.Foundation || (piece.IsDeployable && records[id].Parent == 0)))
                {
                    standing.Add(id);
                }
            }

            // Pieces outside the checked area count as standing.
            bool changed = true;
            List<uint> carriers = new List<uint>();
            while (changed)
            {
                changed = false;
                foreach (uint id in nearby)
                {
                    if (standing.Contains(id))
                    {
                        continue;
                    }

                    BuildingRecord record = records[id];
                    BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
                    Query(record.Position, 6f, carriers);
                    foreach (uint carrierId in carriers)
                    {
                        if (carrierId == id)
                        {
                            continue;
                        }

                        bool carrierStands = standing.Contains(carrierId) || (records[carrierId].Position - around).sqrMagnitude > 40f * 40f;
                        if (carrierStands && Carries(records[carrierId], record, piece))
                        {
                            standing.Add(id);
                            changed = true;
                            break;
                        }
                    }
                }
            }

            foreach (uint id in nearby)
            {
                if (!standing.Contains(id) && records.ContainsKey(id))
                {
                    RemoveOne(id);
                }
            }
        }

        private bool Carries(BuildingRecord carrier, BuildingRecord record, BuildingPieceDefinition piece)
        {
            BuildingPieceDefinition carrierPiece = BuildingDatabase.Get(carrier.Piece);
            if (piece.IsDeployable)
            {
                return carrierPiece != null && (carrierPiece.Kind == BuildKind.Foundation || carrierPiece.Kind == BuildKind.Floor) && StandsOn(carrier, carrierPiece, record.Position);
            }

            int variants = BuildingSnap.VariantCount(piece);
            for (int variant = 0; variant < variants; variant++)
            {
                BuildingSnap.Enumerate(carrierPiece, carrier.Position, carrier.Yaw, piece, variant, candidateScratch);
                foreach (BuildCandidate candidate in candidateScratch)
                {
                    if ((candidate.Position - record.Position).sqrMagnitude < 0.01f && Mathf.Abs(Mathf.DeltaAngle(candidate.Yaw, record.Yaw)) < 2f)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- local state and visuals

        private void Apply(BuildingRecord record)
        {
            bool existed = records.TryGetValue(record.Id, out BuildingRecord old);
            if (existed)
            {
                Unindex(old);
            }

            records[record.Id] = record;
            Index(record);
            if (record.Id >= nextId)
            {
                nextId = record.Id + 1;
            }

            bool rebuild = !existed || old.Tier != record.Tier || !views.ContainsKey(record.Id);
            if (rebuild)
            {
                if (views.TryGetValue(record.Id, out GameObject previous) && previous != null)
                {
                    Destroy(previous);
                }

                views[record.Id] = Spawn(record);
            }

            ApplyState(record);
            if (!existed && OnGround(record))
            {
                grassPending.Add(record.Id);
            }

            if (!existed && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                BuildingPieceDefinition placed = BuildingDatabase.Get(record.Piece);
                if (placed != null && placed.Logic != DeployLogic.None)
                {
                    needLogic.Add(record.Id);
                }
            }

            Changed?.Invoke(record.Id);
        }

        // ---------------------------------------------------------------- deployable logic objects (server)

        private void SpawnLogics()
        {
            BuildingDatabase database = BuildingDatabase.Instance;
            if (database == null || database.LogicPrefab == null)
            {
                needLogic.Clear();
                Debug.LogWarning("[Sweep] BuildingDatabase heeft geen LogicPrefab: bouw de bouwdelen opnieuw (Sweep > Build Building Pieces).");
                return;
            }

            foreach (uint id in needLogic)
            {
                if (logics.ContainsKey(id) || !records.TryGetValue(id, out BuildingRecord record))
                {
                    continue;
                }

                BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
                if (piece == null)
                {
                    continue;
                }

                pendingLogic.TryGetValue(id, out PendingLogic pending);
                List<ulong> authorized = pending != null && pending.Authorized != null ? pending.Authorized : new List<ulong>();
                if (pending == null && piece.Logic == DeployLogic.TerritoryCore && record.Owner != 0)
                {
                    authorized.Add(record.Owner); // whoever places a core is authorised on it
                }

                GameObject instance = Instantiate(database.LogicPrefab, record.Position, BuildingSnap.Rotation(record.Yaw));
                instance.name = "Logic_" + piece.Key + "_" + id;
                BuildingLogic logic = instance.GetComponent<BuildingLogic>();
                logic.ServerSetup(record, piece, authorized, pending != null ? pending.Items : null);
                instance.GetComponent<NetworkObject>().Spawn(true);
                logics[id] = logic;
                pendingLogic.Remove(id);
                dirty = true;
            }

            needLogic.Clear();
        }

        private static void DropAndDespawn(BuildingLogic logic, Vector3 position)
        {
            if (logic == null || !logic.IsSpawned)
            {
                return;
            }

            ItemContainer container = logic.Container;
            if (container != null && Sweep.Combat.WorldLoot.Instance != null)
            {
                for (int i = 0; i < container.SlotCount; i++)
                {
                    ItemStack stack = container.GetSlot(i);
                    if (!stack.IsEmpty)
                    {
                        Vector2 spread = UnityEngine.Random.insideUnitCircle * 0.6f;
                        Sweep.Combat.WorldLoot.Instance.SpawnDropped(stack, position + new Vector3(spread.x, 0.6f, spread.y), Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
                    }
                }
            }

            logic.NetworkObject.Despawn(true);
        }

        public BuildingLogic LogicFor(uint id) => logics.TryGetValue(id, out BuildingLogic logic) ? logic : BuildingLogic.ForRecord(id);

        private GameObject Spawn(BuildingRecord record)
        {
            if (root == null)
            {
                root = new GameObject("Pieces").transform;
                root.SetParent(transform, false);
            }

            BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
            GameObject prefab = piece != null ? piece.PrefabFor(record.Tier) : null;
            GameObject view = prefab != null ? Instantiate(prefab, record.Position, BuildingSnap.Rotation(record.Yaw), root) : new GameObject("Missing piece");
            view.name = (piece != null ? piece.Key : "piece") + "_" + record.Id;
            view.AddComponent<BuildingPieceView>().Id = record.Id;
            return view;
        }

        private void ApplyState(BuildingRecord record)
        {
            if (!views.TryGetValue(record.Id, out GameObject view) || view == null)
            {
                return;
            }

            DoorLeaf[] leaves = view.GetComponentsInChildren<DoorLeaf>();
            foreach (DoorLeaf leaf in leaves)
            {
                leaf.SetOpen(record.DoorOpen);
            }
        }

        private void Index(BuildingRecord record)
        {
            long key = Key(Mathf.FloorToInt(record.Position.x / QueryCell), Mathf.FloorToInt(record.Position.z / QueryCell));
            if (!grid.TryGetValue(key, out List<uint> ids))
            {
                ids = new List<uint>();
                grid[key] = ids;
            }

            ids.Add(record.Id);
            BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
            if (piece != null)
            {
                slots[SlotKey(piece, record.Position, record.Yaw)] = record.Id;
            }
        }

        private void Unindex(BuildingRecord record)
        {
            long key = Key(Mathf.FloorToInt(record.Position.x / QueryCell), Mathf.FloorToInt(record.Position.z / QueryCell));
            if (grid.TryGetValue(key, out List<uint> ids))
            {
                ids.Remove(record.Id);
            }

            BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
            if (piece != null)
            {
                string slot = SlotKey(piece, record.Position, record.Yaw);
                if (slots.TryGetValue(slot, out uint owner) && owner == record.Id)
                {
                    slots.Remove(slot);
                }
            }
        }

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        // One piece per slot: cells by position, walls by edge (either facing), doors by opening.
        private static string SlotKey(BuildingPieceDefinition piece, Vector3 position, float yaw)
        {
            string kind;
            float yawBucket = 0f;
            switch (piece.Kind)
            {
                case BuildKind.Foundation:
                case BuildKind.Floor:
                case BuildKind.Roof:
                case BuildKind.Ramp:
                    kind = "cell";
                    break;
                case BuildKind.Wall:
                    kind = "edge";
                    yawBucket = Mathf.Repeat(Mathf.Round(yaw / 5f) * 5f, 180f);
                    break;
                default:
                    kind = piece.Kind.ToString();
                    break;
            }

            return kind + ":" + Mathf.RoundToInt(position.x * 10f) + ":" + Mathf.RoundToInt(position.y * 10f) + ":" + Mathf.RoundToInt(position.z * 10f) + ":" + yawBucket;
        }

        // ---------------------------------------------------------------- network

        private void Broadcast(byte op, BuildingRecord record)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
            {
                return;
            }

            foreach (ulong clientId in manager.ConnectedClientsIds)
            {
                if (clientId == manager.LocalClientId)
                {
                    continue;
                }

                using (FastBufferWriter writer = new FastBufferWriter(64, Allocator.Temp))
                {
                    writer.WriteValueSafe(1);
                    Write(writer, op, record);
                    manager.CustomMessagingManager.SendNamedMessage(MessageName, clientId, writer, NetworkDelivery.ReliableSequenced);
                }
            }
        }

        /// <summary>Server: the whole list for a player who just joined.</summary>
        public void ServerSendAll(ulong clientId)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer || clientId == manager.LocalClientId || records.Count == 0)
            {
                return;
            }

            int size = 8 + records.Count * 56;
            using (FastBufferWriter writer = new FastBufferWriter(size, Allocator.Temp, Mathf.Max(size, 1 << 20)))
            {
                writer.WriteValueSafe(records.Count);
                foreach (BuildingRecord record in records.Values)
                {
                    Write(writer, OpAdd, record);
                }

                manager.CustomMessagingManager.SendNamedMessage(MessageName, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private static void Write(FastBufferWriter writer, byte op, BuildingRecord record)
        {
            writer.WriteValueSafe(op);
            writer.WriteValueSafe(record.Id);
            if (op == OpRemove)
            {
                return;
            }

            writer.WriteValueSafe(record.Piece);
            writer.WriteValueSafe((byte)record.Tier);
            writer.WriteValueSafe(record.Position);
            writer.WriteValueSafe(record.Yaw);
            writer.WriteValueSafe(record.Health);
            writer.WriteValueSafe(record.Parent);
            writer.WriteValueSafe(record.State);
            writer.WriteValueSafe(record.Owner);
            writer.WriteValueSafe(record.Placed);
        }

        /// <summary>Client: a change (or the full list) from the server.</summary>
        public static void Receive(FastBufferReader reader)
        {
            reader.ReadValueSafe(out int count);
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out byte op);
                reader.ReadValueSafe(out uint id);
                if (op == OpRemove)
                {
                    Ensure().RemoveLocal(id);
                    continue;
                }

                BuildingRecord record = new BuildingRecord { Id = id };
                reader.ReadValueSafe(out record.Piece);
                reader.ReadValueSafe(out byte tier);
                record.Tier = (BuildTier)tier;
                reader.ReadValueSafe(out record.Position);
                reader.ReadValueSafe(out record.Yaw);
                reader.ReadValueSafe(out record.Health);
                reader.ReadValueSafe(out record.Parent);
                reader.ReadValueSafe(out record.State);
                reader.ReadValueSafe(out record.Owner);
                reader.ReadValueSafe(out record.Placed);
                Ensure().Apply(record);
            }
        }

        private void RemoveLocal(uint id)
        {
            if (!records.TryGetValue(id, out BuildingRecord record))
            {
                return;
            }

            Unindex(record);
            records.Remove(id);
            RestoreGrass(id, record.Position);
            if (views.TryGetValue(id, out GameObject view))
            {
                if (view != null)
                {
                    Destroy(view);
                }

                views.Remove(id);
            }

            Changed?.Invoke(id);
        }

        // ---------------------------------------------------------------- grass under pieces (every machine)

        private static bool OnGround(BuildingRecord record)
        {
            BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
            return piece != null && (piece.Kind == BuildKind.Foundation || piece.Kind == BuildKind.FoundationSteps || (piece.IsDeployable && record.Parent == 0));
        }

        private bool DetailRect(BuildingRecord record, BuildingPieceDefinition piece, out int x0, out int y0, out int width, out int height)
        {
            x0 = y0 = width = height = 0;
            Terrain terrain = world != null ? world.Terrain : null;
            if (terrain == null || terrain.terrainData == null)
            {
                return false;
            }

            TerrainData data = terrain.terrainData;
            int resolution = data.detailResolution;
            Vector3 origin = terrain.transform.position;
            Quaternion rotation = BuildingSnap.Rotation(record.Yaw);
            Vector3 center = record.Position + rotation * new Vector3(piece.BoundsCenter.x, 0f, piece.BoundsCenter.z);
            float hx = piece.BoundsSize.x * 0.5f + 0.35f;
            float hz = piece.BoundsSize.z * 0.5f + 0.35f;
            float cos = Mathf.Abs(Mathf.Cos(record.Yaw * Mathf.Deg2Rad));
            float sin = Mathf.Abs(Mathf.Sin(record.Yaw * Mathf.Deg2Rad));
            float ex = cos * hx + sin * hz;
            float ez = sin * hx + cos * hz;
            float scale = resolution / data.size.x;
            x0 = Mathf.Clamp(Mathf.FloorToInt((center.x - ex - origin.x) * scale), 0, resolution - 1);
            y0 = Mathf.Clamp(Mathf.FloorToInt((center.z - ez - origin.z) * scale), 0, resolution - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((center.x + ex - origin.x) * scale), 0, resolution - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt((center.z + ez - origin.z) * scale), 0, resolution - 1);
            width = x1 - x0 + 1;
            height = y1 - y0 + 1;
            return width > 0 && height > 0;
        }

        private void ClearGrass(uint id)
        {
            if (!records.TryGetValue(id, out BuildingRecord record))
            {
                return;
            }

            BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
            if (piece == null || !DetailRect(record, piece, out int x0, out int y0, out int width, out int height))
            {
                return;
            }

            Terrain terrain = world.Terrain;
            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            float cell = data.size.x / data.detailResolution;
            Quaternion inverse = Quaternion.Inverse(BuildingSnap.Rotation(record.Yaw));
            Vector3 center = record.Position + BuildingSnap.Rotation(record.Yaw) * new Vector3(piece.BoundsCenter.x, 0f, piece.BoundsCenter.z);
            float hx = piece.BoundsSize.x * 0.5f + 0.35f;
            float hz = piece.BoundsSize.z * 0.5f + 0.35f;
            int layers = data.detailPrototypes.Length;
            bool keep = !grassPatches.ContainsKey(id);
            GrassPatch patch = keep ? new GrassPatch { X = x0, Y = y0, Layers = new int[layers][,] } : null;
            for (int layer = 0; layer < layers; layer++)
            {
                int[,] values = data.GetDetailLayer(x0, y0, width, height, layer);
                if (keep)
                {
                    patch.Layers[layer] = (int[,])values.Clone();
                }

                bool changed = false;
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        if (values[y, x] == 0)
                        {
                            continue;
                        }

                        Vector3 point = new Vector3(origin.x + (x0 + x + 0.5f) * cell, 0f, origin.z + (y0 + y + 0.5f) * cell);
                        Vector3 local = inverse * (point - new Vector3(center.x, 0f, center.z));
                        if (Mathf.Abs(local.x) <= hx && Mathf.Abs(local.z) <= hz)
                        {
                            values[y, x] = 0;
                            changed = true;
                        }
                    }
                }

                if (changed)
                {
                    data.SetDetailLayer(x0, y0, layer, values);
                }
            }

            if (keep)
            {
                grassPatches[id] = patch;
            }
        }

        private void RestoreGrass(uint id, Vector3 around)
        {
            grassPending.Remove(id);
            if (!grassPatches.TryGetValue(id, out GrassPatch patch))
            {
                return;
            }

            grassPatches.Remove(id);
            Terrain terrain = world != null ? world.Terrain : null;
            if (terrain == null || terrain.terrainData == null)
            {
                return;
            }

            for (int layer = 0; layer < patch.Layers.Length; layer++)
            {
                if (patch.Layers[layer] != null)
                {
                    terrain.terrainData.SetDetailLayer(patch.X, patch.Y, layer, patch.Layers[layer]);
                }
            }

            // Neighbours that share the restored patch clear their part again.
            foreach (uint other in Query(around, 6f, new List<uint>()))
            {
                if (records.TryGetValue(other, out BuildingRecord record) && OnGround(record))
                {
                    grassPending.Add(other);
                }
            }
        }

        // ---------------------------------------------------------------- saving

        private void Save()
        {
            dirty = false;
            if (world == null || !world.Ready)
            {
                return;
            }

            SaveData save = new SaveData { seed = world.Seed, nextId = nextId };
            foreach (BuildingRecord record in records.Values)
            {
                BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
                save.pieces.Add(new SavedPiece
                {
                    id = record.Id,
                    piece = piece != null ? piece.Key : "",
                    tier = (int)record.Tier,
                    x = record.Position.x,
                    y = record.Position.y,
                    z = record.Position.z,
                    yaw = record.Yaw,
                    health = record.Health,
                    parent = record.Parent,
                    state = record.State,
                    owner = record.Owner,
                    placed = record.Placed,
                    items = SaveItems(record.Id),
                    authorized = SaveAuthorized(record.Id)
                });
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
                Debug.LogWarning("[Sweep] Kon gebouwen niet opslaan: " + exception.Message);
            }
        }

        private List<ulong> SaveAuthorized(uint id)
        {
            if (logics.TryGetValue(id, out BuildingLogic logic) && logic != null && logic.IsSpawned)
            {
                return logic.AuthorizedCopy();
            }

            return pendingLogic.TryGetValue(id, out PendingLogic pending) ? pending.Authorized : new List<ulong>();
        }

        private List<SavedStack> SaveItems(uint id)
        {
            List<SavedStack> output = new List<SavedStack>();
            if (logics.TryGetValue(id, out BuildingLogic logic) && logic != null && logic.IsSpawned && logic.Container != null)
            {
                for (int i = 0; i < logic.Container.SlotCount; i++)
                {
                    ItemStack stack = logic.Container.GetSlot(i);
                    ItemDefinition definition = stack.Definition;
                    if (!stack.IsEmpty && definition != null)
                    {
                        output.Add(new SavedStack { slot = i, item = definition.Key, amount = stack.Amount, data = stack.Data, fresh = stack.Fresh });
                    }
                }
            }
            else if (pendingLogic.TryGetValue(id, out PendingLogic pending) && pending.Items != null)
            {
                foreach (ItemStack stack in pending.Items)
                {
                    ItemDefinition definition = stack.Definition;
                    if (definition != null)
                    {
                        output.Add(new SavedStack { slot = output.Count, item = definition.Key, amount = stack.Amount, data = stack.Data, fresh = stack.Fresh });
                    }
                }
            }

            return output;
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
                if (save == null || save.seed != world.Seed)
                {
                    return;
                }

                Dictionary<string, BuildingPieceDefinition> byKey = new Dictionary<string, BuildingPieceDefinition>();
                foreach (BuildingPieceDefinition piece in BuildingDatabase.Instance.Pieces)
                {
                    byKey[piece.Key] = piece;
                }

                foreach (SavedPiece saved in save.pieces)
                {
                    if (!byKey.TryGetValue(saved.piece, out BuildingPieceDefinition piece))
                    {
                        continue;
                    }

                    if (piece.Logic != DeployLogic.None)
                    {
                        PendingLogic pending = new PendingLogic { Items = new List<ItemStack>(), Authorized = saved.authorized ?? new List<ulong>() };
                        if (saved.items != null)
                        {
                            foreach (SavedStack item in saved.items)
                            {
                                ItemDefinition definition = ItemDatabase.Find(item.item);
                                if (definition != null && item.amount > 0)
                                {
                                    pending.Items.Add(new ItemStack
                                    {
                                        Id = definition.Id,
                                        Amount = (ushort)Mathf.Clamp(item.amount, 1, ushort.MaxValue),
                                        Data = (ushort)Mathf.Clamp(item.data, 0, ushort.MaxValue),
                                        Fresh = (ushort)Mathf.Clamp(item.fresh, 0, ItemStack.FullFresh)
                                    });
                                }
                            }
                        }

                        pendingLogic[saved.id] = pending;
                    }

                    Apply(new BuildingRecord
                    {
                        Id = saved.id,
                        Piece = piece.Id,
                        Tier = (BuildTier)saved.tier,
                        Position = new Vector3(saved.x, saved.y, saved.z),
                        Yaw = saved.yaw,
                        Health = saved.health,
                        Parent = saved.parent,
                        State = (byte)saved.state,
                        Owner = saved.owner,
                        Placed = saved.placed
                    });
                }

                nextId = Math.Max(nextId, save.nextId);
                Debug.Log("[Sweep] Gebouwen geladen: " + records.Count + " bouwdelen.");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Sweep] Kon gebouwen niet laden: " + exception.Message);
            }
        }
    }
}
