using System.Collections.Generic;
using Sweep.Combat;
using Sweep.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.PlayTest
{
    /// <summary>
    /// Hotbar (altijd zichtbaar, onderin) en het inventory-scherm (TAB), gebouwd in code.
    /// Doet zelf niets met items: alle acties gaan als verzoek naar PlayerInventory op de server.
    ///
    /// Bediening: klik = selecteren, slepen = verplaatsen, slepen naar buiten = laten vallen,
    /// shift+klik = snel verplaatsen (hotbar ↔ zakken, kleding aan/uit), rechtsklik = stapel halveren.
    /// </summary>
    public sealed class InventoryView
    {
        private const float DragThreshold = 6f;

        private readonly VisualElement root;
        private VisualElement layer;
        private readonly VisualElement hotbar;
        private readonly Label activeName;
        private readonly VisualElement screen;
        private readonly VisualElement panel;
        private readonly Label backpackTitle;
        private readonly Label backpackHint;
        private readonly VisualElement detail;
        private readonly VisualElement detailIcon;
        private readonly Label detailType;
        private readonly Label detailName;
        private readonly Label detailStack;
        private readonly Label detailDescription;
        private readonly VisualElement detailRows;
        private readonly Button dropButton;
        private readonly Button splitButton;
        private readonly Label emptyDetail;
        private readonly Label message;

        private readonly SlotElement[] slots = new SlotElement[PlayerInventory.Total];
        private PlayerInventory inventory;
        private PlayerWeapons weapons;
        private int selected = -1;
        private bool dirty = true;

        private SlotElement pressed;
        private Vector2 pressPosition;
        private VisualElement ghost;
        private int pointerId = -1;
        private float messageUntil;

        public bool IsOpen { get; private set; }

        public InventoryView(VisualElement hudRoot)
        {
            root = hudRoot;

            // ---------------- hotbar
            VisualElement hotbarWrap = new VisualElement { pickingMode = PickingMode.Ignore };
            hotbarWrap.AddToClassList("inv-hotbar-wrap");
            activeName = new Label { pickingMode = PickingMode.Ignore };
            activeName.AddToClassList("inv-active-name");
            hotbarWrap.Add(activeName);
            hotbar = new VisualElement { pickingMode = PickingMode.Ignore };
            hotbar.AddToClassList("inv-hotbar");
            hotbarWrap.Add(hotbar);
            for (int i = 0; i < PlayerInventory.HotbarSize; i++)
            {
                SlotElement slot = CreateSlot(PlayerInventory.HotbarStart + i, "inv-slot--hotbar");
                slot.SetNumber((i + 1).ToString());
                hotbar.Add(slot);
            }

            // ---------------- inventory-scherm
            screen = new VisualElement();
            screen.AddToClassList("inv-screen");
            screen.style.display = DisplayStyle.None;
            screen.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.target == screen)
                {
                    Select(-1);
                }
            });

            panel = new VisualElement();
            panel.AddToClassList("inv-panel");
            screen.Add(panel);

            // Titelbalk
            VisualElement top = Row("inv-top");
            Label title = new Label("INVENTORY");
            title.AddToClassList("inv-tab");
            top.Add(title);
            VisualElement keys = Row("inv-keys");
            keys.Add(KeyHint("LMB", "Slepen = verplaatsen"));
            keys.Add(KeyHint("SHIFT", "Snel verplaatsen"));
            keys.Add(KeyHint("RMB", "Halveren"));
            keys.Add(KeyHint("TAB", "Sluiten"));
            top.Add(keys);
            panel.Add(top);

            VisualElement columns = Row("inv-columns");
            panel.Add(columns);

            // Kleding
            VisualElement left = Column("inv-col inv-col--left");
            left.Add(SectionLabel("KLEDING", ""));
            VisualElement wearGrid = new VisualElement();
            wearGrid.AddToClassList("inv-wear");
            string[] wearNames = { "Hoofd", "Torso", "Handen", "Benen", "Voeten", "Rug" };
            for (int i = 0; i < PlayerInventory.WearSize; i++)
            {
                VisualElement cell = Column("inv-wear__cell");
                SlotElement slot = CreateSlot(PlayerInventory.WearStart + i, "inv-slot--wear");
                slot.SetPlaceholder(wearNames[i]);
                cell.Add(slot);
                Label name = new Label(wearNames[i]);
                name.AddToClassList("inv-wear__name");
                cell.Add(name);
                wearGrid.Add(cell);
            }

            left.Add(wearGrid);
            Label bodyNote = new Label("Je karakter met schade per lichaamsdeel komt in stap 5.");
            bodyNote.AddToClassList("inv-note");
            left.Add(bodyNote);
            columns.Add(left);

            // Zakken + rugzak
            VisualElement center = Column("inv-col inv-col--center");
            center.Add(SectionLabel("ZAKKEN", "24 plekken"));
            VisualElement pockets = new VisualElement();
            pockets.AddToClassList("inv-grid");
            for (int i = 0; i < PlayerInventory.PocketSize; i++)
            {
                pockets.Add(CreateSlot(PlayerInventory.PocketStart + i, null));
            }

            center.Add(pockets);
            VisualElement backpackHeader = Row("inv-section");
            backpackTitle = new Label("RUGZAK");
            backpackTitle.AddToClassList("inv-section__title");
            backpackHint = new Label("");
            backpackHint.AddToClassList("inv-section__hint");
            backpackHeader.Add(backpackTitle);
            backpackHeader.Add(backpackHint);
            backpackHeader.AddToClassList("inv-section--spaced");
            center.Add(backpackHeader);
            VisualElement backpack = new VisualElement();
            backpack.AddToClassList("inv-grid");
            for (int i = 0; i < PlayerInventory.BackpackSize; i++)
            {
                backpack.Add(CreateSlot(PlayerInventory.BackpackStart + i, null));
            }

            center.Add(backpack);
            columns.Add(center);

            // Detail
            VisualElement right = Column("inv-col inv-col--right");
            right.Add(SectionLabel("GESELECTEERD", ""));
            detail = Column("inv-detail");
            VisualElement head = Row("inv-detail__head");
            detailIcon = new VisualElement();
            detailIcon.AddToClassList("inv-detail__icon");
            head.Add(detailIcon);
            VisualElement titles = Column("inv-detail__titles");
            detailType = new Label();
            detailType.AddToClassList("inv-detail__type");
            detailName = new Label();
            detailName.AddToClassList("inv-detail__name");
            detailStack = new Label();
            detailStack.AddToClassList("inv-detail__stack");
            titles.Add(detailType);
            titles.Add(detailName);
            titles.Add(detailStack);
            head.Add(titles);
            detail.Add(head);
            detailDescription = new Label();
            detailDescription.AddToClassList("inv-detail__desc");
            detail.Add(detailDescription);
            detailRows = Column("inv-detail__rows");
            detail.Add(detailRows);
            VisualElement buttons = Row("inv-detail__buttons");
            splitButton = new Button(() => { if (selected >= 0) inventory?.RequestSplit(selected); }) { text = "HALVEREN" };
            splitButton.AddToClassList("btn");
            splitButton.AddToClassList("btn--ghost");
            splitButton.AddToClassList("inv-detail__button");
            dropButton = new Button(DropSelected) { text = "LATEN VALLEN" };
            dropButton.AddToClassList("btn");
            dropButton.AddToClassList("btn--ghost");
            dropButton.AddToClassList("inv-detail__button");
            buttons.Add(splitButton);
            buttons.Add(dropButton);
            detail.Add(buttons);
            right.Add(detail);
            emptyDetail = new Label("Klik op een item");
            emptyDetail.AddToClassList("inv-detail__empty");
            right.Add(emptyDetail);
            message = new Label();
            message.AddToClassList("inv-message");
            right.Add(message);
            columns.Add(right);

            // In het .sweep-root element zetten (anders werken de stijlen niet), vóór het doodscherm.
            // Het scherm komt onder de hotbar zodat de hotbar zichtbaar en bruikbaar blijft.
            VisualElement death = root.Q<VisualElement>("death");
            VisualElement host = death != null ? death.parent : (root.Q<VisualElement>("root") ?? root);
            int index = death != null ? host.IndexOf(death) : host.childCount;
            host.Insert(index, screen);
            host.Insert(index + 1, hotbarWrap);
            layer = host;

            root.RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
            Select(-1);
        }

        // ------------------------------------------------------------------ openen / sluiten

        public void SetOpen(bool open)
        {
            if (IsOpen == open)
            {
                return;
            }

            IsOpen = open;
            screen.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            hotbar.EnableInClassList("inv-hotbar--open", open);
            CancelDrag();
            if (!open)
            {
                Select(-1);
            }

            dirty = true;
        }

        public void Bind(PlayerInventory value, PlayerWeapons weaponsValue)
        {
            if (inventory == value)
            {
                return;
            }

            if (inventory != null)
            {
                inventory.Changed -= MarkDirty;
            }

            inventory = value;
            weapons = weaponsValue;
            if (inventory != null)
            {
                inventory.Changed += MarkDirty;
            }

            dirty = true;
        }

        private void MarkDirty()
        {
            dirty = true;
        }

        public void ShowMessage(string text)
        {
            message.text = text;
            messageUntil = Time.unscaledTime + 2.5f;
        }

        // ------------------------------------------------------------------ per frame

        public void Tick(bool visible)
        {
            hotbar.parent.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            message.style.display = Time.unscaledTime < messageUntil ? DisplayStyle.Flex : DisplayStyle.None;
            if (inventory == null || !inventory.IsSpawned)
            {
                return;
            }

            if (dirty)
            {
                dirty = false;
                Refresh();
            }

            // Magazijn telt live af tijdens schieten.
            int active = inventory.ActiveHotbar;
            ItemStack stack = active >= 0 ? inventory.Get(active) : ItemStack.Empty;
            if (active >= 0 && weapons != null && stack.Definition != null && stack.Definition.IsWeapon)
            {
                slots[active].SetQuantity(weapons.IsReloading ? "..." : weapons.DisplayedMagazine + "/" + stack.Definition.Weapon.MagazineSize);
            }
        }

        private void Refresh()
        {
            int capacity = inventory.BackpackCapacity;
            for (int i = 0; i < slots.Length; i++)
            {
                SlotElement slot = slots[i];
                if (slot == null)
                {
                    continue;
                }

                ItemStack stack = inventory.Get(i);
                bool usable = inventory.IsUsable(i);
                slot.Show(stack, usable, i == selected, i == inventory.ActiveHotbar);
            }

            backpackHint.text = capacity > 0 ? "+" + capacity + " plekken" : "draag een rugzak om dit te gebruiken";

            ItemStack active = inventory.ActiveStack;
            ItemDefinition activeItem = active.Definition;
            activeName.text = activeItem != null ? activeItem.DisplayName.ToUpperInvariant() : "";
            activeName.style.display = activeItem != null && !IsOpen ? DisplayStyle.Flex : DisplayStyle.None;

            if (selected >= 0 && inventory.Get(selected).IsEmpty)
            {
                Select(-1);
            }
            else if (selected >= 0)
            {
                FillDetail(selected);
            }
        }

        // ------------------------------------------------------------------ selectie + detail

        private void Select(int index)
        {
            selected = index;
            bool has = index >= 0 && inventory != null && !inventory.Get(index).IsEmpty;
            detail.style.display = has ? DisplayStyle.Flex : DisplayStyle.None;
            emptyDetail.style.display = has ? DisplayStyle.None : DisplayStyle.Flex;
            if (has)
            {
                FillDetail(index);
                detail.RemoveFromClassList("inv-detail--in");
                detail.schedule.Execute(() => detail.AddToClassList("inv-detail--in")).StartingIn(16);
            }

            dirty = true;
        }

        private void FillDetail(int index)
        {
            ItemStack stack = inventory.Get(index);
            ItemDefinition item = stack.Definition;
            if (item == null)
            {
                return;
            }

            detailIcon.style.backgroundImage = item.Icon != null ? new StyleBackground(item.Icon) : new StyleBackground(StyleKeyword.None);
            detailType.text = CategoryName(item.Category);
            detailName.text = item.DisplayName;
            detailStack.text = item.MaxStack > 1 ? "Stapel " + stack.Amount + " / " + item.MaxStack : "Stapelt niet";
            detailDescription.text = item.Description;

            detailRows.Clear();
            if (item.Weapon != null)
            {
                AddRow("Magazijn", stack.Data + " / " + item.Weapon.MagazineSize);
                AddRow("Munitie", WeaponDefinition.AmmoName(item.Weapon.Ammo) + " (" + inventory.CountAmmo(item.Weapon.Ammo) + ")");
            }

            if (item.HasCondition)
            {
                AddRow("Conditie", stack.Condition + "%");
            }

            if (item.Food > 0f)
            {
                AddRow("Eten", "+" + item.Food + " in " + item.DigestSeconds + " s");
            }

            if (item.Water > 0f)
            {
                AddRow("Drinken", "+" + item.Water + " in " + item.DigestSeconds + " s");
            }

            if (item.StopsBleeds > 0)
            {
                AddRow("Bloeding", "stopt " + item.StopsBleeds);
            }

            if (item.BackpackSlots > 0)
            {
                AddRow("Extra plekken", "+" + item.BackpackSlots);
            }

            splitButton.SetEnabled(stack.Amount > 1);
        }

        private void AddRow(string key, string value)
        {
            VisualElement row = Row("inv-detail__row");
            Label k = new Label(key);
            k.AddToClassList("inv-detail__key");
            Label v = new Label(value);
            v.AddToClassList("inv-detail__value");
            row.Add(k);
            row.Add(v);
            detailRows.Add(row);
        }

        private void DropSelected()
        {
            if (selected >= 0 && inventory != null)
            {
                inventory.RequestDrop(selected, inventory.Get(selected).Amount);
            }
        }

        private static string CategoryName(ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Weapon: return "WAPEN";
                case ItemCategory.Ammo: return "MUNITIE";
                case ItemCategory.Food: return "ETEN";
                case ItemCategory.Drink: return "DRINKEN";
                case ItemCategory.Medical: return "MEDISCH";
                case ItemCategory.Tool: return "GEREEDSCHAP";
                case ItemCategory.Clothing: return "KLEDING";
                default: return "GRONDSTOF";
            }
        }

        // ------------------------------------------------------------------ muis: klikken en slepen

        private SlotElement CreateSlot(int index, string extraClass)
        {
            SlotElement slot = new SlotElement(index);
            if (!string.IsNullOrEmpty(extraClass))
            {
                slot.AddToClassList(extraClass);
            }

            slot.RegisterCallback<PointerDownEvent>(evt => OnSlotDown(slot, evt));
            slots[index] = slot;
            return slot;
        }

        private void OnSlotDown(SlotElement slot, PointerDownEvent evt)
        {
            if (inventory == null || !IsOpen)
            {
                return;
            }

            evt.StopPropagation();
            ItemStack stack = inventory.Get(slot.Index);
            if (evt.button == 1)
            {
                if (!stack.IsEmpty)
                {
                    inventory.RequestSplit(slot.Index);
                }

                return;
            }

            if (evt.button != 0)
            {
                return;
            }

            if (evt.shiftKey && !stack.IsEmpty)
            {
                inventory.RequestQuickMove(slot.Index);
                return;
            }

            Select(stack.IsEmpty ? -1 : slot.Index);
            if (!stack.IsEmpty)
            {
                pressed = slot;
                pressPosition = evt.position;
                pointerId = evt.pointerId;
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (pressed == null || evt.pointerId != pointerId)
            {
                return;
            }

            Vector2 position = evt.position;
            if (ghost == null)
            {
                if ((position - pressPosition).magnitude < DragThreshold)
                {
                    return;
                }

                ItemDefinition item = inventory.Get(pressed.Index).Definition;
                ghost = new VisualElement { pickingMode = PickingMode.Ignore };
                ghost.AddToClassList("inv-ghost");
                if (item != null && item.Icon != null)
                {
                    ghost.style.backgroundImage = new StyleBackground(item.Icon);
                }

                layer.Add(ghost);
                pressed.AddToClassList("inv-slot--dragging");
            }

            Vector2 local = layer.WorldToLocal(position);
            ghost.style.left = local.x - 40f;
            ghost.style.top = local.y - 40f;
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (pressed == null || evt.pointerId != pointerId)
            {
                return;
            }

            SlotElement from = pressed;
            bool dragging = ghost != null;
            CancelDrag();
            if (!dragging)
            {
                return;
            }

            SlotElement target = FindSlot(root.panel.Pick(evt.position));
            ItemStack stack = inventory.Get(from.Index);
            if (target != null)
            {
                if (target.Index != from.Index)
                {
                    inventory.RequestMove(from.Index, target.Index, stack.Amount);
                    Select(target.Index);
                }

                return;
            }

            // Buiten het paneel losgelaten = laten vallen.
            if (!panel.worldBound.Contains(evt.position) && !hotbar.worldBound.Contains(evt.position))
            {
                inventory.RequestDrop(from.Index, stack.Amount);
                Select(-1);
            }
        }

        private void CancelDrag()
        {
            if (ghost != null)
            {
                ghost.RemoveFromHierarchy();
                ghost = null;
            }

            if (pressed != null)
            {
                pressed.RemoveFromClassList("inv-slot--dragging");
            }

            pressed = null;
            pointerId = -1;
        }

        private static SlotElement FindSlot(VisualElement element)
        {
            while (element != null)
            {
                if (element is SlotElement slot)
                {
                    return slot;
                }

                element = element.parent;
            }

            return null;
        }

        // ------------------------------------------------------------------ hulpjes

        private static VisualElement Row(string classes)
        {
            VisualElement element = new VisualElement();
            foreach (string name in classes.Split(' '))
            {
                element.AddToClassList(name);
            }

            element.style.flexDirection = FlexDirection.Row;
            return element;
        }

        private static VisualElement Column(string classes)
        {
            VisualElement element = new VisualElement();
            foreach (string name in classes.Split(' '))
            {
                element.AddToClassList(name);
            }

            return element;
        }

        private static VisualElement SectionLabel(string title, string hint)
        {
            VisualElement row = Row("inv-section");
            Label t = new Label(title);
            t.AddToClassList("inv-section__title");
            Label h = new Label(hint);
            h.AddToClassList("inv-section__hint");
            row.Add(t);
            row.Add(h);
            return row;
        }

        private static VisualElement KeyHint(string key, string text)
        {
            VisualElement row = Row("inv-key");
            Label k = new Label(key);
            k.AddToClassList("key-chip");
            k.AddToClassList("inv-key__chip");
            Label t = new Label(text);
            t.AddToClassList("inv-key__text");
            row.Add(k);
            row.Add(t);
            return row;
        }

        /// <summary>Eén vakje met plaatje, aantal en conditiebalkje.</summary>
        private sealed class SlotElement : VisualElement
        {
            private readonly VisualElement icon;
            private readonly Label quantity;
            private readonly Label number;
            private readonly Label placeholder;
            private readonly VisualElement bar;
            private readonly VisualElement barFill;
            private readonly Label fallback;

            public int Index { get; }

            public SlotElement(int index)
            {
                Index = index;
                AddToClassList("inv-slot");
                icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("inv-slot__icon");
                Add(icon);
                fallback = new Label { pickingMode = PickingMode.Ignore };
                fallback.AddToClassList("inv-slot__fallback");
                Add(fallback);
                placeholder = new Label { pickingMode = PickingMode.Ignore };
                placeholder.AddToClassList("inv-slot__placeholder");
                Add(placeholder);
                number = new Label { pickingMode = PickingMode.Ignore };
                number.AddToClassList("inv-slot__number");
                Add(number);
                quantity = new Label { pickingMode = PickingMode.Ignore };
                quantity.AddToClassList("inv-slot__qty");
                Add(quantity);
                bar = new VisualElement { pickingMode = PickingMode.Ignore };
                bar.AddToClassList("inv-slot__bar");
                barFill = new VisualElement { pickingMode = PickingMode.Ignore };
                barFill.AddToClassList("inv-slot__bar-fill");
                bar.Add(barFill);
                Add(bar);
            }

            public void SetNumber(string text)
            {
                number.text = text;
            }

            public void SetPlaceholder(string text)
            {
                placeholder.text = text.ToUpperInvariant();
            }

            public void SetQuantity(string text)
            {
                quantity.text = text;
            }

            public void Show(ItemStack stack, bool usable, bool isSelected, bool isActive)
            {
                ItemDefinition item = stack.Definition;
                bool has = item != null && !stack.IsEmpty;
                EnableInClassList("inv-slot--filled", has);
                EnableInClassList("inv-slot--locked", !usable);
                EnableInClassList("inv-slot--selected", isSelected);
                EnableInClassList("inv-slot--active", isActive);

                icon.style.backgroundImage = has && item.Icon != null ? new StyleBackground(item.Icon) : new StyleBackground(StyleKeyword.None);
                fallback.text = has && item.Icon == null ? item.DisplayName.ToUpperInvariant() : "";
                placeholder.style.display = has ? DisplayStyle.None : DisplayStyle.Flex;

                if (!has)
                {
                    quantity.text = "";
                    bar.style.display = DisplayStyle.None;
                    tooltip = "";
                    return;
                }

                tooltip = item.DisplayName;
                quantity.text = stack.Amount > 1 ? "x" + (stack.Amount >= 1000 ? (stack.Amount / 1000f).ToString("0.#") + "k" : stack.Amount.ToString()) : "";
                if (item.IsWeapon && !isActive)
                {
                    quantity.text = stack.Data + "/" + item.Weapon.MagazineSize;
                }

                bool showBar = item.HasCondition;
                bar.style.display = showBar ? DisplayStyle.Flex : DisplayStyle.None;
                if (showBar)
                {
                    float value = stack.Condition / 100f;
                    barFill.style.width = Length.Percent(value * 100f);
                    barFill.style.backgroundColor = value > 0.6f ? new Color(0.5f, 0.72f, 0.49f) : value > 0.3f ? new Color(0.85f, 0.64f, 0.25f) : new Color(0.88f, 0.44f, 0.36f);
                }
            }
        }
    }
}
