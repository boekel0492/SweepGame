using UnityEngine;

namespace Sweep.Player
{
    public enum SurfaceType
    {
        Default,
        Grass,
        Dirt,
        Gravel,
        Concrete,
        Wood,
        Metal,
        Sand,
        Snow
    }

    public sealed class SurfaceMaterial : MonoBehaviour
    {
        [SerializeField] private SurfaceType surface = SurfaceType.Default;

        public SurfaceType Surface
        {
            get => surface;
            set => surface = value;
        }
    }
}
