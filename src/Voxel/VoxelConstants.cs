namespace PrimalFrontier.Voxel;

/// <summary>Fundamental world dimensions. Blocks are 1x1x1 m; chunks are 32^3 blocks.</summary>
public static class VoxelConstants
{
    public const int ChunkSize = 32;
    public const int ChunkShift = 5;
    public const int ChunkMask = ChunkSize - 1;
    public const int ChunkVolume = ChunkSize * ChunkSize * ChunkSize;

    public const int WorldHeight = 512;
    public const int ChunksPerColumn = WorldHeight / ChunkSize; // 16

    public const int SeaLevel = 96;

    /// <summary>Packs a column coordinate into a dictionary key.</summary>
    public static long ColumnKey(int cx, int cz) => ((long)cx << 32) | (uint)cz;

    public static int KeyX(long key) => (int)(key >> 32);
    public static int KeyZ(long key) => (int)(key & 0xFFFFFFFFL);

    /// <summary>Floor division by chunk size that is correct for negative coordinates.</summary>
    public static int ToChunk(int world) => world >> ChunkShift;

    public static int ToLocal(int world) => world & ChunkMask;
}
