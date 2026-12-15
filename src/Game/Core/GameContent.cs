using Godot;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.Textures;

namespace PrimalFrontier.Game.Core;

/// <summary>Loads the data-driven content registries once at startup.</summary>
public static class GameContent
{
    public static BlockRegistry Blocks { get; private set; }
    public static TextureGenerator Textures { get; private set; }
    public static ItemRegistry Items { get; private set; }
    public static RecipeRegistry Recipes { get; private set; }
    public static SmeltingRegistry Smelting { get; private set; }

    public static bool IsLoaded => Blocks != null;

    public static void Load()
    {
        if (IsLoaded) return;
        Blocks = BlockRegistry.FromJson(ReadText("res://data/blocks.json"));
        Textures = new TextureGenerator(ReadText("res://data/textures.json"));
        Items = new ItemRegistry(Blocks, ReadText("res://data/items.json"));
        Recipes = new RecipeRegistry(Items, ReadText("res://data/recipes.json"));
        Smelting = new SmeltingRegistry(Items, ReadText("res://data/smelting.json"));
        GD.Print($"[Content] {Blocks.Count} blocks, {Blocks.TextureNames.Count} block textures, {Items.Count - 1} items, {Recipes.Recipes.Count} recipes, {Smelting.Recipes.Count} smelting recipes");
    }

    public static string ReadText(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null)
            throw new System.IO.FileNotFoundException($"Cannot open {path}: {FileAccess.GetOpenError()}");
        return f.GetAsText();
    }
}
