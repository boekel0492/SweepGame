using System;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Components
{
    /// <summary>On/off switch (orange when on).</summary>
    public sealed class SweepSwitch : VisualElement
    {
        bool _value;
        public event Action<bool> ValueChanged;

        public bool Value
        {
            get => _value;
            set => SetValue(value, false);
        }

        public SweepSwitch(bool value)
        {
            AddToClassList("sw-switch");
            focusable = true;
            Add(UIUtil.Div("sw-switch__knob"));
            this.AddManipulator(new Clickable(() => SetValue(!_value, true)));
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Space && e.keyCode != KeyCode.Return) return;
                SetValue(!_value, true);
                e.StopPropagation();
            });
            SetValue(value, false);
        }

        public void SetValue(bool value, bool notify)
        {
            bool changed = value != _value;
            _value = value;
            EnableInClassList("sw-switch--on", value);
            if (notify && changed) ValueChanged?.Invoke(value);
        }
    }
}
