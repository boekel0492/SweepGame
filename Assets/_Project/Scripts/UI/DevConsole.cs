using System;
using System.Collections.Generic;
using System.Text;
using Sweep.Core;
using Sweep.Networking;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Sweep.UI
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class DevConsole : MonoBehaviour
    {
        private const int MaxLines = 300;

        private sealed class Command
        {
            public string Usage;
            public string Help;
            public Action<string[]> Run;
        }

        private struct Line
        {
            public string Text;
            public string Raw;
            public int Count;
            public Color Color;
        }

        private static DevConsole instance;
        private static readonly List<Line> lines = new List<Line>();
        private static readonly Dictionary<string, Command> commands = new Dictionary<string, Command>();

        private readonly List<string> history = new List<string>();
        private int historyIndex;
        private UIDocument document;
        private VisualElement panel;
        private ScrollView log;
        private TextField input;
        private CursorLockMode previousLock;
        private bool previousVisible;

        private static int closedFrame = -1;

        public static bool IsOpen { get; private set; }

        public static bool BlocksEscape => IsOpen || closedFrame == Time.frameCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            lines.Clear();
            commands.Clear();
            IsOpen = false;
            closedFrame = -1;
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            RegisterDefaults();

            GameObject host = new GameObject("DevConsole");
            host.SetActive(false);
            DontDestroyOnLoad(host);
            PanelSettings shared = Resources.Load<PanelSettings>("Sweep/SweepPanelSettings");
            PanelSettings panelSettings = shared != null ? Instantiate(shared) : ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "SweepConsolePanel (Runtime)";
            panelSettings.sortingOrder = 2000;
            UIDocument consoleDocument = host.AddComponent<UIDocument>();
            consoleDocument.panelSettings = panelSettings;
            consoleDocument.sortingOrder = 1000;
            instance = host.AddComponent<DevConsole>();
            host.SetActive(true);
        }

        public static void Register(string name, string usage, string help, Action<string[]> run)
        {
            commands[name.ToLowerInvariant()] = new Command { Usage = usage, Help = help, Run = run };
        }

        public static void Print(string text)
        {
            Add(text, new Color(0.85f, 0.85f, 0.85f));
        }

        public static void Open(string prefill = "")
        {
            if (instance != null)
            {
                instance.SetOpen(true, prefill);
            }
        }

        public static void Close()
        {
            if (instance != null)
            {
                instance.SetOpen(false, "");
            }
        }

        private void Start()
        {
            document = GetComponent<UIDocument>();
            BuildUi();
            Rebuild();
            SetOpen(false, "");
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                Application.logMessageReceived -= OnLog;
                instance = null;
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.backquoteKey.wasPressedThisFrame || keyboard.f1Key.wasPressedThisFrame)
            {
                SetOpen(!IsOpen, "");
            }
            else if (IsOpen && keyboard.escapeKey.wasPressedThisFrame)
            {
                SetOpen(false, "");
            }

            if (IsOpen && UnityEngine.Cursor.lockState != CursorLockMode.None)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
        }

        private void BuildUi()
        {
            VisualElement root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = 0;
            root.style.right = 0;
            root.style.top = 0;
            root.style.bottom = 0;

            Font regular = Resources.Load<Font>("Sweep/Fonts/ConsoleRegular");
            Font bold = Resources.Load<Font>("Sweep/Fonts/ConsoleBold");
            panel = new VisualElement();
            if (regular != null)
            {
                panel.style.unityFontDefinition = FontDefinition.FromFont(regular);
            }

            panel.style.position = Position.Absolute;
            panel.style.left = 0;
            panel.style.right = 0;
            panel.style.top = 0;
            panel.style.height = Length.Percent(45);
            panel.style.backgroundColor = new Color(0.06f, 0.063f, 0.067f, 0.94f);
            panel.style.borderBottomWidth = 2;
            panel.style.borderBottomColor = new Color(1f, 0.416f, 0f);
            panel.style.paddingLeft = 16;
            panel.style.paddingRight = 16;
            panel.style.paddingTop = 10;
            panel.style.paddingBottom = 10;
            root.Add(panel);

            Label title = new Label(Loc.T("SWEEP CONSOLE  ·  typ 'help' voor commando's  ·  ` of F1 om te sluiten"));
            title.style.color = new Color(1f, 0.416f, 0f);
            title.style.fontSize = 12;
            title.style.letterSpacing = 1.2f;
            if (bold != null)
            {
                title.style.unityFontDefinition = FontDefinition.FromFont(bold);
            }
            title.style.marginBottom = 6;
            panel.Add(title);

            log = new ScrollView(ScrollViewMode.Vertical);
            log.style.flexGrow = 1;
            panel.Add(log);

            input = new TextField();
            input.style.marginTop = 8;
            input.style.marginLeft = 0;
            input.style.marginRight = 0;
            input.style.fontSize = 15;
            VisualElement field = input.Q<VisualElement>(className: TextField.inputUssClassName);
            if (field != null)
            {
                field.style.backgroundColor = new Color(0.925f, 0.918f, 0.902f, 0.04f);
                field.style.borderTopWidth = 1;
                field.style.borderBottomWidth = 1;
                field.style.borderLeftWidth = 1;
                field.style.borderRightWidth = 1;
                Color border = new Color(0.925f, 0.918f, 0.902f, 0.12f);
                field.style.borderTopColor = border;
                field.style.borderBottomColor = border;
                field.style.borderLeftColor = border;
                field.style.borderRightColor = border;
                field.style.borderTopLeftRadius = 7;
                field.style.borderTopRightRadius = 7;
                field.style.borderBottomLeftRadius = 7;
                field.style.borderBottomRightRadius = 7;
                field.style.height = 40;
                field.style.paddingLeft = 12;
                field.style.paddingRight = 12;
                field.style.color = new Color(0.925f, 0.918f, 0.902f);
                if (regular != null)
                {
                    field.style.unityFontDefinition = FontDefinition.FromFont(regular);
                }
            }

            input.Query<TextElement>().ForEach(text =>
            {
                text.style.color = new Color(0.925f, 0.918f, 0.902f);
                if (regular != null)
                {
                    text.style.unityFontDefinition = FontDefinition.FromFont(regular);
                }
            });
#pragma warning disable CS0618 // USS-variant werkt niet voor inline-gebouwde velden
            input.textSelection.cursorColor = new Color(1f, 0.416f, 0f);
            input.textSelection.selectionColor = new Color(1f, 0.416f, 0f, 0.35f);
#pragma warning restore CS0618
            input.RegisterCallback<FocusInEvent>(evt => SetFieldFocus(field, true));
            input.RegisterCallback<FocusOutEvent>(evt => SetFieldFocus(field, false));
            input.RegisterCallback<KeyDownEvent>(OnInputKey, TrickleDown.TrickleDown);
            input.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue != null && evt.newValue.IndexOf('`') >= 0)
                {
                    input.SetValueWithoutNotify(evt.newValue.Replace("`", ""));
                }
            });
            panel.Add(input);
        }

        private static void SetFieldFocus(VisualElement field, bool focused)
        {
            if (field == null)
            {
                return;
            }

            Color border = focused ? new Color(1f, 0.416f, 0f, 0.8f) : new Color(0.925f, 0.918f, 0.902f, 0.12f);
            field.style.borderTopColor = border;
            field.style.borderBottomColor = border;
            field.style.borderLeftColor = border;
            field.style.borderRightColor = border;
        }

        private void SetOpen(bool open, string prefill)
        {
            if (panel == null)
            {
                return;
            }

            if (open && !IsOpen)
            {
                previousLock = UnityEngine.Cursor.lockState;
                previousVisible = UnityEngine.Cursor.visible;
            }

            IsOpen = open;
            panel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;

            if (open)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
                input.SetValueWithoutNotify(prefill ?? "");
                input.schedule.Execute(() =>
                {
                    input.Focus();
                    input.SelectRange(input.value.Length, input.value.Length);
                    log.scrollOffset = new Vector2(0f, float.MaxValue);
                }).StartingIn(1);
            }
            else
            {
                closedFrame = Time.frameCount;
                input.Blur();
                UnityEngine.Cursor.lockState = previousLock;
                UnityEngine.Cursor.visible = previousVisible;
            }
        }

        private void OnInputKey(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                string text = input.value;
                input.SetValueWithoutNotify("");
                Execute(text);
                evt.StopPropagation();
                input.schedule.Execute(() => input.Focus()).StartingIn(1);
            }
            else if (evt.keyCode == KeyCode.UpArrow && history.Count > 0)
            {
                historyIndex = Mathf.Clamp(historyIndex - 1, 0, history.Count - 1);
                input.SetValueWithoutNotify(history[historyIndex]);
                evt.StopPropagation();
            }
            else if (evt.keyCode == KeyCode.DownArrow && history.Count > 0)
            {
                historyIndex = Mathf.Clamp(historyIndex + 1, 0, history.Count);
                input.SetValueWithoutNotify(historyIndex < history.Count ? history[historyIndex] : "");
                evt.StopPropagation();
            }
        }

        private void Execute(string text)
        {
            text = text?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            history.Add(text);
            historyIndex = history.Count;
            Add("> " + text, new Color(1f, 0.416f, 0f));

            string[] parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string name = parts[0].ToLowerInvariant();
            string[] args = new string[parts.Length - 1];
            Array.Copy(parts, 1, args, 0, args.Length);

            if (!commands.TryGetValue(name, out Command command))
            {
                Add("Onbekend commando: " + name + ". Typ 'help'.", new Color(1f, 0.45f, 0.4f));
                return;
            }

            try
            {
                command.Run(args);
            }
            catch (Exception exception)
            {
                Add("Fout: " + exception.Message, new Color(1f, 0.45f, 0.4f));
            }
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            Color color;
            switch (type)
            {
                case LogType.Error:
                case LogType.Exception:
                case LogType.Assert:
                    color = new Color(1f, 0.45f, 0.4f);
                    break;
                case LogType.Warning:
                    color = new Color(1f, 0.82f, 0.4f);
                    break;
                default:
                    color = new Color(0.85f, 0.85f, 0.85f);
                    break;
            }

            Add(condition, color);
        }

        private static void Add(string text, Color color)
        {
            text = Loc.T(text);
            if (lines.Count > 0 && lines[lines.Count - 1].Raw == text)
            {
                Line last = lines[lines.Count - 1];
                last.Count++;
                last.Text = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + "  (x" + last.Count + ")";
                lines[lines.Count - 1] = last;
                if (instance != null && instance.log != null && instance.log.contentContainer.childCount > 0)
                {
                    Label label = instance.log.contentContainer[instance.log.contentContainer.childCount - 1] as Label;
                    if (label != null)
                    {
                        label.text = last.Text;
                    }
                }

                return;
            }

            lines.Add(new Line { Text = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text, Raw = text, Count = 1, Color = color });
            if (lines.Count > MaxLines)
            {
                lines.RemoveAt(0);
                if (instance != null && instance.log != null && instance.log.contentContainer.childCount > 0)
                {
                    instance.log.contentContainer.RemoveAt(0);
                }
            }

            if (instance != null && instance.log != null)
            {
                instance.AddLabel(lines[lines.Count - 1]);
            }
        }

        private void Rebuild()
        {
            log.Clear();
            foreach (Line line in lines)
            {
                AddLabel(line);
            }
        }

        private void AddLabel(Line line)
        {
            Label label = new Label(line.Text);
            label.style.color = line.Color;
            label.style.fontSize = 13;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.selection.isSelectable = true;
            log.Add(label);
            if (IsOpen)
            {
                log.schedule.Execute(() => log.scrollOffset = new Vector2(0f, float.MaxValue)).StartingIn(1);
            }
        }

        private static void RegisterDefaults()
        {
            Register("help", "help", "Laat alle commando's zien.", args =>
            {
                StringBuilder builder = new StringBuilder("Commando's:");
                foreach (KeyValuePair<string, Command> pair in commands)
                {
                    builder.Append("\n  ").Append(pair.Value.Usage).Append("  -  ").Append(pair.Value.Help);
                }

                Print(builder.ToString());
            });

            Register("clear", "clear", "Maakt de console leeg.", args =>
            {
                lines.Clear();
                if (instance != null)
                {
                    instance.log.Clear();
                }
            });

            Register("host", "host [lan]", "Start een server. Zonder 'lan' krijg je een servercode (je IP blijft verborgen).", args =>
            {
                bool lan = args.Length > 0 && args[0].ToLowerInvariant() == "lan";
                Connect(lan ? PlaceholderServerListProvider.LanHostId : PlaceholderServerListProvider.HostId, lan ? "LAN server" : "Sweep Play-test");
            });

            Register("join", "join <code>", "Verbind met een server via servercode.", args =>
            {
                if (args.Length == 0)
                {
                    Print("Gebruik: join <code>");
                    return;
                }

                NetworkSession.JoinCode = args[0].Trim().ToUpperInvariant();
                Connect(PlaceholderServerListProvider.JoinId, "Servercode " + NetworkSession.JoinCode);
            });

            Register("connect", "connect <ip>", "Verbind direct met een LAN-server via IP (poort " + NetworkSession.Port + ").", args =>
            {
                if (args.Length == 0)
                {
                    Print("Gebruik: connect <ip>");
                    return;
                }

                NetworkSession.JoinAddress = args[0].Trim();
                Connect(PlaceholderServerListProvider.DirectId, NetworkSession.JoinAddress);
            });

            Register("disconnect", "disconnect", "Verlaat de server en ga terug naar het menu.", args =>
            {
                if (GameRoot.Instance != null)
                {
                    GameRoot.Instance.Connection.Disconnect();
                }
            });

            Register("code", "code", "Laat de servercode van jouw server zien en kopieert hem.", args =>
            {
                if (string.IsNullOrEmpty(NetworkSession.HostCode))
                {
                    Print("Geen servercode. Start eerst een server met 'host'.");
                    return;
                }

                GUIUtility.systemCopyBuffer = NetworkSession.HostCode;
                Print("Servercode: " + NetworkSession.HostCode + " (gekopieerd)");
            });

            Register("status", "status", "Laat de verbinding en spelers zien.", args =>
            {
                NetworkManager manager = NetworkManager.Singleton;
                if (manager == null || !manager.IsListening)
                {
                    Print("Niet verbonden.");
                    return;
                }

                string role = manager.IsHost ? "Host" : manager.IsServer ? "Server" : "Client";
                StringBuilder builder = new StringBuilder();
                builder.Append("Rol: ").Append(role);
                builder.Append(NetworkSession.UseRelay ? "  ·  via Relay" : "  ·  LAN/IP");
                if (!string.IsNullOrEmpty(NetworkSession.HostCode))
                {
                    builder.Append("  ·  code ").Append(NetworkSession.HostCode);
                }

                builder.Append("\nSpelers: ").Append(PlayerIdentity.All.Count).Append("/").Append(NetworkSession.MaxPlayers);
                foreach (PlayerIdentity identity in PlayerIdentity.All)
                {
                    builder.Append("\n  #").Append(identity.OwnerClientId).Append("  ").Append(identity.DisplayName)
                        .Append("  ·  ").Append(identity.Ping).Append(" ms")
                        .Append(identity.IsAdmin ? "  ·  ADMIN" : "")
                        .Append(identity.IsOwner ? "  (jij)" : "");
                }

                Print(builder.ToString());
            });

            RegisterServerCommand("players", "players", "Admin: lijst met spelers, SteamID's en ping.");
            RegisterServerCommand("kick", "kick <speler> [reden]", "Admin: speler van de server gooien.");
            RegisterServerCommand("ban", "ban <speler/steamid> [reden]", "Admin: speler permanent verbannen.");
            RegisterServerCommand("unban", "unban <steamid>", "Admin: ban opheffen.");
            RegisterServerCommand("bans", "bans", "Admin: banlijst bekijken.");
            RegisterServerCommand("tp", "tp <speler> | tp <speler> <naar> | tp <x> <y> <z>", "Admin: teleporteren.");
            RegisterServerCommand("noclip", "noclip [speler]", "Admin: vliegen door muren aan/uit.");
            RegisterServerCommand("whitelist", "whitelist on|off|add|remove|list", "Admin: alleen toegestane spelers toelaten.");
            RegisterServerCommand("admin", "admin add|remove|list <speler/steamid>", "Host: admins beheren.");
            RegisterServerCommand("give", "give <item> [aantal] [speler]", "Admin: item geven (wapens krijgen 3 magazijnen).");
            RegisterServerCommand("items", "items", "Admin: lijst met alle items.");
            RegisterServerCommand("world", "world [naam]", "Admin: wereld bekijken of wisselen (opslag per server).");
            RegisterServerCommand("seed", "seed [getal|random]", "Admin: wereld-seed bekijken of instellen (na herstart).");
            RegisterServerCommand("time", "time [uur]", "Admin: tijd van de dag bekijken of zetten (0-24).");
            RegisterServerCommand("harvest", "harvest stone|ore|tree|regrow", "Admin: naar de dichtstbijzijnde rots/boom, of alles laten teruggroeien.");
            RegisterServerCommand("deur", "deur [nummer|open|dicht]", "Admin: wereld-deuren tellen, naar deur <nummer> gaan, of deuren in de buurt open/dicht zetten.");
            RegisterServerCommand("bw", "bw [aan|uit|lift <0-5>|test]", "Admin: Blackwater - stroom, lift en de automatische test.");
            RegisterServerCommand("save", "save", "Admin: alle spelers nu opslaan.");
            RegisterServerCommand("heal", "heal [speler]", "Admin: volledig genezen, eten en drinken vol.");
            RegisterServerCommand("kill", "kill [speler]", "Admin: speler doden.");

            Register("thirdperson", "thirdperson", "Admin: debug camera behind your character on/off.", args =>
            {
                PlayerController local = PlayerController.Local;
                PlayerIdentity me = null;
                foreach (PlayerIdentity identity in PlayerIdentity.All)
                {
                    if (identity.IsOwner)
                    {
                        me = identity;
                    }
                }

                if (local == null || me == null)
                {
                    Print("Not in a game.");
                    return;
                }

                if (!me.IsAdmin)
                {
                    Print("Admins only.");
                    return;
                }

                local.SetThirdPerson(!local.ThirdPerson);
                Print("Third person " + (local.ThirdPerson ? "on" : "off"));
            });

            Register("look", "look <pitch> [yaw]", "Admin: point your view at a pitch (down = positive) and optional yaw.", args =>
            {
                PlayerController local = PlayerController.Local;
                PlayerIdentity me = null;
                foreach (PlayerIdentity identity in PlayerIdentity.All)
                {
                    if (identity.IsOwner)
                    {
                        me = identity;
                    }
                }

                if (local == null || me == null || !me.IsAdmin)
                {
                    Print(local == null ? "Not in a game." : "Admins only.");
                    return;
                }

                if (args.Length < 1 || !float.TryParse(args[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pitch))
                {
                    Print("Pitch " + local.Look.Pitch.ToString("0") + "  yaw " + local.Look.Yaw.ToString("0"));
                    return;
                }

                float yaw = local.Look.Yaw;
                if (args.Length > 1)
                {
                    float.TryParse(args[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out yaw);
                }

                local.Look.SetLook(pitch, yaw);
            });

            Register("fps", "fps", "Laat de huidige fps zien.", args =>
            {
                Print("FPS: " + Mathf.RoundToInt(1f / Mathf.Max(Time.smoothDeltaTime, 0.0001f)));
            });

            Register("fpslimit", "fpslimit <n>", "Frame limit until the next settings change (0 = none, for measuring).", args =>
            {
                if (args.Length > 0 && int.TryParse(args[0], out int limit))
                {
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = limit > 0 ? limit : -1;
                }

                Print("Frame limit: " + (Application.targetFrameRate > 0 ? Application.targetFrameRate.ToString() : "none"));
            });

            Register("perf", "perf", "Lists visible renderers and draws per world group (performance check).", args =>
            {
                var groups = new Dictionary<string, Vector2Int>();
                foreach (Renderer renderer in UnityEngine.Object.FindObjectsByType<Renderer>())
                {
                    if (!renderer.enabled || !renderer.isVisible) continue;
                    Transform t = renderer.transform;
                    while (t.parent != null && t.parent.parent != null) t = t.parent;
                    string key = t.name;
                    groups.TryGetValue(key, out Vector2Int count);
                    groups[key] = count + new Vector2Int(1, renderer.sharedMaterials.Length);
                }
                var sorted = new List<KeyValuePair<string, Vector2Int>>(groups);
                sorted.Sort((a, b) => b.Value.y.CompareTo(a.Value.y));
                for (int i = 0; i < Mathf.Min(8, sorted.Count); i++)
                {
                    Print(sorted[i].Key + ": " + sorted[i].Value.x + " renderers, " + sorted[i].Value.y + " draws");
                }
                var trees = UnityEngine.Object.FindAnyObjectByType<Sweep.WorldGen.TreeRenderer>();
                if (trees != null)
                {
                    Print("Instanced trees: " + trees.DrawnInstances + " of " + trees.TreeCount + " in " + trees.DrawCalls + " draws, range " + trees.MaxDistance + " m");
                    foreach (string line in trees.Report())
                    {
                        Print("  " + line);
                    }
                }
                Terrain terrain = Terrain.activeTerrain;
                if (terrain != null)
                {
                    Print("Terrain trees: " + terrain.terrainData.treeInstanceCount + ", billboard " + terrain.treeBillboardDistance + " m, full LOD max " + terrain.treeMaximumFullLODCount + ", lodBias " + QualitySettings.lodBias);
                }
            });
        }

        private static void RegisterServerCommand(string name, string usage, string help)
        {
            Register(name, usage, help, args => NetMessages.SendCommand(name + " " + string.Join(" ", args)));
        }

        public static void Connect(string id, string name)
        {
            if (GameRoot.Instance == null)
            {
                Print("Game is nog niet klaar.");
                return;
            }

            Close();
            GameRoot.Instance.Connection.Connect(new ServerInfo
            {
                Id = id,
                Name = name,
                Map = "Play-test map",
                Region = "",
                Mode = "",
                MaxPlayers = NetworkSession.MaxPlayers
            });
        }
    }
}
