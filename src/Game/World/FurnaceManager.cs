using System;
using System.Collections.Generic;
using Godot;
using PrimalFrontier.Game.Core;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.World;

namespace PrimalFrontier.Game.World;

/// <summary>
/// Every furnace in the world: its slots and timers (core <see cref="FurnaceState"/>), ticked each frame
/// whether or not its terrain is loaded, saved in world.json. Burning furnaces near the player get a
/// flickering fire in their mouth and a warm light.
/// </summary>
public partial class FurnaceManager : Node3D
{
    public const float VisualRange = 64f;
    private const int MaxVisuals = 12;

    private sealed class FireVisual
    {
        public Node3D Root;
        public OmniLight3D Light;
        public MeshInstance3D Flames;
        public Vector3I Pos;
        public float Phase;
    }

    private readonly Dictionary<Vector3I, FurnaceState> _furnaces = new();
    private readonly List<FireVisual> _visuals = new();
    private SmeltingRegistry _smelting;
    private ItemRegistry _items;
    private BlockRegistry _blocks;
    private VoxelWorldData _world;
    private Func<Vector3> _playerPosition;
    private StandardMaterial3D _flameMaterial;
    private double _visualTimer;

    public IReadOnlyDictionary<Vector3I, FurnaceState> Furnaces => _furnaces;
    public int Burning { get; private set; }
    public long ItemsSmelted { get; private set; }

    public void Init(SmeltingRegistry smelting, ItemRegistry items, BlockRegistry blocks, VoxelWorldData world, Func<Vector3> playerPosition)
    {
        _smelting = smelting;
        _items = items;
        _blocks = blocks;
        _world = world;
        _playerPosition = playerPosition;
    }

