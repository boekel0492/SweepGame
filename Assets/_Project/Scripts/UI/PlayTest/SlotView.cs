using Sweep.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sweep.UI.PlayTest
{
    public sealed class SlotView
    {
        public readonly VisualElement Root;
        public readonly byte Side;
        public readonly int Index;

        private readonly VisualElement picture;
        private readonly Label quantity;
        private readonly Label fallbackName;
        private readonly VisualElement bar;
        private readonly VisualElement barFill;
        private readonly VisualElement progress;
        private readonly VisualElement ghost;
        private ushort shownId;

        public SlotView(byte side, int index, string key, bool small, bool interactive)
        {
            Side = side;
            Index = index;
            Root = new VisualElement { userData = this, pickingMode = interactive ? PickingMode.Position : PickingMode.Ignore };
            Root.AddToClassList("inv-slot");
            if (small)
            {
                Root.AddToClassList("inv-slot--small");
            }

            ghost = Child("inv-slot__ghost-icon");
            ghost.style.display = DisplayStyle.None;
            picture = Child("inv-slot__pic");
            fallbackName = new Label { pickingMode = PickingMode.Ignore };
            fallbackName.AddToClassList("inv-slot__name");
            Root.Add(fallbackName);

            if (!string.IsNullOrEmpty(key))
            {
                Label keyLabel = new Label(key) { pickingMode = PickingMode.Ignore };
                keyLabel.AddToClassList("inv-slot__key");
                Root.Add(keyLabel);
            }

            bar = Child("inv-slot__bar");
            barFill = new VisualElement { pickingMode = PickingMode.Ignore };
            barFill.AddToClassList("inv-slot__bar-fill");
            bar.Add(barFill);

            quantity = new Label { pickingMode = PickingMode.Ignore };
            quantity.AddToClassList("inv-slot__qty");
            Root.Add(quantity);

            progress = Child("inv-slot__progress");
            progress.style.width = 0f;
        }

        private VisualElement Child(string className)
        {
            VisualElement child = new VisualElement { pickingMode = PickingMode.Ignore };
            child.AddToClassList(className);
            Root.Add(child);
            return child;
        }

        public void SetGhost(System.Action<MeshGenerationContext> draw)
        {
            ghost.generateVisualContent += draw;
            ghost.style.display = DisplayStyle.Flex;
        }

        public void Set(ItemStack stack, bool selected, bool locked, bool active, float useProgress)
        {
            Root.EnableInClassList("inv-slot--selected", selected);
            Root.EnableInClassList("inv-slot--locked", locked);
            Root.EnableInClassList("inv-slot--active", active);

            ItemDefinition definition = stack.Definition;
            ghost.visible = definition == null;
            if (definition == null)
            {
                if (shownId != 0)
                {
                    picture.style.backgroundImage = StyleKeyword.None;
                    shownId = 0;
                }

                fallbackName.text = "";
                quantity.text = "";
                bar.style.display = DisplayStyle.None;
                progress.style.width = 0f;
                return;
            }

            if (shownId != stack.Id)
            {
                shownId = stack.Id;
                picture.style.backgroundImage = definition.Picture != null ? new StyleBackground(definition.Picture) : StyleKeyword.None;
                fallbackName.text = definition.Picture != null ? "" : Sweep.Core.Loc.T(definition.DisplayName);
            }

            if (definition.IsWeapon)
            {
                quantity.text = WeaponLoad.Rounds(stack.Data).ToString();
            }
            else if (definition.IsMagazine)
            {
                quantity.text = stack.Data + "/" + definition.MagazineCapacity;
            }
            else
            {
                quantity.text = stack.Amount > 1 ? "x" + stack.Amount : "";
            }

            float fraction = -1f;
            Color color = new Color(0.5f, 0.77f, 0.54f);
            if (definition.Spoils)
            {
                fraction = stack.Fresh / (float)ItemStack.FullFresh;
                color = Color.Lerp(new Color(0.55f, 0.45f, 0.25f), new Color(0.5f, 0.77f, 0.54f), fraction);
            }
            else if (definition.IsMagazine)
            {
                fraction = stack.Data / (float)definition.MagazineCapacity;
                color = new Color(0.93f, 0.92f, 0.9f);
            }
            else if (definition.IsWeapon)
            {
                // Staat van het wapen (slijt per schot).
                fraction = stack.Fresh / (float)ItemStack.FullFresh;
                color = Color.Lerp(new Color(0.8f, 0.36f, 0.3f), new Color(0.5f, 0.77f, 0.54f), fraction);
            }
            else if (definition.HasDurability)
            {
                fraction = definition.Condition(stack);
                color = Color.Lerp(new Color(0.8f, 0.36f, 0.3f), new Color(0.5f, 0.77f, 0.54f), fraction);
            }
            else if (definition.Uses > 1)
            {
                fraction = stack.Data / (float)definition.Uses;
                color = new Color(0.44f, 0.66f, 0.86f);
            }

            bar.style.display = fraction >= 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (fraction >= 0f)
            {
                barFill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
                barFill.style.backgroundColor = color;
            }

            progress.style.width = Length.Percent(Mathf.Clamp01(useProgress) * 100f);
        }
    }
}
