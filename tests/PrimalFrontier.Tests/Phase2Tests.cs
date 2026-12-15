using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Generation;
using PrimalFrontier.Voxel.Storage;
using PrimalFrontier.Voxel.Textures;
using PrimalFrontier.Voxel.World;
using Xunit;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Tests;

public class StorageTests
{
    private static void AssertColumnsEqual(ChunkColumn a, ChunkColumn b)
    {
        Assert.Equal(a.CX, b.CX);
        Assert.Equal(a.CZ, b.CZ);
        Assert.Equal(a.TopChunk, b.TopChunk);
        Assert.Equal(a.HeightMap, b.HeightMap);
        Assert.Equal(a.Biomes, b.Biomes);
        for (int y = 0; y < WorldHeight; y++)
        for (int z = 0; z < ChunkSize; z++)
        for (int x = 0; x < ChunkSize; x++)
            if (a.GetLocal(x, y, z) != b.GetLocal(x, y, z))
                Assert.Fail($"Block mismatch at {x},{y},{z}: {a.GetLocal(x, y, z)} vs {b.GetLocal(x, y, z)}");
    }

    [Fact]
    public void ColumnRoundTripsThroughSerializer()
    {
        var reg = TestData.Registry;
        var col = new WorldGenerator(4242, reg).GenerateColumn(-3, 7);
        col.Chunks[3].Set(1, 2, 3, reg.IdOf("oak_planks"));
        col.Chunks[3].Set(4, 5, 6, reg.IdOf("oak_log[x]"));
        byte[] blob = ColumnSerializer.Serialize(col, reg);
        var back = ColumnSerializer.Deserialize(blob, reg);
        AssertColumnsEqual(col, back);
        // A generated column with terrain compresses to a small blob.
        Assert.True(blob.Length < 64 * 1024, $"blob is {blob.Length} bytes");
    }

    [Fact]
    public void SerializerUsesNamesSoRegistryChangesRemap()
    {
        var reg = TestData.Registry;
        var col = new WorldGenerator(1, reg).GenerateColumn(0, 0);
        col.Chunks[4].Set(0, 0, 0, reg.IdOf("cobblestone"));
        byte[] blob = ColumnSerializer.Serialize(col, reg);

        // A registry with an extra block inserted early shifts every later id; names keep saves valid.
        string json = File.ReadAllText(Path.Combine(TestData.Dir, "blocks.json"));
        string shifted = json.Replace("\"name\": \"stone\"", "\"name\": \"test_inserted\", \"textures\": { \"all\": \"stone\" } }, { \"name\": \"stone\"");
        var reg2 = BlockRegistry.FromJson(shifted);
        Assert.NotEqual(reg.IdOf("cobblestone"), reg2.IdOf("cobblestone"));
        var back = ColumnSerializer.Deserialize(blob, reg2);
        Assert.Equal("cobblestone", reg2[back.Chunks[4].Get(0, 0, 0)].Name);

        // A registry missing a block loads it as air and reports it.
        string removed = json.Replace("\"name\": \"cobblestone\"", "\"name\": \"cobblestone_renamed\"");
        var reg3 = BlockRegistry.FromJson(removed);
        var unknown = new List<string>();
        var back3 = ColumnSerializer.Deserialize(blob, reg3, unknown);
        Assert.Contains("cobblestone", unknown);
        Assert.Equal(0, back3.Chunks[4].Get(0, 0, 0));
    }

    [Fact]
    public void RegionStorePersistsAcrossInstances()
    {
        var reg = TestData.Registry;
        string dir = Path.Combine(Path.GetTempPath(), "pf_region_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var gen = new WorldGenerator(99, reg);
            var store = new RegionStore(dir, reg);
            var cols = new[] { gen.GenerateColumn(0, 0), gen.GenerateColumn(31, 31), gen.GenerateColumn(-1, -40) };
            foreach (var c in cols)
            {
                c.Chunks[5].Set(7, 7, 7, reg.IdOf("oak_planks"));
                store.SaveColumn(c);
            }
            Assert.Null(store.TryLoadColumn(1, 0));
            Assert.True(store.HasPendingWrites);
            store.Flush();
            Assert.False(store.HasPendingWrites);
            Assert.Equal(2, Directory.GetFiles(dir, "*.pfr").Length); // (0,0)+(31,31) share a region
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));

