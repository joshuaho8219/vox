using System;
using System.Numerics;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.World;

namespace PrimalFrontier.Voxel.Physics;

/// <summary>Axis-aligned box in world space.</summary>
public struct Aabb
{
    public Vector3 Min;
    public Vector3 Max;

    public Aabb(Vector3 min, Vector3 max)
    {
        Min = min;
        Max = max;
    }

    /// <summary>Box with its bottom-centre at <paramref name="feet"/>.</summary>
    public static Aabb FromFeet(Vector3 feet, float width, float height)
    {
        float hw = width * 0.5f;
        return new Aabb(new Vector3(feet.X - hw, feet.Y, feet.Z - hw), new Vector3(feet.X + hw, feet.Y + height, feet.Z + hw));
    }

    public Aabb Offset(Vector3 d) => new(Min + d, Max + d);

    public bool Intersects(in Aabb o) =>
        Min.X < o.Max.X && Max.X > o.Min.X && Min.Y < o.Max.Y && Max.Y > o.Min.Y && Min.Z < o.Max.Z && Max.Z > o.Min.Z;
}

[Flags]
public enum CollisionFlags
{
    None = 0,
    X = 1,
    Y = 2,
    Z = 4,
    Ground = 8,
    Ceiling = 16,
}

/// <summary>
/// Collision against the voxel grid without any physics-engine bodies: the box is moved one axis at a
/// time and clipped against every solid block it would overlap. Unloaded columns count as solid, so
/// entities can never fall through terrain that has not been generated yet.
/// </summary>
public sealed class VoxelPhysics
{
    private const float Epsilon = 1e-4f;
    private readonly IBlockAccess _world;
    private readonly bool[] _solid;

    public VoxelPhysics(IBlockAccess world, BlockRegistry registry)
    {
        _world = world;
        _solid = registry.SolidOf;
    }

    /// <summary>True if the block at the position blocks movement (unloaded counts as blocking).</summary>
    public bool IsBlocking(int x, int y, int z)
    {
        if (y < 0) return true;
        if (!_world.TryGetBlock(x, y, z, out ushort id)) return true;
        return _solid[id];
    }

    public bool IsLoaded(int x, int z) => _world.TryGetBlock(x, 0, z, out _);

    /// <summary>True if any blocking cell overlaps the box.</summary>
    public bool Overlaps(in Aabb box)
    {
        int x0 = FloorI(box.Min.X + Epsilon), x1 = FloorI(box.Max.X - Epsilon);
        int y0 = FloorI(box.Min.Y + Epsilon), y1 = FloorI(box.Max.Y - Epsilon);
        int z0 = FloorI(box.Min.Z + Epsilon), z1 = FloorI(box.Max.Z - Epsilon);
        for (int y = y0; y <= y1; y++)
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            if (IsBlocking(x, y, z)) return true;
        return false;
    }

    /// <summary>Moves the box by <paramref name="motion"/>, resolving collisions. Returns the applied motion.</summary>
    public Vector3 Move(ref Aabb box, Vector3 motion, out CollisionFlags flags)
    {
        flags = CollisionFlags.None;
        Vector3 requested = motion;

        // Large steps are subdivided so nothing tunnels through a 1 m block.
        float maxComponent = MathF.Max(MathF.Abs(motion.X), MathF.Max(MathF.Abs(motion.Y), MathF.Abs(motion.Z)));
        int steps = Math.Max(1, (int)MathF.Ceiling(maxComponent / 0.45f));
        Vector3 step = motion / steps;
        Vector3 total = Vector3.Zero;
        for (int i = 0; i < steps; i++)
        {
            float dy = ClipY(box, step.Y);
            box = box.Offset(new Vector3(0, dy, 0));
            float dx = ClipX(box, step.X);
            box = box.Offset(new Vector3(dx, 0, 0));
            float dz = ClipZ(box, step.Z);
            box = box.Offset(new Vector3(0, 0, dz));
            total += new Vector3(dx, dy, dz);
            if (MathF.Abs(dy - step.Y) > 1e-6f) { flags |= CollisionFlags.Y; step.Y = 0; }
            if (MathF.Abs(dx - step.X) > 1e-6f) { flags |= CollisionFlags.X; step.X = 0; }
            if (MathF.Abs(dz - step.Z) > 1e-6f) { flags |= CollisionFlags.Z; step.Z = 0; }
        }
        if ((flags & CollisionFlags.Y) != 0)
        {
            if (requested.Y < 0) flags |= CollisionFlags.Ground;
            else if (requested.Y > 0) flags |= CollisionFlags.Ceiling;
        }
        return total;
    }

