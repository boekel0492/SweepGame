using Sweep.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Core
{
    /// <summary>
    /// Base for the one UI controller per scene. Moves its UIDocument onto the shared runtime panel
    /// (so UI scale applies everywhere), then calls <see cref="Build"/> with the document root.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public abstract class SceneUIController : MonoBehaviour
    {
        protected UIDocument Document { get; private set; }
        protected VisualElement Root { get; private set; }
        protected GameRoot Game => GameRoot.Instance;

        protected virtual void Awake()
        {
            Document = GetComponent<UIDocument>();
            if (GameRoot.Instance != null && GameRoot.Instance.UIPanel != null)
                Document.panelSettings = GameRoot.Instance.UIPanel;
        }

        protected virtual void OnEnable()
        {
            Root = Document.rootVisualElement;
            if (Root == null) return;
            Root.style.flexGrow = 1;
            // Esc / gamepad B: UI Toolkit sends a navigation cancel event.
            Root.RegisterCallback<NavigationCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            Root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            Build(Root);
            // Give the root focus so keyboard events arrive even before the mouse is used.
            Root.focusable = true;
            Root.schedule.Execute(() => { if (Root.focusController?.focusedElement == null) Root.Focus(); }).StartingIn(50);
        }

        protected virtual void OnDisable()
        {
            if (Root == null) return;
            Root.UnregisterCallback<NavigationCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            Root.UnregisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
        }

        protected abstract void Build(VisualElement root);

        /// <summary>Back/Esc pressed. Return true if handled.</summary>
        protected virtual bool OnBack() => false;

        /// <summary>Raw key press for screens that need it (key rebinding, skip intro).</summary>
        protected virtual bool OnKey(KeyDownEvent evt) => false;

        float _lastBack;

        /// <summary>
        /// Polls Esc / gamepad B directly, so Back works even when no UI element has keyboard focus.
        /// </summary>
        protected virtual void Update()
        {
            if (BackPressedThisFrame()) TryBack();
        }

        protected static bool BackPressedThisFrame()
        {
#if SWEEP_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            return (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Escape);
#else
            return false;
#endif
        }

        protected static bool AnyKeyPressedThisFrame()
        {
#if SWEEP_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            return (kb != null && kb.anyKey.wasPressedThisFrame) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.anyKeyDown;
#else
            return false;
#endif
        }

        void OnCancel(NavigationCancelEvent evt)
        {
            if (TryBack()) evt.StopPropagation();
        }

        void OnKeyDown(KeyDownEvent evt)
        {
            if (OnKey(evt)) { _lastBack = Time.unscaledTime; evt.StopPropagation(); return; }
            if (evt.keyCode == KeyCode.Escape && TryBack()) evt.StopPropagation();
        }

        // Esc can arrive as both a key and a cancel event in the same frame.
        bool TryBack()
        {
            if (DevConsole.BlocksEscape) return true;
            if (Time.unscaledTime - _lastBack < 0.1f) return true;
            _lastBack = Time.unscaledTime;
            return OnBack();
        }
    }
}
