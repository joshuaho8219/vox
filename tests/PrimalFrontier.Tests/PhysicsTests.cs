using System.Numerics;
using PrimalFrontier.Voxel.Physics;
using PrimalFrontier.Voxel.World;
using Xunit;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Tests;

public class PhysicsTests
{
    private static VoxelWorldData FlatWorld(int groundY)
    {
        var reg = TestData.Registry;
        var world = new VoxelWorldData();
        for (int cz = -1; cz <= 1; cz++)
        for (int cx = -1; cx <= 1; cx++)
        {
            var col = new ChunkColumn(cx, cz);
            for (int cy = 0; cy < ChunksPerColumn; cy++) col.Chunks[cy] = new ChunkData(cx, cy, cz);
            world.Add(col);
            for (int z = 0; z < ChunkSize; z++)
            for (int x = 0; x < ChunkSize; x++)
            for (int y = 0; y <= groundY; y++)
                col.Chunks[y >> ChunkShift].Set(x, y & ChunkMask, z, reg.IdOf("stone"));
        }
        return world;
    }

    [Fact]
    public void FallingBoxLandsOnGround()
    {
        var world = FlatWorld(40);
        var phys = new VoxelPhysics(world, TestData.Registry);
        var box = Aabb.FromFeet(new Vector3(0.5f, 45f, 0.5f), 0.6f, 1.8f);
        CollisionFlags flags = CollisionFlags.None;
        for (int i = 0; i < 100; i++) phys.Move(ref box, new Vector3(0, -0.5f, 0), out flags);
        Assert.Equal(41f, box.Min.Y, 3);
        Assert.True(flags.HasFlag(CollisionFlags.Ground));
    }

    [Fact]
    public void FastFallDoesNotTunnel()
    {
        var world = FlatWorld(40);
        var phys = new VoxelPhysics(world, TestData.Registry);
        var box = Aabb.FromFeet(new Vector3(3.2f, 60f, -7.3f), 0.6f, 1.8f);
        phys.Move(ref box, new Vector3(0, -50f, 0), out _);
        Assert.Equal(41f, box.Min.Y, 3);
    }

    [Fact]
    public void WallsStopHorizontalMovement()
    {
        var world = FlatWorld(40);
        var reg = TestData.Registry;
        for (int y = 41; y < 44; y++) world.SetBlock(5, y, 0, reg.IdOf("stone"));
        var phys = new VoxelPhysics(world, reg);
        var box = Aabb.FromFeet(new Vector3(2.5f, 41f, 0.5f), 0.6f, 1.8f);
        phys.Move(ref box, new Vector3(5f, 0, 0), out var flags);
        Assert.True(flags.HasFlag(CollisionFlags.X));
        Assert.Equal(5f, box.Max.X, 3);
    }

    [Fact]
    public void UnloadedTerrainIsSolid()
    {
        var world = FlatWorld(40);
        var phys = new VoxelPhysics(world, TestData.Registry);
        // Column (5,5) is not loaded: walking into it is blocked, falling there is impossible.
        Assert.True(phys.IsBlocking(5 * ChunkSize + 1, 100, 5 * ChunkSize + 1));
    }

    [Fact]
    public void RaycastHitsTopFace()
    {
        var world = FlatWorld(40);
        bool hit = VoxelRaycast.Cast(world, new Vector3(0.5f, 45.5f, 0.5f), new Vector3(0, -1, 0), 10f, id => id != 0, out var h);
        Assert.True(hit);
        Assert.Equal(40, h.Y);
        Assert.Equal(1, h.NY);
        Assert.Equal(4.5f, h.Distance, 3);
    }
}
