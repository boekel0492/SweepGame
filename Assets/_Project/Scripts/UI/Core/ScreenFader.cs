using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Core
{
    /// <summary>Full-screen black veil on top of everything, used between scenes.</summary>
    public sealed class ScreenFader : MonoBehaviour
    {
        public float Duration = 0.22f;

        VisualElement _veil;
        float _alpha;

        public static ScreenFader Create(Transform parent, PanelSettings panel)
        {
            var go = new GameObject("ScreenFader");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.sortingOrder = 100;
            var fader = go.AddComponent<ScreenFader>();
            go.SetActive(true);
            fader.Build(doc.rootVisualElement);
            return fader;
        }

        void Build(VisualElement root)
        {
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = 0; root.style.top = 0; root.style.right = 0; root.style.bottom = 0;
            _veil = new VisualElement { name = "fade-veil" };
            _veil.style.position = Position.Absolute;
            _veil.style.left = 0; _veil.style.top = 0; _veil.style.right = 0; _veil.style.bottom = 0;
            _veil.style.backgroundColor = new Color(0.03f, 0.035f, 0.04f, 1f);
            root.Add(_veil);
            // Start black so the first scene fades in instead of popping.
            SetAlpha(1f);
        }

        public IEnumerator FadeOut() => FadeTo(1f);
        public IEnumerator FadeIn() => FadeTo(0f);

        IEnumerator FadeTo(float target)
        {
            float start = _alpha;
            float t = 0f;
            _veil.pickingMode = PickingMode.Position; // block clicks while fading
            while (t < Duration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / Duration);
                SetAlpha(Mathf.Lerp(start, target, k * k * (3f - 2f * k)));
                yield return null;
            }
            SetAlpha(target);
        }

        public void SetAlpha(float a)
        {
            _alpha = a;
            if (_veil == null) return;
            _veil.style.opacity = a;
            _veil.pickingMode = a > 0.01f ? PickingMode.Position : PickingMode.Ignore;
            _veil.style.display = a > 0.001f ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
