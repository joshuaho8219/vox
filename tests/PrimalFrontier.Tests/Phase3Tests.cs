using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.Physics;
using PrimalFrontier.Voxel.Textures;
using PrimalFrontier.Voxel.Generation;
using PrimalFrontier.Voxel.World;
using Xunit;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Tests;

public class ItemRegistryTests
{
    [Fact]
    public void BlocksGetItemsButVariantsAndLiquidsDoNot()
    {
        var items = TestData.Items;
        var blocks = TestData.Registry;
        Assert.True(items.TryGet("stone", out var stone));
        Assert.Equal(blocks.IdOf("stone"), stone.Block);
        Assert.False(items.TryGet("oak_log[x]", out _));
        Assert.False(items.TryGet("water", out _));
        Assert.False(items.TryGet("air", out _));
        // Variants resolve to the base item.
        Assert.Equal(items.IdOf("oak_log"), items.ItemOfBlock(blocks.IdOf("oak_log[z]")));
        Assert.Equal(0, items.ItemOfBlock(blocks.IdOf("water")));
        Assert.True(items.Get("oak_planks").HasTag("planks"));
    }

    [Fact]
    public void ToolsLoadFromJson()
    {
        var pick = TestData.Items.Get("flint_pickaxe");
        Assert.True(pick.IsTool);
        Assert.Equal("pickaxe", pick.ToolType);
        Assert.Equal(1, pick.ToolTier);
        Assert.Equal(1, pick.MaxStack);
        Assert.True(pick.Durability > 0);
        Assert.False(pick.IsBlock);
        Assert.Equal(64, TestData.Items.Get("stick").MaxStack);
    }

    [Fact]
    public void EveryBlockDropResolvesToAnItem()
    {
        foreach (var b in TestData.Registry.Blocks)
        foreach (var d in b.Drops)
            Assert.True(TestData.Items.TryGet(d.Item, out _), $"{b.Name} drops unknown item {d.Item}");
    }

    [Fact]
    public void IconsAreDeterministicAndVisible()
    {
        foreach (var item in TestData.Items.Items.Where(i => i.Icon != null))
        {
            var a = ItemIconGenerator.Generate(item.Icon, item.Name);
            var b = ItemIconGenerator.Generate(item.Icon, item.Name);
            Assert.Equal(a, b);
            int opaque = 0;
            for (int i = 3; i < a.Length; i += 4) if (a[i] > 0) opaque++;
            Assert.True(opaque > 40, $"{item.Name} icon has only {opaque} opaque pixels");
        }
    }
}

public class InventoryTests
{
    private static PlayerInventory New() => new(TestData.Items);
    private static ushort Id(string n) => TestData.Items.IdOf(n);

    [Fact]
    public void AddFillsStacksHotbarFirstThenMain()
    {
        var inv = New();
        Assert.Equal(0, inv.Add(Id("dirt"), 70));
        Assert.Equal(64, inv[0].Count);
        Assert.Equal(6, inv[1].Count);
        Assert.Equal(0, inv.Add(Id("dirt"), 10));
        Assert.Equal(16, inv[1].Count);
        // Fill the hotbar: the next stack goes to the main inventory.
        for (int i = 2; i < PlayerInventory.HotbarSize; i++) inv.SetSlot(i, new ItemStack(Id("sand"), 64));
        Assert.Equal(0, inv.Add(Id("stone"), 5));
        Assert.Equal(Id("stone"), inv[PlayerInventory.HotbarSize].Item);
        // Completely full: the remainder comes back.
        var fresh = New();
        int left = fresh.Add(Id("gravel"), 64 * PlayerInventory.Size + 7);
        Assert.Equal(7, left);
    }

    [Fact]
    public void ToolsNeverStackAndWear()
    {
        var inv = New();
        Assert.Equal(0, inv.Add(Id("flint_pickaxe"), 2));
        Assert.Equal(1, inv[0].Count);
        Assert.Equal(1, inv[1].Count);
        var def = TestData.Items.Get("flint_pickaxe");
        for (int i = 0; i < def.Durability - 1; i++) Assert.False(inv.DamageSelected());
        Assert.Equal(def.Durability - 1, inv[0].Damage);
        Assert.True(inv.DamageSelected());
        Assert.True(inv[0].IsEmpty);
        // A worn tool does not merge with a new one.
        Assert.False(new ItemStack(def.Id, 1, 3).CanMergeWith(new ItemStack(def.Id, 1)));
    }

