using System;
using System.Numerics;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Physics;
using PrimalFrontier.Voxel.World;

namespace PrimalFrontier.Voxel.Gameplay;

/// <summary>State of one dropped item lying in the world (engine independent, so it is unit tested).</summary>
public sealed class ItemEntityState
{
    public Vector3 Position; // bottom centre
    public Vector3 Velocity;
    public bool OnGround;
    public double Age;
    public double PickupDelay;
}

/// <summary>Simple dropped-item motion: gravity, drag, ground friction, buoyancy in water and voxel collision.</summary>
public static class ItemEntityPhysics
{
    public const float Size = 0.25f;
    public const float Gravity = 20f;
    public const float MaxFallSpeed = 30f;

    public static void Step(ItemEntityState e, VoxelPhysics physics, IBlockAccess world, BlockRegistry reg, float dt)
    {
        var v = e.Velocity;
        bool inWater = world.TryGetBlock((int)MathF.Floor(e.Position.X), (int)MathF.Floor(e.Position.Y + Size * 0.5f), (int)MathF.Floor(e.Position.Z), out ushort id)
                       && reg.RenderOf[id] == BlockRenderType.Liquid;
        if (inWater)
        {
            v.Y += (2.5f - v.Y * 2f) * dt; // drift up to the surface
            float kw = MathF.Exp(-3f * dt);
            v.X *= kw;
            v.Z *= kw;
        }
        else
        {
            v.Y = Math.Max(v.Y - Gravity * dt, -MaxFallSpeed);
            float drag = e.OnGround ? 10f : 0.5f;
            float k = MathF.Exp(-drag * dt); // frame-rate independent
            v.X *= k;
            v.Z *= k;
        }
        var box = Aabb.FromFeet(e.Position, Size, Size);
        // An item spawned inside a block (e.g. a block placed over it) is pushed up out of it.
        if (physics.Overlaps(box))
        {
            e.Position.Y = MathF.Floor(e.Position.Y) + 1.001f;
            e.Velocity = Vector3.Zero;
            return;
        }
        physics.Move(ref box, v * dt, out var flags);
        e.Position = new Vector3((box.Min.X + box.Max.X) * 0.5f, box.Min.Y, (box.Min.Z + box.Max.Z) * 0.5f);
        if ((flags & CollisionFlags.X) != 0) v.X = -v.X * 0.2f;
        if ((flags & CollisionFlags.Z) != 0) v.Z = -v.Z * 0.2f;
        e.OnGround = (flags & CollisionFlags.Ground) != 0;
        if (e.OnGround || (flags & CollisionFlags.Ceiling) != 0) v.Y = 0;
        e.Velocity = v;
        e.Age += dt;
        e.PickupDelay = Math.Max(0, e.PickupDelay - dt);
    }
}
