using System;
using System.Collections.Generic;
using Godot;
using PrimalFrontier.Game.Player;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.Physics;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;
using NVec3 = System.Numerics.Vector3;

namespace PrimalFrontier.Game.World;

/// <summary>
/// Dropped items lying in the world: simulation (core <see cref="ItemEntityPhysics"/>), a spinning
/// visual per entity, magnet pickup into the player's inventory, merging of nearby identical stacks
/// and despawning. Entities in unloaded columns are frozen until their terrain returns.
/// </summary>
public partial class ItemEntityManager : Node3D
{
    public const double DespawnSeconds = 300;
    public const double DefaultPickupDelay = 0.4;
    public const double ThrownPickupDelay = 1.5;
    public const float MagnetRadius = 2.2f;
    public const float CollectRadius = 0.75f;
    public const int MaxEntities = 400;

    public sealed class Entity
    {
        public ItemStack Stack;
        public readonly ItemEntityState State = new();
        public Node3D Visual;
        public float Spin;
    }

    private readonly List<Entity> _entities = new();
    private VoxelWorldData _world;
    private VoxelPhysics _physics;
    private BlockRegistry _blocks;
    private ItemRegistry _items;
    private BlockArt _art;
    private PlayerController _player;
    private PlayerInventory _inventory;
    private double _mergeTimer;

    public IReadOnlyList<Entity> Entities => _entities;
    public int Count => _entities.Count;
    public long PickedUp { get; private set; }

    /// <summary>Raised when the player collects items (item, count).</summary>
    public event Action<ItemStack> Collected;

    public void Init(VoxelWorldData world, BlockRegistry blocks, ItemRegistry items, BlockArt art, PlayerController player, PlayerInventory inventory)
    {
        _world = world;
        _blocks = blocks;
        _items = items;
        _art = art;
        _player = player;
        _inventory = inventory;
        _physics = new VoxelPhysics(world, blocks);
    }

    public Entity Spawn(ItemStack stack, NVec3 position, NVec3 velocity, double pickupDelay = DefaultPickupDelay, double age = 0)
    {
        if (stack.IsEmpty) return null;
        if (_entities.Count >= MaxEntities) Remove(OldestIndex());
        var e = new Entity { Stack = stack, Spin = GD.Randf() * Mathf.Tau };
        e.State.Position = position;
        e.State.Velocity = velocity;
        e.State.PickupDelay = pickupDelay;
        e.State.Age = age;
        e.Visual = new Node3D();
        var visual = _art.CreateItemVisual(stack.Item, 0.25f);
        visual.Position = new Vector3(0, 0.125f, 0);
        e.Visual.AddChild(visual);
        if (stack.Count > 1 && !_items[stack.Item].IsTool)
        {
            // A second copy hints at a stack.
            var extra = _art.CreateItemVisual(stack.Item, 0.25f);
            extra.Position = new Vector3(0.06f, 0.17f, 0.05f);
            e.Visual.AddChild(extra);
        }
        AddChild(e.Visual);
        _entities.Add(e);
        UpdateVisual(e, 0);
        return e;
    }

    /// <summary>Spawns the stack at a block centre with a small random pop (block breaking).</summary>
    public void SpawnFromBlock(ItemStack stack, int x, int y, int z)
    {
        var v = new NVec3((GD.Randf() - 0.5f) * 2.2f, 3.2f + GD.Randf(), (GD.Randf() - 0.5f) * 2.2f);
        Spawn(stack, new NVec3(x + 0.5f, y + 0.3f, z + 0.5f), v);
    }

    /// <summary>Throws a stack from the player's eyes along the view direction.</summary>
    public void Throw(ItemStack stack, NVec3 eye, NVec3 direction)
    {
        var dir = NVec3.Normalize(direction);
        Spawn(stack, eye - new NVec3(0, 0.3f, 0) + dir * 0.4f, dir * 5.5f + new NVec3(0, 1.8f, 0), ThrownPickupDelay);
    }

