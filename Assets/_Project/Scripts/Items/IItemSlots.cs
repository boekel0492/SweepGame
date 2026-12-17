namespace Sweep.Items
{
    public interface IItemSlots
    {
        int SlotCount { get; }
        ItemStack GetSlot(int slot);
        void SetSlot(int slot, ItemStack stack);
        bool Accepts(int slot, ItemStack stack);
    }

    public static class ItemTransfer
    {
        public static bool Move(IItemSlots from, int fromSlot, IItemSlots to, int toSlot, int amount)
        {
            if (from == null || to == null || fromSlot < 0 || fromSlot >= from.SlotCount || toSlot < 0 || toSlot >= to.SlotCount)
            {
                return false;
            }

            if (from == to && fromSlot == toSlot)
            {
                return false;
            }

            ItemStack source = from.GetSlot(fromSlot);
            if (source.IsEmpty)
            {
                return false;
            }

            int moving = amount <= 0 ? source.Amount : System.Math.Min(amount, source.Amount);
            ItemStack target = to.GetSlot(toSlot);
            ItemDefinition definition = source.Definition;
            if (definition == null)
            {
                return false;
            }

            if (target.IsEmpty)
            {
                ItemStack moved = source.WithAmount(moving);
                if (!to.Accepts(toSlot, moved) || !from.Accepts(fromSlot, source.WithAmount(source.Amount - moving)))
                {
                    return false;
                }

                to.SetSlot(toSlot, moved);
                from.SetSlot(fromSlot, source.WithAmount(source.Amount - moving));
                return true;
            }

            if (target.Id == source.Id && definition.MaxStack > 1)
            {
                int space = definition.MaxStack - target.Amount;
                int added = System.Math.Min(space, moving);
                if (added <= 0)
                {
                    return false;
                }

                ItemStack merged = target.WithAmount(target.Amount + added);
                merged.Fresh = (ushort)((target.Fresh * target.Amount + source.Fresh * added) / (target.Amount + added));
                to.SetSlot(toSlot, merged);
                from.SetSlot(fromSlot, source.WithAmount(source.Amount - added));
                return true;
            }

            if (moving != source.Amount || !to.Accepts(toSlot, source) || !from.Accepts(fromSlot, target))
            {
                return false;
            }

            to.SetSlot(toSlot, source);
            from.SetSlot(fromSlot, target);
            return true;
        }

        public static int Add(IItemSlots slots, ItemStack stack, int first, int count)
        {
            ItemDefinition definition = stack.Definition;
            if (definition == null || stack.IsEmpty)
            {
                return 0;
            }

            int remaining = stack.Amount;
            int end = System.Math.Min(slots.SlotCount, first + count);
            if (definition.MaxStack > 1)
            {
                for (int i = first; i < end && remaining > 0; i++)
                {
                    ItemStack current = slots.GetSlot(i);
                    if (current.Id != stack.Id || current.Amount >= definition.MaxStack)
                    {
                        continue;
                    }

                    int added = System.Math.Min(definition.MaxStack - current.Amount, remaining);
                    ItemStack merged = current.WithAmount(current.Amount + added);
                    merged.Fresh = (ushort)((current.Fresh * current.Amount + stack.Fresh * added) / (current.Amount + added));
                    slots.SetSlot(i, merged);
                    remaining -= added;
                }
            }

            for (int i = first; i < end && remaining > 0; i++)
            {
                if (!slots.GetSlot(i).IsEmpty)
                {
                    continue;
                }

                ItemStack placed = stack.WithAmount(System.Math.Min(remaining, System.Math.Max(1, definition.MaxStack)));
                if (!slots.Accepts(i, placed))
                {
                    continue;
                }

                slots.SetSlot(i, placed);
                remaining -= placed.Amount;
            }

            return remaining;
        }
    }
}
