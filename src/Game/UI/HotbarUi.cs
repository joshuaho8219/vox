using Godot;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;

namespace PrimalFrontier.Game.UI;

/// <summary>Ten-slot hotbar along the bottom of the screen, drawn in code, with the selected item's name above it.</summary>
public partial class HotbarUi : Control
{
    private const float Slot = 52f;
    private const float Gap = 4f;
    private const float Pad = 6f;

    private PlayerInventory _inventory;
    private ItemRegistry _items;
    private BlockArt _art;
    private Label _name;
    private double _nameTime;
    private ushort _lastSelectedBlock = ushort.MaxValue;

    public bool Creative { get; set; }

    public void Init(PlayerInventory inventory, ItemRegistry items, BlockArt art)
    {
        _inventory = inventory;
        _items = items;
        _art = art;
        _inventory.Changed += OnChanged;
    }

    public override void _ExitTree()
    {
        if (_inventory != null) _inventory.Changed -= OnChanged;
    }

    private static float Width => PlayerInventory.HotbarSize * Slot + (PlayerInventory.HotbarSize - 1) * Gap + Pad * 2;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 1f;
        AnchorBottom = 1f;
        OffsetLeft = -Width / 2;
        OffsetRight = Width / 2;
        OffsetTop = -(Slot + Pad * 2) - 14;
        OffsetBottom = -14;

        _name = new Label { HorizontalAlignment = HorizontalAlignment.Center, Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _name.AddThemeFontSizeOverride("font_size", 18);
        _name.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.85f));
        _name.AddThemeConstantOverride("shadow_offset_x", 2);
        _name.AddThemeConstantOverride("shadow_offset_y", 2);
        _name.Position = new Vector2(0, -34);
        _name.Size = new Vector2(Width, 28);
        AddChild(_name);
        OnChanged();
    }

    private void OnChanged()
    {
        QueueRedraw();
        if (_name == null) return;
        var stack = _inventory.SelectedStack;
        ushort item = stack.IsEmpty ? (ushort)0 : stack.Item;
        if (item == _lastSelectedBlock) return;
        _lastSelectedBlock = item;
        if (item == 0)
        {
            _name.Visible = false;
            return;
        }
        _name.Text = _items[item].DisplayName;
        _name.Visible = true;
        _name.Modulate = Colors.White;
        _nameTime = 2.0;
    }

    public override void _Process(double delta)
    {
        if (_nameTime <= 0) return;
        _nameTime -= delta;
        if (_nameTime < 0.5) _name.Modulate = new Color(1, 1, 1, (float)Mathf.Max(0, _nameTime / 0.5));
        if (_nameTime <= 0) _name.Visible = false;
    }

    public override void _Draw()
    {
        if (_inventory == null) return;
        var font = ThemeDB.FallbackFont;
        DrawRect(new Rect2(0, 0, Width, Slot + Pad * 2), new Color(0.05f, 0.06f, 0.05f, 0.55f));
        for (int i = 0; i < PlayerInventory.HotbarSize; i++)
        {
            var rect = new Rect2(Pad + i * (Slot + Gap), Pad, Slot, Slot);
            ItemSlotPainter.DrawSlot(this, rect);
            ItemSlotPainter.DrawStack(this, rect, _inventory[i], _art, _items, showCount: !Creative || _items[_inventory[i].Item].IsTool);
            string key = i == 9 ? "0" : (i + 1).ToString();
            DrawString(font, rect.Position + new Vector2(4, 13), key, HorizontalAlignment.Left, -1, 11, new Color(1, 1, 1, 0.45f));
        }
        var sel = new Rect2(Pad + _inventory.Selected * (Slot + Gap), Pad, Slot, Slot).Grow(3);
        DrawRect(sel, new Color(0.98f, 0.9f, 0.62f, 1f), false, 3f);
    }
}
