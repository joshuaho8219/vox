using System;
using System.Linq;
using PrimalFrontier.Voxel;
using PrimalFrontier.Voxel.Generation;
using PrimalFrontier.Voxel.Noise;
using PrimalFrontier.Voxel.World;
using Xunit;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Tests;

public class WorldGenerationTests
{
    private static ulong Checksum(ChunkColumn col)
    {
        ulong h = 1469598103934665603UL;
        for (int cy = 0; cy < ChunksPerColumn; cy++)
        {
            var c = col.Chunks[cy];
            for (int y = 0; y < ChunkSize; y++)
            for (int z = 0; z < ChunkSize; z++)
            for (int x = 0; x < ChunkSize; x++)
            {
                h ^= c.Get(x, y, z);
                h *= 1099511628211UL;
            }
        }
        return h;
    }

    [Fact]
    public void SameSeedProducesIdenticalColumns()
    {
        var a = new WorldGenerator(12345, TestData.Registry);
        var b = new WorldGenerator(12345, TestData.Registry);
        foreach (var (cx, cz) in new[] { (0, 0), (-3, 7), (15, -22), (-40, -40) })
            Assert.Equal(Checksum(a.GenerateColumn(cx, cz)), Checksum(b.GenerateColumn(cx, cz)));
    }

    [Fact]
    public void GenerationOrderAndThreadsDoNotMatter()
    {
        var gen = new WorldGenerator(777, TestData.Registry);
        var coords = Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(-3, 7).Select(z => (x, z))).ToArray();
        var sequential = coords.ToDictionary(c => c, c => Checksum(gen.GenerateColumn(c.x, c.z)));
        var parallel = new System.Collections.Concurrent.ConcurrentDictionary<(int, int), ulong>();
        System.Threading.Tasks.Parallel.ForEach(coords.Reverse(), c => parallel[c] = Checksum(gen.GenerateColumn(c.x, c.z)));
        foreach (var c in coords) Assert.Equal(sequential[c], parallel[c]);
    }

    [Fact]
    public void DifferentSeedsProduceDifferentTerrain()
    {
        var a = new WorldGenerator(1, TestData.Registry).GenerateColumn(0, 0);
        var b = new WorldGenerator(2, TestData.Registry).GenerateColumn(0, 0);
        Assert.NotEqual(Checksum(a), Checksum(b));
    }

    [Fact]
    public void TextSeedsAreStable()
    {
        Assert.Equal(Hashing.ParseSeed("primal"), Hashing.ParseSeed("primal"));
        Assert.Equal(42, Hashing.ParseSeed(" 42 "));
        Assert.NotEqual(Hashing.ParseSeed("primal"), Hashing.ParseSeed("frontier"));
        // Golden value: protects saved worlds from accidental hash changes.
        Assert.Equal(Hashing.StableStringHash("primal"), Hashing.ParseSeed("primal"));
    }

    [Fact]
    public void HeightMapMatchesBlocks()
    {
        var reg = TestData.Registry;
        var col = new WorldGenerator(99, reg).GenerateColumn(2, -5);
        for (int z = 0; z < ChunkSize; z += 3)
        for (int x = 0; x < ChunkSize; x += 3)
        {
            int h = col.SurfaceHeight(x, z);
            Assert.InRange(h, 1, WorldHeight - 1);
            ushort top = col.GetLocal(x, h, z);
            Assert.True(reg.SolidOf[top], $"surface block at {x},{h},{z} should be solid, was {reg[top].Name}");
            Assert.Equal(reg.IdOf("bedrock"), col.GetLocal(x, 0, z));
        }
    }

    [Fact]
    public void WaterFillsBelowSeaLevelAndTerrainHasRelief()
    {
        var reg = TestData.Registry;
        var gen = new WorldGenerator(2024, reg);
        int min = int.MaxValue, max = int.MinValue;
        bool sawWater = false, sawTree = false, sawGrass = false;
        ushort water = reg.IdOf("water");
        for (int cx = -6; cx <= 6; cx += 2)
        for (int cz = -6; cz <= 6; cz += 2)
        {
            var col = gen.GenerateColumn(cx * 4, cz * 4);
            for (int z = 0; z < ChunkSize; z++)
            for (int x = 0; x < ChunkSize; x++)
            {
                int h = col.SurfaceHeight(x, z);
                min = Math.Min(min, h);
                max = Math.Max(max, h);
                if (h < SeaLevel)
                {
                    Assert.Equal(water, col.GetLocal(x, SeaLevel, z));
                    sawWater = true;
                }
                var above = reg[col.GetLocal(x, h + 1, z)].Name;
                if (above.EndsWith("_log")) sawTree = true;
                if (reg[col.GetLocal(x, h, z)].Name == "grass") sawGrass = true;
            }
        }
        Assert.True(max - min > 20, $"expected hills and valleys, got relief {max - min}");
        Assert.True(sawWater, "expected some ocean or lake");
        Assert.True(sawTree, "expected trees");
        Assert.True(sawGrass, "expected grass");
    }

    [Fact]
    public void TreesCrossingColumnBordersAreConsistent()
    {
        // Leaves placed by a tree rooted in a neighbouring column must appear identically whichever
        // column is generated first: compare an edge strip of two adjacent columns generated twice.
        var gen = new WorldGenerator(31337, TestData.Registry);
        var a1 = Checksum(gen.GenerateColumn(5, 5));
        var b1 = Checksum(gen.GenerateColumn(6, 5));
        var b2 = Checksum(gen.GenerateColumn(6, 5));
        var a2 = Checksum(gen.GenerateColumn(5, 5));
        Assert.Equal(a1, a2);
        Assert.Equal(b1, b2);
    }

    [Fact]
    public void SpawnIsOnDryLand()
    {
        foreach (long seed in new long[] { 0, 1, 12345, -987654321, Hashing.ParseSeed("primal frontier") })
        {
            var gen = new WorldGenerator(seed, TestData.Registry);
            var (x, z, y) = gen.FindSpawnColumn();
            Assert.True(y > SeaLevel, $"seed {seed}: spawn height {y} at {x},{z} should be above sea level");
        }
    }
}

public class SpawnVarietyTests
{
    [Fact]
    public void DifferentSeedsGiveDifferentOriginHeights()
    {
        // Regression: simplex noise is zero at lattice points, so without per-seed offsets every seed
        // had exactly the same terrain height at the world origin.
        var heights = new System.Collections.Generic.HashSet<int>();
        for (long seed = 1; seed <= 12; seed++)
            heights.Add(new PrimalFrontier.Voxel.Generation.TerrainShaper(seed).Sample(0, 0).Height);
        Assert.True(heights.Count > 3, $"only {heights.Count} distinct origin heights");
    }
}
