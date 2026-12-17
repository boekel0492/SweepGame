using Sweep.Core;
using Sweep.Networking;
using Sweep.UI.Components;
using Sweep.UI.Core;
using Sweep.UI.Credits;
using Sweep.UI.ServerBrowser;
using Sweep.UI.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.MainMenu
{
    /// <summary>
    /// Main menu hub. Home, server browser, settings and credits are screens inside one scene
    /// (fast switching, no scene loads). Knows nothing about gameplay: it only talks to GameRoot services.
    /// </summary>
    public sealed class MainMenuController : SceneUIController
    {
        [SerializeField] CreditsData credits;

        readonly ScreenStack _stack = new ScreenStack();
        UIScreen _home;
        ServerBrowserScreen _servers;
        SettingsScreen _settings;
        CreditsScreen _credits;
        VisualElement _exitDialog;
        VisualElement _fogA, _fogB;
        bool _exitOpen;

        protected override void Build(VisualElement root)
        {
            _home = new SimpleScreen(root.Require<VisualElement>("screen-home"));
            _servers = new ServerBrowserScreen(root.Require<VisualElement>("screen-servers"), Game.ServerList, s => Game.Connection.Connect(s), () => _stack.Back());
            _settings = new SettingsScreen(root.Require<VisualElement>("screen-settings"), Game.Settings, () => _stack.Back());
            _credits = new CreditsScreen(root.Require<VisualElement>("screen-credits"), credits);
            root.Require<Button>("credits-back").clicked += () => _stack.Back();

            root.Require<Button>("nav-play").clicked += () => _stack.Push(_servers);
            root.Require<Button>("nav-settings").clicked += () => _stack.Push(_settings);
            root.Require<Button>("nav-credits").clicked += () => _stack.Push(_credits);
            root.Require<Button>("nav-exit").clicked += OpenExit;

            root.Require<Label>("version").text = GameInfo.VersionLabel;
            root.Require<Label>("footer").text = $"© {GameInfo.GameName} · {GameInfo.DevelopedBy}. All rights reserved.";

            _exitDialog = root.Require<VisualElement>("exit-dialog");
            _exitDialog.RegisterCallback<PointerDownEvent>(e => { if (e.target == _exitDialog) CloseExit(); });
            root.Require<Button>("exit-cancel").clicked += CloseExit;
            root.Require<Button>("exit-confirm").clicked += Quit;

            _fogA = root.Q("fog-a");
            _fogB = root.Q("fog-b");
            root.schedule.Execute(DriftFog).Every(33);

            _stack.SetRoot(_home);

            if (!string.IsNullOrEmpty(NetworkSession.LastDisconnectReason))
            {
                string reason = Loc.T(NetworkSession.LastDisconnectReason);
                NetworkSession.LastDisconnectReason = "";
                root.schedule.Execute(() => Toast.Show(root, reason, Toast.Kind.Error, 6000)).StartingIn(600);
            }

            // Staggered entrance of the menu items.
            var news = root.Require<VisualElement>("news");
            UIUtil.AnimateIn(news, "sw-screen--hidden", 350);
            int i = 0;
            foreach (var item in root.Require<VisualElement>("nav").Children())
                UIUtil.AnimateIn(item, "nav-item--enter", 180 + 45 * i++);
        }

        void DriftFog()
        {
            float t = Time.unscaledTime;
            if (_fogA != null) _fogA.style.translate = new Translate(Length.Percent(Mathf.Sin(t / 38f * Mathf.PI * 2f) * 4f), 0);
            if (_fogB != null) _fogB.style.translate = new Translate(Length.Percent(-Mathf.Sin(t / 52f * Mathf.PI * 2f) * 4f), 0);
            if (_fogA != null) _fogA.style.opacity = 0.05f + 0.03f * (0.5f + 0.5f * Mathf.Sin(t / 12f * Mathf.PI * 2f));
        }

        protected override bool OnBack()
        {
            if (_exitOpen) { CloseExit(); return true; }
            if (_stack.Back()) return true;
            OpenExit();
            return true;
        }

        protected override bool OnKey(KeyDownEvent evt) => _settings != null && _settings.IsVisible && _settings.HandleKey(evt);

        void OpenExit()
        {
            if (_exitOpen) return;
            _exitOpen = true;
            _exitDialog.style.display = DisplayStyle.Flex;
            _exitDialog.BringToFront();
            _exitDialog.schedule.Execute(() => _exitDialog.RemoveFromClassList("dialog-backdrop--hidden")).StartingIn(16);
            _exitDialog.Q<Button>("exit-cancel")?.Focus();
        }

        void CloseExit()
        {
            if (!_exitOpen) return;
            _exitOpen = false;
            _exitDialog.AddToClassList("dialog-backdrop--hidden");
            _exitDialog.schedule.Execute(() => { if (!_exitOpen) _exitDialog.style.display = DisplayStyle.None; }).StartingIn(170);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
