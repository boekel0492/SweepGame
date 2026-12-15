using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.Core
{
    /// <summary>Small FPS readout in the top-right corner. Toggled by the "Show FPS" setting.</summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        Label _label;
        float _accum;
        int _frames;

        public static FpsCounter Create(Transform parent, PanelSettings panel)
        {
            var go = new GameObject("FpsCounter");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.sortingOrder = 10;
            var counter = go.AddComponent<FpsCounter>();
            go.SetActive(true);
            counter.Build(doc.rootVisualElement);
            return counter;
        }

        void Build(VisualElement root)
        {
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = 0; root.style.top = 0; root.style.right = 0; root.style.bottom = 0;
            _label = new Label("— FPS") { pickingMode = PickingMode.Ignore };
            var s = _label.style;
            s.position = Position.Absolute;
            s.right = 16; s.top = 12;
            s.paddingLeft = 8; s.paddingRight = 8; s.paddingTop = 4; s.paddingBottom = 4;
            s.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
            s.borderTopLeftRadius = 6; s.borderTopRightRadius = 6; s.borderBottomLeftRadius = 6; s.borderBottomRightRadius = 6;
            s.color = new Color(0.93f, 0.92f, 0.9f);
            s.fontSize = 13;
            var overlayStyle = Resources.Load<StyleSheet>("Sweep/SweepOverlay");
            if (overlayStyle != null) root.styleSheets.Add(overlayStyle);
            _label.AddToClassList("fw-bold");
            root.Add(_label);
            SetVisible(false);
        }

        public void SetVisible(bool visible)
        {
            if (_label != null) _label.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            enabled = visible;
        }

        void Update()
        {
            _accum += Time.unscaledDeltaTime;
            _frames++;
            if (_accum < 0.5f) return;
            _label.text = $"{Mathf.RoundToInt(_frames / _accum)} FPS";
            _accum = 0f;
            _frames = 0;
        }
    }
}
