using System.Collections.Generic;
using PrimalFrontier.Voxel.Gameplay;

namespace PrimalFrontier.Voxel.Items;

/// <summary>A saved stack: item by name (ids are not stable between versions).</summary>
public sealed class SavedStack
{
    public int Slot { get; set; }
    public string Item { get; set; } = "";
    public int Count { get; set; }
    public int Damage { get; set; }
}

public static class InventoryPersistence
{
    public static List<SavedStack> Save(PlayerInventory inv)
    {
        var list = new List<SavedStack>();
        for (int i = 0; i < PlayerInventory.SavedSlotCount; i++)
        {
            var s = inv.GetSaved(i);
            if (s.IsEmpty) continue;
            list.Add(new SavedStack { Slot = i, Item = inv.Items[s.Item].Name, Count = s.Count, Damage = s.Damage });
        }
        return list;
    }

    /// <summary>Restores saved stacks. Items that no longer exist are skipped and reported in <paramref name="missing"/>.</summary>
    public static int Load(PlayerInventory inv, IEnumerable<SavedStack> saved, List<string> missing = null)
    {
        int loaded = 0;
        foreach (var s in saved)
        {
            if (s == null || s.Slot < 0 || s.Slot >= PlayerInventory.SavedSlotCount || s.Count <= 0) continue;
            if (!inv.Items.TryGet(s.Item, out var def))
            {
                missing?.Add(s.Item);
                continue;
            }
            int damage = def.HasDurability ? System.Math.Clamp(s.Damage, 0, def.Durability - 1) : 0;
            var stack = new ItemStack(def.Id, System.Math.Min(s.Count, def.MaxStack), damage);
            if (s.Slot >= PlayerInventory.Size && !inv.CanWear(s.Slot - PlayerInventory.Size, stack)) continue;
            inv.SetSaved(s.Slot, stack);
            loaded++;
        }
        return loaded;
    }
}

/// <summary>Saved stacks for containers (furnace slots) and their helpers.</summary>
public static class StackPersistence
{
    public static List<SavedStack> Save(ItemStack[] slots, ItemRegistry items)
    {
        var list = new List<SavedStack>();
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].IsEmpty) continue;
            list.Add(new SavedStack { Slot = i, Item = items[slots[i].Item].Name, Count = slots[i].Count, Damage = slots[i].Damage });
        }
        return list;
    }

    public static void Load(ItemStack[] slots, IEnumerable<SavedStack> saved, ItemRegistry items, List<string> missing = null)
    {
        if (saved == null) return;
        foreach (var s in saved)
        {
            if (s == null || s.Slot < 0 || s.Slot >= slots.Length || s.Count <= 0) continue;
            if (!items.TryGet(s.Item, out var def))
            {
                missing?.Add(s.Item);
                continue;
            }
            int damage = def.HasDurability ? System.Math.Clamp(s.Damage, 0, def.Durability - 1) : 0;
            slots[s.Slot] = new ItemStack(def.Id, System.Math.Min(s.Count, def.MaxStack), damage);
        }
    }
}
