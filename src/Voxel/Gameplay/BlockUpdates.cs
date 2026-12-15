using System.Collections.Generic;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Voxel.Gameplay;

/// <summary>World operations the block-update rules need. Implemented by the game's world editor.</summary>
public interface IBlockUpdateTarget : IBlockAccess
{
    /// <summary>Sets a block and schedules follow-up updates around it.</summary>
    void SetBlockFromUpdate(int x, int y, int z, ushort id);

    /// <summary>Turns the block at a position into a falling entity (the cell has already been cleared).</summary>
    void SpawnFallingBlock(int x, int y, int z, ushort id);
}

/// <summary>
/// Deferred, budgeted block updates (gravity blocks, unsupported plants and water infill). Updates are scheduled when a
/// block changes and processed a limited number per frame, so large cascades spread over time and
/// never stall a frame. Positions in unloaded columns are dropped: they update when next touched.
///
/// Water rule (simple and bounded, a full fluid simulation comes later): an air cell fills with
/// water when water is directly above it, or when it is at or below sea level and touches water
/// horizontally. Water therefore floods dug holes and caves connected to the sea, falls in columns,
/// but never spreads sideways across land above sea level.
/// </summary>
public sealed class BlockUpdateQueue
{
    private readonly BlockRegistry _reg;
    private readonly ushort _water;
    private readonly Queue<(int x, int y, int z)> _queue = new();
    private readonly HashSet<(int, int, int)> _pending = new();

    public int Pending => _queue.Count;
    public long Processed { get; private set; }

    public BlockUpdateQueue(BlockRegistry reg)
    {
        _reg = reg;
        _water = reg.TryGet("water", out var w) ? w.Id : (ushort)0;
    }

    public void Schedule(int x, int y, int z)
    {
        if ((uint)y >= WorldHeight) return;
        if (_pending.Add((x, y, z))) _queue.Enqueue((x, y, z));
    }

    /// <summary>Schedules a position and its six neighbours.</summary>
    public void ScheduleAround(int x, int y, int z)
    {
        Schedule(x, y, z);
        Schedule(x + 1, y, z);
        Schedule(x - 1, y, z);
        Schedule(x, y + 1, z);
        Schedule(x, y - 1, z);
        Schedule(x, y, z + 1);
        Schedule(x, y, z - 1);
    }

    public void Clear()
    {
        _queue.Clear();
        _pending.Clear();
    }

    /// <summary>Processes up to <paramref name="budget"/> updates. Returns how many were processed.</summary>
    public int Process(IBlockUpdateTarget world, int budget)
    {
        int done = 0;
        while (done < budget && _queue.Count > 0)
        {
            var (x, y, z) = _queue.Dequeue();
            _pending.Remove((x, y, z));
            done++;
            Update(world, x, y, z);
        }
        Processed += done;
        return done;
    }

    private void Update(IBlockUpdateTarget world, int x, int y, int z)
    {
        if (!world.TryGetBlock(x, y, z, out ushort id)) return;
        if (id == 0)
        {
            if (_water != 0 && ShouldFillWithWater(world, x, y, z))
                world.SetBlockFromUpdate(x, y, z, _water);
            return;
        }
        var def = _reg[id];
        if (def.NeedsSupport)
        {
            if (world.TryGetBlock(x, y - 1, z, out ushort below) && !_reg.SolidOf[below])
                world.SetBlockFromUpdate(x, y, z, 0);
            return;
        }
        if (def.Gravity && CanFallInto(world, x, y - 1, z))
        {
            world.SetBlockFromUpdate(x, y, z, 0);
            world.SpawnFallingBlock(x, y, z, id);
        }
    }

    /// <summary>True when a falling block may move into the cell (air, water or plants; never unloaded or below the world).</summary>
    public bool CanFallInto(IBlockAccess world, int x, int y, int z)
    {
        if (y < 0) return false;
        if (!world.TryGetBlock(x, y, z, out ushort below)) return false;
        return below == 0 || (!_reg.SolidOf[below] && _reg.ReplaceableOf[below]);
    }

    public bool ShouldFillWithWater(IBlockAccess world, int x, int y, int z)
    {
        if (IsWater(world, x, y + 1, z)) return true;
        if (y > SeaLevel) return false;
        return IsWater(world, x + 1, y, z) || IsWater(world, x - 1, y, z) ||
               IsWater(world, x, y, z + 1) || IsWater(world, x, y, z - 1);
    }

    private bool IsWater(IBlockAccess world, int x, int y, int z) =>
        world.TryGetBlock(x, y, z, out ushort id) && id == _water;
}
