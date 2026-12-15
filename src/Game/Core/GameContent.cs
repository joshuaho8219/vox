using Godot;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Textures;

namespace PrimalFrontier.Game.Core;

/// <summary>Loads the data-driven content registries once at startup.</summary>
public static class GameContent
{
    public static BlockRegistry Blocks { get; private set; }
    public static TextureGenerator Textures { get; private set; }

    public static bool IsLoaded => Blocks != null;

    public static void Load()
    {
        if (IsLoaded) return;
        Blocks = BlockRegistry.FromJson(ReadText("res://data/blocks.json"));
        Textures = new TextureGenerator(ReadText("res://data/textures.json"));
        GD.Print($"[Content] {Blocks.Count} blocks, {Blocks.TextureNames.Count} block textures");
    }

    public static string ReadText(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null)
            throw new System.IO.FileNotFoundException($"Cannot open {path}: {FileAccess.GetOpenError()}");
        return f.GetAsText();
    }
}
