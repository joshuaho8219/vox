using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Voxel.World;

/// <summary>A full-height stack of 16 chunks plus per-column metadata produced by generation.</summary>
public sealed class ChunkColumn
{
    public int CX { get; }
    public int CZ { get; }
    public ChunkData[] Chunks { get; } = new ChunkData[ChunksPerColumn];

    /// <summary>Surface height (y of the top terrain block) for each x,z (index x | z &lt;&lt; 5).</summary>
    public short[] HeightMap { get; } = new short[ChunkSize * ChunkSize];

    /// <summary>Generation-time biome/surface id for each x,z.</summary>
    public byte[] Biomes { get; } = new byte[ChunkSize * ChunkSize];

    /// <summary>Highest chunk index (inclusive) that contains any non-air block.</summary>
    public int TopChunk { get; set; }

    /// <summary>Number of player/world edits applied since the column was loaded (main thread only).</summary>
    public int Edits { get; set; }

    /// <summary>Value of <see cref="Edits"/> when the column was last written to the save.</summary>
    public int SavedEdits { get; set; }

    public bool HasUnsavedEdits => Edits != SavedEdits;

    public ChunkColumn(int cx, int cz)
    {
        CX = cx;
        CZ = cz;
    }

    public long Key => ColumnKey(CX, CZ);

    public ushort GetLocal(int x, int y, int z)
    {
        if ((uint)y >= WorldHeight) return 0;
        return Chunks[y >> ChunkShift].Get(x, y & ChunkMask, z);
    }

    public int SurfaceHeight(int x, int z) => HeightMap[x | (z << ChunkShift)];

    public long MemoryBytes
    {
        get
        {
            long total = 3 * 1024;
            foreach (var c in Chunks) total += c?.MemoryBytes ?? 0;
            return total;
        }
    }
}
