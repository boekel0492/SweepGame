using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sweep.Settings
{
    /// <summary>
    /// Owns the local client settings: loads/saves JSON in persistentDataPath and applies them to the engine.
    /// Player-facing gameplay settings (FOV, sensitivity, key bindings) are stored here and read by
    /// gameplay systems later through <see cref="Current"/> and <see cref="Applied"/>.
    /// </summary>
    public sealed class SettingsService
    {
        const string FileName = "settings.json";
        static readonly string[] MixerParams = { "MasterVolume", "MusicVolume", "EffectsVolume", "EnvironmentVolume", "VoiceVolume" };

        readonly PanelSettings _uiPanel;
        GameSettings _current;
        UniversalRenderPipelineAsset _runtimeUrp;
        RenderPipelineAsset _originalQualityPipeline;
        AudioMixer _mixer;
        bool _mixerLookedUp;

        public SettingsService(PanelSettings uiPanel)
        {
            _uiPanel = uiPanel;
            SceneManager.sceneLoaded += (_, __) => ApplyCameraSettings();
            Application.quitting += RestorePipeline;
        }

        public string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>A copy of the saved and applied settings. Edit the copy, then call Apply.</summary>
        public GameSettings Current => _current.Clone();

        /// <summary>Raised after settings were applied (and saved).</summary>
        public event Action<GameSettings> Applied;

        public void Load()
        {
            _current = null;
            try
            {
                if (File.Exists(FilePath))
                {
                    _current = JsonUtility.FromJson<GameSettings>(File.ReadAllText(FilePath));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Settings] Could not read {FilePath}, using defaults. {e.Message}");
            }
            if (_current == null) _current = GameSettings.CreateDefault();
            _current.Sanitize();
        }

        /// <summary>Saves and applies settings. Pass an edited copy from <see cref="Current"/>.</summary>
        public void Apply(GameSettings settings)
        {
            _current = settings.Clone();
            _current.Sanitize();
            Save();
            ApplyRuntime();
        }

        /// <summary>Applies the current settings without saving (used at startup).</summary>
        public void ApplyRuntime()
        {
            var s = _current;
            ApplyDisplay(s);
            ApplyQuality(s);
            ApplyCameraSettings();
            ApplyAudio(s);
            if (_uiPanel != null) _uiPanel.scale = s.InterfaceScale / 100f;
            Applied?.Invoke(s.Clone());
        }

        void Save()
        {
            try
            {
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(_current, true));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Settings] Could not save settings to {FilePath}: {e.Message}");
            }
        }

        /// <summary>Resolutions the player can pick: what the monitor reports, or common PC sizes in the Editor.</summary>
        public static List<Vector2Int> AvailableResolutions()
        {
            var list = Screen.resolutions
                .Select(r => new Vector2Int(r.width, r.height))
                .Where(r => r.x >= 1280 && r.y >= 720)
                .Distinct()
                .OrderBy(r => r.x * r.y)
                .ToList();
            if (list.Count == 0 || Application.isEditor)
            {
                foreach (var r in new[] { new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(3440, 1440), new Vector2Int(3840, 2160) })
                    if (!list.Contains(r)) list.Add(r);
                list = list.OrderBy(r => r.x * r.y).ToList();
            }
            return list;
        }

        static void ApplyDisplay(GameSettings s)
        {
            QualitySettings.vSyncCount = s.VSync ? 1 : 0;
            Application.targetFrameRate = s.VSync || s.FrameRateLimit <= 0 ? -1 : s.FrameRateLimit;
#if UNITY_EDITOR
            // The Game view ignores vSyncCount, so without a limit the editor always runs the GPU at 100%.
            if (s.VSync)
            {
                int refresh = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
                Application.targetFrameRate = refresh > 0 ? Mathf.Min(refresh, 120) : 120;
            }
#else
            var mode = s.DisplayMode switch
            {
                DisplayModeOption.Fullscreen => FullScreenMode.ExclusiveFullScreen,
                DisplayModeOption.Borderless => FullScreenMode.FullScreenWindow,
                _ => FullScreenMode.Windowed
            };
            Screen.SetResolution(s.ResolutionWidth, s.ResolutionHeight, mode);
#endif
        }

        void ApplyQuality(GameSettings s)
        {
            QualitySettings.globalTextureMipmapLimit = s.Textures switch
            {
                TextureQuality.Low => 2,
                TextureQuality.Medium => 1,
                _ => 0
            };
            QualitySettings.anisotropicFiltering = s.Textures switch
            {
                TextureQuality.Low => AnisotropicFiltering.Disable,
                TextureQuality.Ultra => AnisotropicFiltering.ForceEnable,
                _ => AnisotropicFiltering.Enable
            };
            // Model LOD distances follow the tree/object detail setting.
            QualitySettings.lodBias = s.Trees switch
            {
                DetailLevel.Low => 0.6f,
                DetailLevel.Medium => 1f,
                DetailLevel.Ultra => 1.9f,
                _ => 1.5f
            };

            var urp = GetRuntimeUrp();
            if (urp != null)
            {
                urp.shadowDistance = s.Shadows switch
                {
                    ShadowQuality.Off => 0f,
                    ShadowQuality.Low => 35f,
                    ShadowQuality.Medium => 70f,
                    ShadowQuality.High => 120f,
                    _ => 200f
                };
                urp.shadowCascadeCount = s.Shadows switch
                {
                    ShadowQuality.Low => 1,
                    ShadowQuality.Medium => 2,
                    _ => 4
                };
                urp.mainLightShadowmapResolution = s.Shadows switch
                {
                    ShadowQuality.Low => 1024,
                    ShadowQuality.Medium => 2048,
                    ShadowQuality.High => 2048,
                    _ => 4096
                };
                urp.renderScale = Mathf.Clamp(s.RenderScale, 50, 100) / 100f;
                urp.msaaSampleCount = s.Msaa;
                urp.msaaSampleCount = 1; // anti-aliasing is done per camera (FXAA/SMAA/TAA)
            }
        }

        /// <summary>
        /// Works on a runtime copy of the active URP asset, so changing settings never edits
        /// the shared project asset (important with 3 people in one repo).
        /// </summary>
        UniversalRenderPipelineAsset GetRuntimeUrp()
        {
            if (_runtimeUrp != null) return _runtimeUrp;
            _originalQualityPipeline = QualitySettings.renderPipeline;
            var source = (_originalQualityPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            if (source == null) return null;
            _runtimeUrp = UnityEngine.Object.Instantiate(source);
            _runtimeUrp.name = source.name + " (Runtime)";
            QualitySettings.renderPipeline = _runtimeUrp;
            return _runtimeUrp;
        }

        void RestorePipeline()
        {
            if (_runtimeUrp == null) return;
            QualitySettings.renderPipeline = _originalQualityPipeline;
            _runtimeUrp = null;
        }

        void ApplyCameraSettings()
        {
            if (_current == null) return;
            var mode = _current.AntiAliasing switch
            {
                AntiAliasingOption.FXAA => AntialiasingMode.FastApproximateAntialiasing,
                AntiAliasingOption.SMAA => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                AntiAliasingOption.TAA => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                _ => AntialiasingMode.None
            };
            foreach (var cam in Camera.allCameras)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                if (data == null) continue;
                data.antialiasing = mode;
                data.antialiasingQuality = AntialiasingQuality.High;
            }
        }

        void ApplyAudio(GameSettings s)
        {
            AudioListener.volume = s.MasterVolume / 100f;
            if (!_mixerLookedUp)
            {
                _mixer = Resources.Load<AudioMixer>("Sweep/SweepAudioMixer");
                _mixerLookedUp = true;
            }
            if (_mixer == null) return;
            var channels = (AudioChannel[])Enum.GetValues(typeof(AudioChannel));
            for (int i = 1; i < channels.Length; i++) // master is handled by the listener
                _mixer.SetFloat(MixerParams[i], ToDecibel(s.GetVolume(channels[i])));
        }

        static float ToDecibel(int percent) => percent <= 0 ? -80f : 20f * Mathf.Log10(percent / 100f);
    }
}
