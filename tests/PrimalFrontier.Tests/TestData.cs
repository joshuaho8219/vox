using System.IO;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Items;

namespace PrimalFrontier.Tests;

internal static class TestData
{
    private static BlockRegistry _registry;

    public static string Dir => Path.Combine(System.AppContext.BaseDirectory, "data");

    public static BlockRegistry Registry => _registry ??= BlockRegistry.FromJson(File.ReadAllText(Path.Combine(Dir, "blocks.json")));

    private static ItemRegistry _items;
    private static RecipeRegistry _recipes;

    public static ItemRegistry Items => _items ??= new ItemRegistry(Registry, File.ReadAllText(Path.Combine(Dir, "items.json")));

    public static RecipeRegistry Recipes => _recipes ??= new RecipeRegistry(Items, File.ReadAllText(Path.Combine(Dir, "recipes.json")));

    private static SmeltingRegistry _smelting;
    public static SmeltingRegistry Smelting => _smelting ??= new SmeltingRegistry(Items, File.ReadAllText(Path.Combine(Dir, "smelting.json")));

    public static string TexturesJson => File.ReadAllText(Path.Combine(Dir, "textures.json"));
}
