using System;
using System.Collections.Generic;
using Godot;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.World;

namespace PrimalFrontier.Game.World;

/// <summary>
/// The single entry point for changing blocks at runtime. Every edit goes through here so that the
/// height map, edit counters (persistence), chunk re-meshing and follow-up block updates (falling
/// sand, plants losing support, water infill) stay consistent. Also owns falling-block entities.
/// Main thread only.
/// </summary>
public partial class WorldEditor : Node3D, IBlockUpdateTarget
{
    private const int UpdatesPerFrame = 384;
    private const float FallGravity = 24f;
    private const float MaxFallSpeed = 40f;

    private sealed class FallingBlock
    {
        public ushort Block;
        public int X, Z;
        public int Cell;      // current cell y
        public float Y;       // bottom of the block
        public float Speed;
        public MeshInstance3D Node;
    }

    private VoxelWorldData _world;
    private ChunkStreamer _streamer;
    private BlockRegistry _reg;
    private BlockArt _art;
    private readonly List<FallingBlock> _falling = new();

    public BlockUpdateQueue Updates { get; private set; }

    /// <summary>Called after a falling block lands; lets the session move the player out of the way.</summary>
    public Action<int, int, int> BlockLanded { get; set; }

    public int FallingCount => _falling.Count;
    public long TotalEdits { get; private set; }
    public long BlocksLanded { get; private set; }

    public void Init(VoxelWorldData world, ChunkStreamer streamer, BlockRegistry reg, BlockArt art)
    {
        _world = world;
        _streamer = streamer;
        _reg = reg;
        _art = art;
        Updates = new BlockUpdateQueue(reg);
    }

    public bool TryGetBlock(int x, int y, int z, out ushort id) => _world.TryGetBlock(x, y, z, out id);

    public ushort GetBlock(int x, int y, int z) => _world.GetBlock(x, y, z);

    /// <summary>Changes a block, re-meshes the affected chunks and schedules neighbour updates. Returns false if nothing changed.</summary>
    public bool SetBlock(int x, int y, int z, ushort id)
    {
        if (_world.SetBlock(x, y, z, id) == null) return false;
        TotalEdits++;
        _streamer.MarkDirty(x, y, z);
        Updates.ScheduleAround(x, y, z);
        return true;
    }

    void IBlockUpdateTarget.SetBlockFromUpdate(int x, int y, int z, ushort id) => SetBlock(x, y, z, id);

    void IBlockUpdateTarget.SpawnFallingBlock(int x, int y, int z, ushort id)
    {
        var node = new MeshInstance3D
        {
            Mesh = _art.BlockMesh(id),
            Position = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f),
        };
        AddChild(node);
        _falling.Add(new FallingBlock { Block = id, X = x, Z = z, Cell = y, Y = y, Node = node });
    }

    public override void _Process(double delta)
    {
        if (Updates == null) return;
        float dt = Math.Min((float)delta, 0.1f);
        Updates.Process(this, UpdatesPerFrame);
        for (int i = _falling.Count - 1; i >= 0; i--)
        {
            var f = _falling[i];
            f.Speed = Math.Min(f.Speed + FallGravity * dt, MaxFallSpeed);
            float target = f.Y - f.Speed * dt;
            bool landed = false;
            while (Mathf.FloorToInt(target) < f.Cell)
            {
                if (Updates.CanFallInto(_world, f.X, f.Cell - 1, f.Z)) f.Cell--;
                else
                {
                    landed = true;
                    break;
                }
            }
            if (!landed)
            {
                f.Y = target;
                f.Node.Position = new Vector3(f.X + 0.5f, f.Y + 0.5f, f.Z + 0.5f);
                continue;
            }
            Land(f);
            _falling.RemoveAt(i);
        }
    }

    private void Land(FallingBlock f)
    {
        f.Node.QueueFree();
        // The cell it stops in is air/water/plant (it fell through it); a plant there is crushed.
        if (_world.TryGetBlock(f.X, f.Cell, f.Z, out ushort existing) && (existing == 0 || _reg.ReplaceableOf[existing]))
        {
            SetBlock(f.X, f.Cell, f.Z, f.Block);
            BlocksLanded++;
            BlockLanded?.Invoke(f.X, f.Cell, f.Z);
        }
    }

    /// <summary>Instantly places all falling blocks (used before saving so nothing in flight is lost).</summary>
    public void SettleFallingBlocks()
    {
        foreach (var f in _falling)
        {
            while (Updates.CanFallInto(_world, f.X, f.Cell - 1, f.Z)) f.Cell--;
            Land(f);
        }
        _falling.Clear();
    }
}
