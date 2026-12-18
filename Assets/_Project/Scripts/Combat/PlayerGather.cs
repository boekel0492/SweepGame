using Sweep.Core;
using Sweep.Items;
using Sweep.Player;
using Sweep.WorldGen;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sweep.Combat
{
    /// <summary>
    /// Chopping trees and mining rocks with a tool in the hotbar or with bare hands. The owner swings and picks
    /// the target; the server checks reach, tool and swing speed, applies the damage in WorldHarvest, gives the
    /// resources and wears the tool down.
    /// </summary>
    [RequireComponent(typeof(PlayerWeapons))]
    public sealed class PlayerGather : NetworkBehaviour
    {
        private const float ImpactAt = 0.42f;   // part of the swing where the tool hits
        private const float MaxSwingTime = 0.75f;
        private const float ServerSpeedTolerance = 0.8f;

        private PlayerController controller;
        private PlayerWeapons weapons;
        private PlayerInventory inventory;
        private int mask;

        // Owner.
        private float nextSwing;
        private float swingStart = -10f;
        private float swingLength = 0.6f;
        private bool impactPending;
        private Transform toolHolder;
        private GameObject toolModel;
        private ushort toolModelId;
        private int viewmodelLayer = -1;

        // Server.
        private float serverNextHit;

        public bool IsSwinging => Time.time - swingStart < swingLength;

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            weapons = GetComponent<PlayerWeapons>();
            inventory = GetComponent<PlayerInventory>();
            viewmodelLayer = LayerMask.NameToLayer("Viewmodel");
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

        public override void OnNetworkDespawn()
        {
            if (toolHolder != null)
            {
                Destroy(toolHolder.gameObject);
            }
        }

        private static WorldGatherSettings Settings
        {
            get
            {
                WorldHarvest harvest = WorldHarvest.Instance;
                return harvest != null && harvest.Settings != null ? harvest.Settings : new WorldGatherSettings();
            }
        }

        /// <summary>The tool in hand (null = bare hands); false if the hand holds something that can't gather.</summary>
        private bool CurrentTool(out ItemDefinition tool)
        {
            tool = null;
            if (weapons.ActiveSlot < 0)
            {
                return true;
            }

            ItemStack stack = weapons.ActiveItem;
            if (stack.IsEmpty)
            {
                return true;
            }

            tool = stack.Definition;
            return tool != null && tool.IsGatherTool;
        }

        private static float Interval(ItemDefinition tool)
        {
            return tool != null ? Mathf.Max(0.3f, tool.SwingInterval) : Mathf.Max(0.3f, Settings.HandInterval);
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner)
            {
                return;
            }

            bool canGather = CurrentTool(out ItemDefinition tool);
            UpdateToolModel(canGather ? tool : null);

            Mouse mouse = Mouse.current;
            bool blocked = controller.InputBlocked || controller.Look.IsFreeLooking || controller.ThirdPerson || weapons.Health.IsDead
                || Cursor.lockState != CursorLockMode.Locked || mouse == null || controller.Look.PlayerCamera == null || controller.Motor.IsSprinting;

            if (!blocked && canGather && mouse.leftButton.isPressed && Time.time >= nextSwing && WorldHarvest.Instance != null)
            {
                float interval = Interval(tool);
                nextSwing = Time.time + interval;
                swingStart = Time.time;
                swingLength = Mathf.Min(interval, MaxSwingTime);
                impactPending = true;
            }

            if (impactPending && Time.time - swingStart >= swingLength * ImpactAt)
            {
                impactPending = false;
                if (!blocked)
                {
                    Impact(tool);
                }
            }

            AnimateTool();
        }

        private void Impact(ItemDefinition tool)
        {
            WorldHarvest harvest = WorldHarvest.Instance;
            Transform view = controller.Look.PlayerCamera.transform;
            WorldGatherSettings settings = Settings;
            bool hitSomething = Physics.Raycast(view.position, view.forward, out RaycastHit hit, settings.Range, mask, QueryTriggerInteraction.Ignore);

            // Trunks are tested directly (tree prefabs don't all have colliders); the nearest of both wins.
            if (harvest != null && harvest.Trees != null)
            {
                float trunkDistance;
                int trunk = harvest.Trees.RaycastTrunk(view.position, view.forward, hitSomething ? hit.distance : settings.Range, settings.TrunkRadius, settings.TrunkHeight, harvest.TreePrototypeCount, out trunkDistance);
                if (trunk >= 0)
                {
                    Vector3 point = view.position + view.forward * trunkDistance;
                    Vector3 root = harvest.Trees.PositionOf(trunk);
                    Vector3 normal = new Vector3(point.x - root.x, 0f, point.z - root.z).normalized;
                    GatherRpc((byte)HarvestKind.Tree, trunk);
                    Effects(HarvestKind.Tree, false, point, normal, tool == null);
                    harvest.Shake(trunk);
                    return;
                }
            }

            if (harvest == null || !hitSomething)
            {
                SweepSounds.Play("gather.swing", 0.5f);
                return;
            }

            ResourceNode node = hit.collider.GetComponentInParent<ResourceNode>();
            if (node != null)
            {
                GatherRpc((byte)HarvestKind.Node, node.Index);
                Effects(HarvestKind.Node, node.Kind == NodeKind.Ore, hit.point, hit.normal, tool == null);
                return;
            }

            if (hit.collider is TerrainCollider && harvest.Trees != null && SweepWorld.Instance != null
                && hit.point.y > SweepWorld.Instance.HeightAt(hit.point.x, hit.point.z) + 0.15f)
            {
                int tree = harvest.Trees.FindNearest(hit.point, Settings.TrunkSearchRadius, harvest.TreePrototypeCount);
                if (tree >= 0)
                {
                    GatherRpc((byte)HarvestKind.Tree, tree);
                    Effects(HarvestKind.Tree, false, hit.point, hit.normal, tool == null);
                    harvest.Shake(tree);
                    return;
                }
            }

            // Hit something that gives nothing.
            SweepSounds.PlayAt(tool == null ? "gather.hand" : "gather.stone", hit.point, 0.45f);
        }

        [Rpc(SendTo.Server)]
        private void GatherRpc(byte kind, int index, RpcParams rpcParams = default)
        {
            WorldHarvest harvest = WorldHarvest.Instance;
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapons.Health.IsDead || harvest == null || !CurrentTool(out ItemDefinition tool))
            {
                return;
            }

            // Swing speed is checked here too, with some slack for network jitter.
            if (Time.time < serverNextHit)
            {
                return;
            }

            serverNextHit = Time.time + Interval(tool) * ServerSpeedTolerance;
            WorldGatherSettings settings = harvest.Settings;
            float power = tool != null ? tool.GatherPower : settings.HandPower;
            float yield = tool != null ? tool.YieldMultiplier : settings.HandYield;
            Vector3 eye = controller.ServerEyePosition;
            Vector3 point;
            bool finished;
            bool ore = false;

            if (kind == (byte)HarvestKind.Tree)
            {
                if (!harvest.IsTree(index) || harvest.IsTreeDown(index) || !harvest.InReach(index, eye))
                {
                    return;
                }

                float efficiency = tool != null ? tool.WoodEfficiency : settings.HandWoodEfficiency;
                float wood = harvest.ServerHitTree(index, power * efficiency, eye, out finished) * yield;
                Give("hout", wood);
                point = harvest.Trees.PositionOf(index) + Vector3.up * 1.2f;
            }
            else if (kind == (byte)HarvestKind.Node)
            {
                ResourceNode node = harvest.Node(index);
                if (node == null || harvest.IsNodeDown(index))
                {
                    return;
                }

                Collider body = node.GetComponentInChildren<Collider>();
                Vector3 closest = body != null ? body.bounds.ClosestPoint(eye) : node.transform.position;
                if (Vector3.Distance(eye, closest) > settings.Range + settings.ServerTolerance)
                {
                    return;
                }

                float efficiency = tool != null ? tool.StoneEfficiency : settings.HandStoneEfficiency;
                harvest.ServerHitNode(index, power * efficiency, out float stone, out float metal, out finished);
                Give("steen", stone * yield);
                Give("metaalerts", metal * yield);
                ore = node.Kind == NodeKind.Ore;
                point = closest;
            }
            else
            {
                return;
            }

            WearTool(tool);
            HitFxRpc(kind, index, ore, point, tool == null);
        }

        private void Give(string key, float amount)
        {
            // Fractions carry over as a chance, so slow tools still add up correctly.
            int whole = Mathf.FloorToInt(amount + Random.value);
            ItemDefinition definition = ItemDatabase.Find(key);
            if (whole > 0 && definition != null)
            {
                inventory.ServerAddOrDrop(definition.Create(whole));
            }
        }

        private void WearTool(ItemDefinition tool)
        {
            if (tool == null || !tool.HasDurability || weapons.ActiveSlot < 0)
            {
                return;
            }

            int slot = weapons.ActiveSlot;
            ItemStack stack = inventory.GetSlot(slot);
            if (stack.Id != tool.Id)
            {
                return;
            }

            stack.Data = (ushort)Mathf.Min(stack.Data + 1, ushort.MaxValue);
            if (stack.Data >= tool.ToolDurability)
            {
                inventory.SetSlot(slot, ItemStack.Empty);
                inventory.ServerMessage("Je gereedschap is kapot.");
                BrokeRpc();
                return;
            }

            inventory.SetSlot(slot, stack);
        }

        [Rpc(SendTo.Owner)]
        private void BrokeRpc()
        {
            SweepSounds.Play("gather.break", 0.9f);
        }

        [Rpc(SendTo.NotOwner)]
        private void HitFxRpc(byte kind, int index, bool ore, Vector3 point, bool hand)
        {
            if (kind == (byte)HarvestKind.Tree && WorldHarvest.Instance != null)
            {
                WorldHarvest.Instance.Shake(index);
            }

            Effects((HarvestKind)kind, ore, point, Vector3.up, hand);
        }

        private static void Effects(HarvestKind kind, bool ore, Vector3 point, Vector3 normal, bool hand)
        {
            if (kind == HarvestKind.Tree)
            {
                SweepSounds.PlayAt(hand ? "gather.hand" : "gather.wood", point, 0.9f);
                GatherEffects.Chips(point, normal, new Color(0.55f, 0.42f, 0.28f), hand ? 4 : 9);
            }
            else
            {
                SweepSounds.PlayAt(hand ? "gather.hand" : "gather.stone", point, 0.9f);
                GatherEffects.Chips(point, normal, ore ? new Color(0.5f, 0.38f, 0.3f) : new Color(0.5f, 0.5f, 0.5f), hand ? 4 : 10);
            }
        }

        // ---------------------------------------------------------------- first-person tool

        private void UpdateToolModel(ItemDefinition tool)
        {
            ushort id = tool != null && tool.Model != null && !weapons.Health.IsDead ? tool.Id : (ushort)0;
            if (id == toolModelId)
            {
                return;
            }

            toolModelId = id;
            if (toolModel != null)
            {
                Destroy(toolModel);
                toolModel = null;
            }

            if (id == 0 || controller.Look.PlayerCamera == null)
            {
                return;
            }

            if (toolHolder == null)
            {
                toolHolder = new GameObject("ToolViewmodel").transform;
                toolHolder.SetParent(controller.Look.PlayerCamera.transform, false);
                toolHolder.localScale = Vector3.one * 0.8f;
            }

            toolModel = Instantiate(tool.Model, toolHolder, false);
            toolModel.transform.localPosition = tool.HoldOffset;
            toolModel.transform.localRotation = Quaternion.Euler(tool.HoldRotation);
            foreach (Transform child in toolModel.GetComponentsInChildren<Transform>(true))
            {
                if (viewmodelLayer >= 0)
                {
                    child.gameObject.layer = viewmodelLayer;
                }
            }

            foreach (Renderer renderer in toolModel.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            foreach (Collider collider in toolModel.GetComponentsInChildren<Collider>(true))
            {
                Destroy(collider);
            }
        }

        private void AnimateTool()
        {
            if (toolHolder == null)
            {
                return;
            }

            // Rest pose low on the right; a swing lifts it back, chops forward and comes back.
            Vector3 rest = new Vector3(0.3f, -0.42f, 0.5f);
            float t = Mathf.Clamp01((Time.time - swingStart) / Mathf.Max(0.05f, swingLength));
            float pitch;
            if (t < 0.3f)
            {
                pitch = -Mathf.SmoothStep(0f, 35f, t / 0.3f);
            }
            else if (t < ImpactAt)
            {
                pitch = Mathf.Lerp(-35f, 55f, (t - 0.3f) / (ImpactAt - 0.3f));
            }
            else
            {
                pitch = Mathf.Lerp(55f, 0f, Mathf.SmoothStep(0f, 1f, (t - ImpactAt) / (1f - ImpactAt)));
            }

            float bob = controller.Motor != null && controller.Motor.IsSprinting ? Mathf.Sin(Time.time * 12f) * 0.01f : 0f;
            toolHolder.localPosition = rest + new Vector3(0f, bob + pitch * 0.0012f, pitch > 0f ? pitch * 0.0015f : 0f);
            toolHolder.localRotation = Quaternion.Euler(pitch, -8f, 0f);
        }
    }
}
