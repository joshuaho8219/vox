using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PrimalFrontier.Voxel.Items;

/// <summary>An ingredient: a specific item, or any item with a tag ("#planks").</summary>
public readonly struct Ingredient
{
    public readonly ushort Item;
    public readonly string Tag;

    public Ingredient(ushort item, string tag)
    {
        Item = item;
        Tag = tag;
    }

    public bool IsEmpty => Item == 0 && Tag == null;

    /// <summary>Parses "item_name" or "#tag".</summary>
    public static Ingredient Parse(string text, ItemRegistry items, string context)
    {
        if (text.StartsWith('#')) return new Ingredient(0, text[1..]);
        if (!items.TryGet(text, out var item)) throw new InvalidOperationException($"{context}: unknown item '{text}'");
        return new Ingredient(item.Id, null);
    }

    /// <summary>Items matching this ingredient (for recipe book display).</summary>
    public IEnumerable<ushort> Candidates(ItemRegistry items)
    {
        if (Tag == null)
        {
            if (Item != 0) yield return Item;
            yield break;
        }
        foreach (var def in items.Items)
            if (def.Id != 0 && def.HasTag(Tag)) yield return def.Id;
    }

    public bool Matches(in ItemStack stack, ItemRegistry items)
    {
        if (IsEmpty) return stack.IsEmpty;
        if (stack.IsEmpty) return false;
        return Tag != null ? items[stack.Item].HasTag(Tag) : stack.Item == Item;
    }
}

public sealed class Recipe
{
    public string Id { get; internal set; } = "";
    public bool Shaped { get; internal set; }
    public bool Mirror { get; internal set; }
    public int Width { get; internal set; }
    public int Height { get; internal set; }
    /// <summary>Shaped: Width*Height cells, row-major. Shapeless: the ingredient list.</summary>
    public Ingredient[] Cells { get; internal set; } = Array.Empty<Ingredient>();
    public ItemStack Result { get; internal set; }
}

/// <summary>
/// Crafting recipes from data/recipes.json. Shaped patterns match anywhere in the grid (after trimming
/// empty rows/columns) and optionally mirrored; shapeless recipes match the multiset of ingredients.
/// </summary>
public sealed class RecipeRegistry
{
    private readonly List<Recipe> _recipes = new();
    private readonly ItemRegistry _items;

    public IReadOnlyList<Recipe> Recipes => _recipes;

    public RecipeRegistry(ItemRegistry items, string json)
    {
        _items = items;
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        foreach (var el in doc.RootElement.GetProperty("recipes").EnumerateArray())
            _recipes.Add(Parse(el));
    }

    private Ingredient ParseIngredient(string text, string recipeId) => Ingredient.Parse(text, _items, $"Recipe '{recipeId}'");

    private Recipe Parse(JsonElement el)
    {
        string id = el.GetProperty("id").GetString();
        var res = el.GetProperty("result");
        string resultName = res.GetProperty("item").GetString();
        if (!_items.TryGet(resultName, out var resultItem)) throw new InvalidOperationException($"Recipe '{id}': unknown result '{resultName}'");
        int count = res.TryGetProperty("count", out var c) ? c.GetInt32() : 1;
        var recipe = new Recipe { Id = id, Result = new ItemStack(resultItem.Id, count) };
        string type = el.TryGetProperty("type", out var t) ? t.GetString() : "shaped";
        if (type == "shapeless")
        {
            var list = new List<Ingredient>();
            foreach (var i in el.GetProperty("ingredients").EnumerateArray()) list.Add(ParseIngredient(i.GetString(), id));
            recipe.Cells = list.ToArray();
            return recipe;
        }
        recipe.Shaped = true;
        recipe.Mirror = el.TryGetProperty("mirror", out var m) && m.GetBoolean();
        var rows = new List<string>();
        foreach (var r in el.GetProperty("pattern").EnumerateArray()) rows.Add(r.GetString());
        recipe.Height = rows.Count;
        recipe.Width = 0;
        foreach (var r in rows) recipe.Width = Math.Max(recipe.Width, r.Length);
        var key = new Dictionary<char, Ingredient>();
        foreach (var k in el.GetProperty("key").EnumerateObject()) key[k.Name[0]] = ParseIngredient(k.Value.GetString(), id);
        recipe.Cells = new Ingredient[recipe.Width * recipe.Height];
        for (int y = 0; y < recipe.Height; y++)
        for (int x = 0; x < recipe.Width; x++)
        {
            char ch = x < rows[y].Length ? rows[y][x] : ' ';
            if (ch == ' ') continue;
            if (!key.TryGetValue(ch, out var ing)) throw new InvalidOperationException($"Recipe '{id}': pattern symbol '{ch}' has no key");
            recipe.Cells[x + y * recipe.Width] = ing;
        }
        return recipe;
    }

