using UnityEngine.UIElements;

namespace Sweep.UI.Core
{
    /// <summary>
    /// A full-screen panel inside a UI document (home, server browser, settings, credits).
    /// Show/Hide play the shared USS transition (.sw-screen / .sw-screen--hidden).
    /// </summary>
    public abstract class UIScreen
    {
        const int HideDelayMs = 200;

        public VisualElement Root { get; }
        public bool IsVisible { get; private set; }
        int _version;

        protected UIScreen(VisualElement root)
        {
            Root = root;
            Root.AddToClassList("sw-screen");
            Root.AddToClassList("sw-screen--hidden");
            Root.style.display = DisplayStyle.None;
        }

        public void Show()
        {
            int v = ++_version;
            IsVisible = true;
            Root.style.display = DisplayStyle.Flex;
            Root.BringToFront();
            // Next frame, so the transition starts from the hidden state.
            Root.schedule.Execute(() => { if (v == _version) Root.RemoveFromClassList("sw-screen--hidden"); }).StartingIn(16);
            OnShow();
        }

        public void Hide()
        {
            int v = ++_version;
            IsVisible = false;
            Root.AddToClassList("sw-screen--hidden");
            Root.schedule.Execute(() => { if (v == _version) Root.style.display = DisplayStyle.None; }).StartingIn(HideDelayMs);
            OnHide();
        }

        protected virtual void OnShow() { }
        protected virtual void OnHide() { }

        /// <summary>Called on Back/Esc. Return true when the screen handled it itself (e.g. closed a dropdown).</summary>
        public virtual bool HandleBack() => false;
    }
}
