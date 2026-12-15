using Godot;
using Godot.Collections;
using PrimalFrontier.Game.Core;
using PrimalFrontier.Voxel.Meshing;

namespace PrimalFrontier.Game.Rendering;

/// <summary>
/// Builds the block texture array (one layer per block texture, with mipmaps) and the shared
/// materials for the four chunk mesh surfaces. Created once per session.
/// </summary>
public sealed class BlockMaterials
{
    public Texture2DArray TextureArray { get; }

    /// <summary>RGBA8 pixels of each block texture (after mod overrides), for icons and particle colours.</summary>
    public System.Collections.Generic.Dictionary<string, byte[]> Pixels { get; } = new();
    public int TextureSize { get; private set; }
    public ShaderMaterial Opaque { get; }
    public ShaderMaterial Leaves { get; }
    public ShaderMaterial Plants { get; }
    public ShaderMaterial Water { get; }

    public BlockMaterials()
    {
        TextureArray = BuildTextureArray();
        Opaque = Make("res://shaders/terrain_opaque.gdshader");
        Leaves = Make("res://shaders/terrain_leaves.gdshader");
        Plants = Make("res://shaders/terrain_plants.gdshader");
        Water = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/water.gdshader") };
        Water.RenderPriority = 1;
    }

    public Material For(MeshSurface surface) => surface switch
    {
        MeshSurface.Opaque => Opaque,
        MeshSurface.Leaves => Leaves,
        MeshSurface.Plants => Plants,
        _ => Water,
    };

    public void SetAnimatedFoliage(bool enabled)
    {
        Plants.SetShaderParameter("wind_strength", enabled ? 1.0f : 0.0f);
        Water.SetShaderParameter("wave_strength", enabled ? 1.0f : 0.35f);
    }

    private ShaderMaterial Make(string shaderPath)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(shaderPath) };
        mat.SetShaderParameter("block_textures", TextureArray);
        return mat;
    }

    private Texture2DArray BuildTextureArray()
    {
        var reg = GameContent.Blocks;
        var gen = GameContent.Textures;
        var images = new Array<Image>();
        TextureSize = gen.Size;
        foreach (string name in reg.TextureNames)
        {
            Image img = TryLoadOverride(name, gen.Size);
            if (img == null)
            {
                byte[] rgba = gen.Generate(name);
                img = Image.CreateFromData(gen.Size, gen.Size, false, Image.Format.Rgba8, rgba);
            }
            Pixels[name] = img.GetData();
            img.GenerateMipmaps();
            images.Add(img);
        }
        var arr = new Texture2DArray();
        var err = arr.CreateFromImages(images);
        if (err != Error.Ok) GD.PushError($"[Textures] Texture array creation failed: {err}");
        foreach (var img in images) img.Dispose();
        return arr;
    }

    /// <summary>Lets players/modders replace any block texture with a PNG in user://mods/textures.</summary>
    private static Image TryLoadOverride(string name, int size)
    {
        string path = $"user://mods/textures/{name}.png";
        if (!FileAccess.FileExists(path)) return null;
        var img = Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
        if (img == null || img.IsEmpty()) return null;
        if (img.GetWidth() != size || img.GetHeight() != size) img.Resize(size, size, Image.Interpolation.Nearest);
        img.Convert(Image.Format.Rgba8);
        GD.Print($"[Textures] Using override for '{name}'");
        return img;
    }
}
