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
        for (int i = 0; i < PlayerInventory.Size; i++)
        {
            var s = inv[i];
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
            if (s == null || s.Slot < 0 || s.Slot >= PlayerInventory.Size || s.Count <= 0) continue;
            if (!inv.Items.TryGet(s.Item, out var def))
            {
                missing?.Add(s.Item);
                continue;
            }
            int damage = def.HasDurability ? System.Math.Clamp(s.Damage, 0, def.Durability - 1) : 0;
            inv.SetSlot(s.Slot, new ItemStack(def.Id, s.Count, damage));
            loaded++;
        }
        return loaded;
    }
}
