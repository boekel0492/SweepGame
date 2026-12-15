using Sweep.UI.Core;
using UnityEngine.UIElements;

namespace Sweep.UI.Components
{
    /// <summary>Short notification in the lower-right corner.</summary>
    public static class Toast
    {
        public enum Kind { Success, Error, Info }

        public static void Show(VisualElement anyElement, string message, Kind kind = Kind.Success, long durationMs = 2200)
        {
            var root = anyElement.SweepRoot();
            if (root == null) return;
            var toast = UIUtil.Div("sw-toast sw-toast--" + kind.ToString().ToLowerInvariant());
            toast.pickingMode = PickingMode.Ignore;
            toast.Add(UIUtil.Div("sw-toast__dot"));
            toast.Add(UIUtil.Text(message, "sw-toast__text"));
            root.Add(toast);
            UIUtil.AnimateIn(toast, "sw-toast--enter");
            toast.schedule.Execute(() => toast.AddToClassList("sw-toast--enter")).StartingIn(durationMs);
            toast.schedule.Execute(() => toast.RemoveFromHierarchy()).StartingIn(durationMs + 250);
        }
    }
}
