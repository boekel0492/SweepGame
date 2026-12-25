using System.Collections.Generic;
using Sweep.Combat;
using Sweep.Core;
using Sweep.Items;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Sweep.UI.PlayTest
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [RequireComponent(typeof(UIDocument))]
    public sealed class SurvivalHud : MonoBehaviour
    {
        private const float MaxCarryWeight = 50f;

        public static bool IsOpen { get; private set; }
        public static SurvivalHud Instance { get; private set; }

        private UIDocument document;
        private VisualElement host;
        private VisualElement built;

        private readonly List<SlotView> hotbarHud = new List<SlotView>();
        private readonly List<SlotView> selfSlots = new List<SlotView>();
        private readonly List<SlotView> lootSlots = new List<SlotView>();

        private VisualElement healthFill;
        private Label healthValue;
        private VisualElement energyFill;
        private Label energyValue;
        private VisualElement waterFill;
        private Label waterValue;
        private VisualElement statusList;
        private VisualElement feedList;
        private readonly List<VisualElement> statusRows = new List<VisualElement>();
        private readonly List<VisualElement> feedRows = new List<VisualElement>();
        private double lastUseStart = -1d;
        private int lastBleeds;
        private bool wasHungry;
        private bool wasThirsty;
        private VisualElement useBox;
        private Label useLabel;
        private VisualElement useFill;
        private Label toast;
        private VisualElement thirstOverlay;
        private VisualElement bleedOverlay;

        private VisualElement screen;
        private Button inventoryTab;
        private Button craftingTab;
        private VisualElement inventoryBody;
        private VisualElement craftingBody;
        private Label mainCount;
        private Label weightText;
        private VisualElement weightFill;
        private VisualElement lootSection;
        private Label lootTitle;
        private Label lootCount;
        private VisualElement lootGrid;
        private VisualElement characterBox;
        private VisualElement characterImage;
        private readonly CharacterPreview preview = new CharacterPreview();
        private bool rotating;
        private int rotatePointer = -1;
        private float rotateX;
        private ItemContainer shownContainer;

        private Label statusHealth;
        private Label statusEnergy;
        private Label statusWater;
        private Label statusBleed;
        private VisualElement statusHealthFill;
        private VisualElement statusEnergyFill;
        private VisualElement statusWaterFill;

        private VisualElement detailContent;
        private Label detailEmpty;
        private VisualElement detailPicture;
        private Label detailCategory;
        private Label detailName;
        private Label detailDescription;
        private VisualElement detailRows;
        private VisualElement detailBar;
        private VisualElement detailBarFill;
        private string detailKey;
        private Button primaryButton;
        private Button splitButton;
        private Button dropButton;

        private VisualElement categoryList;
        private VisualElement recipeGrid;
        private VisualElement blueprintPicture;
        private Label blueprintCategory;
        private Label blueprintName;
        private Label blueprintOutput;
        private VisualElement blueprintIngredients;
        private Label craftQuantity;
        private Label craftTime;
        private Button craftButton;
        private VisualElement queueRow;
        private TextField searchField;
        private string search = "";
        private readonly List<string> categories = new List<string>();
        private readonly Dictionary<string, VisualElement> categoryButtons = new Dictionary<string, VisualElement>();
        private readonly List<VisualElement> recipeCards = new List<VisualElement>();
        private string category = "Alles";
        private int selectedRecipe = -1;
        private int craftAmount = 1;
        private bool craftingShown;

        private byte selectedSide = 255;
        private int selectedSlot = -1;
        private SlotView pressSlot;
        private Vector2 pressPosition;
        private bool dragging;
        private bool dragHalf;
        private VisualElement dragGhost;
        private VisualElement dropBadge;
        private SlotView dropTarget;
        private bool overDropZone;
        private int dragPointer = -1;

        private AudioSource heartbeat;
        private PlayerInventory inventory;
        private Label playerNameLabel;
        private PlayerVitals vitals;
        private PlayerWeapons weapons;
        private PlayerCrafting crafting;
        private PlayerHealth health;

        private void Awake()
        {
            Instance = this;
            document = GetComponent<UIDocument>();
            heartbeat = gameObject.AddComponent<AudioSource>();
            heartbeat.clip = CreateHeartbeat();
            heartbeat.loop = true;
            heartbeat.playOnAwake = false;
            heartbeat.spatialBlend = 0f;
            heartbeat.volume = 0f;
        }

        private void OnDestroy()
        {
            preview.Dispose();
            if (Instance == this)
            {
                Instance = null;
                IsOpen = false;
            }
        }

        private void OnDisable()
        {
            SweepSounds.StopAmbience();
            IsOpen = false;
            preview.SetActive(false);
        }

        private void EnsureBuilt()
        {
            VisualElement rootElement = document != null ? document.rootVisualElement : null;
            if (rootElement == null)
            {
                return;
            }

            VisualElement target = rootElement.Q<VisualElement>("root") ?? rootElement;
            if (built != null && built.panel != null && host == target)
            {
                return;
            }

            host = target;
            hotbarHud.Clear();
            selfSlots.Clear();
            lootSlots.Clear();
            categoryButtons.Clear();
            recipeCards.Clear();
            built = new VisualElement { pickingMode = PickingMode.Ignore };
            built.AddToClassList("sv-overlay");
            VisualElement deathPanel = host.Q<VisualElement>("death");
            int index = deathPanel != null ? host.IndexOf(deathPanel) : host.childCount;
            host.Insert(Mathf.Max(0, index), built);
            BuildHud();
            BuildScreen();
        }

        private void BuildHud()
        {
            thirstOverlay = Overlay(CreateVignette(new Color(0.02f, 0.02f, 0.03f), 0.35f));
            bleedOverlay = Overlay(CreateVignette(new Color(0.45f, 0f, 0f), 0.45f));

            VisualElement vitalsPanel = Add(built, "sv-vitals");
            feedList = Add(vitalsPanel, "sv-feed");
            statusList = Add(vitalsPanel, "sv-status");
            healthFill = VitalRow(vitalsPanel, 0, new Color(0.54f, 0.71f, 0.23f), out healthValue);
            waterFill = VitalRow(vitalsPanel, 1, new Color(0.23f, 0.56f, 0.82f), out waterValue);
            energyFill = VitalRow(vitalsPanel, 2, new Color(0.80f, 0.42f, 0.17f), out energyValue);

            VisualElement hotbar = Add(built, "sv-hotbar");
            for (int i = 0; i < PlayerInventory.HotbarSize; i++)
            {
                SlotView slot = new SlotView(PlayerInventory.SideSelf, i, (i + 1).ToString(), false, false);
                hotbarHud.Add(slot);
                hotbar.Add(slot.Root);
            }

            useBox = Add(built, "sv-use");
            useLabel = new Label { pickingMode = PickingMode.Ignore };
            useLabel.AddToClassList("sv-use__label");
            useBox.Add(useLabel);
            VisualElement useBar = Add(useBox, "sv-use__bar");
            useFill = Add(useBar, "sv-use__fill");

            toast = new Label { pickingMode = PickingMode.Ignore };
            toast.AddToClassList("sv-toast");
            built.Add(toast);
        }

        private VisualElement Overlay(Texture2D texture)
        {
            VisualElement overlay = Add(built, "sv-overlay");
            overlay.style.backgroundImage = new StyleBackground(texture);
            overlay.style.opacity = 0f;
            return overlay;
        }

        private static VisualElement VitalRow(VisualElement parent, int icon, Color color, out Label value)
        {
            VisualElement row = Add(parent, "sv-vital");
            VisualElement iconBox = Add(row, "sv-vital__icon");
            iconBox.generateVisualContent += context => DrawVitalIcon(context, icon);
            VisualElement bar = Add(row, "sv-vital__bar");
            VisualElement fill = Add(bar, "sv-vital__fill");
            fill.style.backgroundColor = color;
            value = new Label { pickingMode = PickingMode.Ignore };
            value.AddToClassList("sv-vital__value");
            bar.Add(value);
            return fill;
        }

        private VisualElement NoticeRow(VisualElement parent, List<VisualElement> pool, int index, string className)
        {
            while (pool.Count <= index)
            {
                VisualElement row = Add(parent, className);
                VisualElement icon = Add(row, "sv-notice__icon");
                Label name = Text(row, "sv-notice__name");
                Label extra = Text(row, "sv-notice__extra");
                row.userData = new object[] { icon, name, extra };
                pool.Add(row);
            }

            return pool[index];
        }

        private static void SetNotice(VisualElement row, Texture2D picture, int drawIcon, string name, string extra, Color background)
        {
            object[] parts = (object[])row.userData;
            VisualElement icon = (VisualElement)parts[0];
            if (picture != null)
            {
                icon.style.backgroundImage = new StyleBackground(picture);
                icon.userData = null;
            }
            else
            {
                icon.style.backgroundImage = StyleKeyword.None;
                if (!(icon.userData is int current) || current != drawIcon)
                {
                    icon.userData = drawIcon;
                    icon.generateVisualContent = context => DrawVitalIcon(context, (int)icon.userData);
                    icon.MarkDirtyRepaint();
                }
            }

            ((Label)parts[1]).text = name;
            ((Label)parts[2]).text = extra;
            row.style.backgroundColor = background;
            row.style.display = DisplayStyle.Flex;
        }

        private static void DrawVitalIcon(MeshGenerationContext context, int index)
        {
            Rect rect = context.visualElement.contentRect;
            if (index < 0 || rect.width < 1f)
            {
                return;
            }

            float s = Mathf.Min(rect.width, rect.height) / 24f;
            Vector2 o = new Vector2((rect.width - 24f * s) * 0.5f, (rect.height - 24f * s) * 0.5f);
            Painter2D painter = context.painter2D;
            Color color = new Color(0.86f, 0.86f, 0.84f, 0.9f);
            painter.fillColor = color;
            painter.strokeColor = color;
            painter.lineWidth = 2.2f * s;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            switch (index)
            {
                case 0:
                    Fill(painter, o, s, new[] { new Vector2(9.5f, 3f), new Vector2(14.5f, 3f), new Vector2(14.5f, 9.5f), new Vector2(21f, 9.5f), new Vector2(21f, 14.5f), new Vector2(14.5f, 14.5f), new Vector2(14.5f, 21f), new Vector2(9.5f, 21f), new Vector2(9.5f, 14.5f), new Vector2(3f, 14.5f), new Vector2(3f, 9.5f), new Vector2(9.5f, 9.5f) });
                    break;
                case 1:
                    painter.lineWidth = 1.8f * s;
                    painter.BeginPath();
                    painter.MoveTo(o + new Vector2(5f, 3f) * s);
                    painter.LineTo(o + new Vector2(7f, 21f) * s);
                    painter.LineTo(o + new Vector2(17f, 21f) * s);
                    painter.LineTo(o + new Vector2(19f, 3f) * s);
                    painter.Stroke();
                    Fill(painter, o, s, new[] { new Vector2(6.2f, 11f), new Vector2(17.8f, 11f), new Vector2(17f, 20f), new Vector2(7f, 20f) });
                    break;
                case 2:
                    painter.BeginPath();
                    painter.MoveTo(o + new Vector2(5f, 3f) * s);
                    painter.LineTo(o + new Vector2(19f, 21f) * s);
                    painter.Stroke();
                    painter.BeginPath();
                    painter.MoveTo(o + new Vector2(19f, 3f) * s);
                    painter.LineTo(o + new Vector2(5f, 21f) * s);
                    painter.Stroke();
                    painter.lineWidth = 1.4f * s;
                    painter.BeginPath();
                    painter.MoveTo(o + new Vector2(2.5f, 6f) * s);
                    painter.LineTo(o + new Vector2(6f, 2.5f) * s);
                    painter.Stroke();
                    break;
                case 3:
                    painter.BeginPath();
                    painter.MoveTo(o + new Vector2(12f, 2.5f) * s);
                    painter.BezierCurveTo(o + new Vector2(16f, 9f) * s, o + new Vector2(19f, 12f) * s, o + new Vector2(19f, 15f) * s);
                    painter.Arc(o + new Vector2(12f, 15f) * s, 7f * s, 0f, 180f);
                    painter.BezierCurveTo(o + new Vector2(5f, 12f) * s, o + new Vector2(8f, 9f) * s, o + new Vector2(12f, 2.5f) * s);
                    painter.Fill();
                    break;
                case 4:
                    painter.lineWidth = 2.4f * s;
                    painter.BeginPath();
                    painter.MoveTo(o + new Vector2(12f, 4f) * s);
                    painter.LineTo(o + new Vector2(12f, 14f) * s);
                    painter.Stroke();
                    painter.BeginPath();
                    painter.Arc(o + new Vector2(12f, 19f) * s, 1.6f * s, 0f, 360f);
                    painter.Fill();
                    break;
            }
        }

        private static void Fill(Painter2D painter, Vector2 origin, float scale, Vector2[] points)
        {
            painter.BeginPath();
            painter.MoveTo(origin + points[0] * scale);
            for (int i = 1; i < points.Length; i++)
            {
                painter.LineTo(origin + points[i] * scale);
            }

            painter.ClosePath();
            painter.Fill();
        }

        private static VisualElement Add(VisualElement parent, string className, PickingMode picking = PickingMode.Ignore)
        {
            VisualElement element = new VisualElement { pickingMode = picking };
            element.AddToClassList(className);
            parent.Add(element);
            return element;
        }

        private static string L(string text)
        {
            return Loc.T(text);
        }

        private static Label Text(VisualElement parent, string className, string text = "")
        {
            Label label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }

        private static VisualElement Caption(VisualElement parent, string title, out Label extra)
        {
            VisualElement caption = Add(parent, "inv-caption");
            Text(caption, "inv-caption__title", title);
            extra = Text(caption, "inv-caption__extra");
            return caption;
        }

        private void BuildScreen()
        {
            screen = new VisualElement { pickingMode = PickingMode.Position };
            screen.AddToClassList("inv-screen");
            screen.style.backgroundColor = new Color(0.02f, 0.024f, 0.028f, 0.42f);
            built.Add(screen);
            screen.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            screen.RegisterCallback<PointerUpEvent>(OnPointerUp);

            VisualElement top = Add(screen, "inv-top");
            VisualElement tabs = Add(top, "inv-tabs");
            inventoryTab = new Button(() => { SweepSounds.Play(SweepSounds.UiTab); SetTab(false); }) { text = L("INVENTORY") };
            inventoryTab.AddToClassList("inv-tab");
            tabs.Add(inventoryTab);
            craftingTab = new Button(() => { SweepSounds.Play(SweepSounds.UiTab); SetTab(true); }) { text = L("CRAFTING") };
            craftingTab.AddToClassList("inv-tab");
            tabs.Add(craftingTab);

            VisualElement hints = Add(top, "inv-hints");
            Hint(hints, Keybinds.Label("Inventory", Key.Tab), L("Inventory"));
            Hint(hints, Keybinds.Label("Crafting", Key.Q), L("Crafting"));
            Hint(hints, "ESC", L("Sluiten"));

            inventoryBody = Add(screen, "inv-body");
            BuildInventoryBody();
            craftingBody = new VisualElement { pickingMode = PickingMode.Ignore };
            craftingBody.style.flexGrow = 1f;
            screen.Add(craftingBody);
            BuildCraftingBody();

            dragGhost = new VisualElement { pickingMode = PickingMode.Ignore };
            dragGhost.AddToClassList("inv-drag");
            dragGhost.style.display = DisplayStyle.None;
            screen.Add(dragGhost);

            dropBadge = Add(screen, "inv-drop-badge");
            VisualElement dropIcon = Add(dropBadge, "inv-drop-badge__icon");
            dropIcon.generateVisualContent += DrawDropIcon;
            Text(dropBadge, "inv-drop-badge__text", L("Loslaten om te laten vallen"));
            dropBadge.style.display = DisplayStyle.None;
            SetTab(false);
        }

        private static void Hint(VisualElement parent, string key, string label)
        {
            VisualElement hint = Add(parent, "inv-hint");
            Text(hint, "inv-hint__key", key);
            Text(hint, "inv-hint__label", label);
        }

        private void BuildInventoryBody()
        {
            VisualElement left = Add(inventoryBody, "inv-col");
            left.AddToClassList("inv-col--left");
            VisualElement nameplate = Add(left, "inv-nameplate");
            playerNameLabel = Text(nameplate, "inv-nameplate__name", "SURVIVOR");
            Text(nameplate, "inv-nameplate__sub", L("Overlever"));

            string[] wearNames = { L("HOOFD"), L("BOVENLIJF"), L("HANDEN"), L("BENEN"), L("VOETEN"), L("RUG") };
            VisualElement doll = Add(left, "inv-doll");
            VisualElement wearLeft = Add(doll, "inv-doll__col");
            characterBox = Add(doll, "inv-character", PickingMode.Position);
            VisualElement wearRight = Add(doll, "inv-doll__col");
            for (int i = 0; i < PlayerInventory.WearSize; i++)
            {
                VisualElement holder = Add(i < 3 ? wearLeft : wearRight, "inv-doll__slot");
                SlotView slot = CreateSlot(PlayerInventory.SideSelf, PlayerInventory.WearStart + i, null, true);
                int icon = i;
                slot.SetGhost(context => DrawWearIcon(context, icon));
                slot.Root.AddToClassList("inv-slot--wear");
                holder.Add(slot.Root);
                Text(holder, "inv-doll__label", wearNames[i]);
            }

            characterBox.generateVisualContent += DrawCharacter;
            characterImage = Add(characterBox, "inv-character__image");
            Text(characterBox, "inv-character__hint", L("Sleep om te draaien"));
            characterBox.RegisterCallback<PointerDownEvent>(evt =>
            {
                rotating = true;
                rotatePointer = evt.pointerId;
                rotateX = evt.position.x;
                characterBox.CapturePointer(evt.pointerId);
            });
            characterBox.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (rotating && characterBox.HasPointerCapture(evt.pointerId))
                {
                    preview.Rotate((rotateX - evt.position.x) * 0.6f);
                    rotateX = evt.position.x;
                }
            });
            characterBox.RegisterCallback<PointerUpEvent>(evt =>
            {
                rotating = false;
                if (characterBox.HasPointerCapture(evt.pointerId))
                {
                    characterBox.ReleasePointer(evt.pointerId);
                }
            });

            VisualElement statusBox = Add(left, "inv-statusbox");
            statusHealthFill = StatusRow(statusBox, L("Health"), new Color(0.53f, 0.69f, 0.2f), out statusHealth);
            statusEnergyFill = StatusRow(statusBox, L("Energie"), new Color(0.78f, 0.52f, 0.2f), out statusEnergy);
            statusWaterFill = StatusRow(statusBox, L("Water"), new Color(0.27f, 0.53f, 0.78f), out statusWater);
            VisualElement conditionRow = Add(statusBox, "inv-status-row");
            Text(conditionRow, "inv-status-row__label", L("Conditie"));
            statusBleed = Text(conditionRow, "inv-status-row__text");

            VisualElement center = Add(inventoryBody, "inv-col");
            center.AddToClassList("inv-col--center");
            Caption(center, L("INVENTORY"), out mainCount);
            VisualElement mainGrid = Add(center, "inv-grid");
            mainGrid.AddToClassList("inv-grid--main");
            for (int i = 0; i < PlayerInventory.MainSize; i++)
            {
                mainGrid.Add(CreateSlot(PlayerInventory.SideSelf, PlayerInventory.MainStart + i, null, false).Root);
            }

            Caption(center, L("BELT"), out Label hotbarExtra).AddToClassList("inv-caption--spaced");
            hotbarExtra.text = "1 – 6";
            VisualElement hotbarGrid = Add(center, "inv-grid");
            hotbarGrid.AddToClassList("inv-grid--main");
            hotbarGrid.AddToClassList("inv-grid--belt");
            for (int i = 0; i < PlayerInventory.HotbarSize; i++)
            {
                hotbarGrid.Add(CreateSlot(PlayerInventory.SideSelf, i, (i + 1).ToString(), false).Root);
            }

            VisualElement weight = Add(center, "inv-weight");
            VisualElement weightRow = Add(weight, "inv-weight__row");
            Text(weightRow, "inv-weight__label", L("Draaggewicht"));
            weightText = Text(weightRow, "inv-weight__value");
            VisualElement weightBar = Add(weight, "inv-weight__bar");
            weightFill = Add(weightBar, "inv-weight__fill");

            VisualElement right = Add(inventoryBody, "inv-col");
            right.AddToClassList("inv-col--right");
            Caption(right, L("GESELECTEERD ITEM"), out _);
            VisualElement panel = Add(right, "inv-panel");
            detailEmpty = Text(panel, "inv-detail__empty", L("Selecteer een item om de details te zien"));
            detailContent = Add(panel, "inv-col");
            VisualElement head = Add(detailContent, "inv-detail__head");
            detailPicture = Add(head, "inv-detail__pic");
            VisualElement headText = Add(head, "inv-col");
            headText.style.flexShrink = 1f;
            detailCategory = Text(headText, "inv-detail__cat");
            detailName = Text(headText, "inv-detail__name");
            detailDescription = Text(detailContent, "inv-detail__desc");
            detailRows = Add(detailContent, "inv-col");
            detailBar = Add(detailContent, "inv-detail__bar");
            detailBarFill = Add(detailBar, "inv-detail__bar-fill");
            VisualElement buttons = Add(detailContent, "inv-buttons", PickingMode.Ignore);
            primaryButton = DetailButton(buttons, L("GEBRUIKEN"), OnPrimary, true);
            splitButton = DetailButton(buttons, L("SPLITSEN"), OnSplit, false);
            dropButton = DetailButton(buttons, L("LATEN VALLEN"), OnDrop, false);
            dropButton.style.marginRight = 0f;

            lootSection = Add(right, "inv-col");
            lootSection.AddToClassList("inv-loot");
            Caption(lootSection, L("LOOT"), out lootCount);
            lootTitle = lootSection.Q<Label>(className: "inv-caption__title");
            lootGrid = Add(lootSection, "inv-grid");
            lootGrid.AddToClassList("inv-grid--loot");
            lootSection.style.display = DisplayStyle.None;
        }

        private static VisualElement StatusRow(VisualElement parent, string title, Color color, out Label value)
        {
            VisualElement row = Add(parent, "inv-status-row");
            Text(row, "inv-status-row__label", title);
            VisualElement bar = Add(row, "inv-status-row__bar");
            VisualElement fill = Add(bar, "inv-status-row__fill");
            fill.style.backgroundColor = color;
            value = Text(row, "inv-status-row__value");
            return fill;
        }

        private static Button DetailButton(VisualElement parent, string text, System.Action action, bool primary)
        {
            Button button = new Button(action) { text = text };
            button.AddToClassList("inv-button");
            if (primary)
            {
                button.AddToClassList("inv-button--primary");
            }

            parent.Add(button);
            return button;
        }

        private SlotView CreateSlot(byte side, int index, string key, bool small)
        {
            SlotView slot = new SlotView(side, index, key, small, true);
            slot.Root.RegisterCallback<PointerDownEvent>(evt => OnSlotDown(slot, evt));
            slot.Root.RegisterCallback<PointerEnterEvent>(evt => slot.Root.AddToClassList("inv-slot--hover"));
            slot.Root.RegisterCallback<PointerLeaveEvent>(evt => slot.Root.RemoveFromClassList("inv-slot--hover"));
            if (side == PlayerInventory.SideSelf)
            {
                selfSlots.Add(slot);
            }
            else
            {
                lootSlots.Add(slot);
            }

            return slot;
        }

        private void BuildCraftingBody()
        {
            VisualElement row = Add(craftingBody, "inv-body");
            VisualElement left = Add(row, "inv-col");
            left.AddToClassList("craft-col--left");
            VisualElement searchBox = Add(left, "craft-search");
            VisualElement searchIcon = Add(searchBox, "craft-search__icon");
            searchIcon.generateVisualContent += DrawSearchIcon;
            searchField = new TextField();
            searchField.AddToClassList("craft-search__field");
            searchField.textEdition.placeholder = L("Zoek recepten");
            searchField.textEdition.hidePlaceholderOnFocus = false;
            searchField.RegisterValueChangedCallback(evt =>
            {
                search = evt.newValue != null ? evt.newValue.Trim().ToLowerInvariant() : "";
                RefreshRecipeCards();
            });
            searchBox.Add(searchField);
            categoryList = Add(left, "inv-col");

            VisualElement center = Add(row, "inv-col");
            center.AddToClassList("craft-col--center");
            Caption(center, L("RECEPTEN"), out _);
            recipeGrid = Add(center, "inv-grid");
            recipeGrid.AddToClassList("craft-grid");

            VisualElement right = Add(row, "inv-col");
            right.AddToClassList("craft-col--right");
            Caption(right, L("BLAUWDRUK"), out _);
            VisualElement panel = Add(right, "inv-panel");
            VisualElement head = Add(panel, "inv-detail__head");
            blueprintPicture = Add(head, "inv-detail__pic");
            VisualElement headText = Add(head, "inv-col");
            headText.style.flexShrink = 1f;
            blueprintCategory = Text(headText, "inv-detail__cat");
            blueprintName = Text(headText, "inv-detail__name");
            blueprintOutput = Text(headText, "craft-output");
            Text(panel, "craft-required", L("VEREIST"));
            blueprintIngredients = Add(panel, "inv-col");

            VisualElement amount = Add(panel, "craft-amount");
            VisualElement controls = Add(amount, "craft-amount__controls");
            AmountButton(controls, "−", () => craftAmount = Mathf.Max(1, craftAmount - 1));
            craftQuantity = Text(controls, "craft-amount__qty", "1");
            AmountButton(controls, "+", () => craftAmount = Mathf.Min(PlayerCrafting.MaxCount, craftAmount + 1));
            Button max = AmountButton(controls, "MAX", () =>
            {
                Recipe recipe = ItemDatabase.GetRecipe(selectedRecipe);
                craftAmount = Mathf.Clamp(recipe != null && inventory != null ? PlayerCrafting.MaxCraftable(inventory, recipe) : 1, 1, PlayerCrafting.MaxCount);
            });
            max.AddToClassList("craft-amount__max");
            craftTime = Text(amount, "craft-time");

            craftButton = new Button(OnCraft) { text = L("CRAFTEN") };
            craftButton.AddToClassList("inv-button");
            craftButton.AddToClassList("inv-button--primary");
            craftButton.AddToClassList("craft-go");
            panel.Add(craftButton);

            VisualElement queue = Add(craftingBody, "craft-queue-section");
            Caption(queue, L("WACHTRIJ"), out Label queueExtra);
            queueExtra.text = L("Rechtermuisknop om te annuleren");
            queueRow = Add(queue, "craft-queue");
            for (int i = 0; i < PlayerCrafting.MaxJobs; i++)
            {
                int index = i;
                VisualElement item = Add(queueRow, "craft-queue__item", PickingMode.Position);
                Add(item, "craft-queue__pic");
                Text(item, "craft-queue__count");
                Text(item, "craft-queue__time");
                VisualElement bar = Add(item, "craft-queue__bar");
                Add(bar, "craft-queue__fill");
                item.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.button == 1 && crafting != null && crafting.Queue != null && index < crafting.Queue.Count)
                    {
                        crafting.RequestCancel(index);
                    }
                });
            }
        }

        private static Button AmountButton(VisualElement parent, string text, System.Action action)
        {
            Button button = new Button(action) { text = text };
            button.AddToClassList("craft-amount__btn");
            parent.Add(button);
            return button;
        }

        private void BuildRecipes()
        {
            ItemDatabase database = ItemDatabase.Instance;
            if (database == null || categories.Count > 0)
            {
                return;
            }

            categories.Add("Alles");
            foreach (Recipe recipe in database.Recipes)
            {
                if (recipe != null && !categories.Contains(recipe.Category))
                {
                    categories.Add(recipe.Category);
                }
            }

            foreach (string name in categories)
            {
                string captured = name;
                VisualElement button = Add(categoryList, "craft-cat", PickingMode.Position);
                Add(button, "craft-cat__bar");
                Text(button, "craft-cat__name", L(name));
                int count = name == "Alles" ? database.Recipes.Count : database.Recipes.FindAll(r => r != null && r.Category == name).Count;
                Text(button, "craft-cat__count", count.ToString());
                button.RegisterCallback<PointerDownEvent>(evt => { category = captured; RefreshRecipeCards(); });
                categoryButtons[name] = button;
            }

            for (int i = 0; i < database.Recipes.Count; i++)
            {
                Recipe recipe = database.Recipes[i];
                int index = i;
                VisualElement card = Add(recipeGrid, "craft-card", PickingMode.Position);
                VisualElement picture = Add(card, "craft-card__pic");
                if (recipe.Result != null && recipe.Result.Picture != null)
                {
                    picture.style.backgroundImage = new StyleBackground(recipe.Result.Picture);
                }

                Text(card, "craft-card__name", recipe.Result != null ? L(recipe.Result.DisplayName) + (recipe.Amount > 1 ? " x" + recipe.Amount : "") : recipe.Key);
                Text(card, "craft-card__time", Mathf.RoundToInt(recipe.CraftTime) + "s");
                card.userData = recipe;
                card.RegisterCallback<PointerDownEvent>(evt => { selectedRecipe = index; craftAmount = 1; });
                recipeCards.Add(card);
            }

            if (database.Recipes.Count > 0)
            {
                selectedRecipe = 0;
            }

            RefreshRecipeCards();
        }

        private void RefreshRecipeCards()
        {
            foreach (KeyValuePair<string, VisualElement> pair in categoryButtons)
            {
                pair.Value.EnableInClassList("craft-cat--active", pair.Key == category);
            }

            foreach (VisualElement card in recipeCards)
            {
                Recipe recipe = card.userData as Recipe;
                bool matchesCategory = recipe != null && (category == "Alles" || recipe.Category == category);
                bool matchesSearch = recipe != null && (search.Length == 0 || (recipe.Result != null && L(recipe.Result.DisplayName).ToLowerInvariant().Contains(search)));
                card.style.display = matchesCategory && matchesSearch ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void SetTab(bool crafting)
        {
            craftingShown = crafting;
            inventoryBody.style.display = crafting ? DisplayStyle.None : DisplayStyle.Flex;
            craftingBody.style.display = crafting ? DisplayStyle.Flex : DisplayStyle.None;
            inventoryTab.EnableInClassList("inv-tab--active", !crafting);
            inventoryTab.style.display = crafting ? DisplayStyle.Flex : DisplayStyle.None;
            craftingTab.style.display = crafting ? DisplayStyle.None : DisplayStyle.Flex;
            inventoryTab.text = "\u25C2  " + L("INVENTORY");
            craftingTab.text = L("CRAFTING") + "  \u25B8";
            preview.SetActive(IsOpen && !crafting);
            craftingTab.EnableInClassList("inv-tab--active", crafting);
            if (crafting)
            {
                BuildRecipes();
            }
        }

        public void Open(bool crafting)
        {
            EnsureBuilt();
            if (screen == null)
            {
                return;
            }

            if (WorldMapHud.IsOpen && WorldMapHud.Instance != null)
            {
                WorldMapHud.Instance.Close();
            }

            if (!IsOpen)
            {
                SweepSounds.Play(SweepSounds.UiOpen);
                MenuBlur.Request(true);
            }

            IsOpen = true;
            host.AddToClassList("inv-open");
            if (playerNameLabel != null)
            {
                PlayerController local = PlayerController.Local;
                PlayerIdentity identity = local != null ? local.GetComponent<PlayerIdentity>() : null;
                string displayName = identity != null ? identity.DisplayName : null;
                playerNameLabel.text = string.IsNullOrEmpty(displayName) ? "Survivor" : displayName;
            }

            screen.RemoveFromClassList("inv-screen--shown");
            screen.schedule.Execute(() => screen.AddToClassList("inv-screen--shown")).StartingIn(16);
            screen.style.display = DisplayStyle.Flex;
            SetTab(crafting);
            preview.SetActive(!crafting);
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            SweepSounds.Play(SweepSounds.UiClose);
            MenuBlur.Request(false);
            CancelDrag();
            preview.SetActive(false);
            rotating = false;
            if (host != null)
            {
                host.RemoveFromClassList("inv-open");
            }

            if (screen != null)
            {
                screen.style.display = DisplayStyle.None;
                screen.RemoveFromClassList("inv-screen--shown");
            }

            if (inventory != null)
            {
                inventory.RequestCloseContainer();
                inventory.ClearOpenContainer();
            }

            shownContainer = null;
            if (health == null || !health.IsDead)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
            }
        }

        private void Update()
        {
            EnsureBuilt();
            if (built == null)
            {
                return;
            }

            PlayerController player = PlayerController.Local;
            inventory = player != null ? player.GetComponent<PlayerInventory>() : null;
            vitals = player != null ? player.GetComponent<PlayerVitals>() : null;
            weapons = player != null ? player.GetComponent<PlayerWeapons>() : null;
            crafting = player != null ? player.GetComponent<PlayerCrafting>() : null;
            health = player != null ? player.GetComponent<PlayerHealth>() : null;

            bool alive = inventory != null && inventory.IsSpawned && health != null && !health.IsDead;
            SweepSounds.SetAmbience(inventory != null && inventory.IsSpawned ? "amb.outdoor" : null, 0.12f);
            SweepSounds.UpdateAmbience(Time.unscaledDeltaTime);
            built.style.display = alive ? DisplayStyle.Flex : DisplayStyle.None;
            if (!alive)
            {
                if (IsOpen)
                {
                    Close();
                }

                heartbeat.volume = 0f;
                return;
            }

            HandleKeys();
            UpdateHud();
            if (IsOpen)
            {
                UpdateScreen();
            }
        }

        private void HandleKeys()
        {
            if (inventory.OpenContainer != null && inventory.OpenContainer != shownContainer && !IsOpen)
            {
                Open(false);
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || DevConsole.IsOpen || PlayTestHud.IsPaused)
            {
                return;
            }

            if (IsOpen && searchField != null && searchField.panel != null && searchField.panel.focusController.focusedElement is VisualElement focused && searchField.Contains(focused))
            {
                return;
            }

            if (keyboard[Keybinds.Get("Inventory", Key.Tab)].wasPressedThisFrame)
            {
                if (IsOpen && !craftingShown)
                {
                    Close();
                }
                else
                {
                    Open(false);
                }
            }
            else if (keyboard[Keybinds.Get("Crafting", Key.Q)].wasPressedThisFrame)
            {
                if (IsOpen && craftingShown)
                {
                    Close();
                }
                else
                {
                    Open(true);
                }
            }
        }

        private void UpdateHud()
        {
            VitalsState state = vitals != null ? vitals.State : default;
            float hp = health.Current;
            SetBar(healthFill, healthValue, hp / PlayerHealth.MaxHealth, Mathf.CeilToInt(hp).ToString());
            SetBar(energyFill, energyValue, state.Energy / PlayerVitals.Max, Mathf.CeilToInt(state.Energy).ToString());
            SetBar(waterFill, waterValue, state.Water / PlayerVitals.Max, Mathf.CeilToInt(state.Water).ToString());
            UpdateNotices(state);

            int active = weapons != null ? weapons.ActiveSlot : -1;
            int usingSlot = vitals != null && vitals.IsUsing ? state.UseSlot - 1 : -1;
            float progress = usingSlot >= 0 ? vitals.UseProgress : 0f;
            for (int i = 0; i < hotbarHud.Count; i++)
            {
                hotbarHud[i].Set(inventory.GetSlot(i), false, false, i == active, i == usingSlot ? progress : FillProgressFor(i));
            }

            if (usingSlot >= 0 && state.UseStart != lastUseStart)
            {
                lastUseStart = state.UseStart;
                ItemDefinition used = inventory.GetSlot(usingSlot).Definition;
                if (used != null)
                {
                    SweepSounds.Play(used.Category == ItemCategory.Drinken ? SweepSounds.UseDrink : used.Category == ItemCategory.Medisch ? SweepSounds.UseBandage : SweepSounds.UseEat);
                }
            }

            int fillSlot = weapons != null && weapons.IsFilling ? weapons.FillSlot : -1;
            useBox.style.display = usingSlot >= 0 || fillSlot >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (usingSlot < 0 && fillSlot >= 0)
            {
                ItemStack magazine = inventory.GetSlot(fillSlot);
                ItemDefinition magazineDefinition = magazine.Definition;
                useLabel.text = L("Magazijn vullen") + "…  " + (magazineDefinition != null ? magazine.Data + " / " + magazineDefinition.MagazineCapacity : "");
                useFill.style.width = Length.Percent(weapons.FillProgress * 100f);
            }

            if (usingSlot >= 0)
            {
                ItemDefinition definition = inventory.GetSlot(usingSlot).Definition;
                useLabel.text = (definition != null ? L(UseVerb(definition)) + " " + L(definition.DisplayName).ToLowerInvariant() : L("Bezig")) + "…";
                useFill.style.width = Length.Percent(progress * 100f);
            }

            float messageAge = Time.time - inventory.LastMessageTime;
            toast.text = messageAge < 2.5f ? L(inventory.LastMessage) : "";
            toast.style.opacity = messageAge < 2f ? 1f : Mathf.Clamp01((2.5f - messageAge) / 0.5f);

            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 4f);
            thirstOverlay.style.opacity = state.Water < PlayerVitals.LowThreshold ? Mathf.Lerp(0.9f, 0.4f, state.Water / PlayerVitals.LowThreshold) * pulse : 0f;
            bleedOverlay.style.opacity = state.Bleeds > 0 ? Mathf.Min(1f, 0.35f + state.Bleeds * 0.15f) * pulse : 0f;

            bool racing = state.Water < PlayerVitals.LowThreshold || hp < 25f;
            heartbeat.volume = Mathf.MoveTowards(heartbeat.volume, racing ? 0.55f : 0f, Time.deltaTime);
            if (heartbeat.volume > 0f && !heartbeat.isPlaying)
            {
                heartbeat.Play();
            }
            else if (heartbeat.volume <= 0f && heartbeat.isPlaying)
            {
                heartbeat.Stop();
            }
        }

        private void UpdateNotices(VitalsState state)
        {
            int index = 0;
            Color red = new Color(0.62f, 0.16f, 0.13f, 0.85f);
            Color amber = new Color(0.55f, 0.38f, 0.1f, 0.85f);
            Color sick = new Color(0.36f, 0.42f, 0.14f, 0.85f);
            if (state.Bleeds > 0)
            {
                SetNotice(NoticeRow(statusList, statusRows, index++, "sv-notice"), null, 3, L("BLOEDT"), state.Bleeds > 1 ? "x" + state.Bleeds : "", red);
            }

            if (state.Sick > 0f)
            {
                SetNotice(NoticeRow(statusList, statusRows, index++, "sv-notice"), null, 4, L("MISSELIJK"), Mathf.CeilToInt(state.Sick) + "s", sick);
            }

            bool hungry = state.Energy < PlayerVitals.LowThreshold;
            bool thirsty = state.Water < PlayerVitals.LowThreshold;
            if (thirsty)
            {
                SetNotice(NoticeRow(statusList, statusRows, index++, "sv-notice"), null, 1, L("DORST"), "", amber);
            }

            if (hungry)
            {
                SetNotice(NoticeRow(statusList, statusRows, index++, "sv-notice"), null, 2, L("HONGER"), "", amber);
            }

            for (int i = index; i < statusRows.Count; i++)
            {
                statusRows[i].style.display = DisplayStyle.None;
            }

            if (state.Bleeds > lastBleeds || (hungry && !wasHungry) || (thirsty && !wasThirsty))
            {
                SweepSounds.Play(SweepSounds.VitalWarn);
            }

            lastBleeds = state.Bleeds;
            wasHungry = hungry;
            wasThirsty = thirsty;

            List<PlayerInventory.PickupNotice> pickups = inventory.Pickups;
            pickups.RemoveAll(notice => Time.time - notice.Time > 4f);
            int feed = 0;
            for (int i = pickups.Count - 1; i >= 0 && feed < 5; i--)
            {
                PlayerInventory.PickupNotice notice = pickups[i];
                ItemDefinition definition = ItemDatabase.Get(notice.Id);
                if (definition == null)
                {
                    continue;
                }

                VisualElement row = NoticeRow(feedList, feedRows, feed++, "sv-notice");
                row.AddToClassList("sv-notice--pickup");
                SetNotice(row, definition.Picture, -1, L(definition.DisplayName).ToUpperInvariant(), "+" + notice.Amount + " (" + inventory.CountItem(notice.Id) + ")", new Color(0.33f, 0.42f, 0.16f, 0.82f));
                float age = Time.time - notice.Time;
                row.style.opacity = age > 3.4f ? Mathf.Clamp01((4f - age) / 0.6f) : 1f;
            }

            for (int i = feed; i < feedRows.Count; i++)
            {
                feedRows[i].style.display = DisplayStyle.None;
            }
        }

        private static string UseVerb(ItemDefinition definition)
        {
            switch (definition.Category)
            {
                case ItemCategory.Eten: return "Eten:";
                case ItemCategory.Drinken: return "Drinken:";
                case ItemCategory.Medisch: return "Verbinden:";
                default: return "Gebruiken:";
            }
        }

        private static void SetBar(VisualElement fill, Label value, float fraction, string text)
        {
            fill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
            value.text = text;
        }

        private void UpdateScreen()
        {
            ItemContainer container = inventory.OpenContainer;
            if (container != shownContainer)
            {
                shownContainer = container;
                RebuildLoot();
            }

            int active = weapons != null ? weapons.ActiveSlot : -1;
            int unlocked = inventory.UnlockedMainSlots;
            foreach (SlotView slot in selfSlots)
            {
                bool locked = slot.Index >= PlayerInventory.MainStart && slot.Index < PlayerInventory.MainStart + PlayerInventory.MainSize && slot.Index - PlayerInventory.MainStart >= unlocked;
                slot.Set(inventory.GetSlot(slot.Index), selectedSide == slot.Side && selectedSlot == slot.Index, locked, slot.Index == active, FillProgressFor(slot.Index));
            }

            if (shownContainer != null && shownContainer.IsSpawned)
            {
                foreach (SlotView slot in lootSlots)
                {
                    slot.Set(shownContainer.GetSlot(slot.Index), selectedSide == slot.Side && selectedSlot == slot.Index, false, false, 0f);
                }
            }

            mainCount.text = L(unlocked + " vakken");
            float weight = inventory.TotalWeight;
            weightText.text = weight.ToString("0.0") + " / " + MaxCarryWeight.ToString("0") + " kg";
            weightFill.style.width = Length.Percent(Mathf.Clamp01(weight / MaxCarryWeight) * 100f);
            UpdatePreview();

            VitalsState state = vitals != null ? vitals.State : default;
            SetBar(statusHealthFill, statusHealth, health.Current / PlayerHealth.MaxHealth, Mathf.CeilToInt(health.Current).ToString());
            SetBar(statusEnergyFill, statusEnergy, state.Energy / PlayerVitals.Max, Mathf.CeilToInt(state.Energy).ToString());
            SetBar(statusWaterFill, statusWater, state.Water / PlayerVitals.Max, Mathf.CeilToInt(state.Water).ToString());
            string condition = state.Bleeds > 0 ? L("Bloedt (" + state.Bleeds + ")") : L("Geen bloeding");
            if (state.Sick > 0f)
            {
                condition += ", " + L("misselijk");
            }

            if (vitals != null && vitals.IsFed)
            {
                condition += ", " + L("goed gevoed");
            }

            statusBleed.text = condition;

            UpdateDetails();
            if (craftingShown)
            {
                UpdateCrafting();
            }
        }

        private void RebuildLoot()
        {
            lootGrid.Clear();
            lootSlots.Clear();
            if (selectedSide == PlayerInventory.SideContainer)
            {
                selectedSide = 255;
                selectedSlot = -1;
            }

            bool show = shownContainer != null && shownContainer.IsSpawned;
            lootSection.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                return;
            }

            lootTitle.text = L("LOOT") + "  ·  " + L(shownContainer.Title).ToUpperInvariant();
            lootCount.text = L(shownContainer.SlotCount + " vakken");
            bool compact = shownContainer.SlotCount > 12;
            lootGrid.EnableInClassList("inv-grid--loot-compact", compact);
            for (int i = 0; i < shownContainer.SlotCount; i++)
            {
                lootGrid.Add(CreateSlot(PlayerInventory.SideContainer, i, null, compact).Root);
            }
        }

        private ItemStack Selected()
        {
            if (selectedSide == PlayerInventory.SideSelf)
            {
                return inventory.GetSlot(selectedSlot);
            }

            if (selectedSide == PlayerInventory.SideContainer && shownContainer != null)
            {
                return shownContainer.GetSlot(selectedSlot);
            }

            return ItemStack.Empty;
        }

        private void UpdateDetails()
        {
            ItemStack stack = Selected();
            ItemDefinition definition = stack.Definition;
            detailEmpty.style.display = definition == null ? DisplayStyle.Flex : DisplayStyle.None;
            detailContent.style.display = definition == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (definition == null)
            {
                detailKey = null;
                return;
            }

            string key = selectedSide + ":" + selectedSlot + ":" + stack.Id + ":" + stack.Amount + ":" + stack.Data + ":" + (stack.Fresh / 10) + ":" + stack.Mods + ":" + FillingSelected();
            if (key == detailKey)
            {
                return;
            }

            detailKey = key;
            detailPicture.style.backgroundImage = definition.Picture != null ? new StyleBackground(definition.Picture) : StyleKeyword.None;
            detailCategory.text = L(definition.Category.ToString());
            detailName.text = L(definition.DisplayName) + (stack.Amount > 1 ? "  x" + stack.Amount : "");
            detailDescription.text = L(definition.Description);

            detailRows.Clear();
            DetailRow(L("Gewicht"), (definition.Weight * stack.Amount).ToString("0.0#") + " kg");
            float fraction = -1f;
            Color barColor = new Color(0.5f, 0.77f, 0.54f);
            if (definition.IsWeapon)
            {
                DetailRow(L("Munitie"), L(WeaponDefinition.AmmoName(definition.Weapon.Ammo)));
                int rounds = WeaponLoad.Rounds(stack.Data);
                ItemDefinition inserted = ItemDatabase.Get(WeaponLoad.MagazineId(stack.Data));
                if (definition.Weapon.Reload == ReloadStyle.Magazine)
                {
                    DetailRow(L("Magazijn"), inserted != null ? L(inserted.DisplayName) : L("Geen"));
                    int capacity = inserted != null ? inserted.MagazineCapacity : definition.Weapon.MagazineSize;
                    DetailRow(L("Kogels"), rounds + " / " + capacity + (definition.Weapon.ChamberRound ? "+1" : ""));
                    fraction = rounds / (float)Mathf.Max(1, capacity);
                }
                else
                {
                    DetailRow(L("Kogels"), rounds + " / " + definition.Weapon.MagazineSize);
                    fraction = rounds / (float)Mathf.Max(1, definition.Weapon.MagazineSize);
                }

                barColor = new Color(0.93f, 0.92f, 0.9f);
                DetailRow(L("Onderdelen"), L(WeaponMods.Describe(stack.Mods)));
            }

            if (definition.IsAttachment)
            {
                string fits = string.Empty;
                foreach (ItemDefinition item in ItemDatabase.Instance != null ? ItemDatabase.Instance.Items : new List<ItemDefinition>())
                {
                    if (item != null && item.IsWeapon && definition.FitsAttachment(item.Weapon))
                    {
                        fits += (fits.Length > 0 ? ", " : string.Empty) + item.DisplayName;
                    }
                }

                DetailRow(L("Past op"), fits.Length > 0 ? fits : L("Geen"));
                DetailRow(L("Gebruik"), L("Sleep het op een wapen"));
            }

            if (definition.IsMagazine)
            {
                DetailRow(L("Munitie"), L(WeaponDefinition.AmmoName(definition.MagazineAmmo)));
                DetailRow(L("Kogels"), stack.Data + " / " + definition.MagazineCapacity);
                fraction = stack.Data / (float)definition.MagazineCapacity;
                barColor = new Color(0.93f, 0.92f, 0.9f);
            }

            if (definition.Energy != 0f)
            {
                DetailRow(L("Energie"), definition.Uses > 1 ? L("+" + Mathf.RoundToInt(definition.Energy) + " per hap") : (definition.Energy > 0 ? "+" : "") + Mathf.RoundToInt(definition.Energy));
            }

            if (definition.Water != 0f)
            {
                DetailRow(L("Water"), definition.Uses > 1 ? L("+" + Mathf.RoundToInt(definition.Water) + " per slok") : (definition.Water > 0 ? "+" : "") + Mathf.RoundToInt(definition.Water));
            }

            if (definition.Heal > 0f)
            {
                DetailRow(L("Herstel"), L("+" + Mathf.RoundToInt(definition.Heal) + " health"));
            }

            if (definition.StopBleeding != 0)
            {
                DetailRow(L("Bloeding"), definition.StopBleeding < 0 ? L("Stopt alle bloedingen") : L("Stopt " + definition.StopBleeding + " bloeding"));
            }

            if (definition.IsWeapon)
            {
                float condition = stack.Fresh / (float)ItemStack.FullFresh;
                DetailRow(L("Staat"), stack.Fresh == 0 ? L("Kapot") : Mathf.RoundToInt(condition * 100f) + "%" + (condition < 0.5f ? L(" (klemt soms)") : ""));
                fraction = condition;
                barColor = Color.Lerp(new Color(0.8f, 0.36f, 0.3f), new Color(0.5f, 0.77f, 0.54f), fraction);
            }

            if (definition.HasDurability)
            {
                DetailRow(L("Staat"), Mathf.RoundToInt(definition.Condition(stack) * 100f) + "%");
                fraction = definition.Condition(stack);
                barColor = Color.Lerp(new Color(0.8f, 0.36f, 0.3f), new Color(0.5f, 0.77f, 0.54f), fraction);
            }

            if (definition.Uses > 1 && !definition.IsWeapon)
            {
                DetailRow(L("Over"), stack.Data + " / " + definition.Uses);
                fraction = stack.Data / (float)definition.Uses;
                barColor = new Color(0.44f, 0.66f, 0.86f);
            }

            if (definition.Spoils)
            {
                DetailRow(L("Versheid"), stack.Fresh == 0 ? L("Bedorven") : Mathf.RoundToInt(stack.Fresh / 10f) + "%");
                fraction = stack.Fresh / (float)ItemStack.FullFresh;
                barColor = Color.Lerp(new Color(0.78f, 0.45f, 0.3f), new Color(0.5f, 0.77f, 0.54f), fraction);
            }

            if (definition.ExtraSlots > 0)
            {
                DetailRow(L("Extra ruimte"), L("+" + definition.ExtraSlots + " vakken"));
            }

            detailBar.style.display = fraction >= 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (fraction >= 0f)
            {
                detailBarFill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
                detailBarFill.style.backgroundColor = barColor;
            }

            bool own = selectedSide == PlayerInventory.SideSelf;
            bool wearing = own && selectedSlot >= PlayerInventory.WearStart;
            string primary = own && definition.IsWeapon && stack.Mods != 0 ? "ONDERDEEL ERAF" : own && definition.IsMagazine ? (FillingSelected() ? "STOPPEN" : "VULLEN") : own && definition.IsUsable ? "GEBRUIKEN" : definition.Wear != WearSlot.None && own ? (wearing ? "UITDOEN" : "AANTREKKEN") : own ? "VERPLAATSEN" : "PAKKEN";
            primaryButton.text = L(primary);
            splitButton.SetEnabled(stack.Amount > 1);
            splitButton.EnableInClassList("inv-button--disabled", stack.Amount < 2);
        }

        private float FillProgressFor(int slot)
        {
            return weapons != null && weapons.IsFilling && weapons.FillSlot == slot ? weapons.FillProgress : 0f;
        }

        private bool FillingSelected()
        {
            return weapons != null && weapons.IsFilling && selectedSide == PlayerInventory.SideSelf && weapons.FillSlot == selectedSlot;
        }

        private void DetailRow(string label, string value)
        {
            VisualElement row = Add(detailRows, "inv-detail__row");
            Text(row, "inv-detail__row-label", label);
            Text(row, "inv-detail__row-value", value);
        }

        private void OnPrimary()
        {
            ItemStack stack = Selected();
            ItemDefinition definition = stack.Definition;
            if (definition == null)
            {
                return;
            }

            if (selectedSide == PlayerInventory.SideSelf && definition.IsMagazine && weapons != null)
            {
                if (FillingSelected())
                {
                    weapons.RequestStopFill();
                }
                else
                {
                    weapons.RequestFill(selectedSlot);
                }

                return;
            }

            if (selectedSide == PlayerInventory.SideSelf && definition.IsUsable)
            {
                vitals.RequestUse(selectedSlot);
                return;
            }

            if (selectedSide == PlayerInventory.SideSelf && definition.IsWeapon && stack.Mods != 0 && weapons != null)
            {
                // Eerst de red dot, dan de demper, dan de camo eraf.
                AttachmentKind kind = WeaponMods.HasScope(stack.Mods) ? AttachmentKind.Scope : WeaponMods.HasRedDot(stack.Mods) ? AttachmentKind.RedDot : WeaponMods.HasSuppressor(stack.Mods) ? AttachmentKind.Demper : AttachmentKind.Camo;
                weapons.RequestDetach(selectedSlot, kind);
                return;
            }

            if (selectedSide == PlayerInventory.SideSelf && definition.Wear != WearSlot.None && selectedSlot < PlayerInventory.WearStart)
            {
                // Rechtstreeks aantrekken: snel verplaatsen legt het in het lichaam of de kist die openstaat.
                inventory.RequestMove(PlayerInventory.SideSelf, selectedSlot, PlayerInventory.SideSelf, PlayerInventory.WearIndex(definition.Wear), 1);
                return;
            }

            inventory.RequestQuickMove(selectedSide, selectedSlot);
        }

        private void OnSplit()
        {
            if (Selected().Amount > 1)
            {
                inventory.RequestSplit(selectedSide, selectedSlot);
            }
        }

        private void OnDrop()
        {
            if (!Selected().IsEmpty)
            {
                SweepSounds.Play(SweepSounds.ItemDrop);
                inventory.RequestDrop(selectedSide, selectedSlot, 0);
            }
        }

        private void UpdateCrafting()
        {
            Recipe recipe = ItemDatabase.GetRecipe(selectedRecipe);
            for (int i = 0; i < recipeCards.Count; i++)
            {
                Recipe cardRecipe = recipeCards[i].userData as Recipe;
                recipeCards[i].EnableInClassList("craft-card--selected", i == selectedRecipe);
                recipeCards[i].EnableInClassList("craft-card--missing", cardRecipe != null && PlayerCrafting.MaxCraftable(inventory, cardRecipe) <= 0);
            }

            if (recipe != null && recipe.Result != null)
            {
                blueprintPicture.style.backgroundImage = recipe.Result.Picture != null ? new StyleBackground(recipe.Result.Picture) : StyleKeyword.None;
                blueprintCategory.text = L(recipe.Category);
                blueprintName.text = L(recipe.Result.DisplayName);
                blueprintOutput.text = L("Maakt " + recipe.Amount) + (recipe.Tool != null ? "  ·  " + L("Vereist " + L(recipe.Tool.DisplayName).ToLowerInvariant()) : "");

                int max = PlayerCrafting.MaxCraftable(inventory, recipe);
                if (blueprintIngredients.userData != recipe)
                {
                    blueprintIngredients.Clear();
                    blueprintIngredients.userData = recipe;
                    foreach (Ingredient ingredient in recipe.Ingredients)
                    {
                        VisualElement row = Add(blueprintIngredients, "craft-ing");
                        VisualElement picture = Add(row, "craft-ing__pic");
                        if (ingredient.Item != null && ingredient.Item.Picture != null)
                        {
                            picture.style.backgroundImage = new StyleBackground(ingredient.Item.Picture);
                        }

                        Text(row, "craft-ing__name", ingredient.Item != null ? L(ingredient.Item.DisplayName) : "?");
                        Text(row, "craft-ing__need");
                        Text(row, "craft-ing__have");
                    }
                }

                for (int i = 0; i < recipe.Ingredients.Count && i < blueprintIngredients.childCount; i++)
                {
                    Ingredient ingredient = recipe.Ingredients[i];
                    int have = ingredient.Item != null ? inventory.CountItem(ingredient.Item.Id) : 0;
                    int need = ingredient.Amount * craftAmount;
                    VisualElement row = blueprintIngredients[i];
                    Label needLabel = row.Q<Label>(className: "craft-ing__need");
                    needLabel.text = need.ToString();
                    needLabel.style.color = have >= need ? new Color(0.93f, 0.92f, 0.9f) : new Color(0.88f, 0.44f, 0.36f);
                    row.Q<Label>(className: "craft-ing__have").text = L("heb " + have);
                }

                craftQuantity.text = craftAmount.ToString();
                craftTime.text = L("Tijd") + "  " + Mathf.RoundToInt(recipe.CraftTime * craftAmount) + "s";
                bool can = max >= craftAmount && crafting != null && crafting.Queue != null && crafting.Queue.Count < PlayerCrafting.MaxJobs;
                craftButton.SetEnabled(can);
                craftButton.EnableInClassList("inv-button--disabled", !can);
                craftButton.text = L(max <= 0 ? (recipe.Tool != null && !PlayerCrafting.HasTool(inventory, recipe) ? "GEREEDSCHAP NODIG" : "NIET GENOEG MATERIAAL") : "CRAFTEN");
            }

            double now = NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : 0d;
            for (int i = 0; i < queueRow.childCount; i++)
            {
                VisualElement item = queueRow[i];
                bool has = crafting != null && crafting.Queue != null && i < crafting.Queue.Count;
                item.EnableInClassList("craft-queue__item--empty", !has);
                item.EnableInClassList("craft-queue__item--active", has && i == 0);
                VisualElement picture = item.Q<VisualElement>(className: "craft-queue__pic");
                Label count = item.Q<Label>(className: "craft-queue__count");
                Label time = item.Q<Label>(className: "craft-queue__time");
                VisualElement fill = item.Q<VisualElement>(className: "craft-queue__fill");
                VisualElement bar = item.Q<VisualElement>(className: "craft-queue__bar");
                if (!has)
                {
                    picture.style.backgroundImage = StyleKeyword.None;
                    count.text = "";
                    time.text = "";
                    bar.style.display = DisplayStyle.None;
                    continue;
                }

                CraftJob job = crafting.Queue[i];
                Recipe jobRecipe = ItemDatabase.GetRecipe(job.Recipe);
                picture.style.backgroundImage = jobRecipe != null && jobRecipe.Result != null && jobRecipe.Result.Picture != null ? new StyleBackground(jobRecipe.Result.Picture) : StyleKeyword.None;
                count.text = job.Count > 1 ? "x" + job.Count : "";
                bar.style.display = DisplayStyle.Flex;
                if (i == 0 && job.End > 0d)
                {
                    float remaining = Mathf.Max(0f, (float)(job.End - now));
                    time.text = Mathf.CeilToInt(remaining) + "s";
                    fill.style.width = Length.Percent(Mathf.Clamp01(1f - remaining / Mathf.Max(0.01f, job.Duration)) * 100f);
                }
                else
                {
                    time.text = Mathf.CeilToInt(job.Duration * job.Count) + "s";
                    fill.style.width = 0f;
                }
            }
        }

        private void OnCraft()
        {
            if (crafting != null && selectedRecipe >= 0)
            {
                SweepSounds.Play(SweepSounds.CraftStart);
                crafting.RequestCraft(selectedRecipe, craftAmount);
            }
        }

        private void OnSlotDown(SlotView slot, PointerDownEvent evt)
        {
            if (inventory == null)
            {
                return;
            }

            ItemStack stack = slot.Side == PlayerInventory.SideSelf ? inventory.GetSlot(slot.Index) : shownContainer != null ? shownContainer.GetSlot(slot.Index) : ItemStack.Empty;
            if (evt.button == 1)
            {
                ItemDefinition definition = stack.Definition;
                if (definition != null && slot.Side == PlayerInventory.SideSelf && definition.IsUsable)
                {
                    vitals.RequestUse(slot.Index);
                }
                else if (definition != null)
                {
                    inventory.RequestQuickMove(slot.Side, slot.Index);
                }

                evt.StopPropagation();
                return;
            }

            if (evt.button != 0)
            {
                return;
            }

            selectedSide = slot.Side;
            selectedSlot = slot.Index;
            if (!stack.IsEmpty)
            {
                SweepSounds.Play(SweepSounds.UiClick, 0.6f);
            }

            if (evt.shiftKey)
            {
                if (!stack.IsEmpty)
                {
                    inventory.RequestQuickMove(slot.Side, slot.Index);
                }

                evt.StopPropagation();
                return;
            }

            if (stack.IsEmpty)
            {
                return;
            }

            pressSlot = slot;
            pressPosition = evt.position;
            dragHalf = evt.ctrlKey;
            dragPointer = evt.pointerId;
            screen.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (pressSlot == null)
            {
                return;
            }

            if (!dragging && Vector2.Distance(evt.position, pressPosition) > 6f)
            {
                ItemStack stack = pressSlot.Side == PlayerInventory.SideSelf ? inventory.GetSlot(pressSlot.Index) : shownContainer != null ? shownContainer.GetSlot(pressSlot.Index) : ItemStack.Empty;
                ItemDefinition definition = stack.Definition;
                if (definition == null)
                {
                    CancelDrag();
                    return;
                }

                dragging = true;
                dragGhost.style.backgroundImage = definition.Picture != null ? new StyleBackground(definition.Picture) : StyleKeyword.None;
                dragGhost.style.display = DisplayStyle.Flex;
            }

            if (dragging)
            {
                Vector2 local = screen.WorldToLocal(evt.position);
                dragGhost.style.left = local.x - 40f;
                dragGhost.style.top = local.y - 40f;
                VisualElement picked = screen.panel != null ? screen.panel.Pick(evt.position) : null;
                SlotView target = null;
                for (VisualElement element = picked; element != null; element = element.parent)
                {
                    if (element.userData is SlotView view)
                    {
                        target = view;
                        break;
                    }
                }

                SetDropTarget(target != pressSlot ? target : null);
                SetDropZone(target == null && (picked == screen || picked == inventoryBody || picked == null));
            }
        }

        private void SetDropTarget(SlotView target)
        {
            if (dropTarget == target)
            {
                return;
            }

            dropTarget?.Root.RemoveFromClassList("inv-slot--target");
            dropTarget = target;
            dropTarget?.Root.AddToClassList("inv-slot--target");
        }

        private void SetDropZone(bool active)
        {
            if (overDropZone == active)
            {
                return;
            }

            overDropZone = active;
            screen.EnableInClassList("inv-screen--drop", active);
            dragGhost.EnableInClassList("inv-drag--drop", active);
            dropBadge.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static void DrawDropIcon(MeshGenerationContext context)
        {
            Rect rect = context.visualElement.contentRect;
            Painter2D painter = context.painter2D;
            painter.strokeColor = new Color(0.93f, 0.92f, 0.9f);
            painter.lineWidth = 2f;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            float w = rect.width;
            float h = rect.height;
            painter.BeginPath();
            painter.MoveTo(new Vector2(w * 0.5f, h * 0.12f));
            painter.LineTo(new Vector2(w * 0.5f, h * 0.62f));
            painter.Stroke();
            painter.BeginPath();
            painter.MoveTo(new Vector2(w * 0.28f, h * 0.42f));
            painter.LineTo(new Vector2(w * 0.5f, h * 0.64f));
            painter.LineTo(new Vector2(w * 0.72f, h * 0.42f));
            painter.Stroke();
            painter.BeginPath();
            painter.MoveTo(new Vector2(w * 0.15f, h * 0.82f));
            painter.LineTo(new Vector2(w * 0.85f, h * 0.82f));
            painter.Stroke();
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (pressSlot == null)
            {
                return;
            }

            SlotView source = pressSlot;
            bool wasDragging = dragging;
            CancelDrag();
            if (!wasDragging)
            {
                return;
            }

            ItemStack stack = source.Side == PlayerInventory.SideSelf ? inventory.GetSlot(source.Index) : shownContainer != null ? shownContainer.GetSlot(source.Index) : ItemStack.Empty;
            int amount = dragHalf ? Mathf.Max(1, stack.Amount / 2) : 0;
            VisualElement picked = screen.panel != null ? screen.panel.Pick(evt.position) : null;
            SlotView target = null;
            for (VisualElement element = picked; element != null; element = element.parent)
            {
                if (element.userData is SlotView view)
                {
                    target = view;
                    break;
                }
            }

            if (target != null)
            {
                if (target != source)
                {
                    bool wear = target.Side == PlayerInventory.SideSelf && target.Index >= PlayerInventory.WearStart;
                    SweepSounds.Play(wear ? SweepSounds.ItemEquip : SweepSounds.ItemMove);
                    inventory.RequestMove(source.Side, source.Index, target.Side, target.Index, amount);
                    selectedSide = target.Side;
                    selectedSlot = target.Index;
                }

                return;
            }

            if (picked == screen || picked == inventoryBody || picked == null)
            {
                SweepSounds.Play(SweepSounds.ItemDrop);
                inventory.RequestDrop(source.Side, source.Index, amount);
            }
        }

        private void CancelDrag()
        {
            if (screen != null && dragPointer >= 0 && screen.HasPointerCapture(dragPointer))
            {
                screen.ReleasePointer(dragPointer);
            }

            dragPointer = -1;
            pressSlot = null;
            dragging = false;
            if (dropBadge != null)
            {
                SetDropTarget(null);
                SetDropZone(false);
            }
            if (dragGhost != null)
            {
                dragGhost.style.display = DisplayStyle.None;
            }
        }

        private void UpdatePreview()
        {
            if (!IsOpen || craftingShown || characterBox == null)
            {
                return;
            }

            Rect rect = characterBox.contentRect;
            PlayerController player = PlayerController.Local;
            if (rect.width < 10f || player == null)
            {
                return;
            }

            float scale = Mathf.Max(1f, characterBox.scaledPixelsPerPoint);
            int width = Mathf.Clamp(Mathf.RoundToInt(rect.width * scale), 64, 1024);
            int height = Mathf.Clamp(Mathf.RoundToInt(rect.height * scale), 64, 1024);
            if (preview.Ensure(player.BodyRoot, width, height))
            {
                preview.SetActive(true);
                preview.SetWear(inventory);
                if (!ReferenceEquals(characterImage.userData, preview.Texture))
                {
                    characterImage.userData = preview.Texture;
                    characterImage.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(preview.Texture));
                }

                if (!characterBox.ClassListContains("inv-character--live"))
                {
                    characterBox.AddToClassList("inv-character--live");
                    characterBox.MarkDirtyRepaint();
                }
            }
        }

        private void DrawCharacter(MeshGenerationContext context)
        {
            if (characterBox != null && characterBox.ClassListContains("inv-character--live"))
            {
                return;
            }

            Rect rect = context.visualElement.contentRect;
            float scale = (rect.height - 40f) / 260f;
            Vector2 origin = new Vector2(rect.width * 0.5f - 60f * scale, 20f);
            Painter2D painter = context.painter2D;
            painter.strokeColor = new Color(0.93f, 0.92f, 0.9f, 0.22f);
            painter.lineWidth = 1.5f;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            painter.Arc(origin + new Vector2(60f, 28f) * scale, 18f * scale, 0f, 360f);
            painter.Stroke();
            Vector2[] points =
            {
                new Vector2(36, 58), new Vector2(84, 58), new Vector2(96, 128), new Vector2(86, 132), new Vector2(78, 80),
                new Vector2(78, 256), new Vector2(64, 256), new Vector2(64, 150), new Vector2(56, 150), new Vector2(56, 256),
                new Vector2(42, 256), new Vector2(42, 80), new Vector2(34, 132), new Vector2(24, 128)
            };
            Polyline(painter, origin, scale, points, true);
        }

        private static void Polyline(Painter2D painter, Vector2 origin, float scale, Vector2[] points, bool close)
        {
            painter.BeginPath();
            painter.MoveTo(origin + points[0] * scale);
            for (int i = 1; i < points.Length; i++)
            {
                painter.LineTo(origin + points[i] * scale);
            }

            if (close)
            {
                painter.ClosePath();
            }

            painter.Stroke();
        }

        private static void DrawWearIcon(MeshGenerationContext context, int index)
        {
            Rect rect = context.visualElement.contentRect;
            float scale = Mathf.Min(rect.width, rect.height) / 24f;
            Vector2 origin = new Vector2((rect.width - 24f * scale) * 0.5f, (rect.height - 24f * scale) * 0.5f);
            Painter2D painter = context.painter2D;
            painter.strokeColor = new Color(0.93f, 0.92f, 0.9f, 0.28f);
            painter.lineWidth = 1.4f;
            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Round;
            switch (index)
            {
                case 0:
                    painter.BeginPath();
                    painter.Arc(origin + new Vector2(12f, 15f) * scale, 8f * scale, 180f, 360f);
                    painter.Stroke();
                    Polyline(painter, origin, scale, new[] { new Vector2(2f, 15f), new Vector2(22f, 15f) }, false);
                    break;
                case 1:
                    Polyline(painter, origin, scale, new[]
                    {
                        new Vector2(8f, 3f), new Vector2(3f, 6f), new Vector2(1.5f, 11f), new Vector2(5f, 12f), new Vector2(6f, 9f),
                        new Vector2(6f, 21f), new Vector2(18f, 21f), new Vector2(18f, 9f), new Vector2(19f, 12f), new Vector2(22.5f, 11f),
                        new Vector2(21f, 6f), new Vector2(16f, 3f), new Vector2(12f, 6f)
                    }, true);
                    break;
                case 2:
                    Polyline(painter, origin, scale, new[]
                    {
                        new Vector2(7f, 22f), new Vector2(7f, 13f), new Vector2(4f, 9f), new Vector2(5.5f, 8f), new Vector2(8f, 10f),
                        new Vector2(8f, 3f), new Vector2(10f, 3f), new Vector2(10f, 9f), new Vector2(10.5f, 2f), new Vector2(12.5f, 2f),
                        new Vector2(12.5f, 9f), new Vector2(13f, 3f), new Vector2(15f, 3f), new Vector2(15f, 10f), new Vector2(15.5f, 5f),
                        new Vector2(17.5f, 5f), new Vector2(17.5f, 15f), new Vector2(16f, 22f)
                    }, true);
                    break;
                case 3:
                    Polyline(painter, origin, scale, new[]
                    {
                        new Vector2(6f, 2f), new Vector2(18f, 2f), new Vector2(19f, 22f), new Vector2(14f, 22f), new Vector2(12f, 9f),
                        new Vector2(10f, 22f), new Vector2(5f, 22f)
                    }, true);
                    break;
                case 4:
                    Polyline(painter, origin, scale, new[]
                    {
                        new Vector2(6f, 2f), new Vector2(12f, 2f), new Vector2(12f, 13f), new Vector2(20f, 16f), new Vector2(21f, 21f),
                        new Vector2(5f, 21f), new Vector2(5f, 2f)
                    }, true);
                    break;
                default:
                    Polyline(painter, origin, scale, new[]
                    {
                        new Vector2(3f, 9f), new Vector2(21f, 9f), new Vector2(19f, 21f), new Vector2(5f, 21f)
                    }, true);
                    painter.BeginPath();
                    painter.Arc(origin + new Vector2(12f, 9f) * scale, 4.5f * scale, 180f, 360f);
                    painter.Stroke();
                    break;
            }
        }

        private static void DrawSearchIcon(MeshGenerationContext context)
        {
            Rect rect = context.visualElement.contentRect;
            Painter2D painter = context.painter2D;
            painter.strokeColor = new Color(0.6f, 0.62f, 0.65f, 1f);
            painter.lineWidth = 1.6f;
            painter.lineCap = LineCap.Round;
            Vector2 center = new Vector2(rect.width * 0.44f, rect.height * 0.44f);
            float radius = Mathf.Min(rect.width, rect.height) * 0.3f;
            painter.BeginPath();
            painter.Arc(center, radius, 0f, 360f);
            painter.Stroke();
            painter.BeginPath();
            painter.MoveTo(center + new Vector2(radius, radius) * 0.72f);
            painter.LineTo(new Vector2(rect.width * 0.9f, rect.height * 0.9f));
            painter.Stroke();
        }

        private static Texture2D CreateVignette(Color color, float inner)
        {
            const int size = 256;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - size * 0.5f) / (size * 0.5f);
                    float dy = (y - size * 0.5f) / (size * 0.5f);
                    float distance = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                    float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inner, 1f, distance));
                    pixels[y * size + x] = new Color(color.r, color.g, color.b, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static AudioClip CreateHeartbeat()
        {
            const int rate = 22050;
            int length = rate;
            float[] data = new float[length];
            foreach (float start in new[] { 0f, 0.28f })
            {
                int offset = Mathf.RoundToInt(start * rate);
                for (int i = 0; i < rate / 6 && offset + i < length; i++)
                {
                    float t = i / (float)rate;
                    data[offset + i] += Mathf.Sin(2f * Mathf.PI * 52f * t) * Mathf.Exp(-t * 28f) * (start > 0f ? 0.7f : 1f);
                }
            }

            AudioClip clip = AudioClip.Create("Heartbeat", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
