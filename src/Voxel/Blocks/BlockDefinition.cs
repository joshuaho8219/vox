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
    public string CollisionShape { get; internal set; } = "full";
    public string Material { get; internal set; } = "";
    public float TemperatureConductivity { get; internal set; } = 0.5f;
    public string Placement { get; internal set; } = "";
    public IReadOnlyList<BlockDrop> Drops { get; internal set; } = new List<BlockDrop>();

    /// <summary>Texture-array layer per face, indexed by <see cref="BlockFace"/>.</summary>
    public int[] FaceLayers { get; } = new int[6];

    /// <summary>Texture names per face (resolved to layers by the registry).</summary>
    internal string[] FaceTextures { get; } = new string[6];

    public bool IsAir => Id == 0;

    public override string ToString() => $"{Name}#{Id}";
}
