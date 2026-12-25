using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Sfeer rond Blackwater: hoe dichter bij, hoe heiiger, grijzer en bewolkter. Alleen beeld en per speler; draait na
    /// DayNightCycle, die elke frame de mistkleur zet.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class HarbourMood : MonoBehaviour
    {
        private const float Near = 190f;
        private const float Far = 620f;
        private const float HazeStart = 45f;
        private const float HazeEnd = 1150f;
        private const float Cover = 0.74f;
        private static readonly int Horizon = Shader.PropertyToID("_HorizonColor");
        private static readonly int Ground = Shader.PropertyToID("_GroundColor");
        private static readonly int CloudCover = Shader.PropertyToID("_CloudCover");

        private Vector3 centre;
        private Volume volume;
        private VolumeProfile profile;
        private float baseStart;
        private float baseEnd;
        private float setStart = -1f;
        private float setEnd = -1f;
        private Material sky;
        private float baseCover;
        private float shown = -1f;

        public void Init(Vector3 position)
        {
            centre = position;
            GameObject go = new GameObject("Blackwater sfeer");
            go.transform.SetParent(transform, false);
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            ColorAdjustments color = profile.Add<ColorAdjustments>();
            color.saturation.Override(-24f);
            color.contrast.Override(16f);
            color.postExposure.Override(0.05f);
            color.colorFilter.Override(new Color(1f, 0.965f, 0.915f));
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 5f;
            volume.weight = 0f;
            volume.sharedProfile = profile;
        }

        private void LateUpdate()
        {
            Camera view = Camera.main;
            if (view == null || volume == null)
            {
                return;
            }

            // Verandert iemand de mist (grafische instellingen), dan is dat de nieuwe basis.
            if (!Mathf.Approximately(RenderSettings.fogStartDistance, setStart) || !Mathf.Approximately(RenderSettings.fogEndDistance, setEnd))
            {
                baseStart = RenderSettings.fogStartDistance;
                baseEnd = RenderSettings.fogEndDistance;
            }

            Vector3 offset = view.transform.position - centre;
            offset.y = 0f;
            float weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Near, Far, offset.magnitude));
            setStart = Mathf.Lerp(baseStart, Mathf.Min(baseStart, HazeStart), weight);
            setEnd = Mathf.Lerp(baseEnd, Mathf.Min(baseEnd, HazeEnd), weight);
            RenderSettings.fogStartDistance = setStart;
            RenderSettings.fogEndDistance = setEnd;
            Color fog = RenderSettings.fogColor;
            float grey = fog.r * 0.35f + fog.g * 0.45f + fog.b * 0.2f;
            fog = Color.Lerp(fog, new Color(grey * 0.86f, grey * 0.9f, grey * 0.94f), weight * 0.8f);
            RenderSettings.fogColor = fog;
            volume.weight = weight;

            if (RenderSettings.skybox != sky)
            {
                sky = RenderSettings.skybox;
                baseCover = sky != null && sky.HasProperty(CloudCover) ? sky.GetFloat(CloudCover) : -1f;
                shown = -1f;
            }

            // De lucht vlak boven de horizon krijgt de kleur van de nevel, anders staat er een harde streep boven zee.
            // DayNightCycle zet deze kleuren elke frame opnieuw, dus dit stapelt niet.
            if (sky != null && sky.HasProperty(Horizon))
            {
                sky.SetColor(Horizon, Color.Lerp(sky.GetColor(Horizon), fog, weight * 0.92f));
                sky.SetColor(Ground, Color.Lerp(sky.GetColor(Ground), fog, weight * 0.92f));
            }

            if (baseCover >= 0f && Mathf.Abs(shown - weight) > 0.002f)
            {
                shown = weight;
                sky.SetFloat(CloudCover, Mathf.Lerp(baseCover, Mathf.Max(baseCover, Cover), weight));
            }
        }

        private void OnDestroy()
        {
            if (sky != null && baseCover >= 0f)
            {
                sky.SetFloat(CloudCover, baseCover);
            }

            if (profile != null)
            {
                Destroy(profile);
            }
        }
    }
}
