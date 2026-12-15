using System;
using Godot;
using PrimalFrontier.Game.Player;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Game.World;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.Physics;
using NVec3 = System.Numerics.Vector3;
using Aabb = PrimalFrontier.Voxel.Physics.Aabb;

namespace PrimalFrontier.Game.Interaction;

/// <summary>
/// Block targeting, breaking (timed in Survival, instant in Creative) and placing from the hotbar.
/// Runs before the player controller each frame so one-frame inputs (pick block) are seen.
/// </summary>
public partial class BlockInteraction : Node3D
{
    public const float Reach = 5f;
    public const float PlaceRepeat = 0.22f;
    public const float CreativeBreakRepeat = 0.2f;
    public const float SurvivalBreakDelay = 0.15f;

    private WorldEditor _editor;
    private PlayerController _player;
    private PlayerInventory _inventory;
    private ItemRegistry _items;
    private ushort _breakTool = ushort.MaxValue;
    private BlockRegistry _reg;
    private BlockArt _art;
    private SelectionVisuals _visuals;
    private float _breakCooldown;
    private float _placeCooldown;
    private Vector3I _breakPos = new(int.MinValue, 0, 0);

    public bool Creative { get; set; }
    public bool Enabled { get; set; } = true;
    public bool HasTarget { get; private set; }
    public VoxelHit Target { get; private set; }
    public float BreakProgress { get; private set; }
    public int BlocksBroken { get; private set; }
    public int BlocksPlaced { get; private set; }

    /// <summary>Raised after a block is removed by the player (block id, position).</summary>
    public event Action<ushort, Vector3I> BlockBroken;
    /// <summary>Raised after the player places a block (placed block id, position).</summary>
    public event Action<ushort, Vector3I> BlockPlaced;
    /// <summary>Raised when the held tool wears out (its item id).</summary>
    public event Action<ushort> ToolBroke;
    /// <summary>Raised for every swing of the arm (break, place, and periodically while mining).</summary>
    public event Action Swung;

    /// <summary>Raised when the player uses (right-clicks) a station block such as a workbench (block id, position).</summary>
    public event Action<ushort, Vector3I> StationUsed;

    /// <summary>Receives harvested drops (stack, block position). Survival only.</summary>
    public Action<ItemStack, Vector3I> DropSink { get; set; }

    public bool IsBreaking => BreakProgress > 0f;
    private float _swingTimer;
    // Set after using a station until the use button is released, so the click that opened (or
    // closed) a screen never places a block.
    private bool _useLatched;

    /// <summary>Require the use button to be released before it acts again (after closing a screen).</summary>
    public void LatchUse() => _useLatched = true;

    public void Init(WorldEditor editor, PlayerController player, PlayerInventory inventory, BlockRegistry reg, ItemRegistry items, BlockArt art, bool creative)
    {
        _items = items;
        _editor = editor;
        _player = player;
        _inventory = inventory;
        _reg = reg;
        _art = art;
        Creative = creative;
    }

    public override void _Ready()
    {
        ProcessPriority = -10;
        _visuals = new SelectionVisuals { Name = "Visuals" };
        AddChild(_visuals);
    }

