using System;
using Godot;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Voxel.Gameplay;

namespace PrimalFrontier.Game.Player;

/// <summary>The selected hotbar item shown in the lower right of the first-person view, with a swing animation.</summary>
public partial class HeldItem : Node3D
{
    private static readonly Vector3 RestPosition = new(0.32f, -0.3f, -0.52f);

    private PlayerInventory _inventory;
    private BlockArt _art;
    private PlayerController _player;
    private Node3D _visual;
    private ushort _shownItem = ushort.MaxValue;
    private float _swing = 1f;     // 0..1 animation progress (1 = idle)
    private float _equip = 1f;     // lowers/raises when switching items

    public void Init(PlayerInventory inventory, BlockArt art, PlayerController player)
    {
        _inventory = inventory;
        _art = art;
        _player = player;
        Position = RestPosition;
    }

    public void Swing()
    {
        if (_swing >= 0.5f) _swing = 0f;
    }

    public override void _Process(double delta)
    {
        if (_inventory == null) return;
        float dt = (float)delta;
        var stack = _inventory.SelectedStack;
        ushort item = stack.IsEmpty ? (ushort)0 : stack.Item;
        if (item != _shownItem)
        {
            _shownItem = item;
            _visual?.QueueFree();
            _visual = null;
            _equip = 0f;
            if (item != 0)
            {
                bool tool = _inventory.Items[item].IsTool;
                _visual = _art.CreateItemVisual(item, tool ? 0.42f : 0.26f);
                if (_visual is GeometryInstance3D g) g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                _visual.Rotation = tool ? new Vector3(0, Mathf.DegToRad(-80), Mathf.DegToRad(10)) : new Vector3(0, Mathf.DegToRad(30), 0);
                AddChild(_visual);
            }
        }
        Visible = item != 0 && _player.CameraMode == CameraMode.FirstPerson;
        _swing = Math.Min(1f, _swing + dt * 3.6f);
        _equip = Math.Min(1f, _equip + dt * 5f);
        float s = MathF.Sin(_swing * MathF.PI);
        Position = RestPosition + new Vector3(-0.12f * s, 0.08f * s - (1f - _equip) * 0.25f, -0.1f * s);
        Rotation = new Vector3(-1.1f * s, 0.3f * s, 0);
    }
}
