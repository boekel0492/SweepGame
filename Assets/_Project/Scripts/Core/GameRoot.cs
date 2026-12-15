using Sweep.Networking;
using Sweep.SceneManagement;
using Sweep.Settings;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.Core
{
    /// <summary>
    /// Persistent root that lives for the whole session. Created automatically before the first scene,
    /// so every scene (also when you press Play in another scene) has settings, scene loading and fades.
    /// Owns local client services only. Gameplay and networking hook in through the interfaces.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Instance is cleared in OnDestroy
#endif
    public sealed class GameRoot : MonoBehaviour
    {
        public const string PanelSettingsPath = "Sweep/SweepPanelSettings";

        public static GameRoot Instance { get; private set; }

        public SettingsService Settings { get; private set; }
        public SceneLoader Scenes { get; private set; }
        public ScreenFader Fader { get; private set; }
        public IServerListProvider ServerList { get; private set; }
        public IConnectionService Connection { get; private set; }

        /// <summary>Runtime copy of the shared PanelSettings used by every menu screen.</summary>
        public PanelSettings UIPanel { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("[GameRoot]");
            DontDestroyOnLoad(go);
            go.AddComponent<GameRoot>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            var sharedPanel = Resources.Load<PanelSettings>(PanelSettingsPath);
            if (sharedPanel == null)
            {
                Debug.LogError($"[GameRoot] Missing Resources/{PanelSettingsPath}. Run 'Sweep > Setup Phase 1' in the Editor.");
                sharedPanel = ScriptableObject.CreateInstance<PanelSettings>();
            }

            // Copies, so runtime changes (UI scale) never modify the project asset.
            UIPanel = Instantiate(sharedPanel);
            UIPanel.name = "SweepPanel (Runtime)";
            var overlayPanel = Instantiate(sharedPanel);
            overlayPanel.name = "SweepOverlayPanel (Runtime)";
            overlayPanel.sortingOrder = 1000;

            Fader = ScreenFader.Create(transform, overlayPanel);
            Settings = new SettingsService(UIPanel);
            Settings.Load();
            Scenes = new SceneLoader(this, Fader);
            ServerList = new PlaceholderServerListProvider();
            Connection = new PlaceholderConnectionService(Scenes);

            var fps = FpsCounter.Create(transform, overlayPanel);
            Settings.Applied += s => fps.SetVisible(s.ShowFps);
            Settings.ApplyRuntime();
        }

        void Start()
        {
            // The fader starts black; reveal the first scene once it is running.
            if (!Scenes.IsBusy) StartCoroutine(Fader.FadeIn());
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