    /// <summary>Unit view direction from the player's yaw and pitch (independent of third-person camera placement).</summary>
    public NVec3 ViewDirection
    {
        get
        {
            float yaw = Mathf.DegToRad(_player.Yaw), pitch = Mathf.DegToRad(_player.Pitch);
            return new NVec3(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));
        }
    }

    private bool Targetable(ushort id)
    {
        var r = _reg.RenderOf[id];
        return r != BlockRenderType.None && r != BlockRenderType.Liquid;
    }

    public override void _Process(double delta)
    {
        if (_editor == null) return;
        float dt = Math.Min((float)delta, 0.1f);
        _breakCooldown -= dt;
        _placeCooldown -= dt;

        VoxelHit hit = default;
        HasTarget = Enabled && !_player.Frozen &&
                    VoxelRaycast.Cast(_editor, _player.EyePosition, ViewDirection, Reach, Targetable, out hit);
        if (!HasTarget)
        {
            Target = default;
            _visuals.HideOutline();
            ResetBreaking();
            return;
        }
        Target = hit;
        var pos = new Vector3I(hit.X, hit.Y, hit.Z);
        var (min, max) = SelectionBox(hit.Block);
        _visuals.ShowOutline(new Vector3(pos.X, pos.Y, pos.Z) + min, new Vector3(pos.X, pos.Y, pos.Z) + max);

        var input = _player.InputSource;
        if (input.AttackHeld) UpdateBreaking(pos, hit.Block, dt);
        else ResetBreaking();

        if (input.UseHeld)
        {
            // Using a station (not while crouching: crouch + right click places against it instead).
            if (_reg[hit.Block].IsStation && !_player.Crouching)
            {
                if (!_useLatched) StationUsed?.Invoke(hit.Block, pos);
                _useLatched = true;
            }
            else if (!_useLatched && _placeCooldown <= 0f && TryPlace(hit)) _placeCooldown = PlaceRepeat;
        }
        else
        {
            _placeCooldown = 0f;
            _useLatched = false;
        }

        if (input.PickPressed) Pick(hit.Block);
    }

    private (Vector3 min, Vector3 max) SelectionBox(ushort id) =>
        _reg.RenderOf[id] == BlockRenderType.Cross
            ? (new Vector3(0.15f, 0f, 0.15f), new Vector3(0.85f, 0.8f, 0.85f))
            : (Vector3.Zero, Vector3.One);

    private void ResetBreaking()
    {
        BreakProgress = 0f;
        _breakPos = new Vector3I(int.MinValue, 0, 0);
        _visuals.ShowCrack(default, 0f);
    }

    /// <summary>Break time and drop rule for a block with the currently held item.</summary>
    public HarvestRules.Result Harvest(ushort id) => HarvestRules.Evaluate(_reg[id], _inventory.SelectedItem);

    /// <summary>Seconds to break a block with the held item in Survival; negative = unbreakable.</summary>
    public float BreakTime(ushort id) => Harvest(id).Seconds;

    private void UpdateBreaking(Vector3I pos, ushort id, float dt)
    {
        ushort tool = _inventory.SelectedStack.Item;
        if (pos != _breakPos || tool != _breakTool)
        {
            _breakPos = pos;
            _breakTool = tool;
            BreakProgress = 0f;
        }
        _swingTimer -= dt;
        if (_swingTimer <= 0f)
        {
            _swingTimer = 0.3f;
            Swung?.Invoke();
        }
        if (_breakCooldown > 0f) return;
        if (Creative)
        {
            if (pos.Y <= 0) return; // keep the world floor
            Break(pos, id);
            _breakCooldown = CreativeBreakRepeat;
            return;
        }
        float time = BreakTime(id);
        if (time < 0f) return;
        BreakProgress = time <= 0f ? 1f : BreakProgress + dt / time;
        _visuals.ShowCrack(pos, BreakProgress);
        if (BreakProgress >= 1f)
        {
            Break(pos, id);
            _breakCooldown = SurvivalBreakDelay;
        }
    }

    private void Break(Vector3I pos, ushort id)
    {
        var harvest = Harvest(id);
        var tool = _inventory.SelectedItem;
        if (!_editor.SetBlock(pos.X, pos.Y, pos.Z, 0)) return;
        BlocksBroken++;
        Swung?.Invoke();
        if (!Creative)
        {
            if (harvest.Drops) SpawnDrops(id, pos);
            int wear = HarvestRules.WearFor(_reg[id], tool);
            if (wear > 0 && _inventory.DamageSelected(wear)) ToolBroke?.Invoke(tool.Id);
        }
        _visuals.Burst(new Vector3(pos.X + 0.5f, pos.Y + 0.5f, pos.Z + 0.5f), _art.ParticleColor(id),
            _reg.RenderOf[id] == BlockRenderType.Cross ? 10 : 28);
        ResetBreaking();
        BlockBroken?.Invoke(id, pos);
    }

    /// <summary>Rolls the block's drop table and hands the stacks to <see cref="DropSink"/> (dropped item entities).</summary>
    private void SpawnDrops(ushort id, Vector3I pos)
    {
        var def = _reg[id];
        if (def.DropsSelf)
        {
            ushort item = _items.ItemOfBlock(id);
            if (item != 0) DropSink?.Invoke(new ItemStack(item, 1), pos);
            return;
        }
        foreach (var drop in def.Drops)
        {
            if (drop.Chance < 1f && GD.Randf() >= drop.Chance) continue;
            if (!_items.TryGet(drop.Item, out var item)) continue;
            DropSink?.Invoke(new ItemStack(item.Id, drop.Count), pos);
        }
    }

    private bool TryPlace(VoxelHit hit)
    {
        var held = _inventory.SelectedItem;
        if (held == null || !held.IsBlock) return false;
        ushort item = held.Block;

        bool replaceTarget = _reg.ReplaceableOf[hit.Block] && hit.Block != item;
        int px = hit.X, py = hit.Y, pz = hit.Z;
        int axis = 1;
        if (!replaceTarget)
        {
            px += hit.NX;
            py += hit.NY;
            pz += hit.NZ;
            axis = hit.NX != 0 ? 0 : hit.NZ != 0 ? 2 : 1;
        }
        if (!_editor.TryGetBlock(px, py, pz, out ushort existing)) return false;
        if (existing != 0 && !_reg.ReplaceableOf[existing]) return false;
        if (existing == item) return false;

        ushort place = _reg.OrientForPlacement(item, axis);
        // Blocks with a front (furnace) face the player.
        place = _reg.OrientFacing(place, (LookFacing(_player.Yaw) + 2) % 4);
        var def = _reg[place];
        if (def.NeedsSupport && (!_editor.TryGetBlock(px, py - 1, pz, out ushort below) || !_reg.SolidOf[below])) return false;
        if (_reg.SolidOf[place])
        {
            var cell = new Aabb(new NVec3(px, py, pz), new NVec3(px + 1, py + 1, pz + 1));
            var body = Aabb.FromFeet(_player.Feet, PlayerController.Width, _player.Crouching ? PlayerController.CrouchHeight : PlayerController.StandHeight);
            if (cell.Intersects(body)) return false;
        }
        if (!_editor.SetBlock(px, py, pz, place)) return false;
        _inventory.ConsumeSelected();
        BlocksPlaced++;
        Swung?.Invoke();
        BlockPlaced?.Invoke(place, new Vector3I(px, py, pz));
        return true;
    }

    /// <summary>Horizontal direction the player looks toward: 0 = north (-Z), 1 = east, 2 = south, 3 = west.</summary>
    public static int LookFacing(float yaw) => (int)MathF.Round(Mathf.Wrap(-yaw, 0f, 360f) / 90f) % 4;

    private void Pick(ushort id)
    {
        ushort item = _items.ItemOfBlock(id);
        if (item == 0) return;
        if (Creative) _inventory.Pick(item);
        else _inventory.SelectIfInHotbar(item);
    }
}
