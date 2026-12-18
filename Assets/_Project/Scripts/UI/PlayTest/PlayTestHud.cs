using System.Collections.Generic;
using Sweep.Combat;
using Sweep.Core;
using Sweep.Networking;
using Sweep.Player;
using Sweep.UI.Core;
using Sweep.UI.Settings;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Sweep.UI.PlayTest
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class PlayTestHud : SceneUIController
    {
        private VisualElement pauseDialog;
        private readonly ScreenStack pauseStack = new ScreenStack();
        private UIScreen pauseHome;
        private SettingsScreen pauseSettings;
        private Label pauseServer;
        private Label pausePlayers;
        private int pauseVersion;
        private bool paused;
        private bool leaving;
        private bool hintsFilled;
        private VisualElement hudRoot;
        private Label serverCode;
        private VisualElement playersPanel;
        private VisualElement playersList;
        private Label playersCount;
        private float nextPlayersRefresh;
        private VisualElement crosshair;
        private VisualElement hitmarker;
        private VisualElement damageFlash;
        private VisualElement scope;
        private VisualElement scopeLens;
        private Label prompt;
        private VisualElement status;
        private Label weaponName;
        private Label ammo;
        private VisualElement healthFill;
        private Label healthValue;
        private VisualElement death;
        private Label deathInfo;
        private Button respawn;
        private Button respawnBag;
        private bool wasDead;

        public static bool IsPaused { get; private set; }

        protected override void Build(VisualElement root)
        {
            pauseDialog = root.Require<VisualElement>("pause");
            pauseHome = new SimpleScreen(root.Require<VisualElement>("pause-home"));
            if (Game != null)
            {
                pauseSettings = new SettingsScreen(root.Require<VisualElement>("screen-settings"), Game.Settings, () => pauseStack.Back());
            }

            root.Require<Button>("resume").clicked += () => SetPaused(false);
            root.Require<Button>("pause-settings").clicked += () =>
            {
                if (pauseSettings != null)
                {
                    pauseStack.Push(pauseSettings);
                }
            };
            root.Require<Button>("leave").clicked += Leave;
            root.Require<Button>("quit").clicked += Quit;
            pauseServer = root.Q<Label>("pause-server");
            pausePlayers = root.Q<Label>("pause-players");
            hudRoot = root;
            Loc.TranslateTree(root);
            serverCode = root.Q<Label>("server-code");
            playersPanel = root.Q<VisualElement>("players");
            playersList = root.Q<VisualElement>("players-list");
            playersCount = root.Q<Label>("players-count");
            crosshair = root.Q<VisualElement>("crosshair");
            hitmarker = root.Q<VisualElement>("hitmarker");
            damageFlash = root.Q<VisualElement>("damage-flash");
            scope = root.Q<VisualElement>("scope");
            scopeLens = root.Q<VisualElement>("scope-lens");
            prompt = root.Q<Label>("prompt");
            status = root.Q<VisualElement>("status");
            weaponName = root.Q<Label>("weapon-name");
            ammo = root.Q<Label>("ammo");
            healthFill = root.Q<VisualElement>("health-fill");
            healthValue = root.Q<Label>("health-value");
            death = root.Q<VisualElement>("death");
            deathInfo = root.Q<Label>("death-info");
            respawn = root.Q<Button>("respawn");
            if (respawn != null)
            {
                respawn.clicked += OnRespawnClicked;
                respawnBag = new Button(OnRespawnBagClicked) { name = "respawn-bag" };
                foreach (string cls in respawn.GetClasses())
                {
                    respawnBag.AddToClassList(cls);
                }

                respawnBag.style.marginTop = 10;
                respawnBag.style.display = DisplayStyle.None;
                if (respawn.parent != null)
                {
                    respawn.parent.Insert(respawn.parent.IndexOf(respawn) + 1, respawnBag);
                }
            }

            if (scope != null && scopeLens != null)
            {
                scopeLens.style.backgroundImage = new StyleBackground(CreateScopeTexture());
                scope.RegisterCallback<GeometryChangedEvent>(evt => scopeLens.style.width = scope.resolvedStyle.height);
            }
            hintsFilled = false;
            if (GetComponent<SurvivalHud>() == null)
            {
                gameObject.AddComponent<SurvivalHud>();
            }

            if (GetComponent<WorldMapHud>() == null)
            {
                gameObject.AddComponent<WorldMapHud>();
            }

            if (GetComponent<BuildingHud>() == null)
            {
                gameObject.AddComponent<BuildingHud>();
            }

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

            if (WorldMapHud.IsOpen && WorldMapHud.Instance != null)
            {
                WorldMapHud.Instance.Close();
                return true;
            }

            if (BuildingHud.IsOpen)
            {
                BuildingHud.Instance.Close();
                return true;
            }

            if (SurvivalHud.IsOpen && SurvivalHud.Instance != null)
            {
                SurvivalHud.Instance.Close();
                return true;
            }

            if (Game != null && Game.Scenes.IsBusy)
            {
                return true;
            }

            if (paused && pauseStack.Back())
            {
                return true;
            }

            SetPaused(!paused);
            return true;
        }

        protected override bool OnKey(KeyDownEvent evt)
        {
            return paused && pauseSettings != null && pauseSettings.IsVisible && pauseSettings.HandleKey(evt);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        protected override void Update()
        {
            base.Update();

            PlayerController player = PlayerController.Local;
            if (player != null)
            {
                player.InputBlocked = paused || leaving || DevConsole.IsOpen || (Game != null && Game.Scenes.IsBusy);
                player.MovementOnly = SurvivalHud.IsOpen || WorldMapHud.IsOpen || BuildingHud.IsOpen;

                if (!hintsFilled && hudRoot != null)
                {
                    hintsFilled = true;
                    FillHints(hudRoot, player.LocalInput);
                }
            }

            UpdatePlayerList();
            UpdateCombat(player);

            if (!IsLocalDead() && !paused && !leaving && (Game == null || !Game.Scenes.IsBusy) && !DevConsole.IsOpen && !SurvivalHud.IsOpen && !WorldMapHud.IsOpen && !BuildingHud.IsOpen && UnityEngine.Cursor.lockState != CursorLockMode.Locked)
            {
                Mouse mouse = Mouse.current;
                if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                {
                    LockCursor(true);
                }
            }
        }

        private void UpdateCombat(PlayerController player)
        {
            PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : null;
            PlayerWeapons weapons = player != null ? player.GetComponent<PlayerWeapons>() : null;
            PlayerInteraction interaction = player != null ? player.GetComponent<PlayerInteraction>() : null;
            if (health == null || weapons == null)
            {
                return;
            }

            bool dead = health.IsDead;
            if (dead != wasDead)
            {
                wasDead = dead;
                if (dead)
                {
                    LockCursor(false);
                }
                else if (!paused && !SurvivalHud.IsOpen)
                {
                    LockCursor(true);
                }
            }

            if (dead && !DevConsole.IsOpen && UnityEngine.Cursor.lockState == CursorLockMode.Locked)
            {
                LockCursor(false);
            }

            if (death != null)
            {
                death.style.display = dead ? DisplayStyle.Flex : DisplayStyle.None;
                death.style.backgroundColor = new Color(0.08f, 0f, 0f, 0.75f);
                if (dead)
                {
                    float wait = PlayerHealth.RespawnDelay - (Time.time - health.DeathTime);
                    respawn.SetEnabled(wait <= 0f);
                    respawn.text = wait > 0f ? "RESPAWN (" + Mathf.CeilToInt(wait) + ")" : "RESPAWN";
                    UpdateBagButton(player, health, wait);
                    deathInfo.text = Loc.T(string.IsNullOrEmpty(health.KillerName)
                        ? (string.IsNullOrEmpty(health.DeathCause) ? "Je bent doodgegaan." : "Je " + health.DeathCause.Replace("is ", "bent ") + ".")
                        : "Gedood door " + health.KillerName + " met " + health.KillerWeapon + " (" + health.KillDistance + " m" + (health.KilledByHeadshot ? ", headshot" : "") + ")");
                }
            }

            WeaponDefinition weapon = dead ? null : weapons.ActiveWeapon;
            bool scoped = WeaponMods.IsScoped(weapon, weapons.ActiveMods) && weapons.AimBlend > 0.9f;
            if (scope != null)
            {
                scope.style.display = scoped ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (crosshair != null)
            {
                crosshair.style.display = dead || SurvivalHud.IsOpen || WorldMapHud.IsOpen || BuildingHud.IsOpen || weapons.AimBlend > 0.5f ? DisplayStyle.None : DisplayStyle.Flex;
                crosshair.EnableInClassList("hud-crosshair--interact", !dead && interaction != null && interaction.Current != null);
            }

            if (hitmarker != null)
            {
                float age = Time.time - weapons.LastHitTime;
                hitmarker.style.opacity = age < 0.25f ? 1f - age / 0.25f : 0f;
                hitmarker.EnableInClassList("hud-hitmarker--kill", weapons.LastHitKill);
            }

            if (damageFlash != null)
            {
                float since = Time.time - health.LastDamageTime;
                damageFlash.style.opacity = since < 0.5f ? (1f - since / 0.5f) * 0.35f : 0f;
            }

            if (status != null)
            {
                status.style.display = weapon != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (weapon != null)
                {
                    weaponName.text = Loc.T(weapon.DisplayName).ToUpperInvariant();
                    ammo.text = weapons.IsReloading ? Loc.T("HERLADEN") : weapons.DisplayedMagazine + " / " + weapons.ReserveAmmo;
                }
            }

            if (healthFill != null)
            {
                float fraction = Mathf.Clamp01(health.Current / PlayerHealth.MaxHealth);
                healthFill.style.width = Length.Percent(fraction * 100f);
                healthFill.style.backgroundColor = Color.Lerp(new Color(0.85f, 0.25f, 0.2f), new Color(0.47f, 0.78f, 0.43f), fraction);
                healthValue.text = Mathf.CeilToInt(health.Current).ToString();
            }

            if (prompt != null)
            {
                IInteractable current = interaction != null ? interaction.Current : null;
                // A despawned target (a corpse that just vanished) may still be Current this frame: its lists are gone.
                string text = current != null && (current as UnityEngine.Object) != null && current.CanInteract ? current.Prompt : DoorPrompt(player);
                prompt.text = text != null && !dead ? Loc.T(text).Replace("[E]", "[" + Keybinds.Label("Interact", Key.E) + "]") : "";
            }
        }

        private static string DoorPrompt(PlayerController player)
        {
            Sweep.Building.PlayerBuilding building = player != null ? player.GetComponent<Sweep.Building.PlayerBuilding>() : null;
            Sweep.Building.BuildingManager manager = Sweep.Building.BuildingManager.Instance;
            if (building == null || building.DoorTarget == 0 || manager == null || !manager.TryGet(building.DoorTarget, out Sweep.Building.BuildingRecord record))
            {
                return null;
            }

            return record.DoorOpen ? "[E] Deur sluiten" : "[E] Deur openen";
        }

        private static bool IsLocalDead()
        {
            PlayerController player = PlayerController.Local;
            PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : null;
            return health != null && health.IsDead;
        }

        private void UpdateBagButton(PlayerController player, PlayerHealth health, float wait)
        {
            if (respawnBag == null)
            {
                return;
            }

            Sweep.Building.PlayerBuilding building = player.GetComponent<Sweep.Building.PlayerBuilding>();
            Sweep.Building.BuildingManager manager = Sweep.Building.BuildingManager.Instance;
            bool hasBag = building != null && manager != null && manager.FindSleepingBag(building.OwnerKey, out _);
            respawnBag.style.display = hasBag ? DisplayStyle.Flex : DisplayStyle.None;
            if (!hasBag)
            {
                return;
            }

            float left = Mathf.Max(wait, health.BagCooldownLeft);
            respawnBag.SetEnabled(left <= 0f);
            string label = Loc.T("RESPAWN BIJ SLAAPZAK");
            respawnBag.text = left > 0f ? label + " (" + Mathf.CeilToInt(left) + ")" : label;
        }

        private void OnRespawnBagClicked()
        {
            PlayerController player = PlayerController.Local;
            PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : null;
            if (health != null)
            {
                health.RequestRespawn(true);
            }
        }

        private void OnRespawnClicked()
        {
            PlayerController player = PlayerController.Local;
            PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : null;
            if (health != null)
            {
                health.RequestRespawn();
            }
        }

        private static Texture2D CreateScopeTexture()
        {
            const int size = 512;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            Color32[] pixels = new Color32[size * size];
            float center = (size - 1) * 0.5f;
            float radius = size * 0.47f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    float outside = Mathf.Clamp01((distance - radius) / 3f);
                    bool line = (Mathf.Abs(dx) < 1.2f || Mathf.Abs(dy) < 1.2f) && distance < radius;
                    bool thick = (Mathf.Abs(dx) < 3f && Mathf.Abs(dy) > radius * 0.55f) || (Mathf.Abs(dy) < 3f && Mathf.Abs(dx) > radius * 0.55f);
                    byte alpha = (byte)(Mathf.Max(outside, line || (thick && distance < radius) ? 1f : 0f) * 255f);
                    pixels[y * size + x] = new Color32(0, 0, 0, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private void UpdatePlayerList()
        {
            if (playersPanel == null)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            bool show = keyboard != null && keyboard.pKey.isPressed && !SurvivalHud.IsOpen && !paused && !leaving && !DevConsole.IsOpen;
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

            string name = string.IsNullOrEmpty(identity.DisplayName) ? Loc.T("Speler") : identity.DisplayName;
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
            if (value != paused)
            {
                MenuBlur.Request(value);
            }

            paused = value;
            IsPaused = value;
            if (serverCode != null)
            {
                bool hasCode = !string.IsNullOrEmpty(NetworkSession.HostCode);
                serverCode.text = hasCode ? Loc.T("SERVERCODE: " + NetworkSession.HostCode) : "";
                serverCode.style.display = hasCode ? DisplayStyle.Flex : DisplayStyle.None;
            }

            int version = ++pauseVersion;
            VisualElement sweepRoot = pauseDialog;
            while (sweepRoot != null && !sweepRoot.ClassListContains("sweep-root"))
            {
                sweepRoot = sweepRoot.parent;
            }

            sweepRoot?.EnableInClassList("pm-open", value);
            if (value)
            {
                pauseStack.SetRoot(pauseHome);
                if (pauseServer != null)
                {
                    ServerInfo server = Game != null ? Game.Connection.CurrentServer : null;
                    pauseServer.text = server != null ? server.Name : "Sweep";
                }

                if (pausePlayers != null)
                {
                    int count = 0;
                    foreach (PlayerIdentity unused in PlayerIdentity.All)
                    {
                        count++;
                    }

                    pausePlayers.text = Loc.T("Spelers") + ": " + count + " / " + NetworkSession.MaxPlayers;
                }

                pauseDialog.style.display = DisplayStyle.Flex;
                pauseDialog.BringToFront();
                pauseDialog.AddToClassList("pm--hidden");
                pauseDialog.schedule.Execute(() =>
                {
                    if (version == pauseVersion)
                    {
                        pauseDialog.RemoveFromClassList("pm--hidden");
                    }
                }).StartingIn(16);
                int index = 0;
                VisualElement nav = pauseDialog.Q<VisualElement>("pause-nav");
                if (nav != null)
                {
                    foreach (VisualElement item in nav.Children())
                    {
                        UIUtil.AnimateIn(item, "nav-item--enter", 60 + 40 * index++);
                    }
                }
            }
            else
            {
                pauseDialog.AddToClassList("pm--hidden");
                pauseDialog.schedule.Execute(() =>
                {
                    if (version == pauseVersion)
                    {
                        pauseDialog.style.display = DisplayStyle.None;
                    }
                }).StartingIn(200);
            }

            LockCursor(!value && !IsLocalDead());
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
            SetHint(root, "hint-reload", Keybinds.Label("Reload", Key.R));
            SetHint(root, "hint-pickup", Keybinds.Label("Interact", Key.E) + " / " + Keybinds.Label("Drop item", Key.G));
            SetHint(root, "hint-inventory", Keybinds.Label("Inventory", Key.Tab) + " / " + Keybinds.Label("Crafting", Key.Q));
            SetHint(root, "hint-map", Keybinds.Label("Map", Key.M));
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
