using System;
using System.Collections;
using Sweep.UI.Core;
using Sweep.UI.Loading;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sweep.SceneManagement
{
    /// <summary>
    /// Central place for every scene change. Handles fades and the loading screen.
    /// UI and (later) networking call into this; nothing else calls SceneManager directly.
    /// </summary>
    public sealed class SceneLoader
    {
        readonly MonoBehaviour _host;
        readonly ScreenFader _fader;

        public bool IsBusy { get; private set; }

        /// <summary>True while the loading screen waits on top of an already active gameplay scene.</summary>
        public bool IsHolding { get; private set; }

        string _pendingScene;

        /// <summary>The request the loading screen is currently showing, or null.</summary>
        public LoadingRequest ActiveRequest { get; private set; }

        /// <summary>Real load progress 0..1 of <see cref="ActiveRequest"/>.</summary>
        public float Progress { get; private set; }

        public event Action<float> ProgressChanged;

        /// <summary>Minimum time the finished loading screen stays visible so the 100% is readable.</summary>
        public float LoadingScreenHold = 0.35f;

        public SceneLoader(MonoBehaviour host, ScreenFader fader)
        {
            _host = host;
            _fader = fader;
        }

        /// <summary>Fade out, load a light scene (e.g. the main menu), fade in.</summary>
        public void LoadScene(string sceneName)
        {
            if (IsBusy)
            {
                // A disconnect while the loading screen waits on gameplay: finish that first, then go.
                if (IsHolding) _pendingScene = sceneName;
                return;
            }
            _host.StartCoroutine(LoadDirectRoutine(sceneName));
        }

        /// <summary>Fade to the loading screen, load the target with real async progress, fade in.</summary>
        public void LoadWithLoadingScreen(LoadingRequest request)
        {
            if (IsBusy || request == null || string.IsNullOrEmpty(request.TargetScene)) return;
            _host.StartCoroutine(LoadingScreenRoutine(request));
        }

        IEnumerator LoadDirectRoutine(string sceneName)
        {
            IsBusy = true;
            yield return _fader.FadeOut();
            var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (op == null)
            {
                Debug.LogError($"[SceneLoader] Scene '{sceneName}' is not in Build Settings. Run Sweep > Setup Phase 1.");
                yield return _fader.FadeIn();
                IsBusy = false;
                yield break;
            }
            while (!op.isDone) yield return null;
            yield return null; // let the new scene build its UI
            yield return _fader.FadeIn();
            IsBusy = false;
        }

        IEnumerator LoadingScreenRoutine(LoadingRequest request)
        {
            IsBusy = true;
            ActiveRequest = request;
            SetProgress(0f);

            yield return _fader.FadeOut();
            var loadingOp = SceneManager.LoadSceneAsync(SceneNames.Loading, LoadSceneMode.Single);
            if (loadingOp == null)
            {
                Debug.LogError("[SceneLoader] Loading scene missing from Build Settings.");
                ActiveRequest = null;
                yield return _fader.FadeIn();
                IsBusy = false;
                yield break;
            }
            while (!loadingOp.isDone) yield return null;
            yield return null;
            yield return _fader.FadeIn();

            var target = SceneManager.LoadSceneAsync(request.TargetScene, LoadSceneMode.Single);
            if (target == null)
            {
                Debug.LogError($"[SceneLoader] Scene '{request.TargetScene}' is not in Build Settings.");
                ActiveRequest = null;
                IsBusy = false;
                LoadScene(SceneNames.MainMenu);
                yield break;
            }
            target.allowSceneActivation = false;

            // With a ReadyCheck the scene load is only the first part of the bar.
            float span = request.ReadyCheck != null ? 0.6f : 1f;

            // Unity reports 0..0.9 while loading; 0.9 means "ready to activate".
            while (target.progress < 0.9f)
            {
                SetProgress(span * Mathf.Clamp01(target.progress / 0.9f));
                yield return null;
            }

            if (request.ReadyCheck != null)
            {
                SetProgress(span);
                yield return HoldUntilReady(request, target, span);
                yield break;
            }

            SetProgress(1f);
            yield return new WaitForSecondsRealtime(LoadingScreenHold);

            yield return _fader.FadeOut();
            target.allowSceneActivation = true;
            while (!target.isDone) yield return null;
            ActiveRequest = null;
            yield return null;
            yield return _fader.FadeIn();
            IsBusy = false;
        }

        // Keeps the loading screen on top of the new scene until the game is ready, then fades it away.
        IEnumerator HoldUntilReady(LoadingRequest request, AsyncOperation target, float start)
        {
            LoadingScreenController overlay = LoadingScreenController.Current;
            if (overlay != null) overlay.KeepAlive();
            else yield return _fader.FadeOut();

            float volume = AudioListener.volume;
            AudioListener.volume = 0f;
            IsHolding = true;
            _pendingScene = null;

            target.allowSceneActivation = true;
            while (!target.isDone) yield return null;

            float began = Time.unscaledTime;
            int readyFrames = 0;
            while (_pendingScene == null && Time.unscaledTime - began < request.ReadyTimeout)
            {
                bool ready = false;
                try { ready = request.ReadyCheck(); }
                catch (Exception exception) { Debug.LogException(exception); ready = true; }

                // A few ready frames in a row, so the terrain, grass and HUD have drawn once.
                readyFrames = ready ? readyFrames + 1 : 0;
                if (readyFrames > 15) break;

                float waited = Time.unscaledTime - began;
                SetProgress(Mathf.Lerp(start, 0.97f, 1f - Mathf.Exp(-waited / 5f)));
                yield return null;
            }

            IsHolding = false;
            ActiveRequest = null;

            if (_pendingScene != null)
            {
                string next = _pendingScene;
                _pendingScene = null;
                yield return _fader.FadeOut();
                if (overlay != null) UnityEngine.Object.Destroy(overlay.gameObject);
                AudioListener.volume = volume;
                IsBusy = false;
                LoadScene(next);
                yield break;
            }

            SetProgress(1f);
            yield return new WaitForSecondsRealtime(0.35f);
            if (overlay != null)
            {
                yield return overlay.FadeAway(1.1f, visible => AudioListener.volume = volume * (1f - visible));
            }
            else
            {
                yield return _fader.FadeIn();
            }

            AudioListener.volume = volume;
            IsBusy = false;
        }

        void SetProgress(float value)
        {
            Progress = value;
            ProgressChanged?.Invoke(value);
        }
    }
}
