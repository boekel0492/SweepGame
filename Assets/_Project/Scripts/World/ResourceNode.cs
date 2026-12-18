using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>A mineable stone or metal ore rock. Index is its place in WorldData.Nodes (same on every machine).</summary>
    public sealed class ResourceNode : MonoBehaviour
    {
        public int Index;
        public NodeKind Kind;
    }
}
