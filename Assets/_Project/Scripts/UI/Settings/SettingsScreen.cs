using System;
using System.Collections.Generic;
using System.Linq;
using Sweep.Settings;
using Sweep.UI.Components;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.Settings
{
    /// <summary>
    /// Settings with tabs. Rows are built in code from small builder helpers, so a new option is one line
    /// in the matching Build*Tab method (plus the field in GameSettings).
    /// Edits go to a working copy: Apply saves, Cancel reverts, Reset loads defaults (then Apply).
    /// </summary>
    public sealed class SettingsScreen : UIScreen
    {
        enum Tab { General, Graphics, Controls, Audio }

        static readonly string[] Languages = { "English", "Nederlands", "Deutsch", "Français" };
        static readonly int[] FrameLimits = { 60, 120, 144, 165, 240, 0 };

        readonly SettingsService _service;
        readonly VisualElement _tabsHost;
        readonly VisualElement _content;
        readonly ScrollView _scroll;
        readonly VisualElement _dirty;
        readonly Button _apply;
        readonly Action _back;
        readonly List<SweepDropdown> _dropdowns = new List<SweepDropdown>();
        readonly Dictionary<Tab, Button> _tabButtons = new Dictionary<Tab, Button>();

        GameSettings _edit;
        Tab _tab = Tab.Graphics;
        KeyBinding _listening;
        Button _listeningButton;

        public SettingsScreen(VisualElement root, SettingsService service, Action back) : base(root)
        {
            _service = service;
            _back = back;
            root.Require<Button>("settings-back").clicked += () => back();
            _tabsHost = root.Require<VisualElement>("settings-tabs");
            _content = root.Require<VisualElement>("settings-content");
            _scroll = root.Require<ScrollView>("settings-scroll");
            _dirty = root.Require<VisualElement>("settings-dirty");
            _apply = root.Require<Button>("settings-apply");
            _apply.clicked += Apply;
            root.Require<Button>("settings-cancel").clicked += Cancel;
            root.Require<Button>("settings-reset").clicked += ResetToDefault;

            foreach (Tab tab in Enum.GetValues(typeof(Tab)))
            {
                var t = tab;
                var b = new Button(() => SelectTab(t)) { text = tab.ToString().ToUpperInvariant() };
                b.AddToClassList("tab");
                _tabsHost.Add(b);
                _tabButtons[tab] = b;
            }
        }

        protected override void OnShow()
        {
            _edit = _service.Current;
            SelectTab(_tab, force: true);
        }

        protected override void OnHide()
        {
            CloseDropdowns();
            StopListening();
        }

        public override bool HandleBack()
        {
            if (_dropdowns.Any(d => d.IsOpen)) { CloseDropdowns(); return true; }
            if (_listening != null) { StopListening(); return true; }
            if (IsDirty)
            {
                _edit = _service.Current; // leaving discards unsaved edits
                Toast.Show(Root, "Unsaved changes discarded", Toast.Kind.Info);
            }
            return false;
        }

        /// <summary>Key presses while waiting for a new key binding.</summary>
        public bool HandleKey(KeyDownEvent evt)
        {
            if (_listening == null || evt.keyCode == KeyCode.None) return false;
            if (evt.keyCode == KeyCode.Escape) { StopListening(); return true; }
            string newKey = evt.keyCode.ToString();
            string oldKey = _listening.Key;
            // Conflict: the other action takes over this action's old key (swap), so nothing ends up unbound.
            KeyBinding other = _edit.KeyBindings.FirstOrDefault(b => b != _listening && string.Equals(b.Key, newKey, StringComparison.OrdinalIgnoreCase));
            _listening.Key = newKey;
            if (other != null)
            {
                other.Key = oldKey;
                Toast.Show(Root, $"{Pretty(newKey)} was used by {other.Action} · swapped to {Pretty(oldKey)}", Toast.Kind.Info);
            }
            StopListening();
            Changed(rebuild: true);
            return true;
        }

        bool IsDirty => _edit != null && !_edit.ContentEquals(_service.Current);

        void SelectTab(Tab tab, bool force = false)
        {
            if (!force && tab == _tab) return;
            _tab = tab;
            foreach (var pair in _tabButtons) pair.Value.EnableInClassList("tab--active", pair.Key == tab);
            Rebuild(animate: true);
        }

        void Rebuild(bool animate)
        {
            CloseDropdowns();
            StopListening();
            _dropdowns.Clear();
            _content.Clear();
            switch (_tab)
            {
                case Tab.General: BuildGeneralTab(); break;
                case Tab.Graphics: BuildGraphicsTab(); break;
                case Tab.Controls: BuildControlsTab(); break;
                case Tab.Audio: BuildAudioTab(); break;
            }
            if (animate)
            {
                _scroll.scrollOffset = Vector2.zero;
                UIUtil.AnimateIn(_content, "st__content--enter");
            }
            UpdateDirty();
        }

        // ---------- Tabs ----------

        void BuildGeneralTab()
        {
            AddDropdown("Language", "", Languages, Array.IndexOf(Languages, _edit.Language), i => _edit.Language = Languages[i]);
            AddSwitch("Show FPS", "", _edit.ShowFps, v => _edit.ShowFps = v);
            AddSlider("Interface scale", "Size of all menus and HUD", 80, 125, _edit.InterfaceScale, "%", v => _edit.InterfaceScale = v);
            AddAction("Reset settings", "Restore every setting to its default", "RESET TO DEFAULT", ResetToDefault);
        }

        void BuildGraphicsTab()
        {
            AddEnum("Display mode", _edit.DisplayMode, new[] { "Fullscreen", "Borderless window", "Windowed" }, v => _edit.DisplayMode = v);

            var resolutions = SettingsService.AvailableResolutions();
            var current = new Vector2Int(_edit.ResolutionWidth, _edit.ResolutionHeight);
            if (!resolutions.Contains(current)) resolutions.Add(current);
            AddDropdown("Resolution", "", resolutions.Select(r => $"{r.x} × {r.y}"), resolutions.IndexOf(current), i =>
            {
                _edit.ResolutionWidth = resolutions[i].x;
                _edit.ResolutionHeight = resolutions[i].y;
            });

            AddSwitch("V-Sync", "Removes screen tearing; frame rate limit is ignored", _edit.VSync, v => { _edit.VSync = v; });
            AddDropdown("Frame rate limit", "", FrameLimits.Select(f => f == 0 ? "Unlimited" : f + " FPS"), Mathf.Max(0, Array.IndexOf(FrameLimits, _edit.FrameRateLimit)), i => _edit.FrameRateLimit = FrameLimits[i]);
            AddEnum("Graphics quality", _edit.GraphicsQuality, new[] { "Very low", "Low", "Medium", "High", "Very high", "Custom" }, v =>
            {
                if (v != QualityPreset.Custom) _edit.ApplyPreset(v);
                else _edit.GraphicsQuality = v;
            }, rebuild: true);
            _qualityDropdown = _dropdowns[_dropdowns.Count - 1];
            AddEnum("Texture quality", _edit.Textures, new[] { "Low", "Medium", "High", "Very high" }, v => { _edit.Textures = v; MarkCustom(); });
            AddEnum("Shadow quality", _edit.Shadows, new[] { "Off", "Low", "Medium", "High", "Very high" }, v => { _edit.Shadows = v; MarkCustom(); });
            // Off, FXAA, SMAA: TAA is not offered because it does not work with the stacked viewmodel camera.
            AddDropdown("Anti-aliasing", "", new[] { "Off", "FXAA", "SMAA" }, Mathf.Min((int)_edit.AntiAliasing, 2), i => { _edit.AntiAliasing = (AntiAliasingOption)i; MarkCustom(); });
            AddSlider("View distance", "How far terrain, trees and fog reach", 500, 2500, _edit.ViewDistance, " m", v => { _edit.ViewDistance = v; MarkCustom(); });
            AddEnum("Grass", _edit.Grass, new[] { "Off", "Low", "Medium", "High", "Very high" }, v => { _edit.Grass = v; MarkCustom(); });
            AddEnum("Tree detail", _edit.Trees, new[] { "Low", "Medium", "High", "Very high" }, v => { _edit.Trees = v; MarkCustom(); });
            AddEnum("Terrain detail", _edit.Terrain, new[] { "Low", "Medium", "High", "Very high" }, v => { _edit.Terrain = v; MarkCustom(); });
            AddSlider("Render scale", "Lower renders the 3D view at a lower resolution for more FPS", 50, 100, _edit.RenderScale, "%", v => { _edit.RenderScale = v; MarkCustom(); });
            int[] msaaSamples = { 1, 2, 4, 8 };
            AddDropdown("MSAA", "Smooths the edges of leaves and grass", new[] { "Off", "2x", "4x", "8x" }, Mathf.Max(0, Array.IndexOf(msaaSamples, _edit.Msaa)), i => { _edit.Msaa = msaaSamples[i]; MarkCustom(); });
            AddSwitch("Bloom", "Soft glow around bright light", _edit.Bloom, v => { _edit.Bloom = v; MarkCustom(); });
            AddSlider("Field of view", "", 60, 110, _edit.FieldOfView, "°", v => _edit.FieldOfView = v);
        }

        void BuildControlsTab()
        {
            AddSlider("Mouse sensitivity", "", 1, 100, _edit.MouseSensitivity, "", v => _edit.MouseSensitivity = v);
            AddSlider("Mouse sensitivity X", "Horizontal multiplier", 10, 200, _edit.MouseSensitivityX, "%", v => _edit.MouseSensitivityX = v);
            AddSlider("Mouse sensitivity Y", "Vertical multiplier", 10, 200, _edit.MouseSensitivityY, "%", v => _edit.MouseSensitivityY = v);
            AddSwitch("Invert mouse", "Invert the vertical axis", _edit.InvertMouse, v => _edit.InvertMouse = v);
            AddSlider("Head bob", "Camera movement while walking and running", 0, 100, _edit.HeadBob, "%", v => _edit.HeadBob = v);
            _content.Add(UIUtil.Text("KEY BINDINGS", "st__section"));
            foreach (var binding in _edit.KeyBindings) AddKeyBinding(binding);
        }

        void BuildAudioTab()
        {
            AddSlider("Master volume", "", 0, 100, _edit.MasterVolume, "%", v => _edit.MasterVolume = v);
            AddSlider("Music volume", "", 0, 100, _edit.MusicVolume, "%", v => _edit.MusicVolume = v);
            AddSlider("Effects volume", "Weapons, footsteps, items", 0, 100, _edit.EffectsVolume, "%", v => _edit.EffectsVolume = v);
            AddSlider("Environment volume", "Wind, rain, animals", 0, 100, _edit.EnvironmentVolume, "%", v => _edit.EnvironmentVolume = v);
            AddSlider("Voice chat volume", "", 0, 100, _edit.VoiceVolume, "%", v => _edit.VoiceVolume = v);
        }

        SweepDropdown _qualityDropdown;

        void MarkCustom()
        {
            _edit.GraphicsQuality = QualityPreset.Custom;
            _qualityDropdown?.SetIndex((int)QualityPreset.Custom, false);
        }

        // ---------- Row builders ----------

        VisualElement AddRow(string label, string hint, out VisualElement control)
        {
            var row = UIUtil.Div("st__row");
            var text = UIUtil.Div();
            text.Add(UIUtil.Text(label, "st__label"));
            if (!string.IsNullOrEmpty(hint)) text.Add(UIUtil.Text(hint, "st__hint"));
            row.Add(text);
            control = UIUtil.Div("st__control");
            row.Add(control);
            _content.Add(row);
            return row;
        }

        void AddDropdown(string label, string hint, IEnumerable<string> options, int index, Action<int> onChange, bool rebuild = false)
        {
            AddRow(label, hint, out var control);
            var dd = new SweepDropdown();
            dd.SetOptions(options, Mathf.Max(0, index));
            dd.IndexChanged += i => { onChange(i); Changed(rebuild); };
            control.Add(dd);
            _dropdowns.Add(dd);
        }

        void AddEnum<T>(string label, T value, string[] names, Action<T> onChange, bool rebuild = false) where T : Enum
        {
            var values = (T[])Enum.GetValues(typeof(T));
            var labels = names ?? values.Select(v => v.ToString()).ToArray();
            AddDropdown(label, "", labels, Array.IndexOf(values, value), i => onChange(values[i]), rebuild);
        }

        void AddSlider(string label, string hint, int min, int max, int value, string suffix, Action<int> onChange)
        {
            AddRow(label, hint, out var control);
            var slider = new SweepSlider(min, max, value, suffix);
            slider.ValueChanged += v => { onChange(v); Changed(false); };
            control.Add(slider);
        }

        void AddSwitch(string label, string hint, bool value, Action<bool> onChange)
        {
            AddRow(label, hint, out var control);
            var state = UIUtil.Text(value ? "ON" : "OFF", "st__switch-state");
            var sw = new SweepSwitch(value);
            sw.ValueChanged += v => { state.text = v ? "ON" : "OFF"; onChange(v); Changed(false); };
            control.Add(state);
            control.Add(sw);
        }

        void AddAction(string label, string hint, string buttonText, Action onClick)
        {
            AddRow(label, hint, out var control);
            control.Add(UIUtil.Button(buttonText, onClick, "btn btn--ghost btn--sm"));
        }

        void AddKeyBinding(KeyBinding binding)
        {
            AddRow(binding.Action, "", out var control);
            Button button = null;
            button = new Button(() => StartListening(binding, button)) { text = Pretty(binding.Key) };
            button.AddToClassList("st__key");
            bool conflict = _edit.KeyBindings.Count(b => string.Equals(b.Key, binding.Key, StringComparison.OrdinalIgnoreCase)) > 1;
            if (conflict)
            {
                button.style.color = new Color(0.95f, 0.45f, 0.35f);
                button.tooltip = "This key is used by more than one action";
            }
            control.Add(button);
        }

        static string Pretty(string key) => key switch
        {
            "LeftShift" => "L-SHIFT",
            "RightShift" => "R-SHIFT",
            "LeftControl" => "L-CTRL",
            "LeftAlt" => "L-ALT",
            _ => key.ToUpperInvariant()
        };

        void StartListening(KeyBinding binding, Button button)
        {
            if (_listening == binding) { StopListening(); return; }
            StopListening();
            _listening = binding;
            _listeningButton = button;
            button.text = "Press a key…";
            button.AddToClassList("st__key--listening");
            Root.Focus();
        }

        void StopListening()
        {
            if (_listeningButton != null)
            {
                _listeningButton.RemoveFromClassList("st__key--listening");
                if (_listening != null) _listeningButton.text = Pretty(_listening.Key);
            }
            _listening = null;
            _listeningButton = null;
        }

        void CloseDropdowns()
        {
            foreach (var d in _dropdowns) d.Close();
        }

        // ---------- Apply / cancel / reset ----------

        void Changed(bool rebuild)
        {
            if (rebuild) Root.schedule.Execute(() => Rebuild(animate: false));
            UpdateDirty();
        }

        void UpdateDirty()
        {
            bool dirty = IsDirty;
            _dirty.EnableInClassList("st__dirty--visible", dirty);
            _apply.SetEnabled(dirty);
        }

        void Apply()
        {
            if (!IsDirty) return;
            _service.Apply(_edit);
            _edit = _service.Current;
            UpdateDirty();
            Toast.Show(Root, "Settings saved");
        }

        void Cancel()
        {
            if (!IsDirty) { _back?.Invoke(); return; }
            _edit = _service.Current;
            Rebuild(animate: false);
            Toast.Show(Root, "Changes reverted", Toast.Kind.Info);
        }

        void ResetToDefault()
        {
            _edit = GameSettings.CreateDefault();
            Rebuild(animate: false);
            Toast.Show(Root, "Defaults loaded · press Apply to save", Toast.Kind.Info);
        }
    }
}
