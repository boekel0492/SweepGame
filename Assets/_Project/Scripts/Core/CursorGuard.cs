using UnityEngine;

namespace Sweep.Core
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class CursorGuard : MonoBehaviour
    {
        private static CursorGuard instance;
        private static Texture2D arrow;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (instance != null)
            {
                return;
            }

            GameObject host = new GameObject("CursorGuard");
            host.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(host);
            instance = host.AddComponent<CursorGuard>();
        }

        private void Start()
        {
            ApplyArrow();
        }

        private void LateUpdate()
        {
            if (Cursor.lockState != CursorLockMode.Locked && !Cursor.visible)
            {
                Cursor.visible = true;
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                return;
            }

            ApplyArrow();
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private static void ApplyArrow()
        {
            if (arrow == null)
            {
                arrow = CreateArrow();
            }

            Cursor.SetCursor(arrow, new Vector2(1f, 1f), CursorMode.Auto);
        }

        private static Texture2D CreateArrow()
        {
            const int size = 32;
            Vector2[] shape =
            {
                new Vector2(1f, 1f), new Vector2(1f, 23f), new Vector2(6.5f, 18f), new Vector2(10.5f, 27f),
                new Vector2(14f, 25.5f), new Vector2(10f, 16.5f), new Vector2(17f, 16.5f)
            };

            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float coverage = 0f;
                    float edge = 0f;
                    for (int sy = 0; sy < 4; sy++)
                    {
                        for (int sx = 0; sx < 4; sx++)
                        {
                            Vector2 point = new Vector2(x + (sx + 0.5f) / 4f, y + (sy + 0.5f) / 4f);
                            float distance = SignedDistance(point, shape);
                            if (distance < -1.3f)
                            {
                                coverage += 1f / 16f;
                            }
                            else if (distance < 0.2f)
                            {
                                edge += 1f / 16f;
                            }
                        }
                    }

                    float alpha = Mathf.Clamp01(coverage + edge);
                    Color color = alpha > 0f ? Color.Lerp(new Color(0.05f, 0.05f, 0.06f), new Color(0.96f, 0.95f, 0.93f), coverage / alpha) : Color.clear;
                    color.a = alpha;
                    pixels[(size - 1 - y) * size + x] = color;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static float SignedDistance(Vector2 point, Vector2[] polygon)
        {
            bool inside = false;
            float best = float.MaxValue;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                Vector2 a = polygon[j];
                Vector2 b = polygon[i];
                if ((b.y > point.y) != (a.y > point.y) && point.x < (a.x - b.x) * (point.y - b.y) / (a.y - b.y) + b.x)
                {
                    inside = !inside;
                }

                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(point, a + ab * t));
            }

            return inside ? -best : best;
        }
    }
}
