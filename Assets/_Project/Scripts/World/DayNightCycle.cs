using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Drives sun, moon, sky, stars, ambient light and fog colour from the shared <see cref="WorldClock"/>.
    /// One directional light is the sun by day and the moon by night (swapped while both are dark),
    /// so URP keeps a single shadow-casting main light.
    /// </summary>
    public sealed class DayNightCycle : MonoBehaviour
    {
        private static readonly Color WarmSun = new Color(1f, 0.6f, 0.36f);
        private static readonly Color MoonLight = new Color(0.62f, 0.71f, 0.92f);

        private static readonly Color NightZenith = new Color(0.006f, 0.01f, 0.024f);
        private static readonly Color NightHorizon = new Color(0.026f, 0.036f, 0.062f);
        private static readonly Color NightGround = new Color(0.018f, 0.022f, 0.03f);
        private static readonly Color TwilightZenith = new Color(0.12f, 0.18f, 0.38f);
        private static readonly Color GoldenHorizon = new Color(0.98f, 0.6f, 0.38f);

        private static readonly Color NightReflection = new Color(0.045f, 0.055f, 0.085f);
        private static readonly Color GoldenReflection = new Color(0.95f, 0.62f, 0.45f);
        private static readonly int SkyTintId = Shader.PropertyToID("_SweepSkyTint");
        private static readonly Color NightAmbientSky = new Color(0.05f, 0.065f, 0.11f);
        private static readonly Color NightAmbientEquator = new Color(0.038f, 0.045f, 0.065f);
        private static readonly Color NightAmbientGround = new Color(0.02f, 0.021f, 0.026f);
        private static readonly Color TwilightAmbientSky = new Color(0.36f, 0.32f, 0.42f);
        private static readonly Color TwilightAmbientEquator = new Color(0.46f, 0.34f, 0.3f);

        private static readonly Color NightFog = new Color(0.03f, 0.038f, 0.058f);
        private static readonly Color WarmFog = new Color(0.86f, 0.63f, 0.5f);

        private static readonly Color NightCloud = new Color(0.07f, 0.08f, 0.1f);
        private static readonly Color NightCloudShade = new Color(0.035f, 0.04f, 0.052f);
        private static readonly Color GoldenCloud = new Color(1f, 0.76f, 0.6f);
        private static readonly Color GoldenCloudShade = new Color(0.56f, 0.45f, 0.5f);

        private WorldSettings settings;
        private Material skyMaterial;
        private Color dayZenith;
        private Color dayHorizon;
        private Color dayGround;
        private Color dayCloud;
        private Color dayCloudShade;
        private float daySunGlow;
        private float lastEnvironmentUpdate = -100f;
        private float lastEnvironmentDay = -1f;
        private bool refreshAgain;

        public float DayFactor { get; private set; } = 1f;

        public void Init(WorldSettings worldSettings)
        {
            settings = worldSettings;
        }

        private void CaptureSky(Material material)
        {
            skyMaterial = material;
            if (material == null)
            {
                return;
            }

            dayZenith = material.HasProperty("_ZenithColor") ? material.GetColor("_ZenithColor") : new Color(0.2f, 0.45f, 0.85f);
            dayHorizon = material.HasProperty("_HorizonColor") ? material.GetColor("_HorizonColor") : new Color(0.62f, 0.78f, 0.94f);
            dayGround = material.HasProperty("_GroundColor") ? material.GetColor("_GroundColor") : new Color(0.5f, 0.58f, 0.64f);
            dayCloud = material.HasProperty("_CloudColor") ? material.GetColor("_CloudColor") : Color.white;
            dayCloudShade = material.HasProperty("_CloudShade") ? material.GetColor("_CloudShade") : new Color(0.66f, 0.72f, 0.82f);
            daySunGlow = material.HasProperty("_SunGlow") ? material.GetFloat("_SunGlow") : 0.6f;
        }

        private void LateUpdate()
        {
            if (settings == null)
            {
                return;
            }

            if (RenderSettings.skybox != skyMaterial)
            {
                CaptureSky(RenderSettings.skybox);
            }

            float cycle = WorldClock.Cycle;
            bool day = cycle < WorldClock.DaySeconds;
            float t = day ? cycle / WorldClock.DaySeconds : (cycle - WorldClock.DaySeconds) / WorldClock.NightSeconds;
            float arc = Mathf.Sin(t * Mathf.PI);

            // The light "points" along its azimuth: the sun rises in the east, peaks in the south, sets in the west.
            float sunElevation = day ? arc * 58f : -arc * 40f;
            float sunAzimuth = day ? 270f + t * 180f : 90f + t * 180f;
            float moonElevation = day ? -arc * 40f : arc * 45f;
            float moonAzimuth = day ? 90f + t * 180f : 270f + t * 180f;
            Quaternion sunRotation = Quaternion.Euler(sunElevation, sunAzimuth, 0f);
            Quaternion moonRotation = Quaternion.Euler(Mathf.Max(moonElevation, 2f), moonAzimuth, 0f);

            float dayFactor = Smooth(-4f, 8f, sunElevation);
            float warm = (1f - Smooth(0f, 18f, sunElevation)) * Smooth(-9f, 0f, sunElevation);
            float night = 1f - Smooth(-14f, -2f, sunElevation);
            DayFactor = dayFactor;

            Light light = RenderSettings.sun;
            if (light != null)
            {
                if (sunElevation > -3f)
                {
                    light.transform.rotation = sunRotation;
                    light.color = Color.Lerp(settings.SunColor, WarmSun, warm);
                    light.intensity = settings.SunIntensity * Smooth(-2f, 10f, sunElevation);
                    light.shadowStrength = 1f;
                }
                else
                {
                    light.transform.rotation = moonRotation;
                    light.color = MoonLight;
                    light.intensity = 0.17f * Smooth(-6f, -14f, sunElevation) * Smooth(0f, 12f, moonElevation);
                    light.shadowStrength = 0.75f;
                }

                LightShadows wanted = light.intensity > 0.01f ? LightShadows.Soft : LightShadows.None;
                if (light.shadows != wanted)
                {
                    light.shadows = wanted;
                }
            }

            RenderSettings.ambientSkyColor = Color.Lerp(Color.Lerp(NightAmbientSky, settings.AmbientSky, dayFactor), TwilightAmbientSky, warm * 0.45f);
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(NightAmbientEquator, settings.AmbientEquator, dayFactor), TwilightAmbientEquator, warm * 0.45f);
            RenderSettings.ambientGroundColor = Color.Lerp(NightAmbientGround, settings.AmbientGround, dayFactor);
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(NightFog, settings.FogColor, dayFactor), WarmFog, warm * 0.55f);

            if (skyMaterial != null)
            {
                Vector3 sunDirection = -(sunRotation * Vector3.forward);
                Vector3 moonDirection = -(Quaternion.Euler(moonElevation, moonAzimuth, 0f) * Vector3.forward);
                skyMaterial.SetVector("_SunDirection", sunDirection);
                skyMaterial.SetVector("_MoonDirection", moonDirection);
                skyMaterial.SetColor("_SunColor", Color.Lerp(settings.SunColor, new Color(1f, 0.55f, 0.3f), warm));
                skyMaterial.SetFloat("_SunGlow", Mathf.Lerp(daySunGlow, 1.25f, warm) * Mathf.Max(dayFactor, warm));
                skyMaterial.SetColor("_ZenithColor", Color.Lerp(Color.Lerp(NightZenith, dayZenith, dayFactor), TwilightZenith, warm * 0.4f));
                skyMaterial.SetColor("_HorizonColor", Color.Lerp(Color.Lerp(NightHorizon, dayHorizon, dayFactor), GoldenHorizon, warm * 0.85f));
                skyMaterial.SetColor("_GroundColor", Color.Lerp(NightGround, dayGround, dayFactor));
                skyMaterial.SetColor("_CloudColor", Color.Lerp(Color.Lerp(NightCloud, dayCloud, dayFactor), GoldenCloud, warm * 0.7f));
                skyMaterial.SetColor("_CloudShade", Color.Lerp(Color.Lerp(NightCloudShade, dayCloudShade, dayFactor), GoldenCloudShade, warm * 0.7f));
                skyMaterial.SetFloat("_StarIntensity", night * 1.3f);
                skyMaterial.SetFloat("_StarRotation", cycle * 0.0004f);
            }

            // Baked sky reflections (water) are dimmed and tinted to match the current sky.
            Color reflectionTint = Color.Lerp(Color.Lerp(NightReflection, Color.white, dayFactor), GoldenReflection, warm * 0.6f);
            reflectionTint.a = 1f;
            Shader.SetGlobalColor(SkyTintId, reflectionTint);

            // Reflections and the ambient probe follow the sky, refreshed only when the light really changed.
            // After a jump in time (admin command, joining) one refresh can still pick up the old colours, so a second one follows.
            float mood = dayFactor + warm * 0.5f;
            bool changed = Mathf.Abs(mood - lastEnvironmentDay) > 0.04f;
            if ((changed || refreshAgain) && Time.unscaledTime - lastEnvironmentUpdate > 2f)
            {
                refreshAgain = changed;
                lastEnvironmentDay = mood;
                lastEnvironmentUpdate = Time.unscaledTime;
                DynamicGI.UpdateEnvironment();
            }
        }

        private void OnDestroy()
        {
            Shader.SetGlobalColor(SkyTintId, Color.clear);
        }

        private static float Smooth(float edge0, float edge1, float value)
        {
            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
