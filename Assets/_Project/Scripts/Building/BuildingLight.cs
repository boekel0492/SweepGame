using Sweep.WorldGen;
using UnityEngine;

namespace Sweep.Building
{
    /// <summary>
    /// Sits on a placed lantern's model (built by BuildingBuilder). Turns the light and the glowing glass on at night
    /// and off by day, following the server-synced WorldClock, so every player sees the same thing.
    /// </summary>
    public sealed class BuildingLight : MonoBehaviour
    {
        [SerializeField] private Light lamp;
        [SerializeField] private Renderer glow;
        [SerializeField] private float intensity = 2.2f;
        [SerializeField] private Color emission = new Color(1f, 0.62f, 0.3f) * 2.5f;

        private MaterialPropertyBlock block;
        private float nextCheck;
        private int state = -1;

        public void Setup(Light light, Renderer glass, float lightIntensity)
        {
            lamp = light;
            glow = glass;
            intensity = lightIntensity;
        }

        private void OnEnable()
        {
            state = -1;
            nextCheck = 0f;
        }

        private void Update()
        {
            if (Time.time < nextCheck)
            {
                return;
            }

            nextCheck = Time.time + 1f + Random.value * 0.5f;
            float hour = WorldClock.Hour;
            bool on = hour >= WorldClock.Sunset - 0.5f || hour < WorldClock.Sunrise + 0.5f;
            if ((on ? 1 : 0) == state)
            {
                return;
            }

            state = on ? 1 : 0;
            if (lamp != null)
            {
                lamp.enabled = on;
                lamp.intensity = intensity;
            }

            if (glow != null)
            {
                if (block == null)
                {
                    block = new MaterialPropertyBlock();
                }

                glow.GetPropertyBlock(block);
                block.SetColor("_EmissionColor", on ? emission : Color.black);
                glow.SetPropertyBlock(block);
            }
        }
    }
}
