using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Settings
{
    public enum DisplayModeOption { Fullscreen, Borderless, Windowed }
    public enum QualityPreset { VeryLow, Low, Medium, High, VeryHigh, Custom }
    public enum DetailLevel { Low, Medium, High, Ultra }
    public enum GrassQuality { Off, Low, Medium, High, Ultra }
    public enum TextureQuality { Low, Medium, High, Ultra }
    public enum ShadowQuality { Off, Low, Medium, High, Ultra }
    // TAA stays in the enum so old settings files still load, but it is not offered: URP turns TAA off on a
    // camera with a stack, and the viewmodel camera is stacked on the main camera. Sanitize maps it to SMAA.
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
        public const int CurrentVersion = 3;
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
        public AntiAliasingOption AntiAliasing = AntiAliasingOption.SMAA;
        public int ViewDistance = 2000; // metres: camera far plane, tree distance and fog
        public GrassQuality Grass = GrassQuality.High;
        public DetailLevel Trees = DetailLevel.High;
        public DetailLevel Terrain = DetailLevel.High;
        public int RenderScale = 100; // percent of the screen resolution the 3D view renders at
        public bool Bloom = true;
        // MSAA samples (1 = off). Smooths the edges of leaves and grass (alpha to coverage); works with the viewmodel camera stack.
        public int Msaa = 4;
        public int FieldOfView = 90;

        [Header("Controls")]
        public int MouseSensitivity = 50;
        public int MouseSensitivityX = 100; // percent multiplier
        public int MouseSensitivityY = 100; // percent multiplier
        public bool InvertMouse;
        public int HeadBob = 50; // percent of the full head bob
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
            new KeyBinding("Interact", "E"),
            new KeyBinding("Reload", "R"),
            new KeyBinding("Drop item", "G"),
            new KeyBinding("Map", "M"),
            new KeyBinding("Free look", "LeftAlt"),
            new KeyBinding("Autorun", "X"),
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

        /// <summary>Sets every graphics option to match a preset. Custom leaves them untouched.</summary>
        public void ApplyPreset(QualityPreset preset)
        {
            GraphicsQuality = preset;
            switch (preset)
            {
                case QualityPreset.VeryLow:
                    Textures = TextureQuality.Low; Shadows = ShadowQuality.Off; AntiAliasing = AntiAliasingOption.Off;
                    ViewDistance = 700; Grass = GrassQuality.Off; Trees = DetailLevel.Low; Terrain = DetailLevel.Low; RenderScale = 70; Bloom = false; Msaa = 1;
                    break;
                case QualityPreset.Low:
                    Textures = TextureQuality.Low; Shadows = ShadowQuality.Low; AntiAliasing = AntiAliasingOption.FXAA;
                    ViewDistance = 1000; Grass = GrassQuality.Low; Trees = DetailLevel.Low; Terrain = DetailLevel.Low; RenderScale = 85; Bloom = false; Msaa = 1;
                    break;
                case QualityPreset.Medium:
                    Textures = TextureQuality.Medium; Shadows = ShadowQuality.Medium; AntiAliasing = AntiAliasingOption.SMAA;
                    ViewDistance = 1500; Grass = GrassQuality.Medium; Trees = DetailLevel.Medium; Terrain = DetailLevel.Medium; RenderScale = 100; Bloom = true; Msaa = 2;
                    break;
                case QualityPreset.High:
                    Textures = TextureQuality.High; Shadows = ShadowQuality.High; AntiAliasing = AntiAliasingOption.SMAA;
                    ViewDistance = 2000; Grass = GrassQuality.High; Trees = DetailLevel.High; Terrain = DetailLevel.High; RenderScale = 100; Bloom = true; Msaa = 4;
                    break;
                case QualityPreset.VeryHigh:
                    Textures = TextureQuality.Ultra; Shadows = ShadowQuality.Ultra; AntiAliasing = AntiAliasingOption.SMAA;
                    ViewDistance = 2500; Grass = GrassQuality.Ultra; Trees = DetailLevel.Ultra; Terrain = DetailLevel.Ultra; RenderScale = 100; Bloom = true; Msaa = 8;
                    break;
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
            HeadBob = Mathf.Clamp(HeadBob, 0, 100);
            ViewDistance = Mathf.Clamp(ViewDistance, 500, 2500);
            RenderScale = Mathf.Clamp(RenderScale, 50, 100);
            if (Msaa != 1 && Msaa != 2 && Msaa != 4 && Msaa != 8) Msaa = 4;
            if (AntiAliasing == AntiAliasingOption.TAA) AntiAliasing = AntiAliasingOption.SMAA;
            if (Version < 3)
            {
                // Version 2 presets were Low, Medium, High, Ultra, Custom (0-4); Very Low was added in front.
                GraphicsQuality = (QualityPreset)Mathf.Clamp((int)GraphicsQuality + 1, 0, (int)QualityPreset.Custom);
            }
            if (KeyBindings == null || KeyBindings.Count == 0) KeyBindings = DefaultKeyBindings();
            if (Version < 2)
            {
                // Version 1 listed Interact on F while the game always used E: make the setting match the game.
                KeyBinding interact = KeyBindings.Find(b => b.Action == "Interact");
                if (interact != null && interact.Key == "F") interact.Key = "E";
            }
            // Older settings files: add actions that didn't exist yet, keep the player's own keys.
            foreach (KeyBinding binding in DefaultKeyBindings())
            {
                if (!KeyBindings.Exists(b => b.Action == binding.Action)) KeyBindings.Add(binding);
            }
            Version = CurrentVersion;
        }
    }
}
