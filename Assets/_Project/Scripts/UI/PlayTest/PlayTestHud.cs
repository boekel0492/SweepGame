using System.Collections.Generic;
using Sweep.Networking;
using Sweep.Player;
using Sweep.UI.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Sweep.UI.PlayTest
{
    public sealed class PlayTestHud : SceneUIController
    {
        private VisualElement pauseDialog;
        private bool paused;
        private bool leaving;
        private bool hintsFilled;
        private VisualElement hudRoot;
        private Label serverCode;
        private VisualElement playersPanel;
        private VisualElement playersList;
        private Label playersCount;
        private float nextPlayersRefresh;

        protected override void Build(VisualElement root)
        {
            pauseDialog = root.Require<VisualElement>("pause");
            root.Require<Button>("resume").clicked += () => SetPaused(false);
            root.Require<Button>("leave").clicked += Leave;
            hudRoot = root;
            serverCode = root.Q<Label>("server-code");
            playersPanel = root.Q<VisualElement>("players");
            playersList = root.Q<VisualElement>("players-list");
            playersCount = root.Q<Label>("players-count");
            hintsFilled = false;
            SetPaused(false);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        protected override bool OnBack()
        {
            if (leaving)
            {
                return true;
            }

            SetPaused(!paused);
            return true;
        }

        protected override void Update()
        {
            base.Update();

            PlayerController player = PlayerController.Local;
            if (player != null)
            {
                player.InputBlocked = paused || leaving || DevConsole.IsOpen;

                if (!hintsFilled && hudRoot != null)
                {
                    hintsFilled = true;
                    FillHints(hudRoot, player.LocalInput);
                }
            }

            UpdatePlayerList();

            if (!paused && !leaving && !DevConsole.IsOpen && UnityEngine.Cursor.lockState != CursorLockMode.Locked)
            {
                Mouse mouse = Mouse.current;
                if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                {
                    LockCursor(true);
                }
            }
        }

        private void UpdatePlayerList()
        {
            if (playersPanel == null)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            bool show = keyboard != null && keyboard.tabKey.isPressed && !paused && !leaving && !DevConsole.IsOpen;
            playersPanel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                nextPlayersRefresh = 0f;
                return;
            }

            if (Time.unscaledTime < nextPlayersRefresh)
            {
                return;
            }

            nextPlayersRefresh = Time.unscaledTime + 0.25f;
            List<PlayerIdentity> identities = new List<PlayerIdentity>(PlayerIdentity.All);
            identities.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, System.StringComparison.OrdinalIgnoreCase));

            playersCount.text = identities.Count + " / " + NetworkSession.MaxPlayers;
            playersList.Clear();
            foreach (PlayerIdentity identity in identities)
            {
                playersList.Add(BuildPlayerRow(identity));
            }
        }

        private static VisualElement BuildPlayerRow(PlayerIdentity identity)
        {
            VisualElement row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("hud-player");
            if (identity.IsOwner)
            {
                row.AddToClassList("hud-player--self");
            }

            string name = string.IsNullOrEmpty(identity.DisplayName) ? "Speler" : identity.DisplayName;
            VisualElement avatar = new VisualElement { pickingMode = PickingMode.Ignore };
            avatar.AddToClassList("hud-player__avatar");
            Texture2D picture = SteamService.GetAvatar(identity.SteamId);
            if (picture != null)
            {
                avatar.style.backgroundImage = new StyleBackground(picture);
            }
            else
            {
                Label initial = new Label(name.Substring(0, 1).ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
                initial.AddToClassList("hud-player__initial");
                avatar.Add(initial);
            }

            row.Add(avatar);

            Label nameLabel = new Label(name) { pickingMode = PickingMode.Ignore, enableRichText = false };
            nameLabel.AddToClassList("hud-player__name");
            row.Add(nameLabel);

            if (identity.IsAdmin)
            {
                Label badge = new Label("ADMIN") { pickingMode = PickingMode.Ignore };
                badge.AddToClassList("hud-player__badge");
                row.Add(badge);
            }

            Label ping = new Label(identity.Ping + " ms") { pickingMode = PickingMode.Ignore };
            ping.AddToClassList("hud-player__ping");
            row.Add(ping);
            return row;
        }

        private void SetPaused(bool value)
        {
            paused = value;
            if (serverCode != null)
            {
                bool hasCode = !string.IsNullOrEmpty(NetworkSession.HostCode);
                serverCode.text = hasCode ? "SERVERCODE: " + NetworkSession.HostCode : "";
                serverCode.style.display = hasCode ? DisplayStyle.Flex : DisplayStyle.None;
            }

            pauseDialog.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            if (value)
            {
                pauseDialog.AddToClassList("dialog-backdrop--hidden");
                pauseDialog.schedule.Execute(() => pauseDialog.RemoveFromClassList("dialog-backdrop--hidden")).StartingIn(16);
            }

            LockCursor(!value);
        }

        private void Leave()
        {
            if (leaving)
            {
                return;
            }

            leaving = true;
            pauseDialog.style.display = DisplayStyle.None;
            LockCursor(false);
            if (Game != null)
            {
                Game.Connection.Disconnect();
            }
        }

        private static void LockCursor(bool locked)
        {
            UnityEngine.Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            UnityEngine.Cursor.visible = !locked;
        }

        private static void FillHints(VisualElement root, LocalPlayerInput keys)
        {
            SetHint(root, "hint-move", keys == null ? "W A S D" :
                keys.GetKeyLabel("Move forward") + " " + keys.GetKeyLabel("Move left") + " " + keys.GetKeyLabel("Move backward") + " " + keys.GetKeyLabel("Move right"));
            SetHint(root, "hint-sprint", keys == null ? "LeftShift" : keys.GetKeyLabel("Sprint"));
            SetHint(root, "hint-crouch", keys == null ? "C" : keys.GetKeyLabel("Crouch"));
            SetHint(root, "hint-jump", keys == null ? "Space" : keys.GetKeyLabel("Jump"));
        }

        private static void SetHint(VisualElement root, string name, string keys)
        {
            Label label = root.Q<Label>(name);
            if (label != null)
            {
                label.text = keys.ToUpperInvariant();
            }
        }
    }
}
