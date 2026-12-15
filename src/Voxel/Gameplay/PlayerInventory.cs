using System;
using PrimalFrontier.Voxel.Items;

namespace PrimalFrontier.Voxel.Gameplay;

/// <summary>
/// The player's 40 slots: 0–9 are the hotbar, 10–39 the main inventory (three rows of ten), plus four
/// armour slots (head, body, legs, feet) addressed as <see cref="Size"/> + 0..3 in saves.
/// In <see cref="Infinite"/> mode (Creative) placing never consumes items and tools never wear.
/// </summary>
public sealed class PlayerInventory
{
    public const int HotbarSize = 10;
    public const int MainRows = 3;
    public const int Size = HotbarSize * (1 + MainRows);

    public const int ArmorSlots = 4;

    private readonly ItemStack[] _slots = new ItemStack[Size];
    private readonly ItemStack[] _armor = new ItemStack[ArmorSlots];
    private readonly ItemRegistry _items;
    private int _selected;

    public PlayerInventory(ItemRegistry items) => _items = items;

    public ItemRegistry Items => _items;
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
    public ItemDefinition SelectedItem => _slots[_selected].IsEmpty ? null : _items[_slots[_selected].Item];

    /// <summary>Direct access for UI click operations; call <see cref="NotifyChanged"/> afterwards.</summary>
    public ref ItemStack Slot(int slot) => ref _slots[slot];

    public void NotifyChanged() => Changed?.Invoke();

    // ------------------------------------------------------------------ armour

    /// <summary>The armour slot for an equipment slot (Head = 0 … Feet = 3).</summary>
    public static int ArmorIndex(EquipSlot slot) => (int)slot - 1;

    public ItemStack Armor(int index) => _armor[index];

    /// <summary>Direct access for UI clicks; use <see cref="CanWear"/> as the filter.</summary>
    public ref ItemStack ArmorSlot(int index) => ref _armor[index];

    /// <summary>True if the stack is armour for this armour slot index.</summary>
    public bool CanWear(int armorIndex, in ItemStack stack) =>
        !stack.IsEmpty && _items[stack.Item].IsArmor && ArmorIndex(_items[stack.Item].ArmorSlot) == armorIndex;

    /// <summary>Total defense of the worn armour.</summary>
    public float TotalDefense
    {
        get
        {
            float d = 0;
            foreach (var a in _armor) if (!a.IsEmpty) d += _items[a.Item].Defense;
            return d;
        }
    }

