using System;
using System.Collections.Generic;

namespace PrimalFrontier.Voxel.Items;

/// <summary>Procedural icon recipe for non-block items (see <see cref="Textures.ItemIconGenerator"/>).</summary>
public sealed class ItemIconSpec
{
    public string Shape { get; set; } = "lump";
    public (byte R, byte G, byte B)[] Colors { get; set; } = Array.Empty<(byte, byte, byte)>();
    public (byte R, byte G, byte B)[] Handle { get; set; } = Array.Empty<(byte, byte, byte)>();
    public (byte R, byte G, byte B)? Binding { get; set; }
}

/// <summary>Armour slot an item can be worn in.</summary>
public enum EquipSlot : byte { None = 0, Head = 1, Body = 2, Legs = 3, Feet = 4 }

/// <summary>
/// One item type. Block items are generated from the block registry (same name as the block);
/// everything else comes from data/items.json. Id 0 is "nothing".
/// </summary>
public sealed class ItemDefinition
{
    public ushort Id { get; internal set; }
    public string Name { get; internal set; } = "";
    public string DisplayName { get; internal set; } = "";
    public int MaxStack { get; internal set; } = 64;

    /// <summary>Block placed by this item (0 for non-block items).</summary>
    public ushort Block { get; internal set; }
    public bool IsBlock => Block != 0;

    /// <summary>Tool type matched against a block's harvestTool ("pickaxe", "axe", "shovel"); empty for non-tools.</summary>
    public string ToolType { get; internal set; } = "";
    public int ToolTier { get; internal set; }
    /// <summary>Uses before the tool breaks (0 = no durability).</summary>
    public int Durability { get; internal set; }
    /// <summary>Break-speed multiplier on blocks whose harvest tool matches.</summary>
    public float MiningSpeed { get; internal set; } = 1f;

    /// <summary>Armour slot (None for items that cannot be worn).</summary>
    public EquipSlot ArmorSlot { get; internal set; }
    /// <summary>Damage reduction points while worn (used by the survival stats from Phase 5).</summary>
    public float Defense { get; internal set; }
    public bool IsArmor => ArmorSlot != EquipSlot.None;

    public bool IsTool => ToolType.Length > 0;
    public bool HasDurability => Durability > 0;

    public IReadOnlyList<string> Tags { get; internal set; } = Array.Empty<string>();
    public ItemIconSpec Icon { get; internal set; }

    public bool HasTag(string tag)
    {
        foreach (var t in Tags) if (t == tag) return true;
        return false;
    }
}
