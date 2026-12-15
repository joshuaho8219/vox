using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PrimalFrontier.Voxel.Items;

public sealed class SmeltingRecipe
{
    public string Id { get; internal set; } = "";
    public Ingredient Input { get; internal set; }
    public ItemStack Result { get; internal set; }
    public float Seconds { get; internal set; } = 10f;
}

/// <summary>Furnace recipes and fuel burn times from data/smelting.json.</summary>
public sealed class SmeltingRegistry
{
    private readonly ItemRegistry _items;
    private readonly List<SmeltingRecipe> _recipes = new();
    private readonly List<(Ingredient Fuel, float Seconds)> _fuels = new();

    public IReadOnlyList<SmeltingRecipe> Recipes => _recipes;
    public IReadOnlyList<(Ingredient Fuel, float Seconds)> Fuels => _fuels;

    public SmeltingRegistry(ItemRegistry items, string json)
    {
        _items = items;
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        foreach (var el in doc.RootElement.GetProperty("recipes").EnumerateArray())
        {
            string id = el.GetProperty("id").GetString();
            var res = el.GetProperty("result");
            string resultName = res.GetProperty("item").GetString();
            if (!items.TryGet(resultName, out var result)) throw new InvalidOperationException($"Smelting '{id}': unknown result '{resultName}'");
            int count = res.TryGetProperty("count", out var c) ? c.GetInt32() : 1;
            float seconds = el.TryGetProperty("seconds", out var s) ? s.GetSingle() : 10f;
            if (seconds <= 0) throw new InvalidOperationException($"Smelting '{id}': seconds must be positive");
            _recipes.Add(new SmeltingRecipe
            {
                Id = id,
                Input = Ingredient.Parse(el.GetProperty("input").GetString(), items, $"Smelting '{id}'"),
                Result = new ItemStack(result.Id, count),
                Seconds = seconds,
            });
        }
        foreach (var el in doc.RootElement.GetProperty("fuels").EnumerateArray())
        {
            float seconds = el.GetProperty("seconds").GetSingle();
            _fuels.Add((Ingredient.Parse(el.GetProperty("item").GetString(), items, "Fuel"), seconds));
        }
    }

    /// <summary>The recipe that smelts this stack, or null.</summary>
    public SmeltingRecipe Find(in ItemStack input)
    {
        if (input.IsEmpty) return null;
        foreach (var r in _recipes)
            if (r.Input.Matches(input, _items)) return r;
        return null;
    }

    /// <summary>Seconds one item of this stack burns for (0 = not a fuel).</summary>
    public float FuelSeconds(in ItemStack stack)
    {
        if (stack.IsEmpty) return 0f;
        foreach (var (fuel, seconds) in _fuels)
            if (fuel.Matches(stack, _items)) return seconds;
        return 0f;
    }

    public bool IsFuel(in ItemStack stack) => FuelSeconds(stack) > 0f;
}

/// <summary>
/// One furnace: input, fuel and output slots plus the burn and cook timers. <see cref="Tick"/> is pure
/// logic (no engine), so it runs the same for every furnace in the world and is unit tested.
/// A furnace only lights a new fuel item when there is something it can smelt; cooking progress
/// falls back while the fire is out.
/// </summary>
public sealed class FurnaceState
{
    public const int InputSlot = 0, FuelSlot = 1, OutputSlot = 2;

    public ItemStack[] Slots { get; } = new ItemStack[3];
    public ref ItemStack Input => ref Slots[InputSlot];
    public ref ItemStack Fuel => ref Slots[FuelSlot];
    public ref ItemStack Output => ref Slots[OutputSlot];

    /// <summary>Seconds of burn left on the current fuel item.</summary>
    public float BurnLeft;
    /// <summary>Burn time of the current fuel item (for the flame gauge).</summary>
    public float BurnTotal;
    /// <summary>Seconds cooked on the current input item.</summary>
    public float Progress;

    public bool IsBurning => BurnLeft > 0f;
    public int ItemsSmelted { get; private set; }

    /// <summary>0..1 fraction of the current item cooked (for the arrow gauge).</summary>
    public float CookFraction(SmeltingRegistry smelting)
    {
        var r = smelting.Find(Input);
        return r == null ? 0f : Math.Clamp(Progress / r.Seconds, 0f, 1f);
    }

    public float BurnFraction => BurnTotal <= 0f ? 0f : Math.Clamp(BurnLeft / BurnTotal, 0f, 1f);

    public bool IsEmpty => Input.IsEmpty && Fuel.IsEmpty && Output.IsEmpty;

    private bool CanSmelt(SmeltingRecipe r, ItemRegistry items)
    {
        if (r == null) return false;
        if (Output.IsEmpty) return true;
        return Output.CanMergeWith(r.Result) && Output.Count + r.Result.Count <= items[Output.Item].MaxStack;
    }

    /// <summary>Advances the furnace by <paramref name="dt"/> seconds. Returns true if its lit state changed.</summary>
    public bool Tick(float dt, SmeltingRegistry smelting, ItemRegistry items)
    {
        bool wasBurning = IsBurning;
        while (dt > 0f)
        {
            float step = Math.Min(dt, 0.25f);
            dt -= step;
            var recipe = smelting.Find(Input);
            bool canSmelt = CanSmelt(recipe, items);
            if (BurnLeft <= 0f && canSmelt)
            {
                float burn = smelting.FuelSeconds(Fuel);
                if (burn > 0f)
                {
                    Fuel = Fuel.WithCount(Fuel.Count - 1);
                    BurnLeft = BurnTotal = burn;
                }
            }
            if (BurnLeft > 0f)
            {
                BurnLeft = Math.Max(0f, BurnLeft - step);
                if (canSmelt)
                {
                    Progress += step;
                    if (Progress >= recipe.Seconds)
                    {
                        Progress = 0f;
                        Input = Input.WithCount(Input.Count - 1);
                        Output = Output.IsEmpty ? recipe.Result : Output.WithCount(Output.Count + recipe.Result.Count);
                        ItemsSmelted++;
                    }
                }
                else Progress = 0f;
            }
            else
            {
                Progress = canSmelt ? Math.Max(0f, Progress - step * 2f) : 0f;
                if (!canSmelt && BurnLeft <= 0f) BurnTotal = 0f;
            }
        }
        return wasBurning != IsBurning;
    }
}
