using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PrimalFrontier.Voxel.Blocks;

namespace PrimalFrontier.Voxel.Items;

/// <summary>
/// All item types: one per placeable block (variants such as "oak_log[x]" map to their base block's
/// item) followed by the entries of data/items.json. Ids are assigned at load and are never saved:
/// saves use item names.
/// </summary>
public sealed class ItemRegistry
{
    private readonly List<ItemDefinition> _items = new();
    private readonly Dictionary<string, ItemDefinition> _byName = new(StringComparer.Ordinal);
    private ushort[] _itemOfBlock = Array.Empty<ushort>();

    public BlockRegistry Blocks { get; }
    public IReadOnlyList<ItemDefinition> Items => _items;
    public int Count => _items.Count;
    public ItemDefinition this[ushort id] => _items[id];

    public ItemRegistry(BlockRegistry blocks, string itemsJson)
    {
        Blocks = blocks;
        _items.Add(new ItemDefinition { Id = 0, Name = "", DisplayName = "", MaxStack = 0 });
        _itemOfBlock = new ushort[blocks.Count];
        foreach (var b in blocks.Blocks)
        {
            if (b.Id == 0 || b.IsVariant || !b.HasItem) continue;
            Add(new ItemDefinition
            {
                Name = b.Name,
                DisplayName = b.DisplayName,
                MaxStack = 64,
                Block = b.Id,
                Tags = b.Tags,
            });
        }
        foreach (var b in blocks.Blocks)
            if (b.Id != 0 && _byName.TryGetValue(blocks[b.ItemBlock].Name, out var item) && item.Block == b.ItemBlock)
                _itemOfBlock[b.Id] = item.Id;
        if (itemsJson != null) Load(itemsJson);
    }

    private void Add(ItemDefinition def)
    {
        if (_byName.ContainsKey(def.Name)) throw new InvalidOperationException($"Duplicate item name '{def.Name}'");
        if (_items.Count >= ushort.MaxValue) throw new InvalidOperationException("Too many items");
        def.Id = (ushort)_items.Count;
        _items.Add(def);
        _byName[def.Name] = def;
    }

    public bool TryGet(string name, out ItemDefinition def) => _byName.TryGetValue(name ?? "", out def);

    public ItemDefinition Get(string name) =>
        _byName.TryGetValue(name, out var d) ? d : throw new KeyNotFoundException($"Unknown item '{name}'");

    public ushort IdOf(string name) => Get(name).Id;

    /// <summary>Item for a block id (variants resolve to their base block's item); 0 if the block has no item.</summary>
    public ushort ItemOfBlock(ushort block) => block < _itemOfBlock.Length ? _itemOfBlock[block] : (ushort)0;

    private void Load(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        foreach (var el in doc.RootElement.GetProperty("items").EnumerateArray())
        {
            string name = el.GetProperty("name").GetString();
            var def = new ItemDefinition
            {
                Name = name,
                DisplayName = Str(el, "displayName", name),
                ToolType = Str(el, "tool", ""),
                ToolTier = Int(el, "tier", 0),
                Durability = Int(el, "durability", 0),
                MiningSpeed = Float(el, "speed", 1f),
            };
            if (el.TryGetProperty("armor", out var armor))
            {
                def.ArmorSlot = Str(armor, "slot", "") switch
                {
                    "head" => EquipSlot.Head,
                    "body" => EquipSlot.Body,
                    "legs" => EquipSlot.Legs,
                    "feet" => EquipSlot.Feet,
                    var other => throw new InvalidOperationException($"Item '{name}': unknown armour slot '{other}'"),
                };
                def.Defense = Float(armor, "defense", 0f);
            }
            def.MaxStack = Int(el, "maxStack", def.IsTool || def.HasDurability || def.IsArmor ? 1 : 64);
            if (def.MaxStack < 1) throw new InvalidOperationException($"Item '{name}': maxStack must be at least 1");
            if (def.HasDurability && def.MaxStack != 1) throw new InvalidOperationException($"Item '{name}': items with durability cannot stack");
            if (el.TryGetProperty("tags", out var tags))
            {
                var list = new List<string>();
                foreach (var t in tags.EnumerateArray()) list.Add(t.GetString());
                def.Tags = list;
            }
            if (el.TryGetProperty("icon", out var icon))
            {
                def.Icon = new ItemIconSpec
                {
                    Shape = Str(icon, "shape", "lump"),
                    Colors = Palette(icon, "colors"),
                    Handle = Palette(icon, "handle"),
                };
                if (icon.TryGetProperty("binding", out var bind)) def.Icon.Binding = ParseColor(bind.GetString());
            }
            Add(def);
        }
    }

    private static (byte, byte, byte)[] Palette(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var arr)) return Array.Empty<(byte, byte, byte)>();
        var list = new List<(byte, byte, byte)>();
        foreach (var c in arr.EnumerateArray()) list.Add(ParseColor(c.GetString()));
        return list.ToArray();
    }

    public static (byte, byte, byte) ParseColor(string hex)
    {
        hex = hex.TrimStart('#');
        return (byte.Parse(hex[..2], NumberStyles.HexNumber), byte.Parse(hex[2..4], NumberStyles.HexNumber), byte.Parse(hex[4..6], NumberStyles.HexNumber));
    }

    private static string Str(JsonElement el, string name, string fallback) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : fallback;

    private static int Int(JsonElement el, string name, int fallback) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : fallback;

    private static float Float(JsonElement el, string name, float fallback) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : fallback;
}
