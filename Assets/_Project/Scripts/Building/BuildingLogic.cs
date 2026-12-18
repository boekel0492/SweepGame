using System.Collections.Generic;
using Sweep.Items;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Building
{
    /// <summary>
    /// The networked half of a deployable building piece. The piece itself (model, collider, health, hammer, decay,
    /// saving) is a normal BuildingManager record; this object sits on top of it with a trigger for the interact key,
    /// an ItemContainer for storage or upkeep, and for a territory core the list of authorised players and its claim.
    /// Spawned and despawned by the server's BuildingManager only.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [RequireComponent(typeof(ItemContainer))]
    public sealed class BuildingLogic : NetworkBehaviour, IContainerHost, Territory.IClaim
    {
        private static readonly List<BuildingLogic> all = new List<BuildingLogic>();

        private readonly NetworkVariable<uint> recordId = new NetworkVariable<uint>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<ushort> pieceId = new NetworkVariable<ushort>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<float> radius = new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<float> protectedHours = new NetworkVariable<float>(-1f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<bool> burning = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private NetworkList<ulong> authorized;
        private float fuelLeft;
        private float[] smeltProgress;
        private GameObject fireView;
        private uint fireViewRecord;

        private ItemContainer container;
        private BoxCollider trigger;
        private bool registered;
        private List<ulong> pendingAuthorized;
        private uint pendingRecord;
        private ushort pendingPiece;
        private float pendingRadius;
        private readonly Dictionary<string, float> debt = new Dictionary<string, float>();

        public static IReadOnlyList<BuildingLogic> All => all;
        public uint RecordId => recordId.Value;
        public BuildingPieceDefinition Piece => BuildingDatabase.Get(pieceId.Value);
        public bool IsCore => Piece != null && Piece.Logic == DeployLogic.TerritoryCore;
        public bool IsSmelter => Piece != null && Piece.Logic == DeployLogic.Smelter;
        public bool Burning => burning.Value;
        public ItemContainer Container => container;
        public NetworkList<ulong> Authorized => authorized;
        public Dictionary<string, float> Debt => debt;

        /// <summary>Server: whether the last upkeep tick could pay everything (pieces in range don't decay).</summary>
        public bool Paid { get; set; } = true;

        /// <summary>How long the stored resources pay the upkeep; negative when nothing costs upkeep.</summary>
        public float ProtectedHours
        {
            get => protectedHours.Value;
            set
            {
                if (IsServer && Mathf.Abs(protectedHours.Value - value) > 0.01f)
                {
                    protectedHours.Value = value;
                }
            }
        }

        // Territory.IClaim
        public Vector3 Center => transform.position;
        public float Radius => radius.Value;

        public bool IsAuthorized(ulong steamId)
        {
            if (authorized == null)
            {
                return false;
            }

            for (int i = 0; i < authorized.Count; i++)
            {
                if (authorized[i] == steamId)
                {
                    return true;
                }
            }

            return false;
        }

        private void Awake()
        {
            authorized = new NetworkList<ulong>(null, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
            container = GetComponent<ItemContainer>();
            trigger = GetComponent<BoxCollider>();
        }

        /// <summary>Server, before Spawn.</summary>
        public void ServerSetup(BuildingRecord record, BuildingPieceDefinition piece, List<ulong> authorizedPlayers, List<ItemStack> contents)
        {
            pendingRecord = record.Id;
            pendingPiece = piece.Id;
            pendingRadius = piece.Logic == DeployLogic.TerritoryCore ? BuildingDatabase.RulesOrDefault.TerritoryRadius : 0f;
            pendingAuthorized = authorizedPlayers;
            container.ServerSetup(piece.DisplayName, contents, Mathf.Max(1, piece.StorageSlots));
            FitTrigger(piece);
        }

        public override void OnNetworkSpawn()
        {
            all.Add(this);
            if (IsServer && pendingPiece != 0)
            {
                recordId.Value = pendingRecord;
                pieceId.Value = pendingPiece;
                radius.Value = pendingRadius;
                pendingPiece = 0;
            }

            if (IsServer && pendingAuthorized != null)
            {
                foreach (ulong id in pendingAuthorized)
                {
                    if (!IsAuthorized(id))
                    {
                        authorized.Add(id);
                    }
                }

                pendingAuthorized = null;
            }

            FitTrigger(Piece);
            if (IsCore)
            {
                Territory.Register(this);
                registered = true;
            }

            if (IsServer && container != null && container.Slots != null)
            {
                container.Slots.OnListChanged += OnSlotsChanged;
            }
        }

        private void OnSlotsChanged(NetworkListEvent<ItemStack> change)
        {
            BuildingManager.Instance?.MarkDirty();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                if (container != null && container.Slots != null)
                {
                    container.Slots.OnListChanged -= OnSlotsChanged;
                }

                // Shutting down (or the scene unloading) despawns us before the manager's last save: hand the
                // contents and the authorised list back so they are still written. A removed piece has no record
                // any more and the manager ignores it.
                BuildingManager.Instance?.StashLogic(RecordId, ContentsCopy(), AuthorizedCopy());
            }

            all.Remove(this);
            if (registered)
            {
                Territory.Unregister(this);
                registered = false;
            }
        }

        public override void OnDestroy()
        {
            all.Remove(this);
            if (registered)
            {
                Territory.Unregister(this);
                registered = false;
            }

            base.OnDestroy();
        }

        private void FitTrigger(BuildingPieceDefinition piece)
        {
            if (trigger == null || piece == null)
            {
                return;
            }

            trigger.isTrigger = true;
            trigger.center = piece.BoundsCenter;
            trigger.size = piece.BoundsSize + new Vector3(0.06f, 0.06f, 0.06f);
        }

        public static BuildingLogic ForRecord(uint id)
        {
            foreach (BuildingLogic logic in all)
            {
                if (logic != null && logic.RecordId == id)
                {
                    return logic;
                }
            }

            return null;
        }

        // ---------------------------------------------------------------- server changes

        public bool ServerAuthorize(ulong steamId)
        {
            if (!IsServer || IsAuthorized(steamId) || authorized.Count >= BuildingDatabase.RulesOrDefault.MaxAuthorized)
            {
                return false;
            }

            authorized.Add(steamId);
            BuildingManager.Instance?.MarkDirty();
            return true;
        }

        public void ServerDeauthorize(ulong steamId)
        {
            if (IsServer && authorized.Remove(steamId))
            {
                BuildingManager.Instance?.MarkDirty();
            }
        }

        public void ServerClearAuthorized()
        {
            if (IsServer && authorized.Count > 0)
            {
                authorized.Clear();
                BuildingManager.Instance?.MarkDirty();
            }
        }

        public List<ItemStack> ContentsCopy()
        {
            List<ItemStack> copy = new List<ItemStack>();
            if (container == null)
            {
                return copy;
            }

            for (int i = 0; i < container.SlotCount; i++)
            {
                ItemStack stack = container.GetSlot(i);
                if (!stack.IsEmpty)
                {
                    copy.Add(stack);
                }
            }

            return copy;
        }

        public List<ulong> AuthorizedCopy()
        {
            List<ulong> copy = new List<ulong>();
            for (int i = 0; i < authorized.Count; i++)
            {
                copy.Add(authorized[i]);
            }

            return copy;
        }

        // ---------------------------------------------------------------- smelter

        /// <summary>Client: switch the oven on or off (only works within reach, and with access when it is locked).</summary>
        public void RequestBurn(bool on) => BurnRpc(on);

        [Rpc(SendTo.Server)]
        private void BurnRpc(bool on, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (!IsSmelter || NetworkManager == null || !NetworkManager.ConnectedClients.TryGetValue(sender, out NetworkClient client) || client.PlayerObject == null)
            {
                return;
            }

            PlayerInventory user = client.PlayerObject.GetComponent<PlayerInventory>();
            if ((client.PlayerObject.transform.position - transform.position).sqrMagnitude > 6f * 6f || LockedFor(PlayerBuilding.KeyFor(sender)))
            {
                return;
            }

            if (on && fuelLeft <= 0f && Count(BuildingDatabase.RulesOrDefault.FuelItem) <= 0)
            {
                user?.ServerMessage("Geen brandstof: leg hout in de oven.");
                on = false;
            }

            burning.Value = on;
        }

        private int Count(string key)
        {
            int total = 0;
            for (int i = 0; i < container.SlotCount; i++)
            {
                ItemStack stack = container.GetSlot(i);
                ItemDefinition definition = stack.Definition;
                if (!stack.IsEmpty && definition != null && definition.Key == key)
                {
                    total += stack.Amount;
                }
            }

            return total;
        }

        private void Take(string key, int amount)
        {
            for (int i = container.SlotCount - 1; i >= 0 && amount > 0; i--)
            {
                ItemStack stack = container.GetSlot(i);
                ItemDefinition definition = stack.Definition;
                if (stack.IsEmpty || definition == null || definition.Key != key)
                {
                    continue;
                }

                int used = Mathf.Min(amount, stack.Amount);
                container.SetSlot(i, stack.WithAmount(stack.Amount - used));
                amount -= used;
            }
        }

        private void ServerSmelt(float deltaTime)
        {
            BuildingRules rules = BuildingDatabase.RulesOrDefault;
            fuelLeft -= deltaTime;
            if (fuelLeft <= 0f)
            {
                if (Count(rules.FuelItem) <= 0)
                {
                    fuelLeft = 0f;
                    burning.Value = false;
                    return;
                }

                Take(rules.FuelItem, 1);
                fuelLeft += Mathf.Max(0.1f, rules.FuelSeconds);
            }

            if (smeltProgress == null || smeltProgress.Length != rules.Smelting.Count)
            {
                smeltProgress = new float[rules.Smelting.Count];
            }

            // Recipes run in list order: a later recipe only works when nothing earlier can (ore is smelted before
            // fragments are refined, so a full oven doesn't eat the fragments it just made).
            bool busy = false;
            for (int i = 0; i < rules.Smelting.Count; i++)
            {
                SmeltRecipe recipe = rules.Smelting[i];
                ItemDefinition output = ItemDatabase.Find(recipe.Output);
                if (busy || output == null || Count(recipe.Input) < Mathf.Max(1, recipe.InputAmount))
                {
                    smeltProgress[i] = 0f;
                    continue;
                }

                busy = true;
                smeltProgress[i] += deltaTime;
                if (smeltProgress[i] < Mathf.Max(0.1f, recipe.Seconds))
                {
                    continue;
                }

                smeltProgress[i] = 0f;
                Take(recipe.Input, Mathf.Max(1, recipe.InputAmount));
                int left = ItemTransfer.Add(container, output.Create(Mathf.Max(1, recipe.OutputAmount)), 0, container.SlotCount);
                if (left > 0 && Sweep.Combat.WorldLoot.Instance != null)
                {
                    Sweep.Combat.WorldLoot.Instance.SpawnDropped(output.Create(left), transform.position + transform.forward * 1.2f + Vector3.up * 0.6f, Quaternion.identity);
                }
            }
        }

        private void Update()
        {
            if (!IsSpawned || !IsSmelter)
            {
                return;
            }

            if (IsServer && burning.Value)
            {
                ServerSmelt(Time.deltaTime);
            }

            // The fire inside the oven (a child of the piece's model, built by BuildingBuilder) follows the state.
            if ((fireView == null || fireViewRecord != RecordId) && Time.frameCount % 10 == 0)
            {
                GameObject view = BuildingManager.Instance != null ? BuildingManager.Instance.ViewFor(RecordId) : null;
                Transform fire = view != null ? view.transform.Find("Fire") : null;
                fireView = fire != null ? fire.gameObject : null;
                fireViewRecord = fireView != null ? RecordId : 0;
            }

            if (fireView != null && fireView.activeSelf != burning.Value)
            {
                fireView.SetActive(burning.Value);
            }
        }

        // ---------------------------------------------------------------- IContainerHost

        private bool TryRecord(out BuildingRecord record)
        {
            record = default;
            BuildingManager manager = BuildingManager.Instance;
            return manager != null && manager.TryGet(RecordId, out record);
        }

        private bool LockedFor(ulong key)
        {
            return TryRecord(out BuildingRecord record) && !BuildingManager.HasAccess(record, key);
        }

        public string ContainerPrompt(ItemContainer owner)
        {
            PlayerBuilding local = PlayerBuilding.Local;
            ulong key = local != null ? local.OwnerKey : 0;
            if (IsCore)
            {
                if (IsAuthorized(key))
                {
                    return "[E] Territory Core openen";
                }

                return LockedFor(key) ? "[E] Op slot" : "[E] Autoriseren op de Territory Core";
            }

            if (LockedFor(key))
            {
                return "[E] Op slot";
            }

            return IsSmelter ? "[E] Oven openen" : "[E] Kist openen";
        }

        public bool ServerAllowOpen(ItemContainer owner, PlayerInventory user)
        {
            ulong key = PlayerBuilding.KeyFor(user.OwnerClientId);
            if (!IsCore)
            {
                if (LockedFor(key))
                {
                    user.ServerMessage("Op slot.");
                    return false;
                }

                return true;
            }

            if (IsAuthorized(key))
            {
                return true;
            }

            if (LockedFor(key))
            {
                user.ServerMessage("Op slot.");
                return false;
            }

            // No lock yet: anyone at the core can add themselves, like an unlocked cabinet.
            user.ServerMessage(ServerAuthorize(key) ? "Je bent geautoriseerd: je mag hier bouwen." : "Deze Territory Core heeft geen plek meer.");
            return false;
        }

        public bool Accepts(ItemContainer owner, int slot, ItemStack stack)
        {
            if (!IsCore && !IsSmelter)
            {
                return true;
            }

            ItemDefinition definition = stack.Definition;
            if (definition == null)
            {
                return false;
            }

            if (IsSmelter)
            {
                BuildingRules rules = BuildingDatabase.RulesOrDefault;
                if (definition.Key == rules.FuelItem)
                {
                    return true;
                }

                foreach (SmeltRecipe recipe in rules.Smelting)
                {
                    if (definition.Key == recipe.Input || definition.Key == recipe.Output)
                    {
                        return true;
                    }
                }

                return false;
            }

            foreach (string key in BuildingDatabase.RulesOrDefault.UpkeepItems)
            {
                if (definition.Key == key)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
