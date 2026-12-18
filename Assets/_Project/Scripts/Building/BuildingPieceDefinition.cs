using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Building
{
    [CreateAssetMenu(menuName = "Sweep/Building Piece")]
    public sealed class BuildingPieceDefinition : ScriptableObject
    {
        [Header("Basis")]
        public ushort Id;
        public string Key;
        public string DisplayName;
        [TextArea] public string Description;
        public BuildCategory Category;
        public BuildKind Kind;
        public BuildShape Shape;

        [Header("Vorm")]
        public float Height = 3f;               // walls, pillars: how high the top edge is
        public BuildOpening Opening;             // walls: the opening they have; doors: the opening they fit
        public Vector3 BoundsCenter;            // local overlap box, for placement checks
        public Vector3 BoundsSize = new Vector3(3f, 3f, 3f);

        [Header("Kosten en sterkte")]
        public List<BuildCost> Cost = new List<BuildCost>(); // to place (at Twig, or the fixed tier)
        public float CostScale = 1f;            // tier upgrade costs are multiplied by this
        public float HealthScale = 1f;
        public bool Upgradeable = true;          // doors and deployables keep their tier
        public BuildTier FixedTier = BuildTier.Twig;

        [Header("Deployable")]
        public DeployLogic Logic;                // networked logic next to the piece (container, territory)
        public int StorageSlots;                 // container size for Storage / TerritoryCore
        public bool AllowGround;                 // may stand on the terrain instead of a foundation/floor
        public bool NeedsWorkbench;              // can only be placed within BuildingRules.WorkbenchRange of a workbench
        public bool Lockable;                    // doors, boxes, core: the hammer can put a lock on it

        [Header("Weergave")]
        public GameObject[] TierPrefabs = new GameObject[5];
        public Vector3[] DrawingLines = new Vector3[0];   // technical drawing: pairs of points (piece space)
        public Vector3[] DrawingNormals = new Vector3[0]; // per point: normal of the face on either side
        public Vector3 DrawingSize = new Vector3(3f, 3f, 3f); // overall size, for the dimension labels

        public bool IsCell => Kind == BuildKind.Foundation || Kind == BuildKind.Floor || Kind == BuildKind.Roof || Kind == BuildKind.Ramp;
        public bool IsEdge => Kind == BuildKind.Wall;
        public bool IsDeployable => Kind == BuildKind.Deployable;

        public GameObject PrefabFor(BuildTier tier)
        {
            int index = Mathf.Clamp((int)(Upgradeable ? tier : FixedTier), 0, TierPrefabs.Length - 1);
            for (int i = index; i >= 0; i--)
            {
                if (TierPrefabs[i] != null)
                {
                    return TierPrefabs[i];
                }
            }

            return null;
        }
    }
}
