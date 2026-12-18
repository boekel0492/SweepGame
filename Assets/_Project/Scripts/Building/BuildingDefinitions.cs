using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Building
{
    public enum BuildCategory : byte
    {
        Foundations = 0,
        Floors = 1,
        Walls = 2,
        Doorways = 3,
        Windows = 4,
        Roofs = 5,
        Stairs = 6,
        Ramps = 7,
        Supports = 8,
        Doors = 9,
        Storage = 10,
        Utility = 11,
        Defensive = 12,
        Furniture = 13
    }

    /// <summary>How a piece attaches: the snapping rules in BuildingSnap work per kind.</summary>
    public enum BuildKind : byte
    {
        Foundation = 0,   // cell on the ground, top at local y = 0
        Floor = 1,        // cell on wall tops or next to other floors
        Wall = 2,         // stands on a cell edge, pivot at the bottom centre of the edge
        Roof = 3,         // cell on wall tops, sloped
        Stairs = 4,       // inside a square cell, on its top
        Pillar = 5,       // on a cell corner
        FoundationSteps = 6, // against the outside of a foundation edge
        Door = 7,         // inside a wall opening
        Ramp = 8,         // cell next to a foundation/floor edge, rising away from it
        Deployable = 9    // free standing object on a foundation/floor top (or the ground when allowed)
    }

    /// <summary>What a deployable does besides standing there: its networked logic object.</summary>
    public enum DeployLogic : byte
    {
        None = 0,
        Storage = 1,       // an item container
        TerritoryCore = 2, // building rights in a radius + upkeep storage
        Smelter = 3        // burns fuel to turn ore into metal (BuildingRules.Smelting)
    }

    /// <summary>One smelting step: InputAmount of Input becomes OutputAmount of Output in Seconds.</summary>
    [Serializable]
    public sealed class SmeltRecipe
    {
        public string Input;
        public int InputAmount = 1;
        public string Output;
        public int OutputAmount = 1;
        public float Seconds = 2f;

        public SmeltRecipe()
        {
        }

        public SmeltRecipe(string input, int inputAmount, string output, int outputAmount, float seconds)
        {
            Input = input;
            InputAmount = inputAmount;
            Output = output;
            OutputAmount = outputAmount;
            Seconds = seconds;
        }
    }

    public enum BuildShape : byte
    {
        Square = 0,
        Triangle = 1
    }

    /// <summary>What a wall opening takes (and what a door needs).</summary>
    public enum BuildOpening : byte
    {
        None = 0,
        Doorway = 1,
        Window = 2,
        Frame = 3   // large opening for garage doors
    }

    public enum BuildTier : byte
    {
        Twig = 0,
        Wood = 1,
        Stone = 2,
        Metal = 3,
        Armored = 4
    }

    [Serializable]
    public struct BuildCost
    {
        public string Item;   // ItemDefinition key
        public int Amount;

        public BuildCost(string item, int amount)
        {
            Item = item;
            Amount = amount;
        }
    }

    [Serializable]
    public sealed class BuildingTierDefinition
    {
        public BuildTier Tier;
        public string DisplayName;
        [TextArea] public string Description;
        public float Health = 10f;
        public List<BuildCost> UpgradeCost = new List<BuildCost>(); // for a piece with CostScale 1
        public float RepairCostFraction = 0.25f; // of the upgrade cost, for a full repair
        public float UpkeepPerHour = 0.1f;       // share of this tier's cost paid per hour from a territory core
        public float DecayHours = 3f;            // full health to nothing when nothing pays its upkeep
        public bool NeedsWorkbench;              // upgrading to this tier needs a workbench within BuildingRules.WorkbenchRange
        public Color BlueprintTint = Color.white;
    }

    [Serializable]
    public sealed class BuildingRules
    {
        [Header("Plaatsen")]
        public float CellSize = 3f;
        public float PlaceRange = 6f;
        public float ServerTolerance = 1.5f;
        public float FoundationDepth = 2.5f;     // how far a foundation's skirt reaches into the ground
        public float FoundationMaxGap = 2.3f;    // lowest corner may be at most this far below the top
        public float FoundationMinLift = 0.15f;  // top at least this far above the highest corner
        public float RemoveWindowMinutes = 10f;  // owner may pick a piece back up this long after placing it
        public float RemoveRefund = 0.5f;

        [Header("Hamer")]
        public float RepairPerHit = 0.1f;        // share of max health per hammer hit
        public float HammerInterval = 0.6f;
        public float RecentDamageBlock = 30f;    // no repairs this many seconds after damage

        [Header("Territorium en onderhoud")]
        public float TerritoryRadius = 30f;      // building rights around a territory core (horizontal)
        public int MaxAuthorized = 16;
        public float UpkeepTickSeconds = 60f;    // how often upkeep is taken and decay is applied
        public float DecayDelayMinutes = 30f;    // a new piece outside any paid territory starts decaying after this
        public string[] UpkeepItems = { "hout", "steen", "metaalfragmenten", "hoogwaardig_metaal" };

        [Header("Werkbank, sloten, slaapzak")]
        public string WorkbenchKey = "workbench";
        public string SleepingBagKey = "sleeping_bag";
        public float WorkbenchRange = 30f;       // horizontal distance from a workbench for pieces/tiers that need one
        public List<BuildCost> LockCost = new List<BuildCost> { new BuildCost("metaalfragmenten", 75) };
        public float SleepingBagCooldown = 120f; // seconds between respawns at the same bag

        [Header("Smelten")]
        public string FuelItem = "hout";
        public float FuelSeconds = 2f;           // one unit of fuel burns this long
        public List<SmeltRecipe> Smelting = new List<SmeltRecipe>
        {
            new SmeltRecipe("metaalerts", 1, "metaalfragmenten", 1, 2f),
            new SmeltRecipe("metaalfragmenten", 10, "hoogwaardig_metaal", 1, 10f)
        };

        [Header("Opslaan")]
        public float SaveIntervalSeconds = 30f;
    }
}
