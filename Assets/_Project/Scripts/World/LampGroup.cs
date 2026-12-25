using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Zet de lampen van een groot gebouw uit zolang de camera ver weg is. Een groot gebouw heeft er al snel honderd;
    /// zonder dit rekent elke pixel in de buurt ze allemaal na. Alleen beeld: de server doet hier niets mee.
    /// Lampen op het net van Blackwater branden zonder generator zwakker en haperen; met stroom gaan er extra lampen aan.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class LampGroup : MonoBehaviour
    {
        /// <summary>Draait de generator van Blackwater (gezet door BlackwaterSite)?</summary>
        public static bool Powered;

        /// <summary>De generator slaat net aan: alle lampen schieten heen en weer.</summary>
        public static bool Surge;

        public Light[] Lamps = new Light[0];
        [Tooltip("Lampen die alleen met stroom branden.")]
        public Light[] Extra = new Light[0];
        [Tooltip("Hangt aan het net van de centrale (het schip niet).")]
        public bool OnGrid;
        public float Distance = 45f;

        private float nextCheck;
        private float[] full;

        private void Awake()
        {
            full = new float[Lamps.Length];
            for (int i = 0; i < Lamps.Length; i++)
            {
                full[i] = Lamps[i] != null ? Lamps[i].intensity : 0f;
            }

            foreach (Light lamp in Extra)
            {
                if (lamp != null)
                {
                    lamp.enabled = false;
                }
            }
        }

        private void Update()
        {
            if (OnGrid)
            {
                Flicker();
            }

            if (Time.unscaledTime < nextCheck)
            {
                return;
            }

            nextCheck = Time.unscaledTime + 0.25f;
            Camera view = Camera.main;
            if (view == null)
            {
                return;
            }

            Vector3 eye = view.transform.position;
            Light sun = RenderSettings.sun;
            bool dusk = sun == null || sun.intensity < 0.75f; // zon laag, nacht of maan
            foreach (Light lamp in Lamps)
            {
                Show(lamp, eye, dusk, true);
            }

            foreach (Light lamp in Extra)
            {
                Show(lamp, eye, dusk, Powered);
            }
        }

        private void Show(Light lamp, Vector3 eye, bool dusk, bool live)
        {
            if (lamp == null)
            {
                return;
            }

            // Iets ruimer uit dan aan, zodat een lamp op de grens niet knippert. Verdiepingen tellen zwaarder.
            Vector3 offset = lamp.transform.position - eye;
            offset.y *= lamp.range > 15f ? 1f : 3f;
            // Grote lampen (hallen, kade) zie je 's nachts van ver; daar zijn er maar een paar van.
            float limit = (lamp.range > 15f ? Distance * 4f : Distance) + lamp.range + (lamp.enabled ? 4f : 0f);
            bool street = lamp.range > 15f && lamp.color.b < 0.4f; // straatlampen alleen in de schemer en 's nachts
            bool on = live && offset.sqrMagnitude < limit * limit && (dusk || !street);
            bool red = lamp.color.r > 0.9f && lamp.color.g < 0.2f;
            if (red && eye.y > lamp.transform.position.y + 1.5f)
            {
                on = false; // rode bunkerlamp: van boven de grond zie je die niet, maar hij scheen wel op de buitenmuren
            }

            if (lamp.enabled != on)
            {
                lamp.enabled = on;
            }

            // Rood licht schijnt anders zichtbaar door de muur de kamer ernaast in. Alleen vlakbij, want schaduw van een puntlamp is duur.
            if (red)
            {
                LightShadows shadows = on && offset.sqrMagnitude < 16f * 16f ? LightShadows.Hard : LightShadows.None;
                if (lamp.shadows != shadows)
                {
                    lamp.shadows = shadows;
                }
            }
        }

        private void Flicker()
        {
            float time = Time.time;
            float level = Powered ? 1.2f : 0.8f;
            for (int i = 0; i < Lamps.Length; i++)
            {
                Light lamp = Lamps[i];
                if (lamp == null || !lamp.enabled)
                {
                    continue;
                }

                float value = level;
                if (Surge)
                {
                    value = Mathf.PerlinNoise(time * 9f, i * 0.37f) * 1.9f - 0.35f;
                }
                else if (!Powered && i % 6 == 2)
                {
                    // Een op de zes lampen heeft een slecht contact: lang goed, dan een paar tellen haperen.
                    bool bad = Mathf.PerlinNoise(time * 0.35f, i * 3.1f) > 0.58f;
                    value = bad ? (Mathf.PerlinNoise(time * 17f, i) > 0.5f ? level : level * 0.12f) : level;
                }

                lamp.intensity = full[i] * Mathf.Max(0f, value);
            }
        }
    }
}