    [Fact]
    public void CreativeNeverConsumesOrWears()
    {
        var inv = New();
        inv.Infinite = true;
        inv.Pick(Id("stone"));
        for (int i = 0; i < 100; i++) Assert.True(inv.ConsumeSelected());
        Assert.Equal(64, inv.SelectedStack.Count);
        inv.Selected = 1;
        inv.SetSlot(1, new ItemStack(Id("flint_axe"), 1));
        Assert.False(inv.DamageSelected(1000));
        Assert.Equal(0, inv[1].Damage);
    }

    [Fact]
    public void ClickOperations()
    {
        var items = TestData.Items;
        var slot = new ItemStack(Id("dirt"), 10);
        var cursor = ItemStack.Empty;
        SlotOps.Click(ref slot, ref cursor, rightButton: true, items);   // take half
        Assert.Equal(5, slot.Count);
        Assert.Equal(5, cursor.Count);
        SlotOps.Click(ref slot, ref cursor, rightButton: true, items);   // put one back
        Assert.Equal(6, slot.Count);
        Assert.Equal(4, cursor.Count);
        SlotOps.Click(ref slot, ref cursor, rightButton: false, items);  // merge all
        Assert.Equal(10, slot.Count);
        Assert.True(cursor.IsEmpty);
        SlotOps.Click(ref slot, ref cursor, rightButton: false, items);  // pick up all
        Assert.True(slot.IsEmpty);
        Assert.Equal(10, cursor.Count);
        var other = new ItemStack(Id("sand"), 3);
        SlotOps.Click(ref other, ref cursor, rightButton: false, items); // swap
        Assert.Equal(Id("dirt"), other.Item);
        Assert.Equal(Id("sand"), cursor.Item);
        // Merging respects the stack limit.
        var full = new ItemStack(Id("sand"), 62);
        cursor = new ItemStack(Id("sand"), 5);
        SlotOps.Click(ref full, ref cursor, rightButton: false, items);
        Assert.Equal(64, full.Count);
        Assert.Equal(3, cursor.Count);
    }

    [Fact]
    public void QuickMoveAndHotbarSwap()
    {
        var inv = New();
        inv.SetSlot(0, new ItemStack(Id("dirt"), 20));
        inv.SetSlot(15, new ItemStack(Id("dirt"), 50));
        Assert.True(inv.QuickMove(0));
        Assert.True(inv[0].IsEmpty);
        Assert.Equal(64, inv[15].Count);
        Assert.Equal(6, inv[10].Count);
        Assert.True(inv.QuickMove(15));
        Assert.Equal(64, inv[0].Count);
        inv.SwapWithHotbar(10, 3);
        Assert.Equal(6, inv[3].Count);
        Assert.True(inv[10].IsEmpty);
    }

    [Fact]
    public void PersistenceRoundTripsByName()
    {
        var inv = New();
        inv.SetSlot(0, new ItemStack(Id("cobblestone"), 33));
        inv.SetSlot(12, new ItemStack(Id("flint_shovel"), 1, 9));
        inv.SetSlot(39, new ItemStack(Id("stick"), 4));
        var saved = InventoryPersistence.Save(inv);
        saved.Add(new SavedStack { Slot = 5, Item = "removed_item", Count = 3 });
        var back = New();
        var missing = new List<string>();
        Assert.Equal(3, InventoryPersistence.Load(back, saved, missing));
        Assert.Equal(new[] { "removed_item" }, missing);
        for (int i = 0; i < PlayerInventory.Size; i++) Assert.Equal(inv[i], back[i]);
    }
}

public class CraftingTests
{
    private static ushort Id(string n) => TestData.Items.IdOf(n);

    private static CraftingGrid Grid(params string[] cells)
    {
        var g = new CraftingGrid(TestData.Recipes, 2, 2);
        for (int i = 0; i < cells.Length; i++)
            if (cells[i] != null) g.Cells[i] = new ItemStack(Id(cells[i]), 2);
        g.Refresh();
        return g;
    }