    /// <summary>Finds the recipe matching a width x height grid (row-major), or null.</summary>
    public Recipe Match(ReadOnlySpan<ItemStack> grid, int width, int height)
    {
        // Bounding box of the occupied cells.
        int minX = width, minY = height, maxX = -1, maxY = -1, filled = 0;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (grid[x + y * width].IsEmpty) continue;
            filled++;
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
        }
        if (filled == 0) return null;
        int w = maxX - minX + 1, h = maxY - minY + 1;
        foreach (var r in _recipes)
        {
            if (r.Shaped)
            {
                if (r.Width != w || r.Height != h) continue;
                if (MatchesShaped(r, grid, width, minX, minY, false) || (r.Mirror && MatchesShaped(r, grid, width, minX, minY, true)))
                    return r;
            }
            else if (MatchesShapeless(r, grid, filled)) return r;
        }
        return null;
    }

    private bool MatchesShaped(Recipe r, ReadOnlySpan<ItemStack> grid, int gridWidth, int ox, int oy, bool mirror)
    {
        for (int y = 0; y < r.Height; y++)
        for (int x = 0; x < r.Width; x++)
        {
            int px = mirror ? r.Width - 1 - x : x;
            if (!r.Cells[px + y * r.Width].Matches(grid[ox + x + (oy + y) * gridWidth], _items)) return false;
        }
        return true;
    }

    private bool MatchesShapeless(Recipe r, ReadOnlySpan<ItemStack> grid, int filled)
    {
        if (r.Cells.Length != filled) return false;
        Span<bool> used = stackalloc bool[r.Cells.Length];
        foreach (var stack in grid)
        {
            if (stack.IsEmpty) continue;
            bool found = false;
            for (int i = 0; i < r.Cells.Length; i++)
            {
                if (used[i] || !r.Cells[i].Matches(stack, _items)) continue;
                used[i] = true;
                found = true;
                break;
            }
            if (!found) return false;
        }
        return true;
    }
}

/// <summary>A crafting grid (2x2 in the inventory, 3x3 at a workbench later) with its live result.</summary>
public sealed class CraftingGrid
{
    private readonly RecipeRegistry _recipes;
    public int Width { get; }
    public int Height { get; }
    public ItemStack[] Cells { get; }
    public Recipe Current { get; private set; }
    public ItemStack Output => Current?.Result ?? ItemStack.Empty;

    public CraftingGrid(RecipeRegistry recipes, int width, int height)
    {
        _recipes = recipes;
        Width = width;
        Height = height;
        Cells = new ItemStack[width * height];
    }

    /// <summary>Re-evaluates the result; call after any change to <see cref="Cells"/>.</summary>
    public void Refresh() => Current = _recipes.Match(Cells, Width, Height);

    /// <summary>Consumes one item from every occupied cell and returns the crafted stack (empty if nothing matches).</summary>
    public ItemStack Craft()
    {
        Refresh();
        if (Current == null) return ItemStack.Empty;
        var result = Current.Result;
        for (int i = 0; i < Cells.Length; i++)
            if (!Cells[i].IsEmpty) Cells[i] = Cells[i].WithCount(Cells[i].Count - 1);
        Refresh();
        return result;
    }

    /// <summary>Removes and returns everything left in the grid (when the screen closes).</summary>
    public List<ItemStack> TakeAll()
    {
        var list = new List<ItemStack>();
        for (int i = 0; i < Cells.Length; i++)
        {
            if (!Cells[i].IsEmpty) list.Add(Cells[i]);
            Cells[i] = ItemStack.Empty;
        }
        Current = null;
        return list;
    }
}
