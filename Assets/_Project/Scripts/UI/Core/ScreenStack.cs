using System.Collections.Generic;

namespace Sweep.UI.Core
{
    /// <summary>Push/pop navigation so Back and Esc behave the same on every screen.</summary>
    public sealed class ScreenStack
    {
        readonly Stack<UIScreen> _stack = new Stack<UIScreen>();

        public UIScreen Top => _stack.Count > 0 ? _stack.Peek() : null;
        public int Count => _stack.Count;

        public void SetRoot(UIScreen screen)
        {
            while (_stack.Count > 0) _stack.Pop().Hide();
            _stack.Push(screen);
            screen.Show();
        }

        public void Push(UIScreen screen)
        {
            if (screen == null || Top == screen) return;
            Top?.Hide();
            _stack.Push(screen);
            screen.Show();
        }

        public void Pop()
        {
            if (_stack.Count <= 1) return;
            _stack.Pop().Hide();
            Top.Show();
        }

        /// <summary>Returns true if Back was handled.</summary>
        public bool Back()
        {
            if (Top != null && Top.HandleBack()) return true;
            if (_stack.Count <= 1) return false;
            Pop();
            return true;
        }
    }
}
