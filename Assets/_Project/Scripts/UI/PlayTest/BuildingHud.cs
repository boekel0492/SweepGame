using System.Collections.Generic;
using Sweep.Building;
using Sweep.Combat;
using Sweep.Core;
using Sweep.Items;
using Sweep.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Sweep.UI.PlayTest
{
    /// <summary>
    /// Building screens. The blueprint screen (building plan + right mouse button) shows every piece per category
    /// as a technical line drawing on blueprint paper, with costs, what you have and what is missing. The hammer
    /// menu (hammer + right mouse button on a piece) upgrades, repairs and removes. A small line at the bottom
    /// of the screen tells what the preview or the hammer is pointing at.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [RequireComponent(typeof(UIDocument))]
    public sealed class BuildingHud : MonoBehaviour
    {
        private const float OpenTime = 0.22f;
        private const float DrawingPitch = 26f;

        private static readonly Color Paper = new Color(0.07f, 0.16f, 0.29f, 1f);
        private static readonly Color PaperDark = new Color(0.045f, 0.105f, 0.2f, 1f);
        private static readonly Color Ink = new Color(0.86f, 0.93f, 1f, 1f);
        private static readonly Color InkDim = new Color(0.62f, 0.76f, 0.92f, 1f);
        private static readonly Color InkFaint = new Color(0.55f, 0.7f, 0.9f, 0.22f);
        private static readonly Color Warn = new Color(1f, 0.52f, 0.42f, 1f);
        private static readonly Color Good = new Color(0.56f, 0.92f, 0.64f, 1f);
        private static readonly Color Line = new Color(0.62f, 0.78f, 1f, 0.35f);

        private static readonly BuildCategory[] Categories =
        {
            BuildCategory.Foundations, BuildCategory.Floors, BuildCategory.Walls, BuildCategory.Doorways, BuildCategory.Windows,
            BuildCategory.Roofs, BuildCategory.Stairs, BuildCategory.Ramps, BuildCategory.Supports, BuildCategory.Doors,
            BuildCategory.Storage, BuildCategory.Utility, BuildCategory.Defensive, BuildCategory.Furniture
        };

        public static bool IsOpen => Instance != null && (Instance.blueprintOpen || Instance.pieceOpen);
        public static BuildingHud Instance { get; private set; }

        private UIDocument document;
        private VisualElement host;

        // Blueprint screen.
        private VisualElement blueprint;
        private VisualElement paper;
        private VisualElement categoryList;
        private ScrollView cardList;
        private VisualElement detailDrawing;
        private Label detailName;
        private Label detailSize;
        private Label detailDescription;
        private Label detailTier;
        private VisualElement detailCosts;
        private Label detailStatus;
        private Button selectButton;
        private bool blueprintOpen;
        private float openedAt;
        private int openedFrame;
        private int category;
        private int pieceIndex;
        private readonly List<BuildingPieceDefinition> shown = new List<BuildingPieceDefinition>();
        private readonly List<VisualElement> cards = new List<VisualElement>();
        private BuildingPieceDefinition detailPiece;

        // Hammer menu.
        private VisualElement pieceMenu;
        private VisualElement piecePanel;
        private VisualElement pieceDrawing;
        private Label pieceTitle;
        private Label pieceInfo;
        private VisualElement pieceHealthFill;
        private VisualElement pieceActions;
        private bool pieceOpen;
        private uint pieceId;
        private float nextPieceRefresh;
        private BuildingPieceDefinition pieceDefinition;

        // Bottom line.
        private VisualElement status;
        private Label statusTitle;
        private Label statusDetail;
        private VisualElement statusBar;
        private VisualElement statusFill;

        // Territory core info next to its upkeep storage.
        private VisualElement corePanel;
        private Label coreTitle;
        private Label coreHint;
        private Button burnButton;
        private BuildingLogic panelLogic;
        private Label coreInfo;
        private readonly Dictionary<string, float> upkeepScratch = new Dictionary<string, float>();
        private readonly List<uint> idScratch = new List<uint>();

        private void Awake()
        {
            Instance = this;
            document = GetComponent<UIDocument>();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnDisable()
        {
            blueprintOpen = false;
            pieceOpen = false;
            if (blueprint != null)
            {
                blueprint.style.display = DisplayStyle.None;
                pieceMenu.style.display = DisplayStyle.None;
            }
        }

        // ------------------------------------------------------------------ open / close

        public void OpenBlueprints()
        {
            EnsureBuilt();
            if (blueprint == null || BuildingDatabase.Instance == null)
            {
                return;
            }

            ClosePiece(false);
            blueprintOpen = true;
            openedAt = Time.unscaledTime;
            openedFrame = Time.frameCount;
            blueprint.style.display = DisplayStyle.Flex;
            ShowCategory(category, true);
            SweepSounds.Play(SweepSounds.UiOpen);
            UnlockCursor();
        }

        public void OpenPiece(uint id)
        {
            EnsureBuilt();
            if (pieceMenu == null || BuildingManager.Instance == null || !BuildingManager.Instance.TryGet(id, out BuildingRecord record))
            {
                return;
            }

            CloseBlueprints(false);
            pieceOpen = true;
            pieceId = id;
            pieceDefinition = BuildingDatabase.Get(record.Piece);
            openedAt = Time.unscaledTime;
            openedFrame = Time.frameCount;
            pieceMenu.style.display = DisplayStyle.Flex;
            nextPieceRefresh = 0f;
            pieceDrawing.MarkDirtyRepaint();
            SweepSounds.Play(SweepSounds.UiOpen);
            UnlockCursor();
        }

        public void Close()
        {
            bool was = IsOpen;
            CloseBlueprints(false);
            ClosePiece(false);
            if (was)
            {
                SweepSounds.Play(SweepSounds.UiClose);
                LockCursor();
            }
        }

        private void CloseBlueprints(bool lockCursor)
        {
            if (!blueprintOpen)
            {
                return;
            }

            blueprintOpen = false;
            blueprint.style.display = DisplayStyle.None;
            if (lockCursor)
            {
                LockCursor();
            }
        }

        private void ClosePiece(bool lockCursor)
        {
            if (!pieceOpen)
            {
                return;
            }

            pieceOpen = false;
            pieceMenu.style.display = DisplayStyle.None;
            if (lockCursor)
            {
                LockCursor();
            }
        }

        private static void UnlockCursor()
        {
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        private static void LockCursor()
        {
            if (!SurvivalHud.IsOpen && !WorldMapHud.IsOpen && !PlayTestHud.IsPaused)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
            }
        }

        // ------------------------------------------------------------------ update

        private void Update()
        {
            EnsureBuilt();
            if (blueprint == null)
            {
                return;
            }

            PlayerBuilding building = PlayerBuilding.Local;
            bool alive = building != null && PlayerController.Local != null;
            if (!alive || (blueprintOpen && building.Current != PlayerBuilding.Mode.Plan) || (pieceOpen && building.Current != PlayerBuilding.Mode.Hammer))
            {
                if (IsOpen)
                {
                    Close();
                }
            }

            if (blueprintOpen)
            {
                UpdateBlueprints();
            }

            if (pieceOpen)
            {
                UpdatePiece();
            }

            UpdateStatus(building);
            UpdateCorePanel(building);
        }

        private void UpdateCorePanel(PlayerBuilding building)
        {
            PlayerInventory inventory = LocalInventory();
            ItemContainer open = inventory != null ? inventory.OpenContainer : null;
            BuildingLogic logic = open != null ? open.GetComponent<BuildingLogic>() : null;
            bool show = logic != null && (logic.IsCore || logic.IsSmelter) && SurvivalHud.IsOpen;
            corePanel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                panelLogic = null;
                return;
            }

            bool changed = panelLogic != logic;
            panelLogic = logic;
            if (changed)
            {
                coreTitle.text = logic.IsCore ? Loc.T("TERRITORY CORE") : Loc.T("OVEN");
                coreHint.text = logic.IsCore
                    ? Loc.T("Leg hout, steen of metaal in de core om het onderhoud te betalen.")
                    : Loc.T("Hout is brandstof. Metaalerts wordt metaalfragmenten; als er geen erts meer is, worden 10 fragmenten 1 hoogwaardig metaal.");
                burnButton.style.display = logic.IsSmelter ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (changed || Time.frameCount % 15 == 0)
            {
                if (logic.IsCore)
                {
                    coreInfo.text = CoreText(logic, building);
                }
                else
                {
                    coreInfo.text = logic.Burning ? Loc.T("De oven brandt.") : Loc.T("De oven is uit.");
                    burnButton.text = logic.Burning ? Loc.T("UITZETTEN") : Loc.T("AANZETTEN");
                }
            }
        }

        private void OnBurnClicked()
        {
            if (panelLogic != null && panelLogic.IsSmelter)
            {
                SweepSounds.Play(SweepSounds.UiClick);
                panelLogic.RequestBurn(!panelLogic.Burning);
            }
        }

        /// <summary>Authorised players, upkeep per day and how long the stored resources last.</summary>
        private string CoreText(BuildingLogic core, PlayerBuilding building)
        {
            List<string> lines = new List<string>();
            int count = core.Authorized != null ? core.Authorized.Count : 0;
            bool me = building != null && core.IsAuthorized(building.OwnerKey);
            lines.Add(Loc.F("Geautoriseerd: {0} speler(s)", count) + (me ? "  ·  " + Loc.T("jij ook") : ""));
            lines.Add(Loc.F("Bouwrecht binnen {0} m", Mathf.RoundToInt(core.Radius)));
            BuildingUpkeep.CostPerHour(BuildingManager.Instance, core.Center, core.Radius, upkeepScratch, idScratch);
            if (upkeepScratch.Count == 0)
            {
                lines.Add(Loc.T("Onderhoud: niets nodig"));
            }
            else
            {
                List<string> parts = new List<string>();
                foreach (KeyValuePair<string, float> cost in upkeepScratch)
                {
                    parts.Add(Mathf.CeilToInt(cost.Value * 24f) + " " + ItemName(cost.Key));
                }

                lines.Add(Loc.F("Onderhoud per dag: {0}", string.Join(", ", parts)));
                float hours = core.ProtectedHours;
                if (hours < 0f)
                {
                    lines.Add(Loc.T("Beschermingstijd wordt berekend..."));
                }
                else if (hours <= 0f)
                {
                    lines.Add(Loc.T("Niet betaald: het gebouw vervalt! Leg grondstoffen in de core."));
                }
                else
                {
                    int total = Mathf.FloorToInt(Mathf.Min(hours, 9999f) * 60f);
                    lines.Add(Loc.F("Beschermd tegen verval: {0} u {1} min", total / 60, total % 60));
                }
            }

            return string.Join("\n", lines);
        }

        private float OpenBlend()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - openedAt) / OpenTime);
            return 1f - (1f - t) * (1f - t) * (1f - t);
        }

        private void UpdateBlueprints()
        {
            // Zoom in from slightly too far, like unrolling the plans in front of you.
            float blend = OpenBlend();
            paper.style.opacity = blend;
            paper.style.scale = new Scale(new Vector3(Mathf.Lerp(0.93f, 1f, blend), Mathf.Lerp(0.93f, 1f, blend), 1f));
            detailDrawing.MarkDirtyRepaint();

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (Time.frameCount != openedFrame && mouse != null && mouse.rightButton.wasPressedThisFrame)
            {
                Close();
                return;
            }

            if (keyboard == null || DevConsole.IsOpen)
            {
                return;
            }

            if (keyboard.qKey.wasPressedThisFrame || keyboard.pageUpKey.wasPressedThisFrame)
            {
                ShowCategory((category + Categories.Length - 1) % Categories.Length, true);
            }
            else if (keyboard.eKey.wasPressedThisFrame || keyboard.pageDownKey.wasPressedThisFrame)
            {
                ShowCategory((category + 1) % Categories.Length, true);
            }

            int columns = Mathf.Max(1, Mathf.FloorToInt(cardList.contentContainer.resolvedStyle.width / 166f));
            if (keyboard.rightArrowKey.wasPressedThisFrame)
            {
                Focus(pieceIndex + 1);
            }
            else if (keyboard.leftArrowKey.wasPressedThisFrame)
            {
                Focus(pieceIndex - 1);
            }
            else if (keyboard.downArrowKey.wasPressedThisFrame)
            {
                Focus(pieceIndex + columns);
            }
            else if (keyboard.upArrowKey.wasPressedThisFrame)
            {
                Focus(pieceIndex - columns);
            }

            if ((keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) && detailPiece != null)
            {
                Choose(detailPiece);
            }
        }

        private void UpdatePiece()
        {
            BuildingManager manager = BuildingManager.Instance;
            PlayerController player = PlayerController.Local;
            if (manager == null || player == null || !manager.TryGet(pieceId, out BuildingRecord record)
                || manager.Distance(pieceId, player.transform.position + Vector3.up * 1.6f) > 6f)
            {
                Close();
                return;
            }

            float blend = OpenBlend();
            piecePanel.style.opacity = blend;
            piecePanel.style.scale = new Scale(new Vector3(Mathf.Lerp(0.94f, 1f, blend), Mathf.Lerp(0.94f, 1f, blend), 1f));
            pieceDrawing.MarkDirtyRepaint();
            Mouse mouse = Mouse.current;
            if (Time.frameCount != openedFrame && mouse != null && mouse.rightButton.wasPressedThisFrame)
            {
                Close();
                return;
            }

            if (Time.unscaledTime >= nextPieceRefresh)
            {
                nextPieceRefresh = Time.unscaledTime + 0.25f;
                FillPiece(record);
            }
        }

        // ------------------------------------------------------------------ blueprint screen content

        private void ShowCategory(int index, bool resetFocus)
        {
            category = Mathf.Clamp(index, 0, Categories.Length - 1);
            BuildingDatabase database = BuildingDatabase.Instance;
            for (int i = 0; i < categoryList.childCount; i++)
            {
                VisualElement entry = categoryList[i];
                bool active = i == category;
                entry.style.backgroundColor = active ? new Color(0.62f, 0.78f, 1f, 0.16f) : new Color(0f, 0f, 0f, 0f);
                entry.style.borderLeftColor = active ? Ink : new Color(0f, 0f, 0f, 0f);
            }

            shown.Clear();
            if (database != null)
            {
                foreach (BuildingPieceDefinition piece in database.Pieces)
                {
                    if (piece != null && piece.Category == Categories[category])
                    {
                        shown.Add(piece);
                    }
                }
            }

            cardList.Clear();
            cards.Clear();
            for (int i = 0; i < shown.Count; i++)
            {
                cards.Add(CreateCard(shown[i], i));
                cardList.Add(cards[i]);
            }

            if (shown.Count == 0)
            {
                Label empty = new Label(Loc.T("Nog niets in deze categorie. Dit komt in een volgende bouwfase."));
                empty.style.color = InkDim;
                empty.style.fontSize = 14;
                empty.style.whiteSpace = WhiteSpace.Normal;
                empty.style.marginTop = 20;
                empty.style.marginLeft = 8;
                cardList.Add(empty);
            }

            if (resetFocus)
            {
                int selected = PlayerBuilding.Local != null && PlayerBuilding.Local.Selected != null ? shown.IndexOf(PlayerBuilding.Local.Selected) : -1;
                Focus(selected >= 0 ? selected : 0);
            }
        }

        private VisualElement CreateCard(BuildingPieceDefinition piece, int index)
        {
            VisualElement card = new VisualElement();
            card.style.width = 154;
            card.style.height = 176;
            card.style.marginRight = 12;
            card.style.marginBottom = 12;
            card.style.paddingLeft = card.style.paddingRight = 8;
            card.style.paddingTop = 6;
            card.style.paddingBottom = 8;
            card.style.backgroundColor = PaperDark;
            SetBorder(card, 1, Line);

            VisualElement drawing = new VisualElement { pickingMode = PickingMode.Ignore };
            drawing.style.height = 104;
            drawing.generateVisualContent += ctx => DrawPiece(ctx, piece, 35f, false);
            card.Add(drawing);

            Label name = new Label(Loc.T(piece.DisplayName)) { pickingMode = PickingMode.Ignore };
            name.style.color = Ink;
            name.style.fontSize = 13;
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            name.style.whiteSpace = WhiteSpace.Normal;
            name.style.marginTop = 4;
            card.Add(name);

            Label cost = new Label(CostLine(piece.Cost)) { name = "cost", pickingMode = PickingMode.Ignore };
            cost.style.fontSize = 11;
            cost.style.marginTop = 2;
            card.Add(cost);
            RefreshCard(card, piece);

            card.RegisterCallback<PointerEnterEvent>(_ => Focus(index));
            card.RegisterCallback<ClickEvent>(_ => Choose(piece));
            return card;
        }

        private void RefreshCard(VisualElement card, BuildingPieceDefinition piece)
        {
            bool affordable = PlayerBuilding.CanAfford(LocalInventory(), piece.Cost);
            Label cost = card.Q<Label>("cost");
            if (cost != null)
            {
                cost.style.color = affordable ? InkDim : Warn;
            }
        }

        private void Focus(int index)
        {
            if (shown.Count == 0)
            {
                detailPiece = null;
                FillDetail(null);
                return;
            }

            pieceIndex = Mathf.Clamp(index, 0, shown.Count - 1);
            for (int i = 0; i < cards.Count; i++)
            {
                bool active = i == pieceIndex;
                SetBorder(cards[i], active ? 2 : 1, active ? Ink : Line);
                cards[i].style.backgroundColor = active ? new Color(0.1f, 0.21f, 0.36f, 1f) : PaperDark;
                RefreshCard(cards[i], shown[i]);
            }

            if (detailPiece != shown[pieceIndex])
            {
                detailPiece = shown[pieceIndex];
                FillDetail(detailPiece);
                cardList.ScrollTo(cards[pieceIndex]);
            }
        }

        private void FillDetail(BuildingPieceDefinition piece)
        {
            detailCosts.Clear();
            selectButton.SetEnabled(piece != null);
            if (piece == null)
            {
                detailName.text = "";
                detailSize.text = "";
                detailDescription.text = "";
                detailTier.text = "";
                detailStatus.text = "";
                return;
            }

            detailName.text = Loc.T(piece.DisplayName).ToUpperInvariant();
            Vector3 size = piece.DrawingSize;
            detailSize.text = Loc.F("B {0} m  ·  H {1} m  ·  D {2} m", size.x.ToString("0.0"), size.y.ToString("0.0"), size.z.ToString("0.0"));
            detailDescription.text = Loc.T(piece.Description);
            BuildingTierDefinition tier = BuildingDatabase.Tier(piece.Upgradeable ? BuildTier.Twig : piece.FixedTier);
            string tierName = tier != null ? Loc.T(tier.DisplayName) : "";
            float health = BuildingDatabase.MaxHealth(piece, piece.Upgradeable ? BuildTier.Twig : piece.FixedTier);
            detailTier.text = piece.Upgradeable
                ? Loc.F("Start als {0} ({1} HP). Met de hamer te upgraden tot {2} ({3} HP).", tierName, Mathf.RoundToInt(health),
                    Loc.T(BuildingDatabase.Tier(BuildTier.Armored)?.DisplayName ?? ""), Mathf.RoundToInt(BuildingDatabase.MaxHealth(piece, BuildTier.Armored)))
                : Loc.F("Vaste uitvoering: {0} ({1} HP).", tierName, Mathf.RoundToInt(health));

            PlayerInventory inventory = LocalInventory();
            VisualElement header = CostRow(Loc.T("NODIG"), Loc.T("HEB"), "", InkDim, true);
            detailCosts.Add(header);
            List<string> missing = new List<string>();
            foreach (BuildCost cost in piece.Cost)
            {
                int have = PlayerBuilding.Have(inventory, cost.Item);
                bool enough = have >= cost.Amount;
                detailCosts.Add(CostRow(cost.Amount + "  " + ItemName(cost.Item), have.ToString(), enough ? "" : Loc.F("{0} te weinig", cost.Amount - have), enough ? Ink : Warn, false));
                if (!enough)
                {
                    missing.Add((cost.Amount - have) + " " + ItemName(cost.Item));
                }
            }

            bool can = missing.Count == 0;
            detailStatus.text = can ? Loc.T("Ontgrendeld  ·  Kan gebouwd worden") : Loc.F("Ontgrendeld  ·  Ontbreekt: {0}", string.Join(", ", missing));
            detailStatus.style.color = can ? Good : Warn;
        }

        private VisualElement CostRow(string need, string have, string missing, Color color, bool header)
        {
            VisualElement row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = new Color(0.62f, 0.78f, 1f, 0.12f);
            row.style.paddingTop = row.style.paddingBottom = 3;
            int size = header ? 11 : 14;
            FontStyle weight = header ? FontStyle.Bold : FontStyle.Normal;
            Label left = Text(need, size, color);
            left.style.unityFontStyleAndWeight = weight;
            row.Add(left);
            Label right = Text(missing.Length > 0 ? have + "   (" + missing + ")" : have, size, color);
            right.style.unityFontStyleAndWeight = weight;
            right.style.unityTextAlign = TextAnchor.MiddleRight;
            row.Add(right);
            return row;
        }

        private void Choose(BuildingPieceDefinition piece)
        {
            if (piece == null || PlayerBuilding.Local == null)
            {
                return;
            }

            PlayerBuilding.Local.Select(piece);
            SweepSounds.Play(SweepSounds.UiClick);
            Close();
        }

        // ------------------------------------------------------------------ hammer menu content

        private void FillPiece(BuildingRecord record)
        {
            BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
            PlayerBuilding building = PlayerBuilding.Local;
            if (piece == null || building == null)
            {
                return;
            }

            pieceDefinition = piece;
            BuildingTierDefinition tier = BuildingDatabase.Tier(piece.Upgradeable ? record.Tier : piece.FixedTier);
            float max = BuildingDatabase.MaxHealth(piece, record.Tier);
            pieceTitle.text = Loc.T(piece.DisplayName).ToUpperInvariant();
            pieceInfo.text = (tier != null ? Loc.T(tier.DisplayName) : "") + "  ·  " + Mathf.CeilToInt(record.Health) + " / " + Mathf.RoundToInt(max) + " HP";
            pieceHealthFill.style.width = Length.Percent(Mathf.Clamp01(record.Health / max) * 100f);
            pieceHealthFill.style.backgroundColor = Color.Lerp(Warn, Good, record.Health / max);

            PlayerInventory inventory = LocalInventory();
            pieceActions.Clear();
            if (piece.Upgradeable)
            {
                for (BuildTier next = record.Tier + 1; next <= BuildTier.Armored; next++)
                {
                    BuildTier target = next;
                    List<BuildCost> cost = BuildingDatabase.UpgradeCost(piece, target);
                    bool affordable = PlayerBuilding.CanAfford(inventory, cost);
                    BuildingTierDefinition definition = BuildingDatabase.Tier(target);
                    string label = Loc.F("Upgraden naar {0}", definition != null ? Loc.T(definition.DisplayName) : target.ToString());
                    string detail = CostWithHave(cost, inventory);
                    if (definition != null && definition.NeedsWorkbench && !BuildingManager.Instance.WorkbenchNear(record.Position))
                    {
                        affordable = false;
                        detail += "\n" + Loc.F("Werkbank nodig binnen {0} m.", Mathf.RoundToInt(BuildingDatabase.RulesOrDefault.WorkbenchRange));
                    }

                    pieceActions.Add(ActionButton(label, detail, affordable, () =>
                    {
                        building.RequestUpgrade(pieceId, target);
                        nextPieceRefresh = Time.unscaledTime + 0.15f;
                    }));
                }
            }

            float missing = max - record.Health;
            if (missing > 0.5f)
            {
                List<BuildCost> repair = PlayerBuilding.RepairCost(piece, record.Tier, missing / max);
                bool recent = BuildingManager.Instance.SecondsSinceDamage(pieceId) < BuildingDatabase.RulesOrDefault.RecentDamageBlock;
                string detail = recent ? Loc.T("Net beschadigd: wacht even met repareren.") : CostWithHave(repair, inventory);
                pieceActions.Add(ActionButton(Loc.T("Volledig repareren"), detail, !recent && PlayerBuilding.CanAfford(inventory, repair), () =>
                {
                    building.RequestRepairFull(pieceId);
                    nextPieceRefresh = Time.unscaledTime + 0.15f;
                }));
            }

            if (piece.Logic == DeployLogic.TerritoryCore)
            {
                BuildingLogic core = BuildingManager.Instance.LogicFor(record.Id);
                if (core != null)
                {
                    Label info = Text(CoreText(core, building), 12, InkDim);
                    info.style.marginBottom = 8;
                    info.style.whiteSpace = WhiteSpace.Normal;
                    pieceActions.Add(info);
                    if (core.IsAuthorized(building.OwnerKey))
                    {
                        pieceActions.Add(ActionButton(Loc.T("Autorisatie intrekken"), Loc.T("Je mag hier daarna niet meer bouwen."), true, () =>
                        {
                            building.RequestTerritory(pieceId, false);
                            nextPieceRefresh = Time.unscaledTime + 0.2f;
                        }));
                        pieceActions.Add(ActionButton(Loc.T("Iedereen verwijderen"), Loc.T("Haalt alle spelers van de lijst, jezelf ook."), true, () =>
                        {
                            building.RequestTerritory(pieceId, true);
                            nextPieceRefresh = Time.unscaledTime + 0.2f;
                        }));
                    }
                }
            }
            else if (piece.Logic == DeployLogic.Storage)
            {
                Label info = Text(Loc.F("Opslag: {0} vakken. Open met de interactietoets.", piece.StorageSlots), 12, InkDim);
                info.style.marginBottom = 8;
                pieceActions.Add(info);
            }

            if (piece.Lockable)
            {
                bool access = BuildingManager.HasAccess(record, building.OwnerKey);
                if (!record.Locked)
                {
                    List<BuildCost> lockCost = BuildingDatabase.RulesOrDefault.LockCost;
                    pieceActions.Add(ActionButton(Loc.T("Slot plaatsen"), CostWithHave(lockCost, inventory) + "\n" + Loc.T("Alleen wie hier geautoriseerd is kan het dan openen."),
                        PlayerBuilding.CanAfford(inventory, lockCost), () =>
                        {
                            building.RequestLock(pieceId, true);
                            nextPieceRefresh = Time.unscaledTime + 0.2f;
                        }));
                }
                else
                {
                    pieceActions.Add(ActionButton(Loc.T("Slot verwijderen"), access ? Loc.T("Je krijgt het metaal terug.") : Loc.T("Dit slot is niet van jou."), access, () =>
                    {
                        building.RequestLock(pieceId, false);
                        nextPieceRefresh = Time.unscaledTime + 0.2f;
                    }));
                }
            }

            bool removable = PlayerBuilding.CanRemove(record, building.OwnerKey);
            string removeDetail = removable
                ? Loc.F("Geeft {0}% van de grondstoffen terug.", Mathf.RoundToInt(BuildingDatabase.RulesOrDefault.RemoveRefund * 100f))
                : Loc.F("Alleen je eigen bouwdelen, tot {0} minuten na het plaatsen.", Mathf.RoundToInt(BuildingDatabase.RulesOrDefault.RemoveWindowMinutes));
            pieceActions.Add(ActionButton(Loc.T("Weghalen"), removeDetail, removable, () =>
            {
                building.RequestRemove(pieceId);
                Close();
            }));
        }

        private VisualElement ActionButton(string title, string detail, bool enabled, System.Action action)
        {
            Button button = new Button(() =>
            {
                SweepSounds.Play(SweepSounds.UiClick);
                action();
            });
            button.SetEnabled(enabled);
            button.style.flexDirection = FlexDirection.Column;
            button.style.alignItems = Align.FlexStart;
            button.style.backgroundColor = enabled ? new Color(0.12f, 0.25f, 0.42f, 1f) : PaperDark;
            SetBorder(button, 1, enabled ? Ink : Line);
            button.style.marginLeft = button.style.marginRight = 0;
            button.style.marginBottom = 8;
            button.style.paddingTop = button.style.paddingBottom = 7;
            button.style.paddingLeft = button.style.paddingRight = 12;
            button.text = "";
            Label name = new Label(title) { pickingMode = PickingMode.Ignore };
            name.style.color = enabled ? Ink : InkDim;
            name.style.fontSize = 15;
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.Add(name);
            Label sub = new Label(detail) { pickingMode = PickingMode.Ignore };
            sub.style.color = enabled ? InkDim : Warn;
            sub.style.fontSize = 12;
            sub.style.whiteSpace = WhiteSpace.Normal;
            button.Add(sub);
            return button;
        }

        // ------------------------------------------------------------------ bottom status line

        private void UpdateStatus(PlayerBuilding building)
        {
            if (status == null)
            {
                return;
            }

            string title = null;
            string detail = null;
            float health = -1f;
            Color detailColor = InkDim;
            BuildingManager manager = BuildingManager.Instance;
            if (building != null && !IsOpen && !SurvivalHud.IsOpen && !WorldMapHud.IsOpen)
            {
                if (building.Current == PlayerBuilding.Mode.Plan)
                {
                    if (building.Selected == null)
                    {
                        title = Loc.T("Bouwplan");
                        detail = Loc.T("Rechtermuisknop: kies wat je wilt bouwen");
                    }
                    else
                    {
                        title = Loc.T(building.Selected.DisplayName) + "   " + CostWithHave(building.Selected.Cost, LocalInventory());
                        detail = building.HasPreview && !building.PreviewValid
                            ? Loc.T(building.PreviewReason)
                            : Loc.F("Linkermuisknop: plaatsen  ·  [{0}] draaien  ·  Rechtermuisknop: bouwplannen", Keybinds.Label("Reload", Key.R));
                        detailColor = building.HasPreview && !building.PreviewValid ? Warn : InkDim;
                        if (!building.HasPreview)
                        {
                            detail = building.Selected.Kind == BuildKind.Foundation
                                ? Loc.T("Richt op de grond of naast een fundering")
                                : building.Selected.IsDeployable
                                    ? Loc.T(building.Selected.AllowGround ? "Richt op een fundering, vloer of de grond" : "Richt op een fundering of vloer")
                                    : Loc.T("Richt op een plek waar dit aan een ander bouwdeel past");
                        }
                    }
                }
                else if (building.Current == PlayerBuilding.Mode.Hammer)
                {
                    if (building.Target != 0 && manager != null && manager.TryGet(building.Target, out BuildingRecord record))
                    {
                        BuildingPieceDefinition piece = BuildingDatabase.Get(record.Piece);
                        BuildingTierDefinition tier = piece != null ? BuildingDatabase.Tier(piece.Upgradeable ? record.Tier : piece.FixedTier) : null;
                        float max = piece != null ? BuildingDatabase.MaxHealth(piece, record.Tier) : 1f;
                        title = (piece != null ? Loc.T(piece.DisplayName) : "?") + "  ·  " + (tier != null ? Loc.T(tier.DisplayName) : "") + "  ·  " + Mathf.CeilToInt(record.Health) + " / " + Mathf.RoundToInt(max);
                        detail = Loc.T("Linkermuisknop: repareren  ·  Rechtermuisknop: upgraden, repareren of weghalen");
                        health = Mathf.Clamp01(record.Health / max);
                    }
                    else
                    {
                        title = Loc.T("Hamer");
                        detail = Loc.T("Richt op een bouwdeel");
                    }
                }
            }

            status.style.display = title != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (title == null)
            {
                return;
            }

            statusTitle.text = title;
            statusDetail.text = detail ?? "";
            statusDetail.style.color = detailColor;
            statusBar.style.display = health >= 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (health >= 0f)
            {
                statusFill.style.width = Length.Percent(health * 100f);
                statusFill.style.backgroundColor = Color.Lerp(Warn, Good, health);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static PlayerInventory LocalInventory()
        {
            PlayerController player = PlayerController.Local;
            return player != null ? player.GetComponent<PlayerInventory>() : null;
        }

        private static string ItemName(string key)
        {
            ItemDefinition item = ItemDatabase.Find(key);
            return item != null ? Loc.T(item.DisplayName) : key;
        }

        private static string CostLine(List<BuildCost> costs)
        {
            List<string> parts = new List<string>();
            foreach (BuildCost cost in costs)
            {
                parts.Add(cost.Amount + " " + ItemName(cost.Item));
            }

            return string.Join("  ·  ", parts);
        }

        private static string CostWithHave(List<BuildCost> costs, PlayerInventory inventory)
        {
            List<string> parts = new List<string>();
            foreach (BuildCost cost in costs)
            {
                parts.Add(cost.Amount + " " + ItemName(cost.Item) + " (" + PlayerBuilding.Have(inventory, cost.Item) + ")");
            }

            return string.Join("  ·  ", parts);
        }

        private static string CategoryName(BuildCategory category)
        {
            switch (category)
            {
                case BuildCategory.Foundations: return "Funderingen";
                case BuildCategory.Floors: return "Vloeren";
                case BuildCategory.Walls: return "Muren";
                case BuildCategory.Doorways: return "Deuropeningen";
                case BuildCategory.Windows: return "Ramen";
                case BuildCategory.Roofs: return "Daken";
                case BuildCategory.Stairs: return "Trappen";
                case BuildCategory.Ramps: return "Hellingen";
                case BuildCategory.Supports: return "Steunen";
                case BuildCategory.Doors: return "Deuren";
                case BuildCategory.Storage: return "Opslag";
                case BuildCategory.Utility: return "Werkplaats";
                case BuildCategory.Defensive: return "Verdediging";
                default: return "Meubels";
            }
        }

        private static void SetBorder(VisualElement element, float width, Color color)
        {
            element.style.borderTopWidth = element.style.borderBottomWidth = element.style.borderLeftWidth = element.style.borderRightWidth = width;
            element.style.borderTopColor = element.style.borderBottomColor = element.style.borderLeftColor = element.style.borderRightColor = color;
        }

        private static Label Text(string text, float size, Color color, bool bold = false)
        {
            Label label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.style.fontSize = size;
            label.style.color = color;
            label.style.whiteSpace = WhiteSpace.Normal;
            if (bold)
            {
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
            }

            return label;
        }

        // ------------------------------------------------------------------ drawings

        /// <summary>Technical drawing of a piece: visible edges in ink, hidden edges faint, oblique view.</summary>
        private static void DrawPiece(MeshGenerationContext context, BuildingPieceDefinition piece, float yaw, bool large)
        {
            if (piece == null || piece.DrawingLines == null || piece.DrawingLines.Length < 2)
            {
                return;
            }

            Rect rect = context.visualElement.contentRect;
            if (rect.width < 4f || rect.height < 4f)
            {
                return;
            }

            Quaternion rotation = Quaternion.Euler(-DrawingPitch, 0f, 0f) * Quaternion.Euler(0f, yaw, 0f);
            Vector3[] lines = piece.DrawingLines;
            Vector3[] normals = piece.DrawingNormals;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            Vector3 center = Vector3.zero;
            foreach (Vector3 p in lines)
            {
                center += p;
            }

            center /= lines.Length;
            for (int i = 0; i < lines.Length; i++)
            {
                Vector3 q = rotation * (lines[i] - center);
                min = Vector2.Min(min, new Vector2(q.x, -q.y));
                max = Vector2.Max(max, new Vector2(q.x, -q.y));
            }

            Vector2 extent = max - min;
            float margin = large ? 0.8f : 0.86f;
            float scale = Mathf.Min(rect.width / Mathf.Max(0.01f, extent.x), rect.height / Mathf.Max(0.01f, extent.y)) * margin;
            Vector2 offset = rect.center - (min + max) * 0.5f * scale;
            Painter2D painter = context.painter2D;
            painter.lineCap = LineCap.Round;

            for (int pass = 0; pass < 2; pass++)
            {
                bool front = pass == 1;
                painter.strokeColor = front ? Ink : InkFaint;
                painter.lineWidth = front ? (large ? 1.4f : 1f) : 0.8f;
                painter.BeginPath();
                for (int i = 0; i + 1 < lines.Length; i += 2)
                {
                    Vector3 na = rotation * normals[i];
                    Vector3 nb = rotation * normals[i + 1];
                    bool visible = na.z < 0.02f || nb.z < 0.02f;
                    if (visible != front)
                    {
                        continue;
                    }

                    Vector3 a = rotation * (lines[i] - center);
                    Vector3 b = rotation * (lines[i + 1] - center);
                    painter.MoveTo(new Vector2(a.x, -a.y) * scale + offset);
                    painter.LineTo(new Vector2(b.x, -b.y) * scale + offset);
                }

                painter.Stroke();
            }
        }

        private static void DrawGrid(MeshGenerationContext context)
        {
            Rect rect = context.visualElement.contentRect;
            Painter2D painter = context.painter2D;
            for (int major = 0; major < 2; major++)
            {
                float step = major == 1 ? 120f : 24f;
                painter.strokeColor = major == 1 ? new Color(0.62f, 0.78f, 1f, 0.11f) : new Color(0.62f, 0.78f, 1f, 0.045f);
                painter.lineWidth = major == 1 ? 1.2f : 1f;
                painter.BeginPath();
                for (float x = rect.xMin; x <= rect.xMax; x += step)
                {
                    painter.MoveTo(new Vector2(x, rect.yMin));
                    painter.LineTo(new Vector2(x, rect.yMax));
                }

                for (float y = rect.yMin; y <= rect.yMax; y += step)
                {
                    painter.MoveTo(new Vector2(rect.xMin, y));
                    painter.LineTo(new Vector2(rect.xMax, y));
                }

                painter.Stroke();
            }
        }

        // ------------------------------------------------------------------ building the UI

        private void EnsureBuilt()
        {
            VisualElement rootElement = document != null ? document.rootVisualElement : null;
            if (rootElement == null)
            {
                return;
            }

            VisualElement target = rootElement.Q<VisualElement>("root") ?? rootElement;
            if (blueprint != null && blueprint.panel != null && host == target)
            {
                return;
            }

            host = target;
            BuildBlueprintScreen();
            BuildPieceMenu();
            BuildStatus();
            BuildCorePanel();
        }

        private void BuildCorePanel()
        {
            corePanel = new VisualElement { pickingMode = PickingMode.Ignore };
            corePanel.style.position = Position.Absolute;
            corePanel.style.top = 150;
            corePanel.style.right = 40;
            corePanel.style.alignItems = Align.FlexEnd;
            corePanel.style.display = DisplayStyle.None;
            host.Add(corePanel);
            VisualElement box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.backgroundColor = new Color(0.03f, 0.07f, 0.13f, 0.92f);
            box.style.paddingLeft = box.style.paddingRight = 16;
            box.style.paddingTop = 8;
            box.style.paddingBottom = 10;
            box.style.minWidth = 380;
            SetBorder(box, 1, Line);
            corePanel.Add(box);
            coreTitle = Text(Loc.T("TERRITORY CORE"), 14, Ink, true);
            coreTitle.style.letterSpacing = 2;
            coreTitle.style.marginBottom = 4;
            box.Add(coreTitle);
            coreInfo = Text("", 12, InkDim);
            coreInfo.style.whiteSpace = WhiteSpace.Normal;
            box.Add(coreInfo);
            coreHint = Text("", 11, InkDim);
            coreHint.style.marginTop = 6;
            coreHint.style.whiteSpace = WhiteSpace.Normal;
            coreHint.style.maxWidth = 380;
            box.Add(coreHint);
            burnButton = new Button(OnBurnClicked) { text = "" };
            burnButton.style.marginTop = 8;
            burnButton.style.marginLeft = burnButton.style.marginRight = 0;
            burnButton.style.height = 32;
            burnButton.style.backgroundColor = new Color(0.12f, 0.25f, 0.42f, 1f);
            burnButton.style.color = Ink;
            burnButton.style.fontSize = 14;
            burnButton.style.unityFontStyleAndWeight = FontStyle.Bold;
            SetBorder(burnButton, 1, Ink);
            burnButton.style.display = DisplayStyle.None;
            box.Add(burnButton);
        }

        private static VisualElement Fill(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left = 0;
            element.style.top = 0;
            element.style.right = 0;
            element.style.bottom = 0;
            return element;
        }

        private void BuildBlueprintScreen()
        {
            blueprint = Fill(new VisualElement { name = "blueprints" });
            // Opaque: UI Toolkit alpha reads much lighter in game than its value suggests.
            blueprint.style.backgroundColor = new Color(0.02f, 0.045f, 0.085f, 1f);
            blueprint.style.alignItems = Align.Center;
            blueprint.style.justifyContent = Justify.Center;
            blueprint.style.display = DisplayStyle.None;
            host.Add(blueprint);

            paper = new VisualElement();
            paper.style.width = Length.Percent(94);
            paper.style.height = Length.Percent(90);
            paper.style.backgroundColor = Paper;
            SetBorder(paper, 2, new Color(0.62f, 0.78f, 1f, 0.5f));
            blueprint.Add(paper);
            VisualElement grid = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            grid.generateVisualContent += DrawGrid;
            paper.Add(grid);

            VisualElement inner = Fill(new VisualElement());
            inner.style.left = inner.style.right = 26;
            inner.style.top = 20;
            inner.style.bottom = 18;
            paper.Add(inner);

            // Title block like on a drawing.
            VisualElement header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.FlexEnd;
            header.style.borderBottomWidth = 1;
            header.style.borderBottomColor = Line;
            header.style.paddingBottom = 8;
            header.style.marginBottom = 14;
            inner.Add(header);
            Label title = Text(Loc.T("BOUWPLANNEN"), 28, Ink, true);
            title.style.letterSpacing = 4;
            header.Add(title);
            Label hint = Text(Loc.T("Q / E: categorie  ·  pijltjes: kiezen  ·  Enter of klik: selecteren  ·  Rechtermuisknop / Esc: sluiten"), 12, InkDim);
            hint.style.marginLeft = 24;
            hint.style.marginBottom = 5;
            header.Add(hint);

            VisualElement body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1;
            inner.Add(body);

            categoryList = new VisualElement();
            categoryList.style.width = 200;
            categoryList.style.marginRight = 18;
            body.Add(categoryList);
            for (int i = 0; i < Categories.Length; i++)
            {
                int index = i;
                Label entry = Text(Loc.T(CategoryName(Categories[i])).ToUpperInvariant(), 13, Ink, true);
                entry.pickingMode = PickingMode.Position;
                entry.style.paddingTop = entry.style.paddingBottom = 6;
                entry.style.paddingLeft = 10;
                entry.style.borderLeftWidth = 3;
                entry.style.letterSpacing = 1;
                entry.RegisterCallback<ClickEvent>(_ =>
                {
                    SweepSounds.Play(SweepSounds.UiTab);
                    ShowCategory(index, true);
                });
                categoryList.Add(entry);
            }

            cardList = new ScrollView(ScrollViewMode.Vertical);
            cardList.style.flexGrow = 1;
            cardList.contentContainer.style.flexDirection = FlexDirection.Row;
            cardList.contentContainer.style.flexWrap = Wrap.Wrap;
            cardList.contentContainer.style.alignContent = Align.FlexStart;
            body.Add(cardList);

            VisualElement detail = new VisualElement();
            detail.style.width = 400;
            detail.style.marginLeft = 18;
            detail.style.paddingLeft = 18;
            detail.style.borderLeftWidth = 1;
            detail.style.borderLeftColor = Line;
            body.Add(detail);

            detailDrawing = new VisualElement { pickingMode = PickingMode.Ignore };
            detailDrawing.style.height = 260;
            detailDrawing.generateVisualContent += ctx => DrawPiece(ctx, detailPiece, 35f + Time.unscaledTime * 22f, true);
            detail.Add(detailDrawing);
            detailSize = Text("", 12, InkDim);
            detailSize.style.unityTextAlign = TextAnchor.MiddleCenter;
            detailSize.style.marginBottom = 10;
            detail.Add(detailSize);
            detailName = Text("", 22, Ink, true);
            detailName.style.letterSpacing = 2;
            detail.Add(detailName);
            detailDescription = Text("", 13, InkDim);
            detailDescription.style.marginTop = 4;
            detail.Add(detailDescription);
            detailTier = Text("", 12, Ink);
            detailTier.style.marginTop = 8;
            detail.Add(detailTier);
            detailCosts = new VisualElement();
            detailCosts.style.marginTop = 12;
            detail.Add(detailCosts);
            detailStatus = Text("", 13, Good, true);
            detailStatus.style.marginTop = 10;
            detail.Add(detailStatus);
            selectButton = new Button(() => Choose(detailPiece)) { text = Loc.T("SELECTEREN") };
            selectButton.style.marginTop = 14;
            selectButton.style.height = 38;
            selectButton.style.marginLeft = selectButton.style.marginRight = 0;
            selectButton.style.fontSize = 15;
            selectButton.style.unityFontStyleAndWeight = FontStyle.Bold;
            selectButton.style.color = Ink;
            selectButton.style.backgroundColor = new Color(0.14f, 0.3f, 0.5f, 1f);
            SetBorder(selectButton, 1, Ink);
            detail.Add(selectButton);
        }

        private void BuildPieceMenu()
        {
            pieceMenu = Fill(new VisualElement { name = "piece-menu" });
            pieceMenu.style.alignItems = Align.Center;
            pieceMenu.style.justifyContent = Justify.Center;
            pieceMenu.style.display = DisplayStyle.None;
            host.Add(pieceMenu);

            piecePanel = new VisualElement();
            piecePanel.style.width = 460;
            piecePanel.style.backgroundColor = Paper;
            piecePanel.style.paddingLeft = piecePanel.style.paddingRight = 20;
            piecePanel.style.paddingTop = 16;
            piecePanel.style.paddingBottom = 12;
            SetBorder(piecePanel, 2, new Color(0.62f, 0.78f, 1f, 0.5f));
            pieceMenu.Add(piecePanel);
            VisualElement grid = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            grid.generateVisualContent += DrawGrid;
            piecePanel.Add(grid);

            VisualElement top = new VisualElement();
            top.style.flexDirection = FlexDirection.Row;
            piecePanel.Add(top);
            pieceDrawing = new VisualElement { pickingMode = PickingMode.Ignore };
            pieceDrawing.style.width = 130;
            pieceDrawing.style.height = 110;
            pieceDrawing.generateVisualContent += ctx => DrawPiece(ctx, pieceDefinition, 35f + Time.unscaledTime * 22f, false);
            top.Add(pieceDrawing);
            VisualElement titles = new VisualElement();
            titles.style.flexGrow = 1;
            titles.style.marginLeft = 14;
            titles.style.justifyContent = Justify.Center;
            top.Add(titles);
            pieceTitle = Text("", 20, Ink, true);
            pieceTitle.style.letterSpacing = 2;
            titles.Add(pieceTitle);
            pieceInfo = Text("", 13, InkDim);
            titles.Add(pieceInfo);
            VisualElement bar = new VisualElement();
            bar.style.height = 6;
            bar.style.marginTop = 6;
            bar.style.backgroundColor = PaperDark;
            titles.Add(bar);
            pieceHealthFill = new VisualElement();
            pieceHealthFill.style.height = Length.Percent(100);
            bar.Add(pieceHealthFill);

            pieceActions = new VisualElement();
            pieceActions.style.marginTop = 14;
            piecePanel.Add(pieceActions);
            Label hint = Text(Loc.T("Rechtermuisknop / Esc: sluiten"), 11, InkDim);
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            piecePanel.Add(hint);
        }

        private void BuildStatus()
        {
            status = new VisualElement { pickingMode = PickingMode.Ignore };
            status.style.position = Position.Absolute;
            status.style.left = 0;
            status.style.right = 0;
            status.style.bottom = 150;
            status.style.alignItems = Align.Center;
            status.style.display = DisplayStyle.None;
            host.Add(status);
            VisualElement box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.backgroundColor = new Color(0.03f, 0.07f, 0.13f, 0.85f);
            box.style.paddingLeft = box.style.paddingRight = 14;
            box.style.paddingTop = 6;
            box.style.paddingBottom = 7;
            box.style.alignItems = Align.Center;
            SetBorder(box, 1, Line);
            status.Add(box);
            statusTitle = Text("", 14, Ink, true);
            statusTitle.style.unityTextAlign = TextAnchor.MiddleCenter;
            box.Add(statusTitle);
            statusBar = new VisualElement { pickingMode = PickingMode.Ignore };
            statusBar.style.width = 220;
            statusBar.style.height = 4;
            statusBar.style.marginTop = 4;
            statusBar.style.backgroundColor = PaperDark;
            box.Add(statusBar);
            statusFill = new VisualElement { pickingMode = PickingMode.Ignore };
            statusFill.style.height = Length.Percent(100);
            statusBar.Add(statusFill);
            statusDetail = Text("", 12, InkDim);
            statusDetail.style.unityTextAlign = TextAnchor.MiddleCenter;
            statusDetail.style.marginTop = 3;
            box.Add(statusDetail);
        }
    }
}
