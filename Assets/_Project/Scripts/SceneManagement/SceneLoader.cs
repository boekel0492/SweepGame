using System;
using System.Collections;
using Sweep.UI.Core;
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
            if (IsBusy) return;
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

            // Unity reports 0..0.9 while loading; 0.9 means "ready to activate".
            while (target.progress < 0.9f)
            {
                SetProgress(Mathf.Clamp01(target.progress / 0.9f));
                yield return null;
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

        void SetProgress(float value)
        {
            Progress = value;
            ProgressChanged?.Invoke(value);
        }
    }
}
