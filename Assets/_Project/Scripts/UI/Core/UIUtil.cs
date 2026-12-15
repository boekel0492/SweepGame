using System;
using UnityEngine.UIElements;

namespace Sweep.UI.Core
{
    public static class UIUtil
    {
        public static T Require<T>(this VisualElement root, string name) where T : VisualElement
        {
            var e = root.Q<T>(name);
            if (e == null) throw new InvalidOperationException($"UI element '{name}' ({typeof(T).Name}) not found in layout.");
            return e;
        }

        public static VisualElement Div(string className = null, string name = null)
        {
            var e = new VisualElement();
            if (!string.IsNullOrEmpty(className)) foreach (var c in className.Split(' ')) e.AddToClassList(c);
            if (!string.IsNullOrEmpty(name)) e.name = name;
            return e;
        }

        public static Label Text(string text, string className = null)
        {
            var l = new Label(text);
            if (!string.IsNullOrEmpty(className)) foreach (var c in className.Split(' ')) l.AddToClassList(c);
            return l;
        }

        public static Button Button(string text, Action onClick, string className = "btn btn--ghost")
        {
            var b = new Button(onClick) { text = text };
            foreach (var c in className.Split(' ')) b.AddToClassList(c);
            return b;
        }

        /// <summary>Adds a class next frame so a USS transition plays from the initial state.</summary>
        public static void AnimateIn(VisualElement e, string startClass, long delayMs = 16)
        {
            e.AddToClassList(startClass);
            e.schedule.Execute(() => e.RemoveFromClassList(startClass)).StartingIn(delayMs);
        }

        /// <summary>The element marked .sweep-root that holds the screen's stylesheets.</summary>
        public static VisualElement SweepRoot(this VisualElement e)
        {
            var cur = e;
            while (cur != null)
            {
                if (cur.ClassListContains("sweep-root")) return cur;
                cur = cur.parent;
            }
            return e.panel?.visualTree;
        }
    }
}
