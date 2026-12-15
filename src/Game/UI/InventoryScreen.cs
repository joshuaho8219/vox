using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;

namespace PrimalFrontier.Game.UI;

/// <summary>
/// The inventory screen and the station screens built on it.
/// <list type="bullet">
/// <item>Inventory (E): armour slots, 2×2 hand crafting, recipe book. Creative: an item catalogue instead.</item>
/// <item>Workbench: 3×3 crafting grid with the recipe book listing every recipe.</item>
/// <item>Furnace: input, fuel and output slots with flame and progress gauges; the book lists smelting recipes.</item>
/// </list>
/// Mouse: left = take/put/merge/swap, right = half/one, shift-click = quick move (armour is worn,
/// furnace screens send ores to the input and fuel to the fuel slot), number keys over a slot swap it
/// with that hotbar slot, click outside the panels = drop the carried stack.
/// </summary>
public partial class InventoryScreen : Control
{
    public enum Mode { Inventory, Workbench, Furnace }
    public enum Area { Inventory, Craft, Output, Catalogue, Armor, Furnace, Book, BookFilter }

    private const float Cell = 52f;
    private const float Gap = 4f;
    private const float Pad = 22f;
    private const float BookCell = 44f;
    private const int BookColumns = 4;
    private const int BookRows = 8;
    private const int Columns = PlayerInventory.HotbarSize;
    private const int CatalogueRows = 4;
    private const int TopRows = 4;

    private readonly PlayerInventory _inventory;
    private readonly ItemRegistry _items;
    private readonly BlockRegistry _blocks;
    private readonly RecipeRegistry _recipes;
    private readonly SmeltingRegistry _smelting;
    private readonly BlockArt _art;
    private readonly CraftingGrid _craft;
    private readonly bool _creative;
    private readonly Action<ItemStack> _drop;
    private readonly List<ushort> _catalogue = new();
    private readonly List<(Rect2 Rect, Area Area, int Index)> _slots = new();
    private readonly List<Recipe> _bookRecipes = new();
    private Rect2 _panel, _book, _flameGauge, _arrowGauge;
    private int _catalogueScroll, _bookScroll;
    private (Area Area, int Index)? _hover;

    /// <summary>The stack carried by the mouse.</summary>
    public ItemStack Cursor;

    public Mode ScreenMode { get; }
    public FurnaceState Furnace { get; }
    public CraftingGrid Crafting => _craft;
    public int CraftedCount { get; private set; }
    /// <summary>Recipe book: show only recipes whose ingredients the player carries.</summary>
    public bool CraftableOnly { get; private set; }
    public bool HasBook => !_creative;

    public InventoryScreen(PlayerInventory inventory, ItemRegistry items, BlockRegistry blocks, RecipeRegistry recipes, SmeltingRegistry smelting,
        BlockArt art, bool creative, Action<ItemStack> drop, Mode mode = Mode.Inventory, FurnaceState furnace = null)
    {
        _inventory = inventory;
        _items = items;
        _blocks = blocks;
        _recipes = recipes;
        _smelting = smelting;
        _art = art;
        _drop = drop;
        ScreenMode = mode;
        Furnace = furnace;
        if (mode == Mode.Furnace && furnace == null) throw new ArgumentNullException(nameof(furnace));
        // Creative players get the catalogue in the plain inventory; stations work the same in both modes.
        _creative = creative && mode == Mode.Inventory;
        int size = mode == Mode.Workbench ? 3 : 2;
        _craft = new CraftingGrid(recipes, size, size);
        Name = "InventoryScreen";
        foreach (var item in items.Items) if (item.Id != 0) _catalogue.Add(item.Id);
        RebuildBook();
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        _inventory.Changed += OnInventoryChanged;
        Resized += Layout;
        Layout();
    }

    public override void _ExitTree() => _inventory.Changed -= OnInventoryChanged;

