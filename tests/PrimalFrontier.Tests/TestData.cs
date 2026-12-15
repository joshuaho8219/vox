using System.IO;
using PrimalFrontier.Voxel.Blocks;

namespace PrimalFrontier.Tests;

internal static class TestData
{
    private static BlockRegistry _registry;

    public static string Dir => Path.Combine(System.AppContext.BaseDirectory, "data");

    public static BlockRegistry Registry => _registry ??= BlockRegistry.FromJson(File.ReadAllText(Path.Combine(Dir, "blocks.json")));

    public static string TexturesJson => File.ReadAllText(Path.Combine(Dir, "textures.json"));
}
