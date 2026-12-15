using System;
using System.Collections.Generic;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Components
{
    /// <summary>
    /// Dropdown in the Sweep style. The menu is placed on the screen root so panels never clip it,
    /// and opens upwards when there is no room below.
    /// </summary>
    public sealed class SweepDropdown : VisualElement
    {
        const float ItemHeight = 40f;
        const float MenuPadding = 6f;

        readonly Label _value;
        readonly VisualElement _chevron;
        List<string> _options = new List<string>();
        int _index;
        VisualElement _blocker;
        VisualElement _menu;

        public event Action<int> IndexChanged;

        public IReadOnlyList<string> Options => _options;
        public bool IsOpen => _menu != null;

        public int Index
        {
            get => _index;
            set => SetIndex(value, false);
        }

        public SweepDropdown()
        {
            AddToClassList("sw-dd");
            focusable = true;
            _value = UIUtil.Text("", "sw-dd__value");
            _chevron = UIUtil.Div("sw-dd__chevron");
            Add(_value);
            Add(_chevron);
            this.AddManipulator(new Clickable(Toggle));
            RegisterCallback<KeyDownEvent>(OnKeyDown);
            RegisterCallback<DetachFromPanelEvent>(_ => Close());
        }

        public void SetOptions(IEnumerable<string> options, int index)
        {
            _options = new List<string>(options);
            SetIndex(index, false);
        }

        public void SetIndex(int index, bool notify)
        {
            if (_options.Count == 0) { _value.text = ""; return; }
            int clamped = Mathf.Clamp(index, 0, _options.Count - 1);
            bool changed = clamped != _index;
            _index = clamped;
            _value.text = _options[_index];
            if (notify && changed) IndexChanged?.Invoke(_index);
        }

        public void Toggle()
        {
            if (IsOpen) Close(); else Open();
        }

        public void Open()
        {
            var root = this.SweepRoot();
            if (root == null || _options.Count == 0 || IsOpen) return;

            _blocker = UIUtil.Div("sw-dd__blocker");
            _blocker.RegisterCallback<PointerDownEvent>(e => { Close(); e.StopPropagation(); });
            root.Add(_blocker);

            _menu = UIUtil.Div("sw-dd__menu");
            for (int i = 0; i < _options.Count; i++)
            {
                int idx = i;
                var item = new Button(() => { SetIndex(idx, true); Close(); }) { text = "" };
                item.AddToClassList("sw-dd__item");
                if (i == _index) item.AddToClassList("sw-dd__item--selected");
                item.Add(UIUtil.Text(_options[i], "sw-dd__item-label"));
                item.Add(UIUtil.Div("sw-dd__check"));
                _menu.Add(item);
            }
            root.Add(_menu);

            // Position under (or above) the field, in the root's coordinates.
            var field = worldBound;
            var topLeft = root.WorldToLocal(new Vector2(field.xMin, field.yMax));
            var topRight = root.WorldToLocal(new Vector2(field.xMax, field.yMin));
            float width = topRight.x - topLeft.x;
            float menuHeight = _options.Count * (ItemHeight + 2) + MenuPadding * 2;
            float rootHeight = root.layout.height;
            bool openUp = topLeft.y + 6 + menuHeight > rootHeight - 24;
            _menu.style.left = topLeft.x;
            _menu.style.width = width;
            if (openUp)
            {
                var fieldTop = root.WorldToLocal(new Vector2(field.xMin, field.yMin));
                _menu.style.top = fieldTop.y - 6 - menuHeight;
                _menu.AddToClassList("sw-dd__menu--up");
            }
            else
            {
                _menu.style.top = topLeft.y + 6;
            }
            UIUtil.AnimateIn(_menu, "sw-dd__menu--enter");
            AddToClassList("sw-dd--open");
            _menu.Q<Button>(className: "sw-dd__item--selected")?.Focus();
        }

        public void Close()
        {
            if (!IsOpen) return;
            _menu.RemoveFromHierarchy();
            _blocker?.RemoveFromHierarchy();
            _menu = null;
            _blocker = null;
            RemoveFromClassList("sw-dd--open");
        }

        void OnKeyDown(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space)
            {
                Toggle();
                e.StopPropagation();
            }
        }
    }
}
