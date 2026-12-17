using UnityEngine;

namespace Sweep.Items
{
    public static class ItemSpoilage
    {
        public const float Interval = 10f;

        public static void Tick(IItemSlots slots, float seconds)
        {
            for (int i = 0; i < slots.SlotCount; i++)
            {
                ItemStack stack = slots.GetSlot(i);
                if (stack.IsEmpty || stack.Fresh == 0)
                {
                    continue;
                }

                ItemStack aged = Age(stack, seconds);
                if (aged.Fresh != stack.Fresh)
                {
                    slots.SetSlot(i, aged);
                }
            }
        }

        public static ItemStack Age(ItemStack stack, float seconds)
        {
            ItemDefinition definition = stack.Definition;
            if (definition == null || !definition.Spoils || stack.Fresh == 0)
            {
                return stack;
            }

            float loss = ItemStack.FullFresh * seconds / Mathf.Max(1f, definition.FreshMinutes * 60f);
            stack.Fresh = (ushort)Mathf.Max(0, Mathf.RoundToInt(stack.Fresh - loss));
            return stack;
        }
    }
}