    /// <summary>Shift-click on an armour item: wears it in its slot if that slot is free. Returns true if equipped.</summary>
    public bool TryEquip(int slot)
    {
        var stack = _slots[slot];
        if (stack.IsEmpty || !_items[stack.Item].IsArmor) return false;
        int a = ArmorIndex(_items[stack.Item].ArmorSlot);
        if (!_armor[a].IsEmpty) return false;
        _armor[a] = stack;
        _slots[slot] = ItemStack.Empty;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Shift-click on a worn piece: moves it back into the inventory if there is room.</summary>
    public bool Unequip(int armorIndex)
    {
        var stack = _armor[armorIndex];
        if (stack.IsEmpty) return false;
        var left = AddRange(stack, 0, Size);
        _armor[armorIndex] = left;
        Changed?.Invoke();
        return left.IsEmpty;
    }

    /// <summary>Sets a slot by save index (0..39 storage, 40..43 armour).</summary>
    public void SetSaved(int index, ItemStack stack)
    {
        if (index >= Size) _armor[index - Size] = stack;
        else _slots[index] = stack;
        Changed?.Invoke();
    }

    /// <summary>Any slot by save index (0..39 storage, 40..43 armour).</summary>
    public ItemStack GetSaved(int index) => index >= Size ? _armor[index - Size] : _slots[index];

    public const int SavedSlotCount = Size + ArmorSlots;

    public void SetSlot(int slot, ItemStack stack)
    {
        if (stack.IsEmpty) _slots[slot] = ItemStack.Empty;
        else _slots[slot] = stack.WithCount(Math.Min(stack.Count, _items[stack.Item].MaxStack));
        Changed?.Invoke();
    }

    public void Clear()
    {
        Array.Clear(_slots);
        Array.Clear(_armor);
        Changed?.Invoke();
    }

    public int CountOf(ushort item)
    {
        int n = 0;
        foreach (var s in _slots) if (!s.IsEmpty && s.Item == item) n += s.Count;
        return n;
    }

    /// <summary>Adds items: tops up matching stacks (hotbar first), then fills empty slots (hotbar first). Returns what did not fit.</summary>
    public ItemStack Add(ItemStack stack) => AddRange(stack, 0, Size);

    public int Add(ushort item, int count) => Add(new ItemStack(item, count)).Count;

    private ItemStack AddRange(ItemStack stack, int from, int to)
    {
        if (stack.IsEmpty) return ItemStack.Empty;
        int max = _items[stack.Item].MaxStack;
        int left = stack.Count;
        for (int i = from; i < to && left > 0; i++)
        {
            ref var s = ref _slots[i];
            if (!s.CanMergeWith(stack) || s.Count >= max) continue;
            int add = Math.Min(left, max - s.Count);
            s.Count += add;
            left -= add;
        }
        for (int i = from; i < to && left > 0; i++)
        {
            if (!_slots[i].IsEmpty) continue;
            int add = Math.Min(left, max);
            _slots[i] = stack.WithCount(add);
            left -= add;
        }
        if (left != stack.Count) Changed?.Invoke();
        return stack.WithCount(left);
    }

    /// <summary>True if at least one item of the stack would fit.</summary>
    public bool HasRoomFor(in ItemStack stack)
    {
        if (stack.IsEmpty) return false;
        int max = _items[stack.Item].MaxStack;
        foreach (var s in _slots)
            if (s.IsEmpty || (s.CanMergeWith(stack) && s.Count < max)) return true;
        return false;
    }

    /// <summary>Removes up to <paramref name="count"/> items from a slot and returns them.</summary>
    public ItemStack TakeFromSlot(int slot, int count)
    {
        ref var s = ref _slots[slot];
        if (s.IsEmpty || count <= 0) return ItemStack.Empty;
        int take = Math.Min(count, s.Count);
        var taken = s.WithCount(take);
        s = s.WithCount(s.Count - take);
        Changed?.Invoke();
        return taken;
    }

    /// <summary>Removes one item from the selected slot (no-op in infinite mode). Returns false if the slot is empty.</summary>
    public bool ConsumeSelected()
    {
        if (_slots[_selected].IsEmpty) return false;
        if (Infinite) return true;
        TakeFromSlot(_selected, 1);
        return true;
    }

    /// <summary>Wears the selected tool by <paramref name="uses"/>. Returns true if it broke (and was removed).</summary>
    public bool DamageSelected(int uses = 1)
    {
        ref var s = ref _slots[_selected];
        if (s.IsEmpty || Infinite) return false;
        var def = _items[s.Item];
        if (!def.HasDurability) return false;
        s.Damage += uses;
        bool broke = s.Damage >= def.Durability;
        if (broke) s = ItemStack.Empty;
        Changed?.Invoke();
        return broke;
    }

    /// <summary>Shift-click: moves a stack between the hotbar and the main inventory. Returns true if anything moved.</summary>
    public bool QuickMove(int slot)
    {
        var stack = _slots[slot];
        if (stack.IsEmpty) return false;
        _slots[slot] = ItemStack.Empty;
        var left = slot < HotbarSize ? AddRange(stack, HotbarSize, Size) : AddRange(stack, 0, HotbarSize);
        _slots[slot] = left;
        Changed?.Invoke();
        return left.Count != stack.Count;
    }

    /// <summary>Swaps any slot with a hotbar slot (number keys over a hovered slot).</summary>
    public void SwapWithHotbar(int slot, int hotbarIndex)
    {
        if (slot == hotbarIndex) return;
        (_slots[slot], _slots[hotbarIndex]) = (_slots[hotbarIndex], _slots[slot]);
        Changed?.Invoke();
    }

    /// <summary>Creative pick-block: selects an existing stack of the item or puts a full stack in the hotbar.</summary>
    public void Pick(ushort item)
    {
        if (item == 0) return;
        for (int i = 0; i < HotbarSize; i++)
        {
            if (_slots[i].Item == item && !_slots[i].IsEmpty)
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
        _slots[_selected] = new ItemStack(item, _items[item].MaxStack);
        Changed?.Invoke();
    }

    /// <summary>Survival pick-block: selects a hotbar slot holding the item, if any.</summary>
    public bool SelectIfInHotbar(ushort item)
    {
        for (int i = 0; i < HotbarSize; i++)
        {
            if (_slots[i].Item != item || _slots[i].IsEmpty) continue;
            Selected = i;
            return true;
        }
        return false;
    }
}
