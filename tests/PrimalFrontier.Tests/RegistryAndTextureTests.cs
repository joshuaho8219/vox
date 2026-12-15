using System.Linq;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Textures;
using Xunit;

namespace PrimalFrontier.Tests;

public class RegistryAndTextureTests
{
    [Fact]
    public void RegistryLoadsRequiredBlocks()
    {
        var reg = TestData.Registry;
        Assert.Equal(0, reg.IdOf("air"));
        foreach (var name in new[] { "grass", "dirt", "stone", "sand", "oak_log", "oak_leaves", "water" })
            Assert.True(reg.TryGet(name, out _), name);
        Assert.False(reg.OpaqueOf[reg.IdOf("water")]);
        Assert.False(reg.SolidOf[reg.IdOf("water")]);
        Assert.True(reg.SolidOf[reg.IdOf("oak_leaves")]);
        Assert.Equal(BlockRenderType.Cross, reg.Get("tall_grass").Render);
        var grass = reg.Get("grass");
        Assert.NotEqual(grass.FaceLayers[(int)BlockFace.PosY], grass.FaceLayers[(int)BlockFace.PosX]);
    }

    [Fact]
    public void EveryReferencedTextureHasAGenerator()
    {
        var reg = TestData.Registry;
        var gen = new TextureGenerator(TestData.TexturesJson);
        foreach (var tex in reg.TextureNames) Assert.True(gen.Has(tex), $"texture '{tex}' missing from textures.json");
    }

    [Fact]
    public void TexturesAreDeterministicAndSized()
    {
        var gen = new TextureGenerator(TestData.TexturesJson);
        var a = gen.Generate("grass_side");
        var b = new TextureGenerator(TestData.TexturesJson).Generate("grass_side");
        Assert.Equal(32 * 32 * 4, a.Length);
        Assert.True(a.SequenceEqual(b));
        // Leaves must contain transparent holes, stone must be fully opaque.
        var leaves = gen.Generate("oak_leaves");
        Assert.Contains(leaves.Where((_, i) => i % 4 == 3), alpha => alpha == 0);
        var stone = gen.Generate("stone");
        Assert.All(stone.Where((_, i) => i % 4 == 3), alpha => Assert.Equal(255, alpha));
    }
}