    public override void _Ready()
    {
        _flameMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoTexture = ImageTexture.CreateFromImage(BuildFlameImage()),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = 0.5f,
            EmissionEnabled = true,
            Emission = new Color(1f, 0.55f, 0.2f),
            EmissionEnergyMultiplier = 1.6f,
        };
    }

    /// <summary>The furnace at a block position (created empty if it does not exist yet).</summary>
    public FurnaceState GetOrCreate(Vector3I pos)
    {
        if (!_furnaces.TryGetValue(pos, out var f))
        {
            f = new FurnaceState();
            _furnaces[pos] = f;
        }
        return f;
    }

    public bool TryGet(Vector3I pos, out FurnaceState f) => _furnaces.TryGetValue(pos, out f);

    /// <summary>Removes a furnace (its block was broken) and returns the items it held.</summary>
    public List<ItemStack> Remove(Vector3I pos)
    {
        var items = new List<ItemStack>();
        if (!_furnaces.Remove(pos, out var f)) return items;
        foreach (var s in f.Slots) if (!s.IsEmpty) items.Add(s);
        return items;
    }

    public override void _Process(double delta)
    {
        if (_smelting == null) return;
        float dt = (float)Math.Min(delta, 0.5);
        int burning = 0;
        foreach (var f in _furnaces.Values)
        {
            int before = f.ItemsSmelted;
            f.Tick(dt, _smelting, _items);
            ItemsSmelted += f.ItemsSmelted - before;
            if (f.IsBurning) burning++;
        }
        Burning = burning;
        _visualTimer -= delta;
        if (_visualTimer <= 0)
        {
            _visualTimer = 0.25;
            RefreshVisuals();
        }
        foreach (var v in _visuals)
        {
            if (!v.Root.Visible) continue;
            v.Phase += dt * 9f;
            float flicker = 0.85f + 0.1f * MathF.Sin(v.Phase) + 0.05f * MathF.Sin(v.Phase * 2.7f + 1.3f);
            v.Light.LightEnergy = 1.4f * flicker;
            v.Flames.Scale = new Vector3(1f, 0.9f + 0.12f * flicker, 1f);
        }
    }

    /// <summary>Assigns the pooled fire visuals to the nearest burning furnaces.</summary>
    private void RefreshVisuals()
    {
        var player = _playerPosition();
        var lit = new List<(float D, Vector3I P)>();
        foreach (var (pos, f) in _furnaces)
        {
            if (!f.IsBurning) continue;
            float d = player.DistanceTo(new Vector3(pos.X + 0.5f, pos.Y + 0.5f, pos.Z + 0.5f));
            if (d < VisualRange) lit.Add((d, pos));
        }
        lit.Sort((a, b) => a.D.CompareTo(b.D));
        int n = Math.Min(lit.Count, MaxVisuals);
        while (_visuals.Count < n) _visuals.Add(CreateVisual());
        for (int i = 0; i < _visuals.Count; i++)
        {
            var v = _visuals[i];
            if (i >= n)
            {
                v.Root.Visible = false;
                continue;
            }
            var pos = lit[i].P;
            int facing = _world.TryGetBlock(pos.X, pos.Y, pos.Z, out ushort id) && _blocks[id].Station == "furnace" ? _blocks[id].Facing : -1;
            if (facing < 0)
            {
                v.Root.Visible = false; // terrain not loaded (or the block is gone)
                continue;
            }
            v.Pos = pos;
            v.Root.Visible = true;
            v.Root.Position = new Vector3(pos.X + 0.5f, pos.Y, pos.Z + 0.5f);
            v.Root.Rotation = new Vector3(0, -facing * Mathf.Pi / 2f, 0); // facing 0 = north (-Z)
        }
    }

    private FireVisual CreateVisual()
    {
        var root = new Node3D { Name = "FurnaceFire" };
        var flames = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.5f, 0.375f) },
            MaterialOverride = _flameMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The mouth of furnace_front: x 8..24, y 14..26 of 32 (from the top) on the north face.
            Position = new Vector3(0f, 0.375f, -0.503f),
            Rotation = new Vector3(0, Mathf.Pi, 0),
        };
        var light = new OmniLight3D
        {
            LightColor = new Color(1f, 0.62f, 0.32f),
            OmniRange = 7f,
            LightEnergy = 1.4f,
            ShadowEnabled = false,
            Position = new Vector3(0f, 0.45f, -0.9f),
        };
        root.AddChild(flames);
        root.AddChild(light);
        AddChild(root);
        return new FireVisual { Root = root, Light = light, Flames = flames, Phase = GD.Randf() * 10f };
    }

    private static Image BuildFlameImage()
    {
        const int w = 16, h = 12;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        var colors = new[] { new Color(0.75f, 0.2f, 0.06f), new Color(0.95f, 0.45f, 0.1f), new Color(1f, 0.72f, 0.2f), new Color(1f, 0.92f, 0.6f) };
        for (int x = 0; x < w; x++)
        {
            // Tongue heights vary deterministically across the mouth.
            float top = 2 + 4.5f * (0.5f + 0.5f * MathF.Sin(x * 1.7f + 0.6f)) + (x % 3 == 0 ? 1.5f : 0f);
            for (int y = 0; y < h; y++)
            {
                if (y < top) continue;
                float t = (y - top) / Math.Max(1f, h - top); // 0 at the tip, 1 at the embers
                int ci = t < 0.25f ? 1 : t < 0.6f ? 2 : t < 0.85f ? 3 : 1;
                if (y == h - 1) ci = 0;
                img.SetPixel(x, y, colors[ci]);
            }
        }
        return img;
    }

    // ------------------------------------------------------------------ persistence

    public List<SavedFurnace> Save()
    {
        var list = new List<SavedFurnace>();
        foreach (var (pos, f) in _furnaces)
        {
            if (f.IsEmpty && !f.IsBurning) continue;
            list.Add(new SavedFurnace
            {
                X = pos.X, Y = pos.Y, Z = pos.Z,
                Slots = StackPersistence.Save(f.Slots, _items),
                BurnLeft = f.BurnLeft, BurnTotal = f.BurnTotal, Progress = f.Progress,
            });
        }
        return list;
    }

    public void Load(IEnumerable<SavedFurnace> saved, List<string> missing)
    {
        _furnaces.Clear();
        if (saved == null) return;
        foreach (var s in saved)
        {
            var f = GetOrCreate(new Vector3I(s.X, s.Y, s.Z));
            StackPersistence.Load(f.Slots, s.Slots, _items, missing);
            f.BurnLeft = Math.Max(0, s.BurnLeft);
            f.BurnTotal = Math.Max(f.BurnLeft, s.BurnTotal);
            f.Progress = Math.Max(0, s.Progress);
        }
    }

    public override void _ExitTree()
    {
        _flameMaterial?.AlbedoTexture?.Dispose();
    }
}
