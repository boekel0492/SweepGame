using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Building
{
    /// <summary>All building pieces and tiers; built by Editor/BuildingBuilder, loaded from Resources.</summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class BuildingDatabase : ScriptableObject
    {
        public const string ResourcePath = "Sweep/BuildingDatabase";

        public List<BuildingPieceDefinition> Pieces = new List<BuildingPieceDefinition>();
        public List<BuildingTierDefinition> Tiers = new List<BuildingTierDefinition>();
        public BuildingRules Rules = new BuildingRules();
        public Material GhostMaterial;
        public GameObject LogicPrefab;           // NetworkObject with ItemContainer + BuildingLogic (deployables)

        private static BuildingDatabase instance;
        private Dictionary<ushort, BuildingPieceDefinition> byId;

        public static BuildingDatabase Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Resources.Load<BuildingDatabase>(ResourcePath);
                }

                return instance;
            }
        }

        public static BuildingPieceDefinition Get(ushort id)
        {
            BuildingDatabase database = Instance;
            if (database == null)
            {
                return null;
            }

            if (database.byId == null || database.byId.Count != database.Pieces.Count)
            {
                database.byId = new Dictionary<ushort, BuildingPieceDefinition>();
                foreach (BuildingPieceDefinition piece in database.Pieces)
                {
                    if (piece != null)
                    {
                        database.byId[piece.Id] = piece;
                    }
                }
            }

            database.byId.TryGetValue(id, out BuildingPieceDefinition result);
            return result;
        }

        public static BuildingTierDefinition Tier(BuildTier tier)
        {
            BuildingDatabase database = Instance;
            if (database == null)
            {
                return null;
            }

            foreach (BuildingTierDefinition definition in database.Tiers)
            {
                if (definition.Tier == tier)
                {
                    return definition;
                }
            }

            return null;
        }

        public static BuildingRules RulesOrDefault => Instance != null && Instance.Rules != null ? Instance.Rules : new BuildingRules();

        public static float MaxHealth(BuildingPieceDefinition piece, BuildTier tier)
        {
            BuildingTierDefinition definition = Tier(piece.Upgradeable ? tier : piece.FixedTier);
            return (definition != null ? definition.Health : 100f) * Mathf.Max(0.05f, piece.HealthScale);
        }

        /// <summary>The cost a piece's upkeep is based on: what its current tier cost to build or upgrade to.</summary>
        public static List<BuildCost> TierValue(BuildingPieceDefinition piece, BuildTier tier)
        {
            if (!piece.Upgradeable || tier == BuildTier.Twig)
            {
                return piece.Cost;
            }

            return UpgradeCost(piece, tier);
        }

        /// <summary>What it costs to bring a piece to this tier (scaled by the piece's size).</summary>
        public static List<BuildCost> UpgradeCost(BuildingPieceDefinition piece, BuildTier tier)
        {
            List<BuildCost> costs = new List<BuildCost>();
            BuildingTierDefinition definition = Tier(tier);
            if (definition == null)
            {
                return costs;
            }

            foreach (BuildCost cost in definition.UpgradeCost)
            {
                costs.Add(new BuildCost(cost.Item, Mathf.Max(1, Mathf.RoundToInt(cost.Amount * piece.CostScale))));
            }

            return costs;
        }
    }
}
