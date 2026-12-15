using System;
using System.Collections.Generic;
using PrimalFrontier.Voxel.Gameplay;

namespace PrimalFrontier.Voxel.Items;

/// <summary>
/// Recipe book logic: which recipes fit a crafting grid, whether the player has the ingredients, and
/// laying a recipe out in the grid from the inventory (click a recipe instead of placing items by hand).
/// </summary>
public static class RecipeBook
{
    public static bool Fits(Recipe r, int width, int height) =>
        r.Shaped ? r.Width <= width && r.Height <= height : r.Cells.Length <= width * height;

    /// <summary>Recipes that can be made in a width x height grid, in file order.</summary>
    public static List<Recipe> Available(RecipeRegistry recipes, int width, int height)
    {
        var list = new List<Recipe>();
        foreach (var r in recipes.Recipes) if (Fits(r, width, height)) list.Add(r);
        return list;
    }

    /// <summary>The (cell index, ingredient) pairs of the recipe laid out from the grid's top-left corner.</summary>
    public static List<(int Cell, Ingredient Ingredient)> Layout(Recipe r, int gridWidth)
    {
        var cells = new List<(int, Ingredient)>();
        if (r.Shaped)
        {
            for (int y = 0; y < r.Height; y++)
            for (int x = 0; x < r.Width; x++)
            {
                var ing = r.Cells[x + y * r.Width];
                if (!ing.IsEmpty) cells.Add((x + y * gridWidth, ing));
            }
        }
        else
        {
            for (int i = 0; i < r.Cells.Length; i++) cells.Add((i, r.Cells[i]));
        }
        return cells;
    }

    /// <summary>
    /// Finds one inventory slot per ingredient without taking anything. Returns null if the player
    /// lacks an ingredient. Worn (damaged) items are never used as ingredients.
    /// </summary>
    private static int[] PlanTake(List<(int Cell, Ingredient Ingredient)> layout, PlayerInventory inv, ItemRegistry items)
    {
        var remaining = new int[PlayerInventory.Size];
        for (int i = 0; i < remaining.Length; i++) remaining[i] = inv[i].Damage == 0 ? inv[i].Count : 0;
        var plan = new int[layout.Count];
        for (int k = 0; k < layout.Count; k++)
        {
            int found = -1;
            for (int i = 0; i < PlayerInventory.Size && found < 0; i++)
                if (remaining[i] > 0 && layout[k].Ingredient.Matches(inv[i], items)) found = i;
            if (found < 0) return null;
            remaining[found]--;
            plan[k] = found;
        }
        return plan;
    }

    /// <summary>True if the inventory holds every ingredient of the recipe (ignoring what is in the grid).</summary>
    public static bool HasIngredients(Recipe r, PlayerInventory inv, ItemRegistry items) =>
        PlanTake(Layout(r, 3), inv, items) != null;

    /// <summary>
    /// Lays the recipe out in the grid using items from the inventory. If the grid already shows this
    /// recipe, adds one more layer instead (with <paramref name="all"/>: as many layers as possible).
    /// Otherwise the grid is emptied into the inventory first. Returns false (changing nothing) if the
    /// ingredients are missing or the grid cannot be emptied.
    /// </summary>
    public static bool Fill(Recipe r, CraftingGrid grid, PlayerInventory inv, ItemRegistry items, bool all = false)
    {
        if (!Fits(r, grid.Width, grid.Height)) return false;
        grid.Refresh();
        var layout = Layout(r, grid.Width);
        if (grid.Current != r)
        {
            var plan = PlanTake(layout, inv, items);
            if (plan == null) return false;
            // Empty the grid; if something does not fit back, put everything back as it was.
            var before = (ItemStack[])grid.Cells.Clone();
            for (int i = 0; i < grid.Cells.Length; i++)
            {
                if (grid.Cells[i].IsEmpty) continue;
                var left = inv.Add(grid.Cells[i]);
                grid.Cells[i] = ItemStack.Empty;
                if (!left.IsEmpty)
                {
                    // Undo: take back what was added and restore the grid.
                    for (int j = 0; j <= i; j++)
                    {
                        int added = before[j].Count - (j == i ? left.Count : 0);
                        if (added > 0) RemoveItems(inv, before[j].WithCount(added));
                    }
                    Array.Copy(before, grid.Cells, before.Length);
                    grid.Refresh();
                    return false;
                }
            }
            // Emptying the grid may have changed slot contents: plan again.
            plan = PlanTake(layout, inv, items);
            if (plan == null) return false;
            for (int k = 0; k < layout.Count; k++)
                grid.Cells[layout[k].Cell] = inv.TakeFromSlot(plan[k], 1);
            grid.Refresh();
            if (!all) return true;
        }
        // Top up: one more of the same item in every occupied cell.
        bool any = false;
        for (int guard = 0; guard < 64; guard++)
        {
            if (!TopUp(grid, inv, items)) break;
            any = true;
            if (!all) break;
        }
        grid.Refresh();
        return any || all;
    }

    private static bool TopUp(CraftingGrid grid, PlayerInventory inv, ItemRegistry items)
    {
        var needed = new Dictionary<ushort, int>();
        for (int i = 0; i < grid.Cells.Length; i++)
        {
            var c = grid.Cells[i];
            if (c.IsEmpty) continue;
            if (c.Count >= items[c.Item].MaxStack) return false;
            needed[c.Item] = needed.GetValueOrDefault(c.Item) + 1;
        }
        if (needed.Count == 0) return false;
        foreach (var (item, n) in needed)
            if (CountUndamaged(inv, item) < n) return false;
        for (int i = 0; i < grid.Cells.Length; i++)
        {
            if (grid.Cells[i].IsEmpty) continue;
            RemoveItems(inv, new ItemStack(grid.Cells[i].Item, 1));
            grid.Cells[i] = grid.Cells[i].WithCount(grid.Cells[i].Count + 1);
        }
        return true;
    }

    private static int CountUndamaged(PlayerInventory inv, ushort item)
    {
        int n = 0;
        for (int i = 0; i < PlayerInventory.Size; i++)
            if (inv[i].Item == item && inv[i].Damage == 0) n += inv[i].Count;
        return n;
    }

    /// <summary>Removes items (main inventory first, so the hotbar is kept). Returns how many were removed.</summary>
    public static int RemoveItems(PlayerInventory inv, ItemStack stack)
    {
        int left = stack.Count;
        for (int pass = 0; pass < 2 && left > 0; pass++)
        {
            int from = pass == 0 ? PlayerInventory.HotbarSize : 0, to = pass == 0 ? PlayerInventory.Size : PlayerInventory.HotbarSize;
            for (int i = to - 1; i >= from && left > 0; i--)
            {
                if (inv[i].Item != stack.Item || inv[i].IsEmpty || inv[i].Damage != stack.Damage) continue;
                left -= inv.TakeFromSlot(i, left).Count;
            }
        }
        return stack.Count - left;
    }
}