    [Fact]
    public void ShapelessPlanksFromAnyCell()
    {
        Assert.Equal(Id("oak_planks"), Grid(null, null, null, "oak_log").Output.Item);
        Assert.Equal(4, Grid("oak_log").Output.Count);
        Assert.Equal(Id("pine_planks"), Grid(null, "pine_log").Output.Item);
        Assert.True(Grid("oak_log", "oak_log").Output.IsEmpty);
    }

    [Fact]
    public void ShapedRecipesMatchAnywhereAndMirror()
    {
        // Sticks from any planks (tag), in either column.
        Assert.Equal(Id("stick"), Grid("oak_planks", null, "birch_planks", null).Output.Item);
        Assert.Equal(Id("stick"), Grid(null, "pine_planks", null, "pine_planks").Output.Item);
        // Pickaxe and its mirror image.
        Assert.Equal(Id("flint_pickaxe"), Grid("flint", "flint", "stick", "plant_fiber").Output.Item);
        Assert.Equal(Id("flint_pickaxe"), Grid("flint", "flint", "plant_fiber", "stick").Output.Item);
        // Axe needs the empty cell; shovel is a column.
        Assert.Equal(Id("flint_axe"), Grid("flint", "flint", "stick", null).Output.Item);
        Assert.Equal(Id("flint_axe"), Grid("flint", "flint", null, "stick").Output.Item);
        Assert.Equal(Id("flint_shovel"), Grid(null, "flint", null, "stick").Output.Item);
        // Upside down does not match.
        Assert.True(Grid("stick", null, "flint", null).Output.IsEmpty);
    }

    [Fact]
    public void CraftConsumesOneOfEachIngredient()
    {
        var g = Grid("flint", "flint", "stick", "plant_fiber");
        var result = g.Craft();
        Assert.Equal(Id("flint_pickaxe"), result.Item);
        Assert.All(g.Cells, c => Assert.Equal(1, c.Count));
        Assert.Equal(Id("flint_pickaxe"), g.Craft().Item);
        Assert.All(g.Cells, c => Assert.True(c.IsEmpty));
        Assert.True(g.Output.IsEmpty);
    }
}

public class HarvestTests
{
    private static BlockDefinition B(string n) => TestData.Registry.Get(n);
    private static ItemDefinition I(string n) => TestData.Items.Get(n);

    [Fact]
    public void HandsBreakSoftBlocksAndDrop()
    {
        var r = HarvestRules.Evaluate(B("dirt"), null);
        Assert.Equal(0.75f, r.Seconds, 3);
        Assert.True(r.Drops);
        Assert.True(HarvestRules.Evaluate(B("tall_grass"), null).Seconds == 0f);
        Assert.True(HarvestRules.Evaluate(B("bedrock"), I("copper_pickaxe")).Unbreakable);
    }

    [Fact]
    public void StoneNeedsAPickaxe()
    {
        var hand = HarvestRules.Evaluate(B("stone"), null);
        Assert.False(hand.Drops);
        Assert.Equal(1.5f * 1.5f * HarvestRules.WrongToolPenalty, hand.Seconds, 3);
        var axe = HarvestRules.Evaluate(B("stone"), I("flint_axe"));
        Assert.False(axe.Drops);
        var pick = HarvestRules.Evaluate(B("stone"), I("flint_pickaxe"));
        Assert.True(pick.Drops);
        Assert.Equal(1.5f * 1.5f / 2.5f, pick.Seconds, 3);
        // Copper ore needs a pickaxe (tier 1).
        Assert.False(HarvestRules.Evaluate(B("copper_ore"), null).Drops); // tier 1 since Phase 4 (smelting needs it)
        Assert.True(HarvestRules.Evaluate(B("copper_ore"), I("copper_pickaxe")).Drops);
    }

    [Fact]
    public void MatchingToolsSpeedUpWithoutBeingRequired()
    {
        Assert.True(HarvestRules.Evaluate(B("oak_log"), null).Drops);
        Assert.True(HarvestRules.Evaluate(B("oak_log"), I("flint_axe")).Seconds < HarvestRules.Evaluate(B("oak_log"), null).Seconds);
        Assert.Equal(HarvestRules.Evaluate(B("oak_log"), null).Seconds, HarvestRules.Evaluate(B("oak_log"), I("flint_shovel")).Seconds);
        Assert.Equal(1, HarvestRules.WearFor(B("dirt"), I("flint_shovel")));
        Assert.Equal(0, HarvestRules.WearFor(B("tall_grass"), I("flint_shovel")));
        Assert.Equal(0, HarvestRules.WearFor(B("dirt"), I("stick")));
    }
}

