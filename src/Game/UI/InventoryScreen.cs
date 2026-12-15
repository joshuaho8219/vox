using System;
using System.Collections.Generic;
using Godot;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;

namespace PrimalFrontier.Game.UI;

/// <summary>
/// Inventory screen (E). Survival: 2×2 hand crafting + 30 main slots + hotbar. Creative: a scrollable
/// catalogue of every item instead of crafting. Mouse: left = take/put/merge/swap, right = half/one,
/// shift-click = quick move (or craft everything), number keys over a slot = swap with that hotbar
/// slot, click outside the panel = drop the carried stack.
/// </summary>
public partial class InventoryScreen : Control
{
    public enum Area { Inventory, Craft, Output, Catalogue }

    private const float Cell = 52f;
    private const float Gap = 4f;
    private const float Pad = 22f;
    private const int Columns = PlayerInventory.HotbarSize;
    private const int CatalogueRows = 4;

    private readonly PlayerInventory _inventory;
    private readonly ItemRegistry _items;
    private readonly BlockRegistry _blocks;
    private readonly BlockArt _art;
    private readonly CraftingGrid _craft;
    private readonly bool _creative;
    private readonly Action<ItemStack> _drop;
    private readonly List<ushort> _catalogue = new();
    private readonly List<(Rect2 Rect, Area Area, int Index)> _slots = new();
    private Rect2 _panel;
    private int _catalogueScroll;
    private (Area Area, int Index)? _hover;

    /// <summary>The stack carried by the mouse.</summary>
    public ItemStack Cursor;

    public CraftingGrid Crafting => _craft;
    public int CraftedCount { get; private set; }

    public InventoryScreen(PlayerInventory inventory, ItemRegistry items, BlockRegistry blocks, RecipeRegistry recipes, BlockArt art, bool creative, Action<ItemStack> drop)
    {
        _inventory = inventory;
        _items = items;
        _blocks = blocks;
        _art = art;
        _creative = creative;
        _drop = drop;
        _craft = new CraftingGrid(recipes, 2, 2);
        Name = "InventoryScreen";
        foreach (var item in items.Items) if (item.Id != 0) _catalogue.Add(item.Id);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        _inventory.Changed += QueueRedraw;
        Resized += Layout;
        Layout();
    }

    public override void _ExitTree() => _inventory.Changed -= QueueRedraw;

    private float RowWidth => Columns * Cell + (Columns - 1) * Gap;
    private int CatalogueMaxScroll => Math.Max(0, (_catalogue.Count + Columns - 1) / Columns - CatalogueRows);

    private void Layout()
    {
        _slots.Clear();
        float topHeight = _creative ? CatalogueRows * (Cell + Gap) + 26 : 2 * (Cell + Gap) + 26;
        float height = Pad * 2 + 34 + topHeight + 14 + PlayerInventory.MainRows * (Cell + Gap) + 12 + Cell;
        var size = new Vector2(RowWidth + Pad * 2, height);
        _panel = new Rect2((Size - size) / 2, size);
        float x0 = _panel.Position.X + Pad;
        float y = _panel.Position.Y + Pad + 34 + 22;

        if (_creative)
        {
            for (int r = 0; r < CatalogueRows; r++)
            for (int c = 0; c < Columns; c++)
                _slots.Add((new Rect2(x0 + c * (Cell + Gap), y + r * (Cell + Gap), Cell, Cell), Area.Catalogue, r * Columns + c));
            y += CatalogueRows * (Cell + Gap) + 18;
        }
        else
        {
            // Crafting grid at the right: 2x2, arrow, output.
            float gx = x0 + RowWidth - (Cell * 3 + Gap * 2 + 50);
            for (int r = 0; r < 2; r++)
            for (int c = 0; c < 2; c++)
                _slots.Add((new Rect2(gx + c * (Cell + Gap), y + r * (Cell + Gap), Cell, Cell), Area.Craft, r * 2 + c));
            _slots.Add((new Rect2(gx + 2 * (Cell + Gap) + 50, y + (Cell + Gap) / 2, Cell, Cell), Area.Output, 0));
            y += 2 * (Cell + Gap) + 18;
        }
        for (int r = 0; r < PlayerInventory.MainRows; r++)
        for (int c = 0; c < Columns; c++)
            _slots.Add((new Rect2(x0 + c * (Cell + Gap), y + r * (Cell + Gap), Cell, Cell), Area.Inventory, PlayerInventory.HotbarSize + r * Columns + c));
        y += PlayerInventory.MainRows * (Cell + Gap) + 12;
        for (int c = 0; c < Columns; c++)
            _slots.Add((new Rect2(x0 + c * (Cell + Gap), y, Cell, Cell), Area.Inventory, c));
        QueueRedraw();
    }

