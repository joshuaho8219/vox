using System.Collections.Generic;

namespace PrimalFrontier.Voxel.Blocks;

public enum BlockRenderType : byte
{
    None = 0,
    Cube = 1,
    Leaves = 2,
    Cross = 3,
    Liquid = 4,
}

public enum BlockFace : byte
{
    PosX = 0,
    NegX = 1,
    PosY = 2,
    NegY = 3,
    PosZ = 4,
    NegZ = 5,
}

public sealed class BlockDrop
{
    public string Item { get; set; } = "";
    public int Count { get; set; } = 1;
    public float Chance { get; set; } = 1f;
}

/// <summary>
/// Immutable-after-load description of one block type. All gameplay data is read from data/blocks.json;
/// fields not used yet by Phase 1 systems (hardness, drops, ...) are loaded so later phases can rely on them.
/// </summary>
public sealed class BlockDefinition
{
    public ushort Id { get; internal set; }
    public string Name { get; internal set; } = "";
    public string DisplayName { get; internal set; } = "";
    public BlockRenderType Render { get; internal set; }

    /// <summary>Has collision for entities.</summary>
    public bool Solid { get; internal set; } = true;

    /// <summary>Fully hides the faces of neighbouring blocks.</summary>
    public bool Opaque { get; internal set; } = true;

    /// <summary>Darkens neighbouring vertices for ambient occlusion.</summary>
    public bool OccludesLight { get; internal set; } = true;

    /// <summary>Faces between two blocks of this same type are culled (leaves, water, glass).</summary>
    public bool CullsSelf { get; internal set; } = true;

    public bool Replaceable { get; internal set; }
    public float Hardness { get; internal set; }
    public int Durability { get; internal set; }
    public string HarvestTool { get; internal set; } = "";
    public int HarvestTier { get; internal set; }
    public byte LightEmission { get; internal set; }
    public int Flammability { get; internal set; }
    public bool Gravity { get; internal set; }

    /// <summary>Breaks when the block below stops being solid (plants). Defaults to true for cross-rendered blocks.</summary>
    public bool NeedsSupport { get; internal set; }
    public string CollisionShape { get; internal set; } = "full";
    public string Material { get; internal set; } = "";
    public float TemperatureConductivity { get; internal set; } = 0.5f;
    public string Placement { get; internal set; } = "";
    public IReadOnlyList<BlockDrop> Drops { get; internal set; } = new List<BlockDrop>();

    /// <summary>Content tags (e.g. "planks", "logs") used by recipes as "#tag"; inherited by the block's item.</summary>
    public IReadOnlyList<string> Tags { get; internal set; } = System.Array.Empty<string>();

    /// <summary>False for blocks that never exist as an inventory item (air, liquids, or "item": false).</summary>
    public bool HasItem { get; internal set; } = true;

    /// <summary>True when blocks.json gives no "drops" list: the block drops itself (its item).</summary>
    public bool DropsSelf { get; internal set; } = true;

    /// <summary>
    /// Name of the item this block is collected/placed as. Orientation variants (e.g. "oak_log[x]")
    /// share their base block's item so the hotbar never fills with rotated copies.
    /// </summary>
    public string ItemName { get; internal set; } = "";

    /// <summary>Id of the item block (the base block for variants, otherwise this block).</summary>
    public ushort ItemBlock { get; internal set; }

    /// <summary>For "axis" placement blocks: the variants used when placed along X and Z (Y uses the base block).</summary>
    public ushort AxisX { get; internal set; }
    public ushort AxisZ { get; internal set; }

    public bool IsVariant => ItemBlock != Id;

    /// <summary>Crafting station the block opens when used ("workbench", "furnace"); empty for none.</summary>
    public string Station { get; internal set; } = "";
    public bool IsStation => Station.Length > 0;

    /// <summary>For "facing" placement blocks: the variants whose front faces north, east, south, west (index 0..3).</summary>
    public ushort[] FacingVariants { get; internal set; }

    /// <summary>Direction this block's front faces (0 = north/-Z, 1 = east/+X, 2 = south/+Z, 3 = west/-X).</summary>
    public int Facing { get; internal set; }

    /// <summary>Texture-array layer per face, indexed by <see cref="BlockFace"/>.</summary>
    public int[] FaceLayers { get; private set; } = new int[6];

    /// <summary>Texture names per face (resolved to layers by the registry).</summary>
    internal string[] FaceTextures { get; private set; } = new string[6];

    internal BlockDefinition CloneAs(string name)
    {
        var c = (BlockDefinition)MemberwiseClone();
        c.Name = name;
        c.FaceLayers = new int[6];
        c.FaceTextures = (string[])FaceTextures.Clone();
        c.FacingVariants = null;
        return c;
    }

    public bool IsAir => Id == 0;

    public override string ToString() => $"{Name}#{Id}";
}
