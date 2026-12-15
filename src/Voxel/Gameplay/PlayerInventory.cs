using System;

namespace PrimalFrontier.Voxel.Gameplay;

/// <summary>One stack of a block item. Items are identified by their item block id (0 = empty).</summary>
public struct ItemStack
{
    public ushort Block;
    public int Count;

    public ItemStack(ushort block, int count)
    {
        Block = block;
        Count = count;
    }

    public readonly bool IsEmpty => Block == 0 || Count <= 0;
    public static readonly ItemStack Empty = default;
}

/// <summary>
/// Hotbar inventory. In Phase 2 only block items exist; Phase 3 replaces <see cref="ItemStack.Block"/>
/// with a full item registry. When <see cref="Infinite"/> is set (Creative) counts never decrease.
/// </summary>
public sealed class PlayerInventory
{
    public const int HotbarSize = 10;
    public const int MaxStack = 64;

    private readonly ItemStack[] _slots = new ItemStack[HotbarSize];
    private int _selected;

    public bool Infinite { get; set; }

    /// <summary>Raised whenever a slot or the selection changes.</summary>
    public event Action Changed;

    public int Selected
    {
        get => _selected;
        set
        {
            int v = ((value % HotbarSize) + HotbarSize) % HotbarSize;
            if (v == _selected) return;
            _selected = v;
            Changed?.Invoke();
        }
    }

    public ItemStack this[int slot] => _slots[slot];
    public ItemStack SelectedStack => _slots[_selected];

    public void SetSlot(int slot, ItemStack stack)
    {
        _slots[slot] = stack.IsEmpty ? ItemStack.Empty : new ItemStack(stack.Block, Math.Min(stack.Count, MaxStack));
        Changed?.Invoke();
    }

    public void Clear()
    {
        Array.Clear(_slots);
        Changed?.Invoke();
    }

    /// <summary>Adds items, filling existing stacks first, then empty slots. Returns how many did not fit.</summary>
    public int Add(ushort block, int count)
    {
        if (block == 0 || count <= 0) return 0;
        int left = count;
        for (int i = 0; i < HotbarSize && left > 0; i++)
        {
            if (_slots[i].Block != block || _slots[i].Count >= MaxStack || _slots[i].IsEmpty) continue;
            int add = Math.Min(left, MaxStack - _slots[i].Count);
            _slots[i].Count += add;
            left -= add;
        }
        for (int i = 0; i < HotbarSize && left > 0; i++)
        {
            if (!_slots[i].IsEmpty) continue;
            int add = Math.Min(left, MaxStack);
            _slots[i] = new ItemStack(block, add);
            left -= add;
        }
        if (left != count) Changed?.Invoke();
        return left;
    }

    /// <summary>Removes one item from the selected slot (no-op in infinite mode). Returns false if the slot is empty.</summary>
    public bool ConsumeSelected()
    {
        ref var s = ref _slots[_selected];
        if (s.IsEmpty) return false;
        if (Infinite) return true;
        s.Count--;
        if (s.Count <= 0) s = ItemStack.Empty;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Creative pick-block: selects an existing stack of the block or puts one in the selected slot.</summary>
    public void Pick(ushort block)
    {
        if (block == 0) return;
        for (int i = 0; i < HotbarSize; i++)
        {
            if (_slots[i].Block == block && !_slots[i].IsEmpty)
            {
                _selected = i;
                Changed?.Invoke();
                return;
            }
        }
        if (!_slots[_selected].IsEmpty)
        {
            for (int i = 0; i < HotbarSize; i++)
            {
                if (_slots[i].IsEmpty)
                {
                    _selected = i;
                    break;
                }
            }
        }
        _slots[_selected] = new ItemStack(block, MaxStack);
        Changed?.Invoke();
    }
}
