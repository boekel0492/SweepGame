using System;
using System.Collections.Generic;
using Sweep.Items;
using UnityEngine;

namespace Sweep.Building
{
    /// <summary>
    /// Server side upkeep and decay. Every tick each territory core pays the hourly upkeep of the pieces in its
    /// radius from its own storage (share of each piece's tier cost, BuildingTierDefinition.UpkeepPerHour). Pieces in
    /// the radius of a core that could pay don't decay; every other piece loses health over its tier's DecayHours
    /// once it is older than BuildingRules.DecayDelayMinutes. Runs only while the server runs.
    /// </summary>
    public sealed class BuildingUpkeep
    {
        private readonly BuildingManager manager;
        private readonly List<uint> scratch = new List<uint>();
        private readonly List<uint> ids = new List<uint>();
        private readonly Dictionary<string, float> perHour = new Dictionary<string, float>();
        private readonly List<BuildingLogic> paidCores = new List<BuildingLogic>();
        private float lastTick = -1f;

        public BuildingUpkeep(BuildingManager owner)
        {
            manager = owner;
        }

        /// <summary>Hourly upkeep of every piece in a claim (client and server: clients have the same records).</summary>
        public static void CostPerHour(BuildingManager manager, Vector3 center, float radius, Dictionary<string, float> output, List<uint> scratch)
        {
            output.Clear();
            if (manager == null)
            {
                return;
            }

            foreach (uint id in manager.QueryColumn(center, radius, scratch))
            {
                if (!manager.TryGet(id, out BuildingRecord record))
                {
                    continue;
                }

                BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
                if (piece == null || piece.IsDeployable)
                {
                    continue;
                }

                BuildingTierDefinition tier = BuildingDatabase.Tier(piece.Upgradeable ? record.Tier : piece.FixedTier);
                if (tier == null || tier.UpkeepPerHour <= 0f)
                {
                    continue;
                }

                foreach (BuildCost cost in BuildingDatabase.TierValue(piece, record.Tier))
                {
                    output.TryGetValue(cost.Item, out float current);
                    output[cost.Item] = current + cost.Amount * tier.UpkeepPerHour;
                }
            }
        }

        public static int Count(ItemContainer container, string item)
        {
            int total = 0;
            for (int i = 0; i < container.SlotCount; i++)
            {
                ItemStack stack = container.GetSlot(i);
                if (!stack.IsEmpty && stack.Definition != null && stack.Definition.Key == item)
                {
                    total += stack.Amount;
                }
            }

            return total;
        }

        private static int Take(ItemContainer container, string item, int amount)
        {
            int taken = 0;
            for (int i = container.SlotCount - 1; i >= 0 && taken < amount; i--)
            {
                ItemStack stack = container.GetSlot(i);
                if (stack.IsEmpty || stack.Definition == null || stack.Definition.Key != item)
                {
                    continue;
                }

                int use = Mathf.Min(stack.Amount, amount - taken);
                container.SetSlot(i, stack.WithAmount(stack.Amount - use));
                taken += use;
            }

            return taken;
        }

        public void Tick()
        {
            BuildingRules rules = BuildingDatabase.RulesOrDefault;
            if (lastTick < 0f)
            {
                lastTick = Time.time;
                return;
            }

            if (Time.time - lastTick < rules.UpkeepTickSeconds)
            {
                return;
            }

            // Seconds since the last tick, capped so a long hitch doesn't wipe bases in one go.
            float seconds = Mathf.Min(Time.time - lastTick, rules.UpkeepTickSeconds * 2f);
            lastTick = Time.time;

            paidCores.Clear();
            foreach (BuildingLogic core in BuildingLogic.All)
            {
                if (core == null || !core.IsSpawned || !core.IsCore || core.Container == null)
                {
                    continue;
                }

                PayUpkeep(core, seconds);
                if (core.Paid)
                {
                    paidCores.Add(core);
                }
            }

            ApplyDecay(rules, seconds);
        }

        private void PayUpkeep(BuildingLogic core, float seconds)
        {
            CostPerHour(manager, core.Center, core.Radius, perHour, scratch);
            bool paid = true;
            float hours = float.MaxValue;
            foreach (KeyValuePair<string, float> cost in perHour)
            {
                core.Debt.TryGetValue(cost.Key, out float owed);
                owed += cost.Value * seconds / 3600f;
                int whole = Mathf.FloorToInt(owed);
                if (whole > 0)
                {
                    int taken = Take(core.Container, cost.Key, whole);
                    owed -= taken;
                    if (taken < whole)
                    {
                        paid = false;
                    }
                }

                core.Debt[cost.Key] = Mathf.Min(owed, 1f);
                float left = Count(core.Container, cost.Key) + (1f - core.Debt[cost.Key]);
                hours = Mathf.Min(hours, left / Mathf.Max(0.0001f, cost.Value));
            }

            core.Paid = paid;
            core.ProtectedHours = perHour.Count == 0 ? -1f : (paid ? hours : 0f);
        }

        private bool Protected(Vector3 position)
        {
            foreach (BuildingLogic core in paidCores)
            {
                Vector3 offset = position - core.Center;
                offset.y = 0f;
                if (offset.sqrMagnitude <= core.Radius * core.Radius)
                {
                    return true;
                }
            }

            return false;
        }

        private void ApplyDecay(BuildingRules rules, float seconds)
        {
            long now = DateTime.UtcNow.Ticks;
            long delay = TimeSpan.FromMinutes(rules.DecayDelayMinutes).Ticks;
            ids.Clear();
            foreach (BuildingRecord record in manager.All)
            {
                ids.Add(record.Id);
            }

            foreach (uint id in ids)
            {
                if (!manager.TryGet(id, out BuildingRecord record) || now - record.Placed < delay || Protected(record.Position))
                {
                    continue;
                }

                BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
                if (piece == null)
                {
                    continue;
                }

                BuildingTierDefinition tier = BuildingDatabase.Tier(piece.Upgradeable ? record.Tier : piece.FixedTier);
                float hours = tier != null ? Mathf.Max(0.05f, tier.DecayHours) : 3f;
                float max = BuildingDatabase.MaxHealth(piece, record.Tier);
                manager.ServerDecay(id, max * seconds / (hours * 3600f));
            }
        }
    }
}