public class ItemEntityTests
{
    private static VoxelWorldData Ground(int groundY, out VoxelPhysics physics)
    {
        var reg = TestData.Registry;
        var world = new VoxelWorldData();
        for (int cz = -1; cz <= 1; cz++)
        for (int cx = -1; cx <= 1; cx++)
        {
            var col = new ChunkColumn(cx, cz);
            for (int cy = 0; cy < ChunksPerColumn; cy++) col.Chunks[cy] = new ChunkData(cx, cy, cz);
            world.Add(col);
        }
        for (int z = -8; z < 8; z++)
        for (int x = -8; x < 8; x++)
            world.SetBlock(x, groundY, z, reg.IdOf("stone"));
        physics = new VoxelPhysics(world, reg);
        return world;
    }

    [Fact]
    public void DroppedItemFallsAndRests()
    {
        var world = Ground(40, out var physics);
        var e = new ItemEntityState { Position = new Vector3(0.5f, 50f, 0.5f), Velocity = new Vector3(3f, 4f, 0f) };
        for (int i = 0; i < 400; i++) ItemEntityPhysics.Step(e, physics, world, TestData.Registry, 1f / 60f);
        Assert.True(e.OnGround);
        Assert.Equal(41f, e.Position.Y, 2);
        Assert.True(e.Velocity.Length() < 0.01f);
        Assert.InRange(e.Position.X, 0.6f, 4f); // slid a little, then stopped
    }

    [Fact]
    public void ItemInsideABlockIsPushedOut()
    {
        var world = Ground(40, out var physics);
        var e = new ItemEntityState { Position = new Vector3(0.5f, 40.2f, 0.5f) };
        for (int i = 0; i < 60; i++) ItemEntityPhysics.Step(e, physics, world, TestData.Registry, 1f / 60f);
        Assert.True(e.Position.Y >= 41f - 0.01f);
        Assert.True(e.OnGround);
    }
}

public class TreeShapeTests
{
    /// <summary>The top log of every trunk or branch has leaves directly above it (no bare stumps poking out).</summary>
    [Theory]
    [InlineData(4242L)]
    [InlineData(-334135501385211662L)]
    [InlineData(123456789L)]
    [InlineData(99L)]
    public void TreeTopsAreCoveredByLeaves(long seed)
    {
        var reg = TestData.Registry;
        var gen = new WorldGenerator(seed, reg);
        int trees = 0;
        var bare = new List<string>();
        var (sx, sz, _) = gen.FindSpawnColumn(); // spawn is always on land
        for (int cz = (sz >> ChunkShift) - 4; cz <= (sz >> ChunkShift) + 4; cz++)
        for (int cx = (sx >> ChunkShift) - 4; cx <= (sx >> ChunkShift) + 4; cx++)
        {
            var col = gen.GenerateColumn(cx, cz);
            for (int z = 0; z < ChunkSize; z++)
            for (int x = 0; x < ChunkSize; x++)
            for (int y = WorldHeight - 2; y > 1; y--)
            {
                ushort id = col.GetLocal(x, y, z);
                if (id == 0 || reg.RenderOf[id] == BlockRenderType.Leaves) continue;
                if (!reg[id].Name.Contains("_log")) break; // reached the ground below any tree
                ushort below = col.GetLocal(x, y - 1, z);
                bool belowIsGround = below != 0 && reg.RenderOf[below] != BlockRenderType.Leaves
                                     && !reg[below].Name.Contains("_log");
                if (belowIsGround && !reg[col.GetLocal(x, y + 1, z)].Name.Contains("_log"))
                    break; // an exposed root at the base of a trunk
                trees++;
                ushort above = col.GetLocal(x, y + 1, z);
                if (reg.RenderOf[above] != BlockRenderType.Leaves)
                    bare.Add($"{reg[id].Name} at {cx * ChunkSize + x},{y},{cz * ChunkSize + z} has {reg[above].Name} above");
                break;
            }
        }
        Assert.True(trees > 10, $"only {trees} tree tops found");
        Assert.True(bare.Count == 0, $"{bare.Count}/{trees} bare tops: " + string.Join("; ", bare.Take(8)));
    }
}