    private ushort CatalogueItem(int index)
    {
        int i = _catalogueScroll * Columns + index;
        return i < _catalogue.Count ? _catalogue[i] : (ushort)0;
    }

    public ItemStack StackAt(Area area, int index) => area switch
    {
        Area.Inventory => _inventory[index],
        Area.Craft => _craft.Cells[index],
        Area.Output => _craft.Output,
        _ => CatalogueItem(index) == 0 ? ItemStack.Empty : new ItemStack(CatalogueItem(index), 1),
    };

    // ------------------------------------------------------------------ interaction

    /// <summary>Applies one click to a slot (also used by the automated tests).</summary>
    public void Click(Area area, int index, bool right, bool shift)
    {
        switch (area)
        {
            case Area.Inventory:
                if (shift && Cursor.IsEmpty) _inventory.QuickMove(index);
                else SlotOps.Click(ref _inventory.Slot(index), ref Cursor, right, _items);
                _inventory.NotifyChanged();
                break;
            case Area.Craft:
                if (shift && Cursor.IsEmpty)
                {
                    var left = _inventory.Add(_craft.Cells[index]);
                    _craft.Cells[index] = left;
                }
                else SlotOps.Click(ref _craft.Cells[index], ref Cursor, right, _items);
                _craft.Refresh();
                break;
            case Area.Output:
                TakeOutput(shift);
                break;
            case Area.Catalogue:
                ushort item = CatalogueItem(index);
                if (!Cursor.IsEmpty) Cursor = ItemStack.Empty; // dropping onto the catalogue deletes
                else if (item != 0)
                {
                    int count = right ? 1 : _items[item].MaxStack;
                    if (shift) _inventory.Add(new ItemStack(item, _items[item].MaxStack));
                    else Cursor = new ItemStack(item, count);
                }
                break;
        }
        QueueRedraw();
    }

    private void TakeOutput(bool all)
    {
        var output = _craft.Output;
        if (output.IsEmpty) return;
        if (all)
        {
            // Craft as many as the ingredients allow, straight into the inventory.
            var recipe = _craft.Current;
            int guard = 0;
            while (_craft.Current == recipe && _inventory.HasRoomFor(output) && guard++ < 640)
            {
                var made = _craft.Craft();
                var left = _inventory.Add(made);
                CraftedCount++;
                if (!left.IsEmpty)
                {
                    _drop(left);
                    break;
                }
            }
            return;
        }
        int max = _items[output.Item].MaxStack;
        if (!Cursor.IsEmpty && !(Cursor.CanMergeWith(output) && Cursor.Count + output.Count <= max)) return;
        var crafted = _craft.Craft();
        CraftedCount++;
        Cursor = Cursor.IsEmpty ? crafted : Cursor.WithCount(Cursor.Count + crafted.Count);
    }

    /// <summary>Number key over a hovered inventory slot: swap with that hotbar slot.</summary>
    public bool HandleHotbarKey(int hotbarIndex)
    {
        if (_hover is not { Area: Area.Inventory } h) return false;
        _inventory.SwapWithHotbar(h.Index, hotbarIndex);
        QueueRedraw();
        return true;
    }

    /// <summary>Puts the carried stack and the crafting grid back into the inventory (anything that does not fit is dropped).</summary>
    public void ReturnItems()
    {
        var all = _craft.TakeAll();
        if (!Cursor.IsEmpty) all.Add(Cursor);
        Cursor = ItemStack.Empty;
        foreach (var s in all)
        {
            var left = _inventory.Add(s);
            if (!left.IsEmpty) _drop(left);
        }
    }

