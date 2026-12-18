using System.Collections.Generic;
using Sweep.Combat;
using Sweep.Core;
using Sweep.Items;
using Sweep.Networking;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sweep.Building
{
    /// <summary>
    /// Building with the building plan and the hammer, and opening doors. The owner picks a piece in the
    /// blueprint screen, sees a green/red preview that snaps to existing pieces, and asks the server to place it.
    /// The server rebuilds the pose from (parent, socket, variant), checks everything again, takes the
    /// resources and tells BuildingManager. The hammer repairs on hit; its menu upgrades, repairs and removes.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [RequireComponent(typeof(PlayerWeapons))]
    public sealed class PlayerBuilding : NetworkBehaviour
    {
        public const string PlanItem = "bouwplan";
        public const string HammerItem = "hamer";
        private const float HammerRange = 4f;
        private const float DoorRange = 2.6f;
        private const float RangeTolerance = 1.5f;
        private const float PieceReach = 2.5f;   // pieces are up to 3 m wide: their pivot can be this much further
        private const float SnapRadius = 1.1f;

        public enum Mode
        {
            None,
            Plan,
            Hammer
        }

        public static PlayerBuilding Local { get; private set; }

        // Owner state the HUD reads.
        public Mode Current { get; private set; }
        public BuildingPieceDefinition Selected { get; private set; }
        public bool HasPreview { get; private set; }
        public bool PreviewValid { get; private set; }
        public string PreviewReason { get; private set; }
        public uint Target { get; private set; }
        public uint DoorTarget { get; private set; }
        public ulong OwnerKey => ownerKey.Value;

        private readonly NetworkVariable<ulong> ownerKey = new NetworkVariable<ulong>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private PlayerController controller;
        private PlayerWeapons weapons;
        private PlayerInventory inventory;
        private int mask;
        private int viewmodelLayer = -1;
        private int ignoreLayer = 2;

        // Preview.
        private GameObject ghost;
        private ushort ghostPiece;
        private Material ghostMaterial;
        private int variant;
        private float freeRotation;
        private BuildCandidate pose;
        private uint poseParent;
        private readonly List<uint> nearby = new List<uint>();
        private readonly List<BuildCandidate> candidates = new List<BuildCandidate>();

        // Hand model and hammer swing.
        private Transform holder;
        private GameObject handModel;
        private ushort handModelId;
        private float swingStart = -10f;
        private float nextSwing;
        private bool impactPending;
        private uint swingTarget;

        // Server.
        private float serverNextHammer;

        private static readonly Color ValidColor = new Color(0.32f, 0.9f, 0.48f, 0.3f);
        private static readonly Color InvalidColor = new Color(1f, 0.28f, 0.22f, 0.3f);

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            weapons = GetComponent<PlayerWeapons>();
            inventory = GetComponent<PlayerInventory>();
            viewmodelLayer = LayerMask.NameToLayer("Viewmodel");
            int ignore = LayerMask.NameToLayer("Ignore Raycast");
            ignoreLayer = ignore >= 0 ? ignore : 2;
            mask = ~0;
            foreach (string layer in new[] { "Player", "Viewmodel", "Ignore Raycast" })
            {
                int index = LayerMask.NameToLayer(layer);
                if (index >= 0)
                {
                    mask &= ~(1 << index);
                }
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner)
            {
                Local = this;
            }

            if (IsServer)
            {
                ownerKey.Value = KeyFor(OwnerClientId);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (Local == this)
            {
                Local = null;
            }

            DestroyGhost();
            if (holder != null)
            {
                Destroy(holder.gameObject);
            }
        }

        /// <summary>Who owns what: the Steam id when there is one, otherwise the connection.</summary>
        public static ulong KeyFor(ulong clientId)
        {
            ServerPlayer player = ServerGate.Current != null ? ServerGate.Current.Get(clientId) : null;
            if (player != null && player.SteamId != 0)
            {
                return player.SteamId;
            }

            return clientId + 1;
        }

        public void Select(BuildingPieceDefinition piece)
        {
            Selected = piece;
            variant = 0;
        }

        // ---------------------------------------------------------------- owner

        private Mode HeldMode()
        {
            if (weapons.ActiveSlot < 0)
            {
                return Mode.None;
            }

            ItemDefinition item = weapons.ActiveItem.Definition;
            if (item == null)
            {
                return Mode.None;
            }

            return item.Key == PlanItem ? Mode.Plan : item.Key == HammerItem ? Mode.Hammer : Mode.None;
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner)
            {
                return;
            }

            Current = weapons.Health.IsDead ? Mode.None : HeldMode();
            UpdateHandModel();
            BuildingManager manager = BuildingManager.Instance;
            Camera camera = controller.Look.PlayerCamera;
            bool menuOpen = Sweep.UI.PlayTest.BuildingHud.IsOpen;
            bool blocked = controller.InputBlocked || controller.ThirdPerson || weapons.Health.IsDead || camera == null
                || Cursor.lockState != CursorLockMode.Locked || menuOpen;

            HasPreview = false;
            Target = 0;
            DoorTarget = 0;
            if (manager == null || camera == null || BuildingDatabase.Instance == null)
            {
                HideGhost();
                AnimateHand();
                return;
            }

            Transform view = camera.transform;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool hasHit = Physics.Raycast(view.position, view.forward, out RaycastHit hit, BuildingDatabase.RulesOrDefault.PlaceRange, mask, QueryTriggerInteraction.Ignore);
            uint aimed = hasHit ? BuildingManager.IdOf(hit.collider) : 0;

            // Doors open with the interact key, whatever is in hand.
            if (aimed != 0 && hit.distance <= DoorRange && manager.TryGet(aimed, out BuildingRecord aimedRecord))
            {
                BuildingPieceDefinition aimedPiece = BuildingDatabase.Get(aimedRecord.Piece);
                if (aimedPiece != null && aimedPiece.Kind == BuildKind.Door && aimedPiece.Opening != BuildOpening.Window)
                {
                    DoorTarget = aimed;
                    if (!blocked && keyboard != null && keyboard[Keybinds.Get("Interact", Key.E)].wasPressedThisFrame)
                    {
                        DoorRpc(aimed);
                    }
                }
            }

            if (Current == Mode.Plan)
            {
                if (!blocked && mouse != null && mouse.rightButton.wasPressedThisFrame && Sweep.UI.PlayTest.BuildingHud.Instance != null)
                {
                    Sweep.UI.PlayTest.BuildingHud.Instance.OpenBlueprints();
                }

                if (!blocked && keyboard != null && keyboard[Keybinds.Get("Reload", Key.R)].wasPressedThisFrame && Selected != null)
                {
                    variant++;
                    freeRotation = Mathf.Repeat(freeRotation + 45f, 360f);
                    SweepSounds.Play(SweepSounds.UiTab, 0.5f);
                }

                if (Selected != null && !menuOpen)
                {
                    UpdatePreview(manager, view, hasHit, hit);
                    if (!blocked && HasPreview && mouse != null && mouse.leftButton.wasPressedThisFrame)
                    {
                        if (PreviewValid)
                        {
                            PlaceRpc(Selected.Id, poseParent, (sbyte)pose.Socket, (byte)(variant & 0xff), pose.Position, pose.Yaw);
                        }
                        else
                        {
                            SweepSounds.Play(SweepSounds.BuildDeny, 0.6f);
                        }
                    }
                }
            }
            else if (Current == Mode.Hammer)
            {
                if (aimed != 0 && hit.distance <= HammerRange)
                {
                    Target = aimed;
                }

                if (!blocked && mouse != null)
                {
                    if (mouse.rightButton.wasPressedThisFrame && Target != 0 && Sweep.UI.PlayTest.BuildingHud.Instance != null)
                    {
                        Sweep.UI.PlayTest.BuildingHud.Instance.OpenPiece(Target);
                    }
                    else if (mouse.leftButton.isPressed && Time.time >= nextSwing && !controller.Motor.IsSprinting)
                    {
                        float interval = BuildingDatabase.RulesOrDefault.HammerInterval;
                        nextSwing = Time.time + interval;
                        swingStart = Time.time;
                        impactPending = true;
                        swingTarget = Target;
                    }
                }
            }

            if (impactPending && Time.time - swingStart >= 0.22f)
            {
                impactPending = false;
                if (swingTarget != 0 && swingTarget == Target)
                {
                    RepairRpc(swingTarget);
                }
                else
                {
                    SweepSounds.Play(SweepSounds.GatherSwing, 0.4f);
                }
            }

            if (!HasPreview)
            {
                HideGhost();
            }

            AnimateHand();
        }

        private void UpdatePreview(BuildingManager manager, Transform view, bool hasHit, RaycastHit hit)
        {
            BuildingPieceDefinition piece = Selected;
            BuildingRules rules = BuildingDatabase.RulesOrDefault;
            Vector3 origin = view.position;
            Vector3 direction = view.forward;
            Vector3 aim = hasHit ? hit.point : origin + direction * rules.PlaceRange;

            // Best free socket on a nearby piece: the one whose anchor is closest to the line of sight.
            bool found = false;
            float bestScore = float.MaxValue;
            int variants = BuildingSnap.VariantCount(piece);
            int useVariant = variants > 0 ? variant % variants : 0;
            if (piece.IsDeployable)
            {
                nearby.Clear();
                uint on = hasHit ? BuildingManager.IdOf(hit.collider) : 0;
                bool surface = hasHit && hit.normal.y > 0.6f && (on != 0 || hit.collider is TerrainCollider);
                if (surface && manager.DeployPose(piece, on, hit.point, view.eulerAngles.y + 180f + freeRotation, out pose))
                {
                    poseParent = on;
                    found = true;
                }
            }
            else
            {
                manager.Query(aim, 9f, nearby);
            }

            foreach (uint id in nearby)
            {
                if (!manager.TryGet(id, out BuildingRecord parent))
                {
                    continue;
                }

                BuildingSnap.Enumerate(BuildingDatabase.Get(parent.Piece), parent.Position, parent.Yaw, piece, useVariant, candidates);
                foreach (BuildCandidate candidate in candidates)
                {
                    Vector3 toAnchor = candidate.Anchor - origin;
                    float along = Vector3.Dot(toAnchor, direction);
                    if (along < 0.3f || along > rules.PlaceRange + 2f)
                    {
                        continue;
                    }

                    float perpendicular = (toAnchor - direction * along).magnitude;
                    if (perpendicular > SnapRadius || manager.SlotTaken(piece, candidate.Position, candidate.Yaw))
                    {
                        continue;
                    }

                    float score = perpendicular + along * 0.03f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        pose = candidate;
                        poseParent = id;
                        found = true;
                    }
                }
            }

            if (!found && piece.Kind == BuildKind.Foundation && hasHit && BuildingManager.IdOf(hit.collider) == 0)
            {
                pose = manager.GroundPose(piece, hit.point, view.eulerAngles.y + freeRotation);
                poseParent = 0;
                found = true;
            }

            if (!found)
            {
                return;
            }

            HasPreview = true;
            string reason = manager.Check(piece, pose, poseParent, ownerKey.Value);
            if (reason == null && Vector3.Distance(controller.transform.position + Vector3.up * 1.6f, pose.Position) > rules.PlaceRange + PieceReach)
            {
                reason = "Te ver weg.";
            }

            if (reason == null && !CanAfford(inventory, piece.Cost))
            {
                reason = "Niet genoeg grondstoffen.";
            }

            PreviewValid = reason == null;
            PreviewReason = reason;
            ShowGhost(piece, pose, PreviewValid);
        }

        // ---------------------------------------------------------------- ghost

        private void ShowGhost(BuildingPieceDefinition piece, BuildCandidate at, bool valid)
        {
            if (ghost == null || ghostPiece != piece.Id)
            {
                DestroyGhost();
                GameObject prefab = piece.PrefabFor(piece.Upgradeable ? BuildTier.Twig : piece.FixedTier);
                if (prefab == null)
                {
                    return;
                }

                if (ghostMaterial == null && BuildingDatabase.Instance.GhostMaterial != null)
                {
                    ghostMaterial = new Material(BuildingDatabase.Instance.GhostMaterial);
                }

                ghost = Instantiate(prefab);
                ghost.name = "BuildPreview";
                ghostPiece = piece.Id;
                foreach (Collider collider in ghost.GetComponentsInChildren<Collider>(true))
                {
                    Destroy(collider);
                }

                foreach (DoorLeaf leaf in ghost.GetComponentsInChildren<DoorLeaf>(true))
                {
                    leaf.enabled = false;
                }

                foreach (Transform child in ghost.GetComponentsInChildren<Transform>(true))
                {
                    child.gameObject.layer = ignoreLayer;
                }

                foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] materials = new Material[renderer.sharedMaterials.Length];
                    for (int i = 0; i < materials.Length; i++)
                    {
                        materials[i] = ghostMaterial;
                    }

                    renderer.sharedMaterials = materials;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            ghost.SetActive(true);
            ghost.transform.SetPositionAndRotation(at.Position, BuildingSnap.Rotation(at.Yaw));
            if (ghostMaterial != null)
            {
                ghostMaterial.SetColor("_Color", valid ? ValidColor : InvalidColor);
            }
        }

        private void HideGhost()
        {
            if (ghost != null)
            {
                ghost.SetActive(false);
            }
        }

        private void DestroyGhost()
        {
            if (ghost != null)
            {
                Destroy(ghost);
            }

            ghost = null;
            ghostPiece = 0;
        }

        // ---------------------------------------------------------------- costs

        public static int Have(PlayerInventory inventory, string key)
        {
            ItemDefinition item = ItemDatabase.Find(key);
            return item != null && inventory != null ? inventory.CountItem(item.Id) : 0;
        }

        public static bool CanAfford(PlayerInventory inventory, List<BuildCost> costs)
        {
            foreach (BuildCost cost in costs)
            {
                if (Have(inventory, cost.Item) < cost.Amount)
                {
                    return false;
                }
            }

            return true;
        }

        private static void Pay(PlayerInventory inventory, List<BuildCost> costs)
        {
            foreach (BuildCost cost in costs)
            {
                ItemDefinition item = ItemDatabase.Find(cost.Item);
                if (item != null)
                {
                    inventory.ServerRemove(item.Id, cost.Amount);
                }
            }
        }

        private static void Refund(PlayerInventory inventory, List<BuildCost> costs, float fraction)
        {
            foreach (BuildCost cost in costs)
            {
                ItemDefinition item = ItemDatabase.Find(cost.Item);
                int amount = Mathf.FloorToInt(cost.Amount * fraction);
                if (item != null && amount > 0)
                {
                    inventory.ServerAddOrDrop(item.Create(amount));
                }
            }
        }

        /// <summary>What a piece at this tier cost: the placing cost for twig (and fixed pieces), else the tier's upgrade.</summary>
        public static List<BuildCost> TierCost(BuildingPieceDefinition piece, BuildTier tier)
        {
            if (!piece.Upgradeable || tier == BuildTier.Twig)
            {
                return piece.Cost;
            }

            return BuildingDatabase.UpgradeCost(piece, tier);
        }

        /// <summary>Cost to repair this much health (share of the tier's cost).</summary>
        public static List<BuildCost> RepairCost(BuildingPieceDefinition piece, BuildTier tier, float healthFraction)
        {
            BuildingTierDefinition definition = BuildingDatabase.Tier(piece.Upgradeable ? tier : piece.FixedTier);
            float share = (definition != null ? definition.RepairCostFraction : 0.25f) * Mathf.Clamp01(healthFraction);
            List<BuildCost> costs = new List<BuildCost>();
            foreach (BuildCost cost in TierCost(piece, tier))
            {
                int amount = Mathf.CeilToInt(cost.Amount * share);
                if (amount > 0)
                {
                    costs.Add(new BuildCost(cost.Item, amount));
                }
            }

            return costs;
        }

        // ---------------------------------------------------------------- server

        private bool ServerHolds(string key, ulong sender)
        {
            if (sender != OwnerClientId || weapons.Health.IsDead || weapons.ActiveSlot < 0)
            {
                return false;
            }

            ItemDefinition item = weapons.ActiveItem.Definition;
            return item != null && item.Key == key;
        }

        [Rpc(SendTo.Server)]
        private void PlaceRpc(ushort pieceId, uint parentId, sbyte socket, byte requestedVariant, Vector3 freePosition, float freeYaw, RpcParams rpcParams = default)
        {
            BuildingManager manager = BuildingManager.Instance;
            BuildingPieceDefinition piece = BuildingDatabase.Get(pieceId);
            if (manager == null || piece == null || !ServerHolds(PlanItem, rpcParams.Receive.SenderClientId))
            {
                return;
            }

            BuildCandidate at;
            if (piece.IsDeployable)
            {
                if (!manager.DeployPose(piece, parentId, freePosition, freeYaw, out at))
                {
                    return;
                }
            }
            else if (parentId != 0)
            {
                if (!manager.SocketPose(parentId, piece, socket, requestedVariant % Mathf.Max(1, BuildingSnap.VariantCount(piece)), out at))
                {
                    return;
                }
            }
            else
            {
                if (piece.Kind != BuildKind.Foundation)
                {
                    return;
                }

                at = manager.GroundPose(piece, freePosition, freeYaw);
            }

            BuildingRules rules = BuildingDatabase.RulesOrDefault;
            string reason = null;
            if (Vector3.Distance(controller.ServerEyePosition, at.Position) > rules.PlaceRange + PieceReach + rules.ServerTolerance)
            {
                reason = "Te ver weg.";
            }

            if (reason == null)
            {
                reason = manager.Check(piece, at, parentId, ownerKey.Value);
            }

            if (reason == null && !CanAfford(inventory, piece.Cost))
            {
                reason = "Niet genoeg grondstoffen.";
            }

            if (reason != null)
            {
                inventory.ServerMessage(reason);
                return;
            }

            Pay(inventory, piece.Cost);
            manager.ServerPlace(piece, at, parentId, ownerKey.Value);
            FxRpc(0, at.Position + Vector3.up * 0.5f);
        }

        private bool ServerPieceInReach(uint id, float range, out BuildingRecord record, out BuildingPieceDefinition piece)
        {
            piece = null;
            BuildingManager manager = BuildingManager.Instance;
            if (manager == null || !manager.TryGet(id, out record))
            {
                record = default;
                return false;
            }

            piece = BuildingDatabase.Get(record.Piece);
            return piece != null && manager.Distance(id, controller.ServerEyePosition) <= range + RangeTolerance;
        }

        [Rpc(SendTo.Server)]
        private void RepairRpc(uint id, RpcParams rpcParams = default)
        {
            if (!ServerHolds(HammerItem, rpcParams.Receive.SenderClientId) || Time.time < serverNextHammer)
            {
                return;
            }

            BuildingRules rules = BuildingDatabase.RulesOrDefault;
            serverNextHammer = Time.time + rules.HammerInterval * 0.8f;
            if (!ServerPieceInReach(id, HammerRange, out BuildingRecord record, out BuildingPieceDefinition piece))
            {
                return;
            }

            BuildingManager manager = BuildingManager.Instance;
            float max = BuildingDatabase.MaxHealth(piece, record.Tier);
            if (record.Health >= max - 0.01f)
            {
                FxRpc(2, record.Position + Vector3.up);
                return;
            }

            if (manager.SecondsSinceDamage(id) < rules.RecentDamageBlock)
            {
                inventory.ServerMessage("Net beschadigd: wacht even met repareren.");
                return;
            }

            float amount = Mathf.Min(max * rules.RepairPerHit, max - record.Health);
            List<BuildCost> cost = RepairCost(piece, record.Tier, amount / max);
            if (!CanAfford(inventory, cost))
            {
                inventory.ServerMessage("Niet genoeg grondstoffen om te repareren.");
                return;
            }

            Pay(inventory, cost);
            manager.ServerSetHealth(id, record.Health + amount);
            FxRpc(2, record.Position + Vector3.up);
        }

        /// <summary>Owner: ask the server to upgrade, repair fully or remove a piece (from the hammer menu).</summary>
        public void RequestUpgrade(uint id, BuildTier tier) => UpgradeRpc(id, (byte)tier);

        public void RequestRepairFull(uint id) => RepairFullRpc(id);

        public void RequestRemove(uint id) => RemoveRpc(id);

        [Rpc(SendTo.Server)]
        private void UpgradeRpc(uint id, byte tier, RpcParams rpcParams = default)
        {
            if (!ServerHolds(HammerItem, rpcParams.Receive.SenderClientId) || !ServerPieceInReach(id, HammerRange + 1f, out BuildingRecord record, out BuildingPieceDefinition piece))
            {
                return;
            }

            BuildTier target = (BuildTier)tier;
            if (!piece.Upgradeable || target <= record.Tier || target > BuildTier.Armored)
            {
                return;
            }

            if (!Territory.CanBuild(record.Position, ownerKey.Value, out string reason))
            {
                inventory.ServerMessage(reason);
                return;
            }

            BuildingTierDefinition targetTier = BuildingDatabase.Tier(target);
            if (targetTier != null && targetTier.NeedsWorkbench && !BuildingManager.Instance.WorkbenchNear(record.Position))
            {
                inventory.ServerMessage("Je hebt een werkbank in de buurt nodig.");
                return;
            }

            List<BuildCost> cost = BuildingDatabase.UpgradeCost(piece, target);
            if (!CanAfford(inventory, cost))
            {
                inventory.ServerMessage("Niet genoeg grondstoffen.");
                return;
            }

            Pay(inventory, cost);
            BuildingManager.Instance.ServerSetTier(id, target);
            FxRpc(1, record.Position + Vector3.up);
        }

        [Rpc(SendTo.Server)]
        private void RepairFullRpc(uint id, RpcParams rpcParams = default)
        {
            if (!ServerHolds(HammerItem, rpcParams.Receive.SenderClientId) || !ServerPieceInReach(id, HammerRange + 1f, out BuildingRecord record, out BuildingPieceDefinition piece))
            {
                return;
            }

            BuildingManager manager = BuildingManager.Instance;
            float max = BuildingDatabase.MaxHealth(piece, record.Tier);
            if (record.Health >= max - 0.01f)
            {
                return;
            }

            if (manager.SecondsSinceDamage(id) < BuildingDatabase.RulesOrDefault.RecentDamageBlock)
            {
                inventory.ServerMessage("Net beschadigd: wacht even met repareren.");
                return;
            }

            List<BuildCost> cost = RepairCost(piece, record.Tier, (max - record.Health) / max);
            if (!CanAfford(inventory, cost))
            {
                inventory.ServerMessage("Niet genoeg grondstoffen om te repareren.");
                return;
            }

            Pay(inventory, cost);
            manager.ServerSetHealth(id, max);
            FxRpc(2, record.Position + Vector3.up);
        }

        /// <summary>Whether this player may still pick the piece back up (own piece, shortly after placing).</summary>
        public static bool CanRemove(BuildingRecord record, ulong key)
        {
            double minutes = (System.DateTime.UtcNow.Ticks - record.Placed) / (double)System.TimeSpan.TicksPerMinute;
            return record.Owner == key && minutes <= BuildingDatabase.RulesOrDefault.RemoveWindowMinutes;
        }

        [Rpc(SendTo.Server)]
        private void RemoveRpc(uint id, RpcParams rpcParams = default)
        {
            if (!ServerHolds(HammerItem, rpcParams.Receive.SenderClientId) || !ServerPieceInReach(id, HammerRange + 1f, out BuildingRecord record, out BuildingPieceDefinition piece))
            {
                return;
            }

            if (!CanRemove(record, ownerKey.Value))
            {
                inventory.ServerMessage("Je kunt alleen je eigen bouwdelen kort na het plaatsen weghalen.");
                return;
            }

            float refund = BuildingDatabase.RulesOrDefault.RemoveRefund;
            Refund(inventory, piece.Cost, refund);
            if (piece.Upgradeable && record.Tier != BuildTier.Twig)
            {
                Refund(inventory, BuildingDatabase.UpgradeCost(piece, record.Tier), refund);
            }

            BuildingManager.Instance.ServerRemove(id);
            FxRpc(3, record.Position + Vector3.up * 0.5f);
        }

        public void RequestTerritory(uint id, bool clearAll) => TerritoryRpc(id, clearAll);

        public void RequestLock(uint id, bool locked) => LockRpc(id, locked);

        [Rpc(SendTo.Server)]
        private void LockRpc(uint id, bool locked, RpcParams rpcParams = default)
        {
            if (!ServerHolds(HammerItem, rpcParams.Receive.SenderClientId) || !ServerPieceInReach(id, HammerRange + 1f, out BuildingRecord record, out BuildingPieceDefinition piece))
            {
                return;
            }

            if (!piece.Lockable || record.Locked == locked)
            {
                return;
            }

            if (!BuildingManager.HasAccess(record, ownerKey.Value) || !Territory.CanBuild(record.Position, ownerKey.Value, out _))
            {
                inventory.ServerMessage("Dit slot is niet van jou.");
                return;
            }

            List<BuildCost> cost = BuildingDatabase.RulesOrDefault.LockCost;
            if (locked)
            {
                if (!CanAfford(inventory, cost))
                {
                    inventory.ServerMessage("Niet genoeg grondstoffen.");
                    return;
                }

                Pay(inventory, cost);
            }
            else
            {
                foreach (BuildCost part in cost)
                {
                    ItemDefinition item = ItemDatabase.Find(part.Item);
                    if (item != null)
                    {
                        inventory.ServerAddOrDrop(item.Create(part.Amount));
                    }
                }
            }

            BuildingManager.Instance.ServerSetState(id, (byte)(locked ? record.State | 2 : record.State & ~2));
            inventory.ServerMessage(locked ? "Slot geplaatst: alleen wie hier geautoriseerd is kan erin." : "Slot verwijderd.");
            FxRpc(locked ? (byte)1 : (byte)3, record.Position + Vector3.up);
        }

        [Rpc(SendTo.Server)]
        private void TerritoryRpc(uint id, bool clearAll, RpcParams rpcParams = default)
        {
            BuildingManager manager = BuildingManager.Instance;
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapons.Health.IsDead || manager == null || !ServerPieceInReach(id, HammerRange, out _, out _))
            {
                return;
            }

            BuildingLogic logic = manager.LogicFor(id);
            if (logic == null || !logic.IsCore || !logic.IsAuthorized(ownerKey.Value))
            {
                return;
            }

            if (clearAll)
            {
                logic.ServerClearAuthorized();
                inventory.ServerMessage("Iedereen is van de Territory Core gehaald.");
            }
            else
            {
                logic.ServerDeauthorize(ownerKey.Value);
                inventory.ServerMessage("Je bent niet meer geautoriseerd.");
            }
        }

        [Rpc(SendTo.Server)]
        private void DoorRpc(uint id, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapons.Health.IsDead || !ServerPieceInReach(id, DoorRange, out BuildingRecord record, out BuildingPieceDefinition piece))
            {
                return;
            }

            if (piece.Kind != BuildKind.Door || piece.Opening == BuildOpening.Window)
            {
                return;
            }

            if (!BuildingManager.HasAccess(record, ownerKey.Value))
            {
                inventory.ServerMessage("Op slot.");
                FxRpc(6, record.Position + Vector3.up * 1.2f);
                return;
            }

            byte state = (byte)(record.State ^ 1);
            BuildingManager.Instance.ServerSetState(id, state);
            FxRpc((byte)((state & 1) != 0 ? 4 : 5), record.Position + Vector3.up * 1.2f);
        }

        [Rpc(SendTo.Everyone)]
        private void FxRpc(byte kind, Vector3 position)
        {
            switch (kind)
            {
                case 0: SweepSounds.PlayAt(SweepSounds.BuildPlace, position, 0.9f); break;
                case 1: SweepSounds.PlayAt(SweepSounds.BuildUpgrade, position, 0.9f); break;
                case 2: SweepSounds.PlayAt(SweepSounds.BuildRepair, position, 0.8f); break;
                case 3: SweepSounds.PlayAt(SweepSounds.BuildRemove, position, 0.9f); break;
                case 4: SweepSounds.PlayAt(SweepSounds.DoorOpen, position, 0.8f); break;
                case 5: SweepSounds.PlayAt(SweepSounds.DoorClose, position, 0.8f); break;
            }

            if (kind <= 2)
            {
                GatherEffects.Chips(position, Vector3.up, new Color(0.55f, 0.47f, 0.38f), kind == 2 ? 4 : 10);
            }
        }

        // ---------------------------------------------------------------- hand model

        private void UpdateHandModel()
        {
            ItemDefinition item = Current != Mode.None ? weapons.ActiveItem.Definition : null;
            ushort id = item != null && item.Model != null ? item.Id : (ushort)0;
            if (id == handModelId)
            {
                return;
            }

            handModelId = id;
            if (handModel != null)
            {
                Destroy(handModel);
                handModel = null;
            }

            if (id == 0 || controller.Look.PlayerCamera == null)
            {
                return;
            }

            if (holder == null)
            {
                holder = new GameObject("BuildViewmodel").transform;
                holder.SetParent(controller.Look.PlayerCamera.transform, false);
                holder.localScale = Vector3.one * 0.8f;
            }

            handModel = Instantiate(item.Model, holder, false);
            handModel.transform.localPosition = item.HoldOffset;
            handModel.transform.localRotation = Quaternion.Euler(item.HoldRotation);
            foreach (Transform child in handModel.GetComponentsInChildren<Transform>(true))
            {
                if (viewmodelLayer >= 0)
                {
                    child.gameObject.layer = viewmodelLayer;
                }
            }

            foreach (Renderer renderer in handModel.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            foreach (Collider collider in handModel.GetComponentsInChildren<Collider>(true))
            {
                Destroy(collider);
            }
        }

        private void AnimateHand()
        {
            if (holder == null)
            {
                return;
            }

            holder.gameObject.SetActive(handModel != null);
            if (Current == Mode.Plan)
            {
                // Held low in front, like reading a clipboard.
                float bob = Mathf.Sin(Time.time * 1.7f) * 0.004f;
                holder.localPosition = new Vector3(0.18f, -0.36f + bob, 0.42f);
                holder.localRotation = Quaternion.Euler(0f, -12f, 0f);
                return;
            }

            float t = Mathf.Clamp01((Time.time - swingStart) / 0.45f);
            float pitch;
            if (t < 0.3f)
            {
                pitch = -Mathf.SmoothStep(0f, 30f, t / 0.3f);
            }
            else if (t < 0.5f)
            {
                pitch = Mathf.Lerp(-30f, 45f, (t - 0.3f) / 0.2f);
            }
            else
            {
                pitch = Mathf.Lerp(45f, 0f, Mathf.SmoothStep(0f, 1f, (t - 0.5f) / 0.5f));
            }

            holder.localPosition = new Vector3(0.3f, -0.4f + pitch * 0.001f, 0.5f + (pitch > 0f ? pitch * 0.0012f : 0f));
            holder.localRotation = Quaternion.Euler(pitch, -8f, 0f);
        }
    }
}
