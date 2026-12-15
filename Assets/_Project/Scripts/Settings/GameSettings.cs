using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Settings
{
    public enum DisplayModeOption { Fullscreen, Borderless, Windowed }
    public enum QualityPreset { Low, Medium, High, Ultra, Custom }
    public enum TextureQuality { Low, Medium, High, Ultra }
    public enum ShadowQuality { Off, Low, Medium, High, Ultra }
    public enum AntiAliasingOption { Off, FXAA, SMAA, TAA }
    public enum AudioChannel { Master, Music, Effects, Environment, Voice }

    [Serializable]
    public sealed class KeyBinding
    {
        public string Action;
        public string Key;

        public KeyBinding(string action, string key)
        {
            Action = action;
            Key = key;
        }
    }

    /// <summary>
    /// Local client settings. Plain data: saved as JSON, applied by <see cref="SettingsService"/>.
    /// To add a setting: add a field here, give it a default in <see cref="CreateDefault"/>,
    /// apply it in SettingsService.ApplyRuntime and add a row in SettingsDefinitions.
    /// </summary>
    [Serializable]
    public sealed class GameSettings
    {
        public const int CurrentVersion = 1;
        public int Version = CurrentVersion;

        [Header("General")]
        public string Language = "English";
        public bool ShowFps;
        public int InterfaceScale = 100; // percent

        [Header("Graphics")]
        public DisplayModeOption DisplayMode = DisplayModeOption.Fullscreen;
        public int ResolutionWidth;
        public int ResolutionHeight;
        public bool VSync = true;
        public int FrameRateLimit = 144; // 0 = unlimited
        public QualityPreset GraphicsQuality = QualityPreset.High;
        public TextureQuality Textures = TextureQuality.High;
        public ShadowQuality Shadows = ShadowQuality.Medium;
        public AntiAliasingOption AntiAliasing = AntiAliasingOption.TAA;
        public int FieldOfView = 90;

        [Header("Controls")]
        public int MouseSensitivity = 50;
        public int MouseSensitivityX = 100; // percent multiplier
        public int MouseSensitivityY = 100; // percent multiplier
        public bool InvertMouse;
        public List<KeyBinding> KeyBindings = new List<KeyBinding>();

        [Header("Audio")]
        public int MasterVolume = 80;
        public int MusicVolume = 45;
        public int EffectsVolume = 85;
        public int EnvironmentVolume = 70;
        public int VoiceVolume = 75;

        public static GameSettings CreateDefault()
        {
            var s = new GameSettings();
            var current = Screen.currentResolution;
            s.ResolutionWidth = current.width > 0 ? current.width : 1920;
            s.ResolutionHeight = current.height > 0 ? current.height : 1080;
            s.KeyBindings = DefaultKeyBindings();
            return s;
        }

        public static List<KeyBinding> DefaultKeyBindings() => new List<KeyBinding>
        {
            new KeyBinding("Move forward", "W"),
            new KeyBinding("Move backward", "S"),
            new KeyBinding("Move left", "A"),
            new KeyBinding("Move right", "D"),
            new KeyBinding("Jump", "Space"),
            new KeyBinding("Crouch", "C"),
            new KeyBinding("Sprint", "LeftShift"),
            new KeyBinding("Inventory", "Tab"),
            new KeyBinding("Crafting", "Q"),
            new KeyBinding("Interact", "F"),
        };

        public GameSettings Clone() => JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(this));

        public bool ContentEquals(GameSettings other) =>
            other != null && JsonUtility.ToJson(this) == JsonUtility.ToJson(other);

        public int GetVolume(AudioChannel channel) => channel switch
        {
            AudioChannel.Master => MasterVolume,
            AudioChannel.Music => MusicVolume,
            AudioChannel.Effects => EffectsVolume,
            AudioChannel.Environment => EnvironmentVolume,
            AudioChannel.Voice => VoiceVolume,
            _ => 100
        };

        /// <summary>Sets texture, shadow and AA quality to match a preset. Custom leaves them untouched.</summary>
        public void ApplyPreset(QualityPreset preset)
        {
            GraphicsQuality = preset;
            switch (preset)
            {
                case QualityPreset.Low: Textures = TextureQuality.Low; Shadows = ShadowQuality.Low; AntiAliasing = AntiAliasingOption.FXAA; break;
                case QualityPreset.Medium: Textures = TextureQuality.Medium; Shadows = ShadowQuality.Medium; AntiAliasing = AntiAliasingOption.SMAA; break;
                case QualityPreset.High: Textures = TextureQuality.High; Shadows = ShadowQuality.Medium; AntiAliasing = AntiAliasingOption.TAA; break;
                case QualityPreset.Ultra: Textures = TextureQuality.Ultra; Shadows = ShadowQuality.Ultra; AntiAliasing = AntiAliasingOption.TAA; break;
            }
        }

        /// <summary>Fixes values from old or hand-edited files.</summary>
        public void Sanitize()
        {
            InterfaceScale = Mathf.Clamp(InterfaceScale, 80, 125);
            FieldOfView = Mathf.Clamp(FieldOfView, 60, 110);
            MouseSensitivity = Mathf.Clamp(MouseSensitivity, 1, 100);
            MouseSensitivityX = Mathf.Clamp(MouseSensitivityX, 10, 200);
            MouseSensitivityY = Mathf.Clamp(MouseSensitivityY, 10, 200);
            MasterVolume = Mathf.Clamp(MasterVolume, 0, 100);
            MusicVolume = Mathf.Clamp(MusicVolume, 0, 100);
            EffectsVolume = Mathf.Clamp(EffectsVolume, 0, 100);
            EnvironmentVolume = Mathf.Clamp(EnvironmentVolume, 0, 100);
            VoiceVolume = Mathf.Clamp(VoiceVolume, 0, 100);
            if (FrameRateLimit < 0) FrameRateLimit = 0;
            if (string.IsNullOrEmpty(Language)) Language = "English";
            if (ResolutionWidth <= 0 || ResolutionHeight <= 0)
            {
                ResolutionWidth = 1920;
                ResolutionHeight = 1080;
            }
            if (KeyBindings == null || KeyBindings.Count == 0) KeyBindings = DefaultKeyBindings();
            Version = CurrentVersion;
        }
    }
}