    private void OnInventoryChanged()
    {
        RebuildBook();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (Furnace != null) QueueRedraw(); // live gauges
    }

    private float RowWidth => Columns * Cell + (Columns - 1) * Gap;
    private int CatalogueMaxScroll => Math.Max(0, (_catalogue.Count + Columns - 1) / Columns - CatalogueRows);
    private int BookCount => ScreenMode == Mode.Furnace ? _smelting.Recipes.Count : _bookRecipes.Count;
    private int BookMaxScroll => Math.Max(0, (BookCount + BookColumns - 1) / BookColumns - BookRows);

    private void RebuildBook()
    {
        _bookRecipes.Clear();
        if (ScreenMode == Mode.Furnace) return;
        foreach (var r in RecipeBook.Available(_recipes, _craft.Width, _craft.Height))
            if (!CraftableOnly || RecipeBook.HasIngredients(r, _inventory, _items))
                _bookRecipes.Add(r);
        _bookScroll = Math.Clamp(_bookScroll, 0, BookMaxScroll);
    }

    private void Layout()
    {
        _slots.Clear();
        float topHeight = TopRows * (Cell + Gap) + 26;
        float height = Pad * 2 + 34 + topHeight + 14 + PlayerInventory.MainRows * (Cell + Gap) + 12 + Cell;
        var size = new Vector2(RowWidth + Pad * 2, height);
        float bookWidth = HasBook ? BookColumns * (BookCell + Gap) - Gap + Pad * 2 : 0f;
        float groupWidth = size.X + (HasBook ? bookWidth + 12f : 0f);
        float left = (Size.X - groupWidth) / 2f;
        _book = HasBook ? new Rect2(left, (Size.Y - height) / 2, bookWidth, height) : new Rect2();
        _panel = new Rect2(new Vector2(left + (HasBook ? bookWidth + 12f : 0f), (Size.Y - height) / 2), size);
        float x0 = _panel.Position.X + Pad;
        float y = _panel.Position.Y + Pad + 34 + 22;

        if (_creative)
        {
            for (int r = 0; r < CatalogueRows; r++)
            for (int c = 0; c < Columns; c++)
                _slots.Add((new Rect2(x0 + c * (Cell + Gap), y + r * (Cell + Gap), Cell, Cell), Area.Catalogue, r * Columns + c));
        }
        else
        {
            // Armour column at the left.
            for (int i = 0; i < PlayerInventory.ArmorSlots; i++)
                _slots.Add((new Rect2(x0, y + i * (Cell + Gap), Cell, Cell), Area.Armor, i));
            float right = x0 + RowWidth;
            if (ScreenMode == Mode.Furnace)
            {
                // Input above the flame, fuel below; arrow to the output.
                float fx = right - (Cell * 2 + 90);
                float midY = y + (TopRows * (Cell + Gap) - Gap) / 2 - Cell / 2;
                _slots.Add((new Rect2(fx, midY - Cell - 10, Cell, Cell), Area.Furnace, FurnaceState.InputSlot));
                _slots.Add((new Rect2(fx, midY + Cell + 10, Cell, Cell), Area.Furnace, FurnaceState.FuelSlot));
                _slots.Add((new Rect2(right - Cell, midY, Cell, Cell), Area.Furnace, FurnaceState.OutputSlot));
                _flameGauge = new Rect2(fx + Cell / 2 - 9, midY + 6, 18, Cell - 12);
                _arrowGauge = new Rect2(fx + Cell + 20, midY + Cell / 2 - 7, right - Cell - (fx + Cell + 20) - 16, 14);
            }
            else
            {
                int n = _craft.Width;
                float gridW = n * Cell + (n - 1) * Gap;
                float gx = right - (gridW + 50 + Cell + Gap);
                float gy = y + (TopRows * (Cell + Gap) - Gap - (n * Cell + (n - 1) * Gap)) / 2;
                for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                    _slots.Add((new Rect2(gx + c * (Cell + Gap), gy + r * (Cell + Gap), Cell, Cell), Area.Craft, r * n + c));
                float oy = gy + (n * Cell + (n - 1) * Gap) / 2 - Cell / 2;
                _slots.Add((new Rect2(gx + gridW + 50 + Gap, oy, Cell, Cell), Area.Output, 0));
            }
        }
        y += TopRows * (Cell + Gap) + 18;
        for (int r = 0; r < PlayerInventory.MainRows; r++)
        for (int c = 0; c < Columns; c++)
            _slots.Add((new Rect2(x0 + c * (Cell + Gap), y + r * (Cell + Gap), Cell, Cell), Area.Inventory, PlayerInventory.HotbarSize + r * Columns + c));
        y += PlayerInventory.MainRows * (Cell + Gap) + 12;
        for (int c = 0; c < Columns; c++)
            _slots.Add((new Rect2(x0 + c * (Cell + Gap), y, Cell, Cell), Area.Inventory, c));

        if (HasBook)
        {
            float bx = _book.Position.X + Pad, by = _book.Position.Y + Pad + 34 + 22;
            if (ScreenMode != Mode.Furnace)
                _slots.Add((new Rect2(bx, by, _book.Size.X - Pad * 2, 24), Area.BookFilter, 0));
            by += 34;
            for (int r = 0; r < BookRows; r++)
            for (int c = 0; c < BookColumns; c++)
                _slots.Add((new Rect2(bx + c * (BookCell + Gap), by + r * (BookCell + Gap), BookCell, BookCell), Area.Book, r * BookColumns + c));
        }
        QueueRedraw();
    }

