using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Combat
{
    /// <summary>
    /// Raak-feedback voor de schutter (alleen lokaal): een hitmarker in het midden van het scherm
    /// en zwevende schade-getallen op de plek waar je raakte. Geel = hoofd, rood = kill.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class HitFeedback : MonoBehaviour
    {
        private const float NumberLifetime = 1.1f;
        private const float MarkerLifetime = 0.22f;

        private struct Number
        {
            public Vector3 Point;
            public float Damage;
            public HitZone Zone;
            public bool Kill;
            public float Time;
            public Vector2 Drift;
        }

        private static HitFeedback instance;
        private readonly List<Number> numbers = new List<Number>();
        private float markerTime = -10f;
        private bool markerKill;
        private bool markerHead;
        private GUIStyle style;

        /// <summary>Uit te zetten (bijv. via instellingen).</summary>
        public static bool ShowNumbers = true;

        public static void Show(Vector3 point, float damage, HitZone zone, bool kill)
        {
            if (instance == null)
            {
                GameObject host = new GameObject("HitFeedback");
                DontDestroyOnLoad(host);
                instance = host.AddComponent<HitFeedback>();
            }

            instance.markerTime = Time.time;
            instance.markerKill = kill;
            instance.markerHead = zone == HitZone.Head;
            instance.numbers.Add(new Number
            {
                Point = point,
                Damage = damage,
                Zone = zone,
                Kill = kill,
                Time = Time.time,
                Drift = new Vector2(Random.Range(-18f, 18f), 0f)
            });

            if (instance.numbers.Count > 24)
            {
                instance.numbers.RemoveAt(0);
            }
        }

        public static string ZoneName(HitZone zone)
        {
            switch (zone)
            {
                case HitZone.Head: return "HOOFD";
                case HitZone.Stomach: return "BUIK";
                case HitZone.Arm: return "ARM";
                case HitZone.Limb: return "BEEN";
                default: return "BORST";
            }
        }

        private void OnGUI()
        {
            Camera cam = Camera.main;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }

            float scale = Screen.height / 1080f;
            style.fontSize = Mathf.RoundToInt(22f * scale);

            // Hitmarker: vier streepjes om het midden.
            float markerAge = Time.time - markerTime;
            if (markerAge < MarkerLifetime)
            {
                float alpha = 1f - markerAge / MarkerLifetime;
                Color color = markerKill ? new Color(1f, 0.2f, 0.15f, alpha) : markerHead ? new Color(1f, 0.85f, 0.2f, alpha) : new Color(1f, 1f, 1f, alpha);
                DrawMarker(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), (markerKill ? 14f : 10f) * scale, 2.5f * scale, color);
            }

            if (!ShowNumbers || cam == null)
            {
                numbers.Clear();
                return;
            }

            for (int i = numbers.Count - 1; i >= 0; i--)
            {
                Number number = numbers[i];
                float age = Time.time - number.Time;
                if (age > NumberLifetime)
                {
                    numbers.RemoveAt(i);
                    continue;
                }

                Vector3 screen = cam.WorldToScreenPoint(number.Point);
                if (screen.z <= 0f)
                {
                    continue;
                }

                float t = age / NumberLifetime;
                Vector2 position = new Vector2(screen.x + number.Drift.x * t * scale, Screen.height - screen.y - 50f * scale * t);
                Color color = number.Kill ? new Color(1f, 0.25f, 0.2f) : number.Zone == HitZone.Head ? new Color(1f, 0.85f, 0.2f) : Color.white;
                color.a = 1f - t * t;
                string text = Mathf.RoundToInt(number.Damage) + (number.Zone == HitZone.Head ? "  HOOFD" : string.Empty);
                Rect rect = new Rect(position.x - 120f, position.y - 20f, 240f, 40f);

                GUI.color = new Color(0f, 0f, 0f, color.a * 0.8f);
                GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, style);
                GUI.color = color;
                GUI.Label(rect, text, style);
            }

            GUI.color = Color.white;
        }

        private static void DrawMarker(Vector2 center, float size, float thickness, Color color)
        {
            Matrix4x4 old = GUI.matrix;
            GUI.color = color;
            for (int i = 0; i < 4; i++)
            {
                GUIUtility.RotateAroundPivot(45f + 90f * i, center);
                GUI.DrawTexture(new Rect(center.x + size * 0.45f, center.y - thickness * 0.5f, size, thickness), Texture2D.whiteTexture);
                GUI.matrix = old;
            }

            GUI.color = Color.white;
        }
    }
}
