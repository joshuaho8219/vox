using System;
using Godot;
using PrimalFrontier.Game.Player;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Game.World;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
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
    public const float BreakTimePerHardness = 1.5f;
    public const float PlaceRepeat = 0.22f;
    public const float CreativeBreakRepeat = 0.2f;
    public const float SurvivalBreakDelay = 0.15f;

    private WorldEditor _editor;
    private PlayerController _player;
    private PlayerInventory _inventory;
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

    public void Init(WorldEditor editor, PlayerController player, PlayerInventory inventory, BlockRegistry reg, BlockArt art, bool creative)
    {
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
            if (_placeCooldown <= 0f && TryPlace(hit)) _placeCooldown = PlaceRepeat;
        }
        else _placeCooldown = 0f;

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

    /// <summary>Seconds to break a block by hand in Survival; negative = unbreakable.</summary>
    public float BreakTime(ushort id)
    {
        float hardness = _reg[id].Hardness;
        return hardness < 0 ? -1f : hardness * BreakTimePerHardness;
    }

    private void UpdateBreaking(Vector3I pos, ushort id, float dt)
    {
        if (pos != _breakPos)
        {
            _breakPos = pos;
            BreakProgress = 0f;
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
        if (!_editor.SetBlock(pos.X, pos.Y, pos.Z, 0)) return;
        BlocksBroken++;
        if (!Creative) GiveDrops(id);
        _visuals.Burst(new Vector3(pos.X + 0.5f, pos.Y + 0.5f, pos.Z + 0.5f), _art.ParticleColor(id),
            _reg.RenderOf[id] == BlockRenderType.Cross ? 10 : 28);
        ResetBreaking();
        BlockBroken?.Invoke(id, pos);
    }

    /// <summary>Phase 2 drops go straight to the hotbar; non-block items (flint, sticks) arrive with the item system in Phase 3.</summary>
    private void GiveDrops(ushort id)
    {
        var def = _reg[id];
        if (def.DropsSelf)
        {
            _inventory.Add(def.ItemBlock, 1);
            return;
        }
        foreach (var drop in def.Drops)
        {
            if (drop.Chance < 1f && GD.Randf() >= drop.Chance) continue;
            if (!_reg.TryGet(drop.Item, out var item)) continue;
            _inventory.Add(item.ItemBlock, drop.Count);
        }
    }

    private bool TryPlace(VoxelHit hit)
    {
        var stack = _inventory.SelectedStack;
        if (stack.IsEmpty) return false;
        ushort item = stack.Block;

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
        BlockPlaced?.Invoke(place, new Vector3I(px, py, pz));
        return true;
    }

    private void Pick(ushort id)
    {
        ushort item = _reg[id].ItemBlock;
        if (Creative)
        {
            _inventory.Pick(item);
            return;
        }
        for (int i = 0; i < PlayerInventory.HotbarSize; i++)
        {
            if (_inventory[i].Block == item && !_inventory[i].IsEmpty)
            {
                _inventory.Selected = i;
                return;
            }
        }
    }
}
