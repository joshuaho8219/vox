namespace PrimalFrontier.Voxel.World;

/// <summary>Read access to world blocks in world coordinates.</summary>
public interface IBlockAccess
{
    /// <summary>Returns false if the containing column is not loaded.</summary>
    bool TryGetBlock(int x, int y, int z, out ushort id);
}