    private int OldestIndex()
    {
        int idx = 0;
        for (int i = 1; i < _entities.Count; i++) if (_entities[i].State.Age > _entities[idx].State.Age) idx = i;
        return idx;
    }

    private void Remove(int index)
    {
        _entities[index].Visual.QueueFree();
        _entities.RemoveAt(index);
    }

    public void Clear()
    {
        for (int i = _entities.Count - 1; i >= 0; i--) Remove(i);
    }

    private bool ColumnLoaded(NVec3 p) =>
        _world.HasColumn((int)MathF.Floor(p.X) >> ChunkShift, (int)MathF.Floor(p.Z) >> ChunkShift);

    public override void _Process(double delta)
    {
        if (_world == null) return;
        float dt = Math.Min((float)delta, 0.1f);
        var center = _player.Feet + new NVec3(0, 0.9f, 0);
        for (int i = _entities.Count - 1; i >= 0; i--)
        {
            var e = _entities[i];
            var s = e.State;
            if (!ColumnLoaded(s.Position)) continue; // frozen until the terrain is back
            if (s.Age > DespawnSeconds)
            {
                Remove(i);
                continue;
            }
            // Magnet: items drift toward a nearby player once their pickup delay is over.
            var itemCenter = s.Position + new NVec3(0, 0.125f, 0);
            var toPlayer = center - itemCenter;
            float dist = toPlayer.Length();
            bool canCollect = s.PickupDelay <= 0 && !_player.Frozen;
            if (canCollect && dist < CollectRadius + 0.3f)
            {
                var left = _inventory.Add(e.Stack);
                int got = e.Stack.Count - left.Count;
                if (got > 0)
                {
                    PickedUp += got;
                    Collected?.Invoke(e.Stack.WithCount(got));
                }
                if (left.IsEmpty)
                {
                    Remove(i);
                    continue;
                }
                e.Stack = left;
            }
            if (canCollect && dist < MagnetRadius && dist > 0.01f && _inventory.HasRoomFor(e.Stack))
            {
                // Magnet: home straight in (ignoring friction) so pickup works at any frame rate.
                float step = Math.Min(dist, (4f + (MagnetRadius - dist) * 4f) * dt);
                s.Position += toPlayer / dist * step;
                s.Velocity = NVec3.Zero;
                s.OnGround = false;
                s.Age += dt;
            }
            else
            {
                ItemEntityPhysics.Step(s, _physics, _world, _blocks, dt);
            }
            if (s.Position.Y < -32) // fell out of the world
            {
                Remove(i);
                continue;
            }
            UpdateVisual(e, dt);
        }
        _mergeTimer -= delta;
        if (_mergeTimer <= 0)
        {
            _mergeTimer = 0.5;
            MergeNearby();
        }
    }

    private static void UpdateVisual(Entity e, float dt)
    {
        e.Spin += dt * 1.8f;
        float bob = MathF.Sin((float)e.State.Age * 2.6f) * 0.05f + 0.06f;
        e.Visual.Position = new Vector3(e.State.Position.X, e.State.Position.Y + bob, e.State.Position.Z);
        e.Visual.Rotation = new Vector3(0, e.Spin, 0);
    }

    private void MergeNearby()
    {
        for (int i = 0; i < _entities.Count; i++)
        {
            var a = _entities[i];
            int max = _items[a.Stack.Item].MaxStack;
            if (a.Stack.Count >= max) continue;
            for (int j = _entities.Count - 1; j > i; j--)
            {
                var b = _entities[j];
                if (!a.Stack.CanMergeWith(b.Stack)) continue;
                if (NVec3.DistanceSquared(a.State.Position, b.State.Position) > 1f) continue;
                int move = Math.Min(max - a.Stack.Count, b.Stack.Count);
                if (move <= 0) break;
                a.Stack.Count += move;
                a.State.Age = Math.Min(a.State.Age, b.State.Age);
                b.Stack = b.Stack.WithCount(b.Stack.Count - move);
                if (b.Stack.IsEmpty) Remove(j);
            }
        }
    }
}
