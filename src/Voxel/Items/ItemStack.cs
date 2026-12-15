using System;

namespace PrimalFrontier.Voxel.Items;

/// <summary>A stack of one item type. <see cref="Damage"/> counts uses taken from a tool's durability.</summary>
public struct ItemStack : IEquatable<ItemStack>
{
    public ushort Item;
    public int Count;
    public int Damage;

    public ItemStack(ushort item, int count, int damage = 0)
    {
        Item = item;
        Count = count;
        Damage = damage;
    }

    public readonly bool IsEmpty => Item == 0 || Count <= 0;
    public static readonly ItemStack Empty = default;

    /// <summary>Stacks merge only when the item matches and neither carries wear.</summary>
    public readonly bool CanMergeWith(in ItemStack other) => !IsEmpty && !other.IsEmpty && Item == other.Item && Damage == 0 && other.Damage == 0;

    public readonly ItemStack WithCount(int count) => count <= 0 ? Empty : new ItemStack(Item, count, Damage);

    public readonly bool Equals(ItemStack o) => (IsEmpty && o.IsEmpty) || (Item == o.Item && Count == o.Count && Damage == o.Damage);
    public override readonly bool Equals(object obj) => obj is ItemStack s && Equals(s);
    public override readonly int GetHashCode() => IsEmpty ? 0 : HashCode.Combine(Item, Count, Damage);
    public override readonly string ToString() => IsEmpty ? "empty" : $"{Item}x{Count}{(Damage > 0 ? $" (damage {Damage})" : "")}";
}

/// <summary>Click behaviour shared by every slot in the UI (inventory, crafting grid, later chests).</summary>
public static class SlotOps
{
    /// <summary>
    /// Left click: pick up / put down / merge / swap. Right click: pick up half, or put down one.
    /// </summary>
    public static void Click(ref ItemStack slot, ref ItemStack cursor, bool rightButton, ItemRegistry items)
    {
        if (slot.IsEmpty) slot = ItemStack.Empty;
        if (cursor.IsEmpty) cursor = ItemStack.Empty;
        if (!rightButton)
        {
            if (cursor.IsEmpty)
            {
                cursor = slot;
                slot = ItemStack.Empty;
            }
            else if (slot.IsEmpty)
            {
                int put = Math.Min(cursor.Count, items[cursor.Item].MaxStack);
                slot = cursor.WithCount(put);
                cursor = cursor.WithCount(cursor.Count - put);
            }
            else if (slot.CanMergeWith(cursor))
            {
                int room = items[slot.Item].MaxStack - slot.Count;
                int move = Math.Min(room, cursor.Count);
                slot.Count += move;
                cursor = cursor.WithCount(cursor.Count - move);
            }
            else (slot, cursor) = (cursor, slot);
            return;
        }

        if (cursor.IsEmpty)
        {
            if (slot.IsEmpty) return;
            int take = (slot.Count + 1) / 2;
            cursor = slot.WithCount(take);
            slot = slot.WithCount(slot.Count - take);
        }
        else if (slot.IsEmpty)
        {
            slot = cursor.WithCount(1);
            cursor = cursor.WithCount(cursor.Count - 1);
        }
        else if (slot.CanMergeWith(cursor))
        {
            if (slot.Count >= items[slot.Item].MaxStack) return;
            slot.Count++;
            cursor = cursor.WithCount(cursor.Count - 1);
        }
        else (slot, cursor) = (cursor, slot);
    }

    /// <summary>
    /// A slot that only accepts some items (armour slots, furnace fuel). Taking out always works;
    /// putting in or swapping is refused when the carried stack is not accepted.
    /// </summary>
    public static void ClickFiltered(ref ItemStack slot, ref ItemStack cursor, bool rightButton, ItemRegistry items, Func<ItemStack, bool> accepts)
    {
        if (!cursor.IsEmpty && !accepts(cursor)) return;
        Click(ref slot, ref cursor, rightButton, items);
    }

    /// <summary>
    /// An output slot (furnace result): items can only be taken. The whole stack is picked up, or
    /// merged into a matching carried stack as far as it fits. Right click takes half.
    /// </summary>
    public static void ClickTakeOnly(ref ItemStack slot, ref ItemStack cursor, bool rightButton, ItemRegistry items)
    {
        if (slot.IsEmpty) return;
        int want = rightButton ? (slot.Count + 1) / 2 : slot.Count;
        if (cursor.IsEmpty)
        {
            cursor = slot.WithCount(want);
            slot = slot.WithCount(slot.Count - want);
            return;
        }
        if (!cursor.CanMergeWith(slot)) return;
        int move = Math.Min(want, items[cursor.Item].MaxStack - cursor.Count);
        if (move <= 0) return;
        cursor = cursor.WithCount(cursor.Count + move);
        slot = slot.WithCount(slot.Count - move);
    }
}