    private (Area Area, int Index)? SlotAt(Vector2 p)
    {
        foreach (var s in _slots)
            if (s.Rect.HasPoint(p)) return (s.Area, s.Index);
        return null;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion m)
        {
            var h = SlotAt(m.Position);
            if (h != _hover)
            {
                _hover = h;
            }
            QueueRedraw();
            return;
        }
        if (e is not InputEventMouseButton mb || !mb.Pressed) return;
        if (mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (_creative)
            {
                _catalogueScroll = Math.Clamp(_catalogueScroll + (mb.ButtonIndex == MouseButton.WheelDown ? 1 : -1), 0, CatalogueMaxScroll);
                QueueRedraw();
            }
            AcceptEvent();
            return;
        }
        if (mb.ButtonIndex is not (MouseButton.Left or MouseButton.Right)) return;
        bool right = mb.ButtonIndex == MouseButton.Right;
        var slot = SlotAt(mb.Position);
        if (slot is { } s) Click(s.Area, s.Index, right, mb.ShiftPressed);
        else if (!_panel.HasPoint(mb.Position) && !Cursor.IsEmpty)
        {
            // Outside the panel: drop the carried stack (right click drops one).
            var thrown = right ? Cursor.WithCount(1) : Cursor;
            Cursor = right ? Cursor.WithCount(Cursor.Count - 1) : ItemStack.Empty;
            _drop(thrown);
        }
        AcceptEvent();
        QueueRedraw();
    }

    // ------------------------------------------------------------------ drawing

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.45f));
        DrawRect(_panel, new Color(0.09f, 0.1f, 0.09f, 0.94f));
        DrawRect(_panel, new Color(0.45f, 0.42f, 0.3f, 0.9f), false, 2f);
        float x0 = _panel.Position.X + Pad;
        DrawString(font, new Vector2(x0, _panel.Position.Y + Pad + 20), _creative ? "Creative Inventory" : "Inventory",
            HorizontalAlignment.Left, -1, 22, new Color(0.95f, 0.9f, 0.75f));
        var caption = new Color(0.75f, 0.73f, 0.65f);
        float captionY = _panel.Position.Y + Pad + 48;
        if (_creative)
        {
            DrawString(font, new Vector2(x0, captionY), $"All items  ·  scroll for more ({_catalogueScroll + 1}/{CatalogueMaxScroll + 1})  ·  drop a stack here to delete it",
                HorizontalAlignment.Left, -1, 13, caption);
        }
        else
        {
            DrawString(font, new Vector2(x0, captionY), "Crafting", HorizontalAlignment.Left, -1, 13, caption);
            string hint = "Logs → planks · 2 planks (stacked) → sticks\nFlint + sticks (+ plant fiber) → flint tools\nShift-click the result to craft all";
            DrawMultilineString(font, new Vector2(x0, captionY + 26), hint, HorizontalAlignment.Left, 300, 13, -1, new Color(0.62f, 0.6f, 0.54f));
        }

        foreach (var (rect, area, index) in _slots)
        {
            bool hovered = _hover is { } h && h.Area == area && h.Index == index;
            ItemSlotPainter.DrawSlot(this, rect, hovered);
            if (area == Area.Inventory && index < PlayerInventory.HotbarSize && index == _inventory.Selected)
                DrawRect(rect.Grow(1), new Color(0.98f, 0.9f, 0.62f, 0.9f), false, 2f);
            ItemSlotPainter.DrawStack(this, rect, StackAt(area, index), _art, _items, showCount: area != Area.Catalogue);
            if (area == Area.Output)
            {
                var a = new Vector2(rect.Position.X - 40, rect.Position.Y + Cell / 2);
                DrawLine(a, a + new Vector2(28, 0), caption, 3f);
                DrawColoredPolygon(new[] { a + new Vector2(28, -7), a + new Vector2(36, 0), a + new Vector2(28, 7) }, caption);
            }
        }

        var mouse = GetLocalMousePosition();
        if (!Cursor.IsEmpty)
        {
            ItemSlotPainter.DrawStack(this, new Rect2(mouse - new Vector2(Cell / 2, Cell / 2), new Vector2(Cell, Cell)), Cursor, _art, _items);
        }
        else if (_hover is { } hov)
        {
            var st = StackAt(hov.Area, hov.Index);
            if (!st.IsEmpty)
            {
                string text = ItemSlotPainter.Describe(st, _items, _blocks);
                var lines = text.Split('\n');
                float w = 0;
                foreach (var l in lines) w = Math.Max(w, font.GetStringSize(l, HorizontalAlignment.Left, -1, 15).X);
                var box = new Rect2(mouse + new Vector2(16, 10), new Vector2(w + 16, lines.Length * 19 + 10));
                if (box.End.X > Size.X) box.Position = new Vector2(Size.X - box.Size.X - 4, box.Position.Y);
                DrawRect(box, new Color(0.05f, 0.04f, 0.08f, 0.95f));
                DrawRect(box, new Color(0.42f, 0.3f, 0.7f, 0.9f), false, 1.5f);
                for (int i = 0; i < lines.Length; i++)
                    DrawString(font, box.Position + new Vector2(8, 20 + i * 19), lines[i], HorizontalAlignment.Left, -1, 15,
                        i == 0 ? Colors.White : new Color(0.7f, 0.7f, 0.75f));
            }
        }
    }
}
