using UnityEngine.UIElements;

namespace Sweep.UI.Core
{
    /// <summary>A screen without its own logic (e.g. the home menu).</summary>
    public sealed class SimpleScreen : UIScreen
    {
        public SimpleScreen(VisualElement root) : base(root) { }
    }
}