    private ushort CatalogueItem(int index)
    {
        int i = _catalogueScroll * Columns + index;
        return i < _catalogue.Count ? _catalogue[i] : (ushort)0;
    }

    /// <summary>Index into the book list for a visible book cell (-1 when empty).</summary>
    private int BookIndex(int cell)
    {
        int i = _bookScroll * BookColumns + cell;
        return i < BookCount ? i : -1;
    }

    public int BookEntryCount => BookCount;

    private ItemStack BookResult(int index) => ScreenMode == Mode.Furnace ? _smelting.Recipes[index].Result : _bookRecipes[index].Result;

    public ItemStack StackAt(Area area, int index) => area switch
    {
        Area.Inventory => _inventory[index],
        Area.Craft => _craft.Cells[index],
        Area.Output => _craft.Output,
        Area.Armor => _inventory.Armor(index),
        Area.Furnace => Furnace.Slots[index],
        Area.Book => BookIndex(index) is var b and >= 0 ? BookResult(b) : ItemStack.Empty,
        Area.Catalogue => CatalogueItem(index) == 0 ? ItemStack.Empty : new ItemStack(CatalogueItem(index), 1),
        _ => ItemStack.Empty,
    };

    // ------------------------------------------------------------------ interaction

    /// <summary>Applies one click to a slot (also used by the automated tests).</summary>
    public void Click(Area area, int index, bool right, bool shift)
    {
        switch (area)
        {
            case Area.Inventory:
                if (shift && Cursor.IsEmpty) ShiftFromInventory(index);
                else SlotOps.Click(ref _inventory.Slot(index), ref Cursor, right, _items);
                _inventory.NotifyChanged();
                break;
            case Area.Armor:
                if (shift && Cursor.IsEmpty) _inventory.Unequip(index);
                else SlotOps.ClickFiltered(ref _inventory.ArmorSlot(index), ref Cursor, right, _items, s => _inventory.CanWear(index, s));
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
            case Area.Furnace:
                ClickFurnace(index, right, shift);
                break;
            case Area.Book:
                ClickBook(index, shift);
                break;
            case Area.BookFilter:
                CraftableOnly = !CraftableOnly;
                _bookScroll = 0;
                RebuildBook();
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

    private void ShiftFromInventory(int index)
    {
        var stack = _inventory[index];
        if (stack.IsEmpty) return;
        if (Furnace != null)
        {
            int target = _smelting.Find(stack) != null ? FurnaceState.InputSlot : _smelting.IsFuel(stack) ? FurnaceState.FuelSlot : -1;
            if (target >= 0)
            {
                MoveInto(ref Furnace.Slots[target], ref _inventory.Slot(index));
                return;
            }
        }
        if (!_creative && _items[stack.Item].IsArmor && _inventory.TryEquip(index)) return;
        _inventory.QuickMove(index);
    }

    /// <summary>Moves as much of <paramref name="from"/> into <paramref name="into"/> as fits.</summary>
    private void MoveInto(ref ItemStack into, ref ItemStack from)
    {
        if (from.IsEmpty) return;
        if (into.IsEmpty)
        {
            into = from;
            from = ItemStack.Empty;
            return;
        }
        if (!into.CanMergeWith(from)) return;
        int move = Math.Min(from.Count, _items[into.Item].MaxStack - into.Count);
        into = into.WithCount(into.Count + move);
        from = from.WithCount(from.Count - move);
    }

    private void ClickFurnace(int slot, bool right, bool shift)
    {
        ref var s = ref Furnace.Slots[slot];
        if (shift && Cursor.IsEmpty)
        {
            s = _inventory.Add(s);
            return;
        }
        switch (slot)
        {
            case FurnaceState.InputSlot:
                SlotOps.Click(ref s, ref Cursor, right, _items);
                break;
            case FurnaceState.FuelSlot:
                SlotOps.ClickFiltered(ref s, ref Cursor, right, _items, st => _smelting.IsFuel(st));
                break;
            default:
                SlotOps.ClickTakeOnly(ref s, ref Cursor, right, _items);
                break;
        }
    }

    /// <summary>
    /// Recipe book click. Crafting: lay the recipe out in the grid from the inventory (shift = as many
    /// as possible). Furnace: move a stack of a matching input from the inventory to the furnace.
    /// </summary>
    public bool ClickBook(int cell, bool shift)
    {
        int i = BookIndex(cell);
        if (i < 0 || !Cursor.IsEmpty) return false;
        if (ScreenMode == Mode.Furnace)
        {
            var recipe = _smelting.Recipes[i];
            for (int k = 0; k < PlayerInventory.Size; k++)
            {
                if (!recipe.Input.Matches(_inventory[k], _items)) continue;
                if (!Furnace.Input.IsEmpty && !Furnace.Input.CanMergeWith(_inventory[k])) return false;
                MoveInto(ref Furnace.Input, ref _inventory.Slot(k));
                _inventory.NotifyChanged();
                return true;
            }
            return false;
        }
        bool ok = RecipeBook.Fill(_bookRecipes[i], _craft, _inventory, _items, shift);
        _inventory.NotifyChanged();
        return ok;
    }

    /// <summary>Index of a recipe in the visible book (for tests), or -1.</summary>
    public int BookCellOf(string recipeId)
    {
        for (int i = 0; i < BookCount; i++)
        {
            string id = ScreenMode == Mode.Furnace ? _smelting.Recipes[i].Id : _bookRecipes[i].Id;
            if (id != recipeId) continue;
            _bookScroll = Math.Clamp(i / BookColumns - BookRows + 1, 0, BookMaxScroll);
            if (i / BookColumns < _bookScroll) _bookScroll = i / BookColumns;
            QueueRedraw();
            return i - _bookScroll * BookColumns;
        }
        return -1;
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
        _inventory.NotifyChanged(); // the book's "craftable" state may change
    }

    /// <summary>Number key over a hovered inventory slot: swap with that hotbar slot.</summary>
    public bool HandleHotbarKey(int hotbarIndex)
    {
        if (_hover is not { Area: Area.Inventory } h) return false;
        _inventory.SwapWithHotbar(h.Index, hotbarIndex);
        QueueRedraw();
        return true;
    }

    /// <summary>Puts the carried stack and the crafting grid back into the inventory (anything that does not fit is dropped). Furnace slots stay in the furnace.</summary>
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
            _hover = SlotAt(m.Position);
            QueueRedraw();
            return;
        }
        if (e is not InputEventMouseButton mb || !mb.Pressed) return;
        if (mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            int dir = mb.ButtonIndex == MouseButton.WheelDown ? 1 : -1;
            if (HasBook && _book.HasPoint(mb.Position)) _bookScroll = Math.Clamp(_bookScroll + dir, 0, BookMaxScroll);
            else if (_creative) _catalogueScroll = Math.Clamp(_catalogueScroll + dir, 0, CatalogueMaxScroll);
            QueueRedraw();
            AcceptEvent();
            return;
        }
        if (mb.ButtonIndex is not (MouseButton.Left or MouseButton.Right)) return;
        bool right = mb.ButtonIndex == MouseButton.Right;
        var slot = SlotAt(mb.Position);
        if (slot is { } s) Click(s.Area, s.Index, right, mb.ShiftPressed);
        else if (!_panel.HasPoint(mb.Position) && !(HasBook && _book.HasPoint(mb.Position)) && !Cursor.IsEmpty)
        {
            // Outside the panels: drop the carried stack (right click drops one).
            var thrown = right ? Cursor.WithCount(1) : Cursor;
            Cursor = right ? Cursor.WithCount(Cursor.Count - 1) : ItemStack.Empty;
            _drop(thrown);
        }
        AcceptEvent();
        QueueRedraw();
    }

