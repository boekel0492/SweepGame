using System;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Components
{
    /// <summary>Integer slider with an orange fill and a value readout ("90°", "80%").</summary>
    public sealed class SweepSlider : VisualElement
    {
        readonly SliderInt _slider;
        readonly VisualElement _fill;
        readonly Label _valueLabel;
        readonly string _suffix;

        public event Action<int> ValueChanged;

        public int Value
        {
            get => _slider.value;
            set => _slider.SetValueWithoutNotify(value);
        }

        public SweepSlider(int min, int max, int value, string suffix = "")
        {
            AddToClassList("sw-slider");
            _suffix = suffix;
            _slider = new SliderInt(min, max) { value = value };
            _slider.AddToClassList("sw-slider__input");
            _valueLabel = UIUtil.Text("", "sw-slider__value");
            Add(_slider);
            Add(_valueLabel);

            _fill = UIUtil.Div("sw-slider__fill");
            _fill.pickingMode = PickingMode.Ignore;
            var tracker = _slider.Q(className: "unity-base-slider__tracker");
            (tracker ?? _slider).Add(_fill);

            _slider.RegisterValueChangedCallback(e =>
            {
                Refresh();
                ValueChanged?.Invoke(e.newValue);
            });
            Refresh();
        }

        public void SetValueWithoutNotify(int value)
        {
            _slider.SetValueWithoutNotify(value);
            Refresh();
        }

        void Refresh()
        {
            float range = Mathf.Max(1, _slider.highValue - _slider.lowValue);
            float pct = (_slider.value - _slider.lowValue) / range * 100f;
            _fill.style.width = Length.Percent(pct);
            _valueLabel.text = _slider.value + _suffix;
        }
    }
}
