using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PrimalFrontier.Voxel.Blocks;

/// <summary>
/// Data-driven block registry loaded from JSON. Thread-safe for reads after <see cref="Load"/> completes.
/// Hot paths use the flat per-id arrays (<see cref="RenderOf"/>, <see cref="OpaqueOf"/>, ...).
/// </summary>
public sealed class BlockRegistry
{
    private readonly List<BlockDefinition> _blocks = new();
    private readonly Dictionary<string, BlockDefinition> _byName = new(StringComparer.Ordinal);
    private readonly List<string> _textureNames = new();
    private readonly Dictionary<string, int> _textureLayers = new(StringComparer.Ordinal);

    // Flattened lookup tables for meshing / physics hot loops.
    public BlockRenderType[] RenderOf { get; private set; } = Array.Empty<BlockRenderType>();
    public bool[] OpaqueOf { get; private set; } = Array.Empty<bool>();
    public bool[] SolidOf { get; private set; } = Array.Empty<bool>();
    public bool[] OccludesOf { get; private set; } = Array.Empty<bool>();
    public bool[] CullsSelfOf { get; private set; } = Array.Empty<bool>();
    public bool[] ReplaceableOf { get; private set; } = Array.Empty<bool>();

    public IReadOnlyList<BlockDefinition> Blocks => _blocks;
    public IReadOnlyList<string> TextureNames => _textureNames;
    public int Count => _blocks.Count;

    public BlockDefinition this[ushort id] => _blocks[id];

    public BlockDefinition Get(string name) =>
        _byName.TryGetValue(name, out var def) ? def : throw new KeyNotFoundException($"Unknown block '{name}'");

    public bool TryGet(string name, out BlockDefinition def) => _byName.TryGetValue(name, out def);

    public ushort IdOf(string name) => Get(name).Id;

    public int TextureLayer(string textureName) =>
        _textureLayers.TryGetValue(textureName, out int layer) ? layer : 0;

    public static BlockRegistry FromJson(string json)
    {
        var reg = new BlockRegistry();
        reg.Load(json);
        return reg;
    }

