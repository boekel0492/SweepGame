using Sweep.Core;
using Sweep.SceneManagement;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Startup
{
    /// <summary>
    /// Splash screen: logo intro, small loader, then the main menu.
    /// Services are already initialised by GameRoot; the short minimum time only lets the logo animation finish.
    /// Click or press a key to skip.
    /// </summary>
    public sealed class StartupController : SceneUIController
    {
        [SerializeField, Tooltip("Seconds before moving on to the main menu.")]
        float minimumDuration = 1.8f;

        VisualElement _runner;
        float _startTime;
        bool _leaving;

        protected override void Build(VisualElement root)
        {
            _startTime = Time.unscaledTime;
            var logo = root.Require<VisualElement>("logo");
            var loader = root.Require<VisualElement>("loader");
            var footer = root.Require<VisualElement>("footer");
            root.Require<Label>("developer").text = GameInfo.DevelopedBy;

            root.schedule.Execute(() => logo.RemoveFromClassList("startup__logo--enter")).StartingIn(80);
            root.schedule.Execute(() => loader.RemoveFromClassList("startup__fade--enter")).StartingIn(500);
            root.schedule.Execute(() => footer.RemoveFromClassList("startup__fade--enter")).StartingIn(700);

            _runner = root.Require<VisualElement>("bar-runner");
            _runner.schedule.Execute(AnimateBar).Every(16);
            root.RegisterCallback<PointerDownEvent>(_ => TrySkip());
        }

        void AnimateBar()
        {
            const float period = 1.4f;
            float k = (Time.unscaledTime % period) / period;
            k = k * k * (3f - 2f * k);
            _runner.style.left = Length.Percent(Mathf.Lerp(-35f, 100f, k));
        }

        protected override void Update()
        {
            if (AnyKeyPressedThisFrame()) TrySkip();
            if (!_leaving && Game != null && Time.unscaledTime - _startTime >= minimumDuration) Leave();
        }

        protected override bool OnKey(KeyDownEvent evt)
        {
            TrySkip();
            return true;
        }

        void TrySkip()
        {
            if (Time.unscaledTime - _startTime > 0.4f) Leave();
        }

        void Leave()
        {
            if (_leaving || Game == null) return;
            _leaving = true;
            Game.Scenes.LoadScene(SceneNames.MainMenu);
        }
    }
}
