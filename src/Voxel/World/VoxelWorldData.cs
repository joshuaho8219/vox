using System.Collections.Generic;
using System.Runtime.CompilerServices;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Voxel.World;

/// <summary>
/// The set of loaded chunk columns. Owned by the main (simulation) thread: only that thread adds,
/// removes or edits. Worker threads receive direct column references for the jobs they run.
/// </summary>
public sealed class VoxelWorldData : IBlockAccess
{
    private readonly Dictionary<long, ChunkColumn> _columns = new();

    // One-entry cache: physics and raycasts hit the same column repeatedly.
    private ChunkColumn _lastColumn;

    public int ColumnCount => _columns.Count;
    public IEnumerable<ChunkColumn> Columns => _columns.Values;

    public bool TryGetColumn(int cx, int cz, out ChunkColumn column)
    {
        var last = _lastColumn;
        if (last != null && last.CX == cx && last.CZ == cz)
        {
            column = last;
            return true;
        }
        if (_columns.TryGetValue(ColumnKey(cx, cz), out column))
        {
            _lastColumn = column;
            return true;
        }
        return false;
    }

    public bool HasColumn(int cx, int cz) => _columns.ContainsKey(ColumnKey(cx, cz));

    public void Add(ChunkColumn column) => _columns[column.Key] = column;

    public bool Remove(int cx, int cz)
    {
        if (_lastColumn != null && _lastColumn.CX == cx && _lastColumn.CZ == cz) _lastColumn = null;
        return _columns.Remove(ColumnKey(cx, cz));
    }

    public void Clear()
    {
        _columns.Clear();
        _lastColumn = null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetBlock(int x, int y, int z, out ushort id)
    {
        if (!TryGetColumn(x >> ChunkShift, z >> ChunkShift, out var col))
        {
            id = 0;
            return false;
        }
        id = (uint)y < WorldHeight ? col.Chunks[y >> ChunkShift].Get(x & ChunkMask, y & ChunkMask, z & ChunkMask) : (ushort)0;
        return true;
    }

    /// <summary>Returns air for unloaded positions.</summary>
    public ushort GetBlock(int x, int y, int z) => TryGetBlock(x, y, z, out var id) ? id : (ushort)0;

    /// <summary>
    /// Sets a block (main thread only), keeping the column's height map and top chunk current and
    /// counting the edit for persistence. Returns the chunk that changed, or null.
    /// </summary>
    public ChunkData SetBlock(int x, int y, int z, ushort id)
    {
        if ((uint)y >= WorldHeight) return null;
        if (!TryGetColumn(x >> ChunkShift, z >> ChunkShift, out var col)) return null;
        var chunk = col.Chunks[y >> ChunkShift];
        int lx = x & ChunkMask, lz = z & ChunkMask;
        if (chunk.Get(lx, y & ChunkMask, lz) == id) return null;
        chunk.Set(lx, y & ChunkMask, lz, id);
        chunk.Modified = true;
        col.Edits++;
        int cy = y >> ChunkShift;
        if (id != 0 && cy > col.TopChunk) col.TopChunk = cy;

        int hi = lx | (lz << ChunkShift);
        if (id != 0 && y > col.HeightMap[hi]) col.HeightMap[hi] = (short)y;
        else if (id == 0 && y == col.HeightMap[hi])
        {
            int h = y - 1;
            while (h > 0 && col.GetLocal(lx, h, lz) == 0) h--;
            col.HeightMap[hi] = (short)h;
        }
        return chunk;
    }

    public long EstimateMemoryBytes()
    {
        long total = 0;
        foreach (var c in _columns.Values) total += c.MemoryBytes;
        return total;
    }
}
