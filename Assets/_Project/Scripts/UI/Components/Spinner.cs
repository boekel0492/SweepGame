using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Components
{
    /// <summary>Small rotating ring used as a loading indicator.</summary>
    public sealed class Spinner : VisualElement
    {
        float _angle;
        IVisualElementScheduledItem _tick;

        public Spinner()
        {
            AddToClassList("sw-spinner");
            RegisterCallback<AttachToPanelEvent>(_ => _tick = schedule.Execute(Step).Every(16));
            RegisterCallback<DetachFromPanelEvent>(_ => _tick?.Pause());
        }

        void Step(TimerState t)
        {
            _angle = (_angle + t.deltaTime * 0.4f) % 360f;
            style.rotate = new Rotate(new Angle(_angle, AngleUnit.Degree));
        }
    }
}