    private float ClipY(in Aabb box, float dy)
    {
        if (dy == 0) return 0;
        int x0 = FloorI(box.Min.X + Epsilon), x1 = FloorI(box.Max.X - Epsilon);
        int z0 = FloorI(box.Min.Z + Epsilon), z1 = FloorI(box.Max.Z - Epsilon);
        if (dy < 0)
        {
            int yStart = FloorI(box.Min.Y - Epsilon), yEnd = FloorI(box.Min.Y + dy);
            for (int y = yStart; y >= yEnd; y--)
            {
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (IsBlocking(x, y, z))
                        return MathF.Max(dy, (y + 1) - box.Min.Y);
                }
            }
        }
        else
        {
            int yStart = FloorI(box.Max.Y + Epsilon), yEnd = FloorI(box.Max.Y + dy);
            for (int y = yStart; y <= yEnd; y++)
            {
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (IsBlocking(x, y, z))
                        return MathF.Min(dy, y - box.Max.Y);
                }
            }
        }
        return dy;
    }

    private float ClipX(in Aabb box, float dx)
    {
        if (dx == 0) return 0;
        int y0 = FloorI(box.Min.Y + Epsilon), y1 = FloorI(box.Max.Y - Epsilon);
        int z0 = FloorI(box.Min.Z + Epsilon), z1 = FloorI(box.Max.Z - Epsilon);
        if (dx < 0)
        {
            int start = FloorI(box.Min.X - Epsilon), end = FloorI(box.Min.X + dx);
            for (int x = start; x >= end; x--)
                for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    if (IsBlocking(x, y, z)) return MathF.Max(dx, (x + 1) - box.Min.X);
        }
        else
        {
            int start = FloorI(box.Max.X + Epsilon), end = FloorI(box.Max.X + dx);
            for (int x = start; x <= end; x++)
                for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    if (IsBlocking(x, y, z)) return MathF.Min(dx, x - box.Max.X);
        }
        return dx;
    }

    private float ClipZ(in Aabb box, float dz)
    {
        if (dz == 0) return 0;
        int y0 = FloorI(box.Min.Y + Epsilon), y1 = FloorI(box.Max.Y - Epsilon);
        int x0 = FloorI(box.Min.X + Epsilon), x1 = FloorI(box.Max.X - Epsilon);
        if (dz < 0)
        {
            int start = FloorI(box.Min.Z - Epsilon), end = FloorI(box.Min.Z + dz);
            for (int z = start; z >= end; z--)
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (IsBlocking(x, y, z)) return MathF.Max(dz, (z + 1) - box.Min.Z);
        }
        else
        {
            int start = FloorI(box.Max.Z + Epsilon), end = FloorI(box.Max.Z + dz);
            for (int z = start; z <= end; z++)
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (IsBlocking(x, y, z)) return MathF.Min(dz, z - box.Max.Z);
        }
        return dz;
    }

    public static int FloorI(float v) => (int)MathF.Floor(v);
}

/// <summary>Result of a voxel raycast.</summary>
public struct VoxelHit
{
    public int X, Y, Z;
    /// <summary>Face normal of the entered face (points back toward the ray origin).</summary>
    public int NX, NY, NZ;
    public float Distance;
    public ushort Block;
}

public static class VoxelRaycast
{
    /// <summary>
    /// Amanatides-Woo grid traversal. Returns the first block for which <paramref name="hits"/> is true.
    /// </summary>
    public static bool Cast(IBlockAccess world, Vector3 origin, Vector3 direction, float maxDistance,
        Func<ushort, bool> hits, out VoxelHit hit)
    {
        hit = default;
        if (direction.LengthSquared() < 1e-12f) return false;
        direction = Vector3.Normalize(direction);
        int x = (int)MathF.Floor(origin.X), y = (int)MathF.Floor(origin.Y), z = (int)MathF.Floor(origin.Z);
        int stepX = Math.Sign(direction.X), stepY = Math.Sign(direction.Y), stepZ = Math.Sign(direction.Z);
        float tDeltaX = stepX != 0 ? MathF.Abs(1f / direction.X) : float.PositiveInfinity;
        float tDeltaY = stepY != 0 ? MathF.Abs(1f / direction.Y) : float.PositiveInfinity;
        float tDeltaZ = stepZ != 0 ? MathF.Abs(1f / direction.Z) : float.PositiveInfinity;
        float tMaxX = stepX > 0 ? (x + 1 - origin.X) * tDeltaX : stepX < 0 ? (origin.X - x) * tDeltaX : float.PositiveInfinity;
        float tMaxY = stepY > 0 ? (y + 1 - origin.Y) * tDeltaY : stepY < 0 ? (origin.Y - y) * tDeltaY : float.PositiveInfinity;
        float tMaxZ = stepZ > 0 ? (z + 1 - origin.Z) * tDeltaZ : stepZ < 0 ? (origin.Z - z) * tDeltaZ : float.PositiveInfinity;
        int nx = 0, ny = 0, nz = 0;
        float t = 0;
        while (t <= maxDistance)
        {
            if (world.TryGetBlock(x, y, z, out ushort id) && hits(id))
            {
                hit = new VoxelHit { X = x, Y = y, Z = z, NX = nx, NY = ny, NZ = nz, Distance = t, Block = id };
                return true;
            }
            if (tMaxX < tMaxY && tMaxX < tMaxZ)
            {
                x += stepX; t = tMaxX; tMaxX += tDeltaX; nx = -stepX; ny = 0; nz = 0;
            }
            else if (tMaxY < tMaxZ)
            {
                y += stepY; t = tMaxY; tMaxY += tDeltaY; nx = 0; ny = -stepY; nz = 0;
            }
            else
            {
                z += stepZ; t = tMaxZ; tMaxZ += tDeltaZ; nx = 0; ny = 0; nz = -stepZ;
            }
        }
        return false;
    }
}