    // ------------------------------------------------------------------ drawing

    private static readonly Color Title = new(0.95f, 0.9f, 0.75f);
    private static readonly Color Caption = new(0.75f, 0.73f, 0.65f);
    private static readonly Color Faint = new(0.62f, 0.6f, 0.54f);
    private static readonly string[] ArmorNames = { "Head", "Body", "Legs", "Feet" };

    private void DrawPanel(Rect2 r)
    {
        DrawRect(r, new Color(0.09f, 0.1f, 0.09f, 0.94f));
        DrawRect(r, new Color(0.45f, 0.42f, 0.3f, 0.9f), false, 2f);
    }

    private string Heading => ScreenMode switch
    {
        Mode.Workbench => "Workbench",
        Mode.Furnace => "Stone Furnace",
        _ => _creative ? "Creative Inventory" : "Inventory",
    };

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.45f));
        DrawPanel(_panel);
        if (HasBook) DrawPanel(_book);
        float x0 = _panel.Position.X + Pad;
        DrawString(font, new Vector2(x0, _panel.Position.Y + Pad + 20), Heading, HorizontalAlignment.Left, -1, 22, Title);
        float captionY = _panel.Position.Y + Pad + 48;
        if (_creative)
        {
            DrawString(font, new Vector2(x0, captionY), $"All items  ·  scroll for more ({_catalogueScroll + 1}/{CatalogueMaxScroll + 1})  ·  drop a stack here to delete it",
                HorizontalAlignment.Left, -1, 13, Caption);
        }
        else
        {
            DrawString(font, new Vector2(x0, captionY), "Armour", HorizontalAlignment.Left, -1, 13, Caption);
            DrawString(font, new Vector2(x0 + Cell + 12, captionY + 34), $"Defense {_inventory.TotalDefense:0.#}", HorizontalAlignment.Left, -1, 15, Title);
            string label = ScreenMode switch
            {
                Mode.Furnace => "Smelting",
                Mode.Workbench => "Crafting (3×3)",
                _ => "Crafting (2×2)",
            };
            float labelX = ScreenMode == Mode.Furnace ? _slots.First(s => s.Area == Area.Furnace).Rect.Position.X : _slots.First(s => s.Area == Area.Craft).Rect.Position.X;
            DrawString(font, new Vector2(labelX, captionY), label, HorizontalAlignment.Left, -1, 13, Caption);
            string hint = ScreenMode switch
            {
                Mode.Furnace => "Ore or logs on top,\nfuel below.\nShift-click items to\nsend them here.",
                Mode.Workbench => "Pick a recipe on the\nleft to fill the grid.\nShift-click the result\nto craft all.",
                _ => "Bigger recipes need\na workbench.\nShift-click armour\nto wear it.",
            };
            DrawMultilineString(font, new Vector2(x0 + Cell + 12, captionY + 64), hint, HorizontalAlignment.Left, 170, 13, -1, Faint);
        }
        if (HasBook) DrawBookHeader(font);

        foreach (var (rect, area, index) in _slots)
        {
            bool hovered = _hover is { } h && h.Area == area && h.Index == index;
            if (area == Area.BookFilter)
            {
                DrawRect(rect, hovered ? new Color(0.25f, 0.27f, 0.22f) : new Color(0.17f, 0.18f, 0.15f));
                DrawRect(rect, ItemSlotPainter.SlotBorder, false, 1.5f);
                var box = new Rect2(rect.Position + new Vector2(6, 5), new Vector2(14, 14));
                DrawRect(box, new Color(0.08f, 0.08f, 0.07f));
                DrawRect(box, Caption, false, 1f);
                if (CraftableOnly) DrawRect(box.Grow(-3), new Color(0.75f, 0.85f, 0.45f));
                DrawString(font, rect.Position + new Vector2(28, 17), "Craftable only", HorizontalAlignment.Left, -1, 13, Caption);
                continue;
            }
            if (area == Area.Book)
            {
                DrawBookCell(rect, index, hovered);
                continue;
            }
            ItemSlotPainter.DrawSlot(this, rect, hovered);
            if (area == Area.Inventory && index < PlayerInventory.HotbarSize && index == _inventory.Selected)
                DrawRect(rect.Grow(1), new Color(0.98f, 0.9f, 0.62f, 0.9f), false, 2f);
            var stack = StackAt(area, index);
            if (area == Area.Armor && stack.IsEmpty)
                DrawString(font, rect.Position + new Vector2(0, Cell / 2 + 5), ArmorNames[index], HorizontalAlignment.Center, Cell, 12, new Color(1, 1, 1, 0.25f));
            ItemSlotPainter.DrawStack(this, rect, stack, _art, _items, showCount: area != Area.Catalogue);
            if (area == Area.Output) DrawArrow(new Vector2(rect.Position.X - 40, rect.Position.Y + Cell / 2), 28, 1f);
        }
        if (ScreenMode == Mode.Furnace) DrawFurnaceGauges();

        var mouse = GetLocalMousePosition();
        if (!Cursor.IsEmpty)
        {
            ItemSlotPainter.DrawStack(this, new Rect2(mouse - new Vector2(Cell / 2, Cell / 2), new Vector2(Cell, Cell)), Cursor, _art, _items);
        }
        else if (_hover is { } hov)
        {
            string text = TooltipFor(hov.Area, hov.Index);
            if (text != null) DrawTooltip(font, mouse, text);
        }
    }

    private void DrawArrow(Vector2 a, float length, float fill)
    {
        DrawLine(a, a + new Vector2(length, 0), new Color(Caption, 0.35f), 3f);
        DrawColoredPolygon(new[] { a + new Vector2(length, -7), a + new Vector2(length + 8, 0), a + new Vector2(length, 7) }, new Color(Caption, fill >= 1f ? 1f : 0.35f));
        if (fill > 0f) DrawLine(a, a + new Vector2(length * Math.Min(fill, 1f), 0), Caption, 3f);
    }

    private void DrawFurnaceGauges()
    {
        // Flame: drains from the top as the fuel item burns.
        var g = _flameGauge;
        DrawRect(g, new Color(0.06f, 0.05f, 0.05f, 0.9f));
        float burn = Furnace.BurnFraction;
        if (burn > 0)
        {
            float h = g.Size.Y * burn;
            var flame = new Rect2(g.Position.X, g.End.Y - h, g.Size.X, h);
            DrawRect(flame, new Color(0.95f, 0.45f, 0.12f));
            DrawRect(new Rect2(flame.Position.X + 4, flame.Position.Y + h * 0.3f, flame.Size.X - 8, h * 0.7f), new Color(1f, 0.8f, 0.35f));
        }
        DrawRect(g, ItemSlotPainter.SlotBorder, false, 1f);
        // Progress arrow toward the output.
        var a = _arrowGauge;
        float cook = Furnace.CookFraction(_smelting);
        DrawRect(a, new Color(0.06f, 0.05f, 0.05f, 0.9f));
        if (cook > 0) DrawRect(new Rect2(a.Position, new Vector2(a.Size.X * cook, a.Size.Y)), new Color(0.9f, 0.88f, 0.75f));
        DrawRect(a, ItemSlotPainter.SlotBorder, false, 1f);
        DrawColoredPolygon(new[] { new Vector2(a.End.X + 2, a.Position.Y - 6), new Vector2(a.End.X + 14, a.Position.Y + a.Size.Y / 2), new Vector2(a.End.X + 2, a.End.Y + 6) },
            cook > 0.98f ? new Color(0.9f, 0.88f, 0.75f) : new Color(Caption, 0.4f));
        var font = ThemeDB.FallbackFont;
        string state = Furnace.IsBurning ? $"Burning · {Furnace.BurnLeft:0} s left" : "Not burning";
        DrawString(font, new Vector2(a.Position.X, a.End.Y + 26), state, HorizontalAlignment.Left, -1, 13, Furnace.IsBurning ? new Color(1f, 0.75f, 0.4f) : Faint);
    }

    private void DrawBookHeader(Font font)
    {
        float bx = _book.Position.X + Pad;
        DrawString(font, new Vector2(bx, _book.Position.Y + Pad + 20), ScreenMode == Mode.Furnace ? "Smelting" : "Recipes", HorizontalAlignment.Left, -1, 22, Title);
        string sub = ScreenMode == Mode.Furnace
            ? "Click: send ore to the furnace"
            : $"{BookCount} recipes  ·  page {_bookScroll + 1}/{BookMaxScroll + 1}";
        DrawString(font, new Vector2(bx, _book.Position.Y + Pad + 48), sub, HorizontalAlignment.Left, -1, 12, Caption);
        if (ScreenMode == Mode.Furnace)
        {
            var fuels = string.Join(", ", _smelting.Fuels.Select(f => FuelName(f.Fuel)));
            DrawMultilineString(font, new Vector2(bx, _book.End.Y - Pad - 58), "Fuels: " + fuels, HorizontalAlignment.Left, _book.Size.X - Pad * 2, 12, -1, Faint);
        }
        else
        {
            DrawMultilineString(font, new Vector2(bx, _book.End.Y - Pad - 30), "Click: fill the grid\nShift-click: fill as many as possible", HorizontalAlignment.Left, _book.Size.X - Pad * 2, 12, -1, Faint);
        }
    }

    private string FuelName(Ingredient i) => i.Tag != null ? $"any {i.Tag}" : _items[i.Item].DisplayName.ToLowerInvariant();

    private bool BookEntryAvailable(int index) => ScreenMode == Mode.Furnace
        ? Enumerable.Range(0, PlayerInventory.Size).Any(k => _smelting.Recipes[index].Input.Matches(_inventory[k], _items))
        : RecipeBook.HasIngredients(_bookRecipes[index], _inventory, _items);

    private void DrawBookCell(Rect2 rect, int cell, bool hovered)
    {
        int i = BookIndex(cell);
        if (i < 0) return;
        bool ok = BookEntryAvailable(i);
        DrawRect(rect, ok ? new Color(0.2f, 0.24f, 0.17f, 0.9f) : new Color(0.13f, 0.13f, 0.12f, 0.9f));
        DrawRect(rect, ok ? new Color(0.5f, 0.62f, 0.35f, 0.9f) : ItemSlotPainter.SlotBorder, false, 1.5f);
        if (hovered) DrawRect(rect, ItemSlotPainter.Hover);
        ItemSlotPainter.DrawStack(this, rect, BookResult(i), _art, _items, true, ok ? 1f : 0.4f);
    }

    private string IngredientName(Ingredient ing) => ing.Tag != null ? $"any {ing.Tag}" : _items[ing.Item].DisplayName;

    private string TooltipFor(Area area, int index)
    {
        if (area == Area.BookFilter) return "Show only recipes you have the ingredients for";
        if (area == Area.Book)
        {
            int i = BookIndex(index);
            if (i < 0) return null;
            if (ScreenMode == Mode.Furnace)
            {
                var sr = _smelting.Recipes[i];
                return $"{_items[sr.Result.Item].DisplayName}\nSmelt {IngredientName(sr.Input)} · {sr.Seconds:0.#} s each" +
                       (BookEntryAvailable(i) ? "\nClick to put it in the furnace" : "\nYou have none to smelt");
            }
            var r = _bookRecipes[i];
            var parts = new Dictionary<string, int>();
            foreach (var ing in r.Cells)
            {
                if (ing.IsEmpty) continue;
                string n = IngredientName(ing);
                parts[n] = parts.GetValueOrDefault(n) + 1;
            }
            string result = r.Result.Count > 1 ? $"{r.Result.Count} × {_items[r.Result.Item].DisplayName}" : _items[r.Result.Item].DisplayName;
            return $"{result}\n{string.Join(", ", parts.Select(p => $"{p.Value} {p.Key}"))}" +
                   (r.Shaped ? $"\nShaped {r.Width}×{r.Height}" : "\nAny arrangement") +
                   (BookEntryAvailable(i) ? "\nClick to fill the grid" : "\nMissing ingredients");
        }
        var st = StackAt(area, index);
        if (st.IsEmpty)
        {
            if (area == Area.Armor) return $"{ArmorNames[index]} armour slot";
            if (area == Area.Furnace)
                return index switch
                {
                    FurnaceState.InputSlot => "Input: ore, cobblestone or logs",
                    FurnaceState.FuelSlot => "Fuel: coal, charcoal, wood",
                    _ => "Output",
                };
            return null;
        }
        return ItemSlotPainter.Describe(st, _items, _blocks, _smelting);
    }

    private void DrawTooltip(Font font, Vector2 mouse, string text)
    {
        var lines = text.Split('\n');
        float w = 0;
        foreach (var l in lines) w = Math.Max(w, font.GetStringSize(l, HorizontalAlignment.Left, -1, 15).X);
        var box = new Rect2(mouse + new Vector2(16, 10), new Vector2(w + 16, lines.Length * 19 + 10));
        if (box.End.X > Size.X) box.Position = new Vector2(Size.X - box.Size.X - 4, box.Position.Y);
        if (box.End.Y > Size.Y) box.Position = new Vector2(box.Position.X, Size.Y - box.Size.Y - 4);
        DrawRect(box, new Color(0.05f, 0.04f, 0.08f, 0.95f));
        DrawRect(box, new Color(0.42f, 0.3f, 0.7f, 0.9f), false, 1.5f);
        for (int i = 0; i < lines.Length; i++)
            DrawString(font, box.Position + new Vector2(8, 20 + i * 19), lines[i], HorizontalAlignment.Left, -1, 15,
                i == 0 ? Colors.White : new Color(0.7f, 0.7f, 0.75f));
    }
}
