using System;
using System.Runtime.CompilerServices;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Voxel.World;

/// <summary>
/// Block storage for one 32^3 chunk. Chunks that contain a single block type (all air, all stone)
/// store no array at all, which keeps the memory cost of a 512-block-tall world small.
/// Index layout: x | z &lt;&lt; 5 | y &lt;&lt; 10 (y-major so vertical scans are cache friendly per layer).
/// </summary>
public sealed class ChunkData
{
    private ushort[] _blocks;
    private ushort _uniform;

    public int CX { get; }
    public int CY { get; }
    public int CZ { get; }

    /// <summary>Incremented on every modification; mesh results carry the version they were built from.</summary>
    public int Version { get; private set; }

    /// <summary>True when modified by the player since generation (must be persisted).</summary>
    public bool Modified { get; set; }

    public ChunkData(int cx, int cy, int cz, ushort fill = 0)
    {
        CX = cx;
        CY = cy;
        CZ = cz;
        _uniform = fill;
    }

    public bool IsUniform => _blocks == null;
    public ushort UniformBlock => _uniform;
    public bool IsEmpty => _blocks == null && _uniform == 0;

    /// <summary>Raw block array, or null when uniform. Callers must not mutate.</summary>
    public ushort[] RawBlocks => _blocks;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Index(int x, int y, int z) => x | (z << ChunkShift) | (y << (ChunkShift * 2));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort Get(int x, int y, int z) => _blocks == null ? _uniform : _blocks[Index(x, y, z)];

    public void Set(int x, int y, int z, ushort id)
    {
        if (_blocks == null)
        {
            if (id == _uniform) return;
            _blocks = new ushort[ChunkVolume];
            if (_uniform != 0) Array.Fill(_blocks, _uniform);
        }
        _blocks[Index(x, y, z)] = id;
        Version++;
    }

    /// <summary>Fast write used during generation (does not bump the version).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetRaw(int index, ushort id) => _blocks[index] = id;

    internal void EnsureArray()
    {
        if (_blocks != null) return;
        _blocks = new ushort[ChunkVolume];
        if (_uniform != 0) Array.Fill(_blocks, _uniform);
    }

    /// <summary>Releases the array if every block is identical.</summary>
    public void Compact()
    {
        if (_blocks == null) return;
        ushort first = _blocks[0];
        var span = _blocks.AsSpan();
        if (span.IndexOfAnyExcept(first) >= 0) return;
        _uniform = first;
        _blocks = null;
    }

    public long MemoryBytes => _blocks == null ? 64 : 64 + ChunkVolume * sizeof(ushort);
}
