using PrimalFrontier.Voxel.Blocks;

namespace PrimalFrontier.Voxel.Items;

/// <summary>
/// How long a block takes to break with a given item and whether it drops anything.
///   base time = hardness × 1.5 s (bare hands)
///   matching tool type: divided by the tool's mining speed
///   block needs a tier (harvestTier &gt; 0) the tool does not reach: × 10/3 and no drops
/// </summary>
public static class HarvestRules
{
    public const float SecondsPerHardness = 1.5f;
    public const float WrongToolPenalty = 10f / 3f;

    public readonly struct Result
    {
        public readonly float Seconds;   // negative = unbreakable
        public readonly bool Drops;
        public readonly bool ToolMatches;

        public Result(float seconds, bool drops, bool toolMatches)
        {
            Seconds = seconds;
            Drops = drops;
            ToolMatches = toolMatches;
        }

        public bool Unbreakable => Seconds < 0;
    }

    public static bool ToolMatches(BlockDefinition block, ItemDefinition tool) =>
        tool != null && tool.IsTool && block.HarvestTool.Length > 0 && tool.ToolType == block.HarvestTool;

    public static bool CanHarvest(BlockDefinition block, ItemDefinition tool) =>
        block.HarvestTier <= 0 || (ToolMatches(block, tool) && tool.ToolTier >= block.HarvestTier);

    public static Result Evaluate(BlockDefinition block, ItemDefinition tool)
    {
        if (block.Hardness < 0) return new Result(-1f, false, false);
        bool matches = ToolMatches(block, tool);
        bool harvest = CanHarvest(block, tool);
        float t = block.Hardness * SecondsPerHardness;
        if (matches) t /= tool.MiningSpeed;
        if (!harvest) t *= WrongToolPenalty;
        return new Result(t, harvest, matches);
    }

    /// <summary>Durability cost of breaking the block with the item (0 for instant-break blocks and non-tools).</summary>
    public static int WearFor(BlockDefinition block, ItemDefinition tool) =>
        tool != null && tool.HasDurability && block.Hardness > 0 ? 1 : 0;
}