    public void Load(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        var arr = doc.RootElement.GetProperty("blocks");
        foreach (var el in arr.EnumerateArray())
        {
            var def = ParseBlock(el);
            if (_byName.ContainsKey(def.Name))
                throw new InvalidOperationException($"Duplicate block name '{def.Name}'");
            if (_blocks.Count == 0 && def.Name != "air")
                throw new InvalidOperationException("The first block in blocks.json must be 'air'.");
            Register(def);
            def.ItemName = def.Name;
            def.ItemBlock = def.Id;
            if (def.Placement == "axis") AddAxisVariants(def);
            else if (def.Placement == "facing") AddFacingVariants(def);
        }

        foreach (var def in _blocks)
        {
            for (int f = 0; f < 6; f++)
            {
                string tex = def.FaceTextures[f];
                if (string.IsNullOrEmpty(tex)) continue;
                if (!_textureLayers.TryGetValue(tex, out int layer))
                {
                    layer = _textureNames.Count;
                    _textureNames.Add(tex);
                    _textureLayers[tex] = layer;
                }
                def.FaceLayers[f] = layer;
            }
        }

        int n = _blocks.Count;
        RenderOf = new BlockRenderType[n];
        OpaqueOf = new bool[n];
        SolidOf = new bool[n];
        OccludesOf = new bool[n];
        CullsSelfOf = new bool[n];
        ReplaceableOf = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var b = _blocks[i];
            RenderOf[i] = b.Render;
            OpaqueOf[i] = b.Opaque;
            SolidOf[i] = b.Solid;
            OccludesOf[i] = b.OccludesLight;
            CullsSelfOf[i] = b.CullsSelf;
            ReplaceableOf[i] = b.Replaceable;
        }
    }

    private void Register(BlockDefinition def)
    {
        if (_blocks.Count >= ushort.MaxValue) throw new InvalidOperationException("Too many block types");
        def.Id = (ushort)_blocks.Count;
        _blocks.Add(def);
        _byName[def.Name] = def;
    }

    /// <summary>
    /// Pillar-like blocks (logs) get two generated variants lying along X and Z. Their side textures use
    /// 90-degree rotated layers ("name@r90") so bark grain follows the log's axis.
    /// </summary>
    private void AddAxisVariants(BlockDefinition baseDef)
    {
        string top = baseDef.FaceTextures[(int)BlockFace.PosY];
        string bottom = baseDef.FaceTextures[(int)BlockFace.NegY];
        string side = baseDef.FaceTextures[(int)BlockFace.PosX];
        string rotated = side + "@r90";

        var x = baseDef.CloneAs(baseDef.Name + "[x]");
        x.FaceTextures[(int)BlockFace.PosX] = top;
        x.FaceTextures[(int)BlockFace.NegX] = bottom;
        x.FaceTextures[(int)BlockFace.PosY] = rotated;
        x.FaceTextures[(int)BlockFace.NegY] = rotated;
        x.FaceTextures[(int)BlockFace.PosZ] = rotated;
        x.FaceTextures[(int)BlockFace.NegZ] = rotated;
        Register(x);

        var z = baseDef.CloneAs(baseDef.Name + "[z]");
        z.FaceTextures[(int)BlockFace.PosZ] = top;
        z.FaceTextures[(int)BlockFace.NegZ] = bottom;
        z.FaceTextures[(int)BlockFace.PosY] = side;
        z.FaceTextures[(int)BlockFace.NegY] = side;
        z.FaceTextures[(int)BlockFace.PosX] = rotated;
        z.FaceTextures[(int)BlockFace.NegX] = rotated;
        Register(z);

        foreach (var v in new[] { x, z })
        {
            v.ItemName = baseDef.Name;
            v.ItemBlock = baseDef.Id;
        }
        baseDef.AxisX = x.Id;
        baseDef.AxisZ = z.Id;
    }

    private static readonly BlockFace[] Horizontal = { BlockFace.NegZ, BlockFace.PosX, BlockFace.PosZ, BlockFace.NegX };
    private static readonly string[] FacingSuffix = { "", "[e]", "[s]", "[w]" };

    /// <summary>
    /// Blocks with a front (furnace) get three generated variants so the front can face east, south
    /// or west; the base block faces north. Side faces rotate with the front.
    /// </summary>
    private void AddFacingVariants(BlockDefinition baseDef)
    {
        var variants = new ushort[4];
        variants[0] = baseDef.Id;
        for (int d = 1; d < 4; d++)
        {
            var v = baseDef.CloneAs(baseDef.Name + FacingSuffix[d]);
            for (int i = 0; i < 4; i++)
                v.FaceTextures[(int)Horizontal[(i + d) % 4]] = baseDef.FaceTextures[(int)Horizontal[i]];
            v.Facing = d;
            Register(v);
            v.ItemName = baseDef.Name;
            v.ItemBlock = baseDef.Id;
            variants[d] = v.Id;
        }
        foreach (ushort id in variants) _blocks[id].FacingVariants = variants;
    }

    /// <summary>The block to place so its front faces <paramref name="facing"/> (0..3); unchanged for other blocks.</summary>
    public ushort OrientFacing(ushort itemBlock, int facing)
    {
        var def = _blocks[itemBlock];
        return def.FacingVariants == null ? itemBlock : def.FacingVariants[((facing % 4) + 4) % 4];
    }

    /// <summary>The block to place for an item block when the player clicks a face with this normal axis (0=x,1=y,2=z).</summary>
    public ushort OrientForPlacement(ushort itemBlock, int axis)
    {
        var def = _blocks[itemBlock];
        if (def.Placement != "axis") return itemBlock;
        return axis switch { 0 => def.AxisX, 2 => def.AxisZ, _ => itemBlock };
    }

    private static BlockDefinition ParseBlock(JsonElement el)
    {
        var def = new BlockDefinition
        {
            Name = el.GetProperty("name").GetString() ?? throw new InvalidOperationException("Block without name"),
        };
        def.DisplayName = Str(el, "displayName", def.Name);
        def.Render = Str(el, "render", "cube") switch
        {
            "none" => BlockRenderType.None,
            "cube" => BlockRenderType.Cube,
            "leaves" => BlockRenderType.Leaves,
            "cross" => BlockRenderType.Cross,
            "liquid" => BlockRenderType.Liquid,
            var other => throw new InvalidOperationException($"Block '{def.Name}': unknown render type '{other}'"),
        };
        bool cube = def.Render == BlockRenderType.Cube;
        def.Solid = Bool(el, "solid", def.Render is BlockRenderType.Cube or BlockRenderType.Leaves);
        def.Opaque = Bool(el, "opaque", cube);
        def.OccludesLight = Bool(el, "occludes", cube || def.Render == BlockRenderType.Leaves);
        def.CullsSelf = Bool(el, "cullsSelf", true);
        def.Replaceable = Bool(el, "replaceable", def.Render is BlockRenderType.None or BlockRenderType.Liquid);
        def.Hardness = Float(el, "hardness", 1f);
        def.Durability = Int(el, "durability", 0);
        def.HarvestTool = Str(el, "harvestTool", "");
        def.HarvestTier = Int(el, "harvestTier", 0);
        def.LightEmission = (byte)Math.Clamp(Int(el, "lightEmission", 0), 0, 15);
        def.Flammability = Int(el, "flammability", 0);
        def.Gravity = Bool(el, "gravity", false);
        def.NeedsSupport = Bool(el, "needsSupport", def.Render == BlockRenderType.Cross);
        def.CollisionShape = Str(el, "collision", def.Solid ? "full" : "none");
        def.Material = Str(el, "material", "");
        def.TemperatureConductivity = Float(el, "temperatureConductivity", 0.5f);
        def.Placement = Str(el, "placement", "");
        def.Station = Str(el, "station", "");
        def.HasItem = Bool(el, "item", def.Render is not (BlockRenderType.None or BlockRenderType.Liquid));
        if (el.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
        {
            var list = new List<string>();
            foreach (var t in tags.EnumerateArray()) list.Add(t.GetString());
            def.Tags = list;
        }

        if (el.TryGetProperty("drops", out var drops))
        {
            def.DropsSelf = false;
            var list = new List<BlockDrop>();
            foreach (var d in drops.EnumerateArray())
            {
                list.Add(new BlockDrop
                {
                    Item = Str(d, "item", ""),
                    Count = Int(d, "count", 1),
                    Chance = Float(d, "chance", 1f),
                });
            }
            def.Drops = list;
        }

        if (el.TryGetProperty("textures", out var tex))
        {
            string all = Str(tex, "all", null);
            string side = Str(tex, "side", all);
            string top = Str(tex, "top", all ?? side);
            string bottom = Str(tex, "bottom", all ?? top);
            def.FaceTextures[(int)BlockFace.PosX] = Str(tex, "east", side);
            def.FaceTextures[(int)BlockFace.NegX] = Str(tex, "west", side);
            def.FaceTextures[(int)BlockFace.PosZ] = Str(tex, "south", side);
            def.FaceTextures[(int)BlockFace.NegZ] = Str(tex, "north", Str(tex, "front", side));
            def.FaceTextures[(int)BlockFace.PosY] = top;
            def.FaceTextures[(int)BlockFace.NegY] = bottom;
        }
        return def;
    }

    private static string Str(JsonElement el, string name, string fallback) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : fallback;

    private static bool Bool(JsonElement el, string name, bool fallback) =>
        el.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False)
            ? v.GetBoolean()
            : fallback;

    private static float Float(JsonElement el, string name, float fallback) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : fallback;

    private static int Int(JsonElement el, string name, int fallback) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : fallback;
}
