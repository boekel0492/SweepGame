using UnityEngine;

namespace Sweep.Building
{
    /// <summary>Makes a fire's point light breathe (intensity and a little range), only while it is enabled.</summary>
    public sealed class FireFlicker : MonoBehaviour
    {
        [SerializeField] private Light lamp;
        [SerializeField] private float intensity = 2.5f;
        [SerializeField] private float range = 5f;

        private float seed;

        public void Setup(Light light, float lightIntensity, float lightRange)
        {
            lamp = light;
            intensity = lightIntensity;
            range = lightRange;
        }

        private void OnEnable()
        {
            seed = Random.value * 100f;
        }

        private void Update()
        {
            if (lamp == null)
            {
                return;
            }

            float t = Time.time * 6f + seed;
            float n = Mathf.PerlinNoise(t, seed) * 0.7f + Mathf.PerlinNoise(t * 2.7f, seed + 7f) * 0.3f;
            lamp.intensity = intensity * (0.75f + n * 0.5f);
            lamp.range = range * (0.92f + n * 0.16f);
        }
    }
}
