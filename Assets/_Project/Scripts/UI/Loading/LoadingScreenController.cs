using System;
using System.Collections;
using System.Collections.Generic;
using Sweep.SceneManagement;
using Sweep.UI.Components;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Loading
{
    /// <summary>
    /// Reusable loading screen. Shows the active LoadingRequest and the real async progress from SceneLoader.
    /// The bar eases toward the real value for smoothness but never runs ahead of it.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class LoadingScreenController : SceneUIController
    {
        [SerializeField, Tooltip("Optional background per map later; empty = default forest.")]
        Texture2D backgroundOverride;

        static readonly string[] DefaultTips =
        {
            "Find shelter before sunset. A fire makes you visible to other players at night.",
            "Bandages stop bleeding. Craft them from cloth with Q.",
            "Your carry weight affects your speed. Leave what you don't need.",
            "Keep valuables in a storage box inside your base.",
        };

        Label _percent, _stage, _tip, _subtitle;
        string _subtitleBase = "";
        VisualElement _fill;
        IReadOnlyList<string> _tips = DefaultTips;
        int _tipIndex;
        float _shown;
        float _target;
        bool _orphan;
        float _orphanTime;
        bool _kept;

        /// <summary>The loading screen that is showing right now, if any.</summary>
        public static LoadingScreenController Current { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            Current = this;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        /// <summary>Keeps this loading screen alive and on top while the next scene starts underneath.</summary>
        public void KeepAlive()
        {
            if (_kept) return;
            _kept = true;
            _orphan = false;
            transform.SetParent(null, false);
            DontDestroyOnLoad(gameObject);
            if (Document != null) Document.sortingOrder = 500;
        }

        /// <summary>Fades the whole loading screen out, then removes it. Reports 0..1 visibility gone.</summary>
        public IEnumerator FadeAway(float duration, Action<float> progress)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / duration);
                k = k * k * (3f - 2f * k);
                if (Root != null) Root.style.opacity = 1f - k;
                progress?.Invoke(k);
                yield return null;
            }

            progress?.Invoke(1f);
            Destroy(gameObject);
        }

        protected override void Build(VisualElement root)
        {
            var request = Game != null ? Game.Scenes.ActiveRequest : null;
            root.Require<Label>("caption").text = Sweep.Core.Loc.T(request?.Caption ?? "LOADING");
            root.Require<Label>("title").text = Sweep.Core.Loc.T(request?.Title ?? "").ToUpperInvariant();
            _subtitle = root.Require<Label>("subtitle");
            _subtitleBase = request?.Subtitle ?? "";
            if (request?.Tips != null && request.Tips.Count > 0) _tips = request.Tips;
            if (backgroundOverride != null) root.Require<VisualElement>("background").style.backgroundImage = new StyleBackground(backgroundOverride);

            _percent = root.Require<Label>("percent");
            _stage = root.Require<Label>("stage");
            _tip = root.Require<Label>("tip");
            _fill = root.Require<VisualElement>("progress-fill");

            _tipIndex = UnityEngine.Random.Range(0, _tips.Count);
            _tip.text = "TIP  ·  " + _tips[_tipIndex];
            _tip.schedule.Execute(NextTip).Every(4500).StartingIn(4500);

            if (Game != null) Game.Scenes.ProgressChanged += OnProgress;
            _target = Game != null ? Game.Scenes.Progress : 0f;
            _orphan = request == null;
            _orphanTime = Time.unscaledTime;
            Render();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (Game != null) Game.Scenes.ProgressChanged -= OnProgress;
        }

        void OnProgress(float value) => _target = value;

        protected override void Update()
        {
            // Pressed Play in this scene: nothing to load, go back to the menu.
            if (_orphan && Time.unscaledTime - _orphanTime > 1f && Game != null && !Game.Scenes.IsBusy)
            {
                _orphan = false;
                Game.Scenes.LoadScene(SceneNames.MainMenu);
            }
            _shown = Mathf.Lerp(_shown, _target, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            if (Mathf.Abs(_target - _shown) < 0.004f) _shown = _target;
            Render();
        }

        void Render()
        {
            if (_fill == null) return;
            int pct = Mathf.RoundToInt(_shown * 100f);
            _fill.style.width = Length.Percent(pct);
            _percent.text = pct.ToString();
            string stage = _shown < 0.2f ? "Connecting" : _shown < 0.6f ? "Loading world" : _shown < 0.85f ? "Generating world" : _shown < 0.99f ? "Spawning" : "Almost there";
            _subtitle.text = string.IsNullOrEmpty(_subtitleBase) ? stage : _subtitleBase + "  ·  " + stage;
            _stage.text = "Please wait";
        }

        void NextTip()
        {
            if (_tips.Count < 2) return;
            _tip.AddToClassList("ld__tip--hidden");
            _tip.schedule.Execute(() =>
            {
                _tipIndex = (_tipIndex + 1) % _tips.Count;
                _tip.text = "TIP  ·  " + _tips[_tipIndex];
                _tip.RemoveFromClassList("ld__tip--hidden");
            }).StartingIn(300);
        }
    }
}