            var reopened = new RegionStore(dir, reg);
            foreach (var c in cols) AssertColumnsEqual(c, reopened.TryLoadColumn(c.CX, c.CZ));
            Assert.Null(reopened.TryLoadColumn(5, 5));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void CorruptRegionFallsBackToGeneration()
    {
        var reg = TestData.Registry;
        string dir = Path.Combine(Path.GetTempPath(), "pf_region_bad_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "r.0.0.pfr"), new byte[] { 1, 2, 3, 4, 5 });
            var store = new RegionStore(dir, reg);
            Assert.Null(store.TryLoadColumn(0, 0));
            Assert.NotEmpty(store.Warnings);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}

public class InventoryTests
{
    [Fact]
    public void AddFillsStacksThenEmptySlots()
    {
        var inv = new PlayerInventory();
        Assert.Equal(0, inv.Add(5, 70));
        Assert.Equal(new ItemStack(5, 64).Count, inv[0].Count);
        Assert.Equal(6, inv[1].Count);
        Assert.Equal(0, inv.Add(5, 10));
        Assert.Equal(16, inv[1].Count);
        Assert.Equal(0, inv.Add(7, 1));
        Assert.Equal(7, inv[2].Block);
        // Full hotbar returns the remainder.
        int left = inv.Add(9, 64 * 20);
        Assert.Equal(64 * 20 - 64 * 7, left);
    }

    [Fact]
    public void ConsumeAndSelection()
    {
        var inv = new PlayerInventory();
        inv.Add(3, 2);
        Assert.True(inv.ConsumeSelected());
        Assert.True(inv.ConsumeSelected());
        Assert.True(inv.SelectedStack.IsEmpty);
        Assert.False(inv.ConsumeSelected());
        inv.Selected = -1;
        Assert.Equal(9, inv.Selected);
        inv.Selected = 10;
        Assert.Equal(0, inv.Selected);

        var creative = new PlayerInventory { Infinite = true };
        creative.Pick(4);
        for (int i = 0; i < 200; i++) Assert.True(creative.ConsumeSelected());
        Assert.Equal(64, creative.SelectedStack.Count);
        creative.Selected = 3;
        creative.Pick(4);
        Assert.Equal(0, creative.Selected); // selects the existing stack
    }
}

public class AxisVariantTests
{
    [Fact]
    public void LogsGetAxisVariantsThatDropTheBaseItem()
    {
        var reg = TestData.Registry;
        var log = reg.Get("oak_log");
        var x = reg.Get("oak_log[x]");
        var z = reg.Get("oak_log[z]");
        Assert.True(x.IsVariant);
        Assert.Equal(log.Id, x.ItemBlock);
        Assert.Equal(log.Id, z.ItemBlock);
        Assert.Equal(x.Id, reg.OrientForPlacement(log.Id, 0));
        Assert.Equal(log.Id, reg.OrientForPlacement(log.Id, 1));
        Assert.Equal(z.Id, reg.OrientForPlacement(log.Id, 2));
        Assert.Equal(reg.IdOf("stone"), reg.OrientForPlacement(reg.IdOf("stone"), 0));
        // The end grain faces the axis.
        Assert.Equal(log.FaceTextures[(int)BlockFace.PosY], x.FaceTextures[(int)BlockFace.PosX]);
        Assert.EndsWith("@r90", x.FaceTextures[(int)BlockFace.PosY]);
        Assert.True(x.FaceLayers.All(l => l >= 0));
        Assert.Contains(x.FaceTextures[(int)BlockFace.PosY], reg.TextureNames);
    }

    [Fact]
    public void RotatedTextureIsRotation()
    {
        var gen = new TextureGenerator(TestData.TexturesJson);
        Assert.True(gen.Has("oak_log_side@r90"));
        var a = gen.Generate("oak_log_side");
        var r = gen.Generate("oak_log_side@r90");
        Assert.Equal(TextureGenerator.Rotate90(a, gen.Size), r);
        var full = TextureGenerator.Rotate90(TextureGenerator.Rotate90(TextureGenerator.Rotate90(TextureGenerator.Rotate90(a, gen.Size), gen.Size), gen.Size), gen.Size);
        Assert.Equal(a, full);
        Assert.NotEqual(a, r);
    }
}

public class BlockUpdateTests
{
    private sealed class TestWorld : IBlockUpdateTarget
    {
        public readonly VoxelWorldData Data = new();
        public readonly BlockUpdateQueue Queue;
        public readonly List<(int x, int y, int z, ushort id)> Falling = new();

        public TestWorld(BlockRegistry reg, int groundY)
        {
            Queue = new BlockUpdateQueue(reg);
            var col = new ChunkColumn(0, 0);
            for (int cy = 0; cy < ChunksPerColumn; cy++) col.Chunks[cy] = new ChunkData(0, cy, 0);
            Data.Add(col);
            ushort stone = reg.IdOf("stone");
            for (int y = 0; y <= groundY; y++)
            for (int z = 0; z < ChunkSize; z++)
            for (int x = 0; x < ChunkSize; x++)
                Data.SetBlock(x, y, z, stone);
        }

        public bool TryGetBlock(int x, int y, int z, out ushort id) => Data.TryGetBlock(x, y, z, out id);

        public void SetBlockFromUpdate(int x, int y, int z, ushort id)
        {
            Data.SetBlock(x, y, z, id);
            Queue.ScheduleAround(x, y, z);
        }

        public void SpawnFallingBlock(int x, int y, int z, ushort id) => Falling.Add((x, y, z, id));
    }

    [Fact]
    public void SandFallsWhenUnsupported()
    {
        var reg = TestData.Registry;
        var w = new TestWorld(reg, 50);
        ushort sand = reg.IdOf("sand");
        w.Data.SetBlock(5, 60, 5, sand);
        w.Data.SetBlock(5, 61, 5, sand);
        w.Data.SetBlock(6, 51, 6, sand); // resting on the ground
        w.Queue.ScheduleAround(5, 60, 5);
        w.Queue.ScheduleAround(6, 51, 6);
        w.Queue.Process(w, 1000);
        Assert.Equal(2, w.Falling.Count);
        Assert.Equal(0, w.Data.GetBlock(5, 60, 5));
        Assert.Equal(0, w.Data.GetBlock(5, 61, 5));
        Assert.Equal(sand, w.Data.GetBlock(6, 51, 6));
        // Stone never falls.
        w.Data.SetBlock(8, 70, 8, reg.IdOf("stone"));
        w.Queue.ScheduleAround(8, 70, 8);
        w.Queue.Process(w, 1000);
        Assert.Equal(2, w.Falling.Count);
    }

    [Fact]
    public void WaterFloodsBelowSeaLevelButNotOnLand()
    {
        var reg = TestData.Registry;
        ushort water = reg.IdOf("water");
        // Sea-level pool: a channel of air next to water floods.
        var w = new TestWorld(reg, SeaLevel - 3);
        w.Data.SetBlock(10, SeaLevel - 2, 10, water);
        w.Queue.ScheduleAround(10, SeaLevel - 2, 10);
        w.Queue.Process(w, 100000);
        Assert.Equal(water, w.Data.GetBlock(11, SeaLevel - 2, 10));
        Assert.Equal(water, w.Data.GetBlock(31, SeaLevel - 2, 31)); // the whole layer floods
        Assert.Equal(0, w.Data.GetBlock(10, SeaLevel - 1, 10)); // water does not climb
        Assert.Equal(0, w.Queue.Pending);

        // Above sea level, water only falls.
        var land = new TestWorld(reg, SeaLevel + 10);
        land.Data.SetBlock(10, SeaLevel + 20, 10, water);
        land.Queue.ScheduleAround(10, SeaLevel + 20, 10);
        land.Queue.Process(land, 100000);
        for (int y = SeaLevel + 11; y < SeaLevel + 20; y++) Assert.Equal(water, land.Data.GetBlock(10, y, 10));
        Assert.Equal(0, land.Data.GetBlock(11, SeaLevel + 11, 10));
    }

    [Fact]
    public void PlantsBreakWithoutSupport()
    {
        var reg = TestData.Registry;
        var w = new TestWorld(reg, 50);
        ushort grass = reg.IdOf("tall_grass");
        w.Data.SetBlock(3, 51, 3, grass);
        w.Queue.ScheduleAround(3, 51, 3);
        w.Queue.Process(w, 100);
        Assert.Equal(grass, w.Data.GetBlock(3, 51, 3));
        w.Data.SetBlock(3, 50, 3, 0);
        w.Queue.ScheduleAround(3, 50, 3);
        w.Queue.Process(w, 100);
        Assert.Equal(0, w.Data.GetBlock(3, 51, 3));
    }

    [Fact]
    public void SetBlockTracksHeightMapAndEdits()
    {
        var reg = TestData.Registry;
        var w = new TestWorld(reg, 50);
        Assert.True(w.Data.TryGetColumn(0, 0, out var col));
        int before = col.Edits;
        w.Data.SetBlock(4, 80, 4, reg.IdOf("stone"));
        Assert.Equal(80, col.SurfaceHeight(4, 4));
        Assert.Equal(before + 1, col.Edits);
        Assert.True(col.HasUnsavedEdits);
        w.Data.SetBlock(4, 80, 4, 0);
        Assert.Equal(50, col.SurfaceHeight(4, 4));
        Assert.Null(w.Data.SetBlock(4, 80, 4, 0)); // no-op edits are ignored
    }

    [Fact]
    public void BudgetLimitsWorkPerCall()
    {
        var reg = TestData.Registry;
        var w = new TestWorld(reg, SeaLevel - 3);
        w.Data.SetBlock(10, SeaLevel - 2, 10, reg.IdOf("water"));
        w.Queue.ScheduleAround(10, SeaLevel - 2, 10);
        Assert.Equal(16, w.Queue.Process(w, 16));
        Assert.True(w.Queue.Pending > 0);
    }
}
