using System.Collections.Generic;
using System.Linq;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.Textures;
using Xunit;

namespace PrimalFrontier.Tests;

public class StationBlockTests
{
    [Fact]
    public void FurnaceHasFourFacingsSharingOneItem()
    {
        var reg = TestData.Registry;
        var items = TestData.Items;
        var furnace = reg.Get("furnace");
        Assert.Equal("furnace", furnace.Station);
        Assert.NotNull(furnace.FacingVariants);
        int front = reg.TextureLayer("furnace_front"), side = reg.TextureLayer("cobblestone");
        // Facing index -> face that shows the front texture.
        var frontFace = new[] { BlockFace.NegZ, BlockFace.PosX, BlockFace.PosZ, BlockFace.NegX };
        for (int d = 0; d < 4; d++)
        {
            var v = reg[reg.OrientFacing(furnace.Id, d)];
            Assert.Equal(d, v.Facing);
            Assert.Equal("furnace", v.Station);
            Assert.Equal(items.IdOf("furnace"), items.ItemOfBlock(v.Id));
            for (int f = 0; f < 6; f++)
            {
                var face = (BlockFace)f;
                if (face is BlockFace.PosY or BlockFace.NegY) continue;
                Assert.Equal(face == frontFace[d] ? front : side, v.FaceLayers[f]);
            }
        }
        Assert.Equal(reg.IdOf("stone"), reg.OrientFacing(reg.IdOf("stone"), 2)); // other blocks are unchanged
        Assert.False(items.TryGet("furnace[e]", out _));
    }

    [Fact]
    public void WorkbenchAndTorchAreDataDriven()
    {
        var reg = TestData.Registry;
        Assert.Equal("workbench", reg.Get("workbench").Station);
        var torch = reg.Get("torch");
        Assert.True(torch.LightEmission > 10);
        Assert.False(torch.Solid);
        Assert.True(torch.NeedsSupport);
    }

    [Fact]
    public void NewTexturesAndIconsRender()
    {
        var gen = new TextureGenerator(TestData.TexturesJson);
        foreach (var name in new[] { "workbench_top", "workbench_side", "furnace_front", "furnace_top", "torch" })
        {
            Assert.True(gen.Has(name), name);
            var px = gen.Generate(name);
            Assert.True(px.Where((_, i) => i % 4 == 3 && px[i] > 0).Count() > 60, $"{name} is nearly empty");
        }
        var items = TestData.Items;
        foreach (var name in new[] { "copper_ingot", "fiber_hood", "copper_chestplate", "fiber_leggings", "copper_boots" })
        {
            var def = items.Get(name);
            var icon = ItemIconGenerator.Generate(def.Icon, def.Name);
            Assert.True(icon.Where((_, i) => i % 4 == 3 && icon[i] > 0).Count() > 80, $"{name} icon is nearly empty");
        }
    }

    [Fact]
    public void CopperOreNeedsOnlyAFlintPickaxeNow()
    {
        var reg = TestData.Registry;
        var items = TestData.Items;
        Assert.True(HarvestRules.Evaluate(reg.Get("copper_ore"), items.Get("flint_pickaxe")).Drops);
        Assert.False(HarvestRules.Evaluate(reg.Get("copper_ore"), null).Drops);
        Assert.True(HarvestRules.Evaluate(reg.Get("furnace"), items.Get("stone_pickaxe")).Drops);
    }
}

public class WorkbenchRecipeTests
{
    private static ItemStack S(string name, int n = 1) => new(TestData.Items.IdOf(name), n);

    private static Recipe Match(int w, int h, params string[] cells)
    {
        var grid = new ItemStack[w * h];
        for (int i = 0; i < cells.Length; i++) if (cells[i] != null) grid[i] = S(cells[i]);
        return TestData.Recipes.Match(grid, w, h);
    }

    [Fact]
    public void WorkbenchFromMixedPlanksInTheHandGrid()
    {
        Assert.Equal("workbench", Match(2, 2, "oak_planks", "birch_planks", "pine_planks", "oak_planks")?.Id);
    }

    [Fact]
    public void ThreeByThreeRecipesNeedTheWorkbench()
    {
        var hand = RecipeBook.Available(TestData.Recipes, 2, 2).Select(r => r.Id).ToHashSet();
        var bench = RecipeBook.Available(TestData.Recipes, 3, 3).Select(r => r.Id).ToHashSet();
        Assert.Contains("workbench", hand);
        Assert.Contains("torch", hand);
        Assert.DoesNotContain("furnace", hand);
        Assert.DoesNotContain("stone_pickaxe", hand);
        Assert.Contains("furnace", bench);
        Assert.Contains("copper_chestplate", bench);
        Assert.True(hand.IsSubsetOf(bench));
    }

    [Fact]
    public void FurnaceStoneAndCopperToolsMatch()
    {
        const string c = "cobblestone";
        Assert.Equal("furnace", Match(3, 3, c, c, c, c, null, c, c, c, c)?.Id);
        Assert.Equal("stone_pickaxe", Match(3, 3, c, c, c, null, "stick", null, null, "stick", null)?.Id);
        Assert.Equal("stone_axe", Match(3, 3, null, c, c, null, "stick", c, null, "stick", null)?.Id); // mirrored
        const string i = "copper_ingot";
        Assert.Equal("copper_pickaxe", Match(3, 3, i, i, i, null, "stick", null, null, "stick", null)?.Id);
        Assert.Equal("copper_helmet", Match(3, 3, i, i, i, i, null, i)?.Id);
        Assert.Equal("copper_boots", Match(3, 3, null, null, null, i, null, i, i, null, i)?.Id);
    }

    [Fact]
    public void TorchesAcceptCoalOrCharcoal()
    {
        Assert.Equal("torch", Match(2, 2, "coal", null, "stick", null)?.Id);
        Assert.Equal("torch", Match(2, 2, null, "charcoal", null, "stick")?.Id);
    }
}

public class SmeltingTests
{
    private static ItemStack S(string name, int n = 1) => new(TestData.Items.IdOf(name), n);

    [Fact]
    public void SmeltsCopperOreWithCoal()
    {
        var f = new FurnaceState();
        f.Input = S("copper_ore", 10);
        f.Fuel = S("coal", 2);
        bool changed = f.Tick(0.5f, TestData.Smelting, TestData.Items);
        Assert.True(changed && f.IsBurning);
        Assert.Equal(1, f.Fuel.Count);
        f.Tick(9.6f, TestData.Smelting, TestData.Items); // 10.1 s in total
        Assert.Equal(S("copper_ingot", 1), f.Output);
        Assert.Equal(9, f.Input.Count);
        // One coal (80 s) smelts eight items; the second coal lights for the ninth.
        f.Tick(71f, TestData.Smelting, TestData.Items); // 81.1 s: the first coal ran out at 80.5 s
        Assert.Equal(8, f.Output.Count);
        Assert.Equal(0, f.Fuel.Count);
        Assert.True(f.IsBurning);
    }

    [Fact]
    public void DoesNotBurnFuelWithoutSomethingToSmelt()
    {
        var f = new FurnaceState();
        f.Fuel = S("oak_planks", 3);
        f.Tick(30f, TestData.Smelting, TestData.Items);
        Assert.False(f.IsBurning);
        Assert.Equal(3, f.Fuel.Count);
        f.Input = S("dirt", 5); // not smeltable
        f.Tick(30f, TestData.Smelting, TestData.Items);
        Assert.Equal(3, f.Fuel.Count);
    }

    [Fact]
    public void StopsWhenTheOutputIsFullOrDifferent()
    {
        var f = new FurnaceState();
        f.Input = S("cobblestone", 4);
        f.Fuel = S("coal", 1);
        f.Output = S("copper_ingot", 1); // different item blocks the output
        f.Tick(20f, TestData.Smelting, TestData.Items);
        Assert.Equal(4, f.Input.Count);
        Assert.Equal(1, f.Fuel.Count);
        f.Output = S("stone", 63);
        f.Tick(25f, TestData.Smelting, TestData.Items);
        Assert.Equal(64, f.Output.Count);
        Assert.Equal(3, f.Input.Count);
        Assert.Equal(0f, f.Progress);
    }

    [Fact]
    public void LogsAreFuelAndInputAndProgressDecaysWhenTheFireIsOut()
    {
        var sm = TestData.Smelting;
        Assert.Equal(15f, sm.FuelSeconds(S("birch_log")));
        Assert.Equal(80f, sm.FuelSeconds(S("charcoal")));
        Assert.Equal(0f, sm.FuelSeconds(S("cobblestone")));
        Assert.Equal("charcoal", sm.Find(S("pine_log"))?.Id);

        var f = new FurnaceState();
        f.Input = S("copper_ore", 2);
        f.Fuel = S("stick", 1); // 5 s of fire
        f.Tick(5f, sm, TestData.Items);
        Assert.False(f.IsBurning);
        Assert.InRange(f.Progress, 4.5f, 5.01f);
        f.Tick(1f, sm, TestData.Items);
        Assert.InRange(f.Progress, 2.5f, 3.01f); // cools at twice the cooking speed
        Assert.True(f.Output.IsEmpty);
    }
}

public class EquipmentTests
{
    private static ItemStack S(string name, int n = 1) => new(TestData.Items.IdOf(name), n);

    [Fact]
    public void ArmourGoesOnlyInItsSlot()
    {
        var items = TestData.Items;
        var inv = new PlayerInventory(items);
        var hood = items.Get("fiber_hood");
        Assert.Equal(EquipSlot.Head, hood.ArmorSlot);
        Assert.Equal(1, hood.MaxStack);
        Assert.True(inv.CanWear(0, S("fiber_hood")));
        Assert.False(inv.CanWear(1, S("fiber_hood")));
        Assert.False(inv.CanWear(0, S("dirt")));

        var cursor = S("dirt", 5);
        SlotOps.ClickFiltered(ref inv.ArmorSlot(0), ref cursor, false, items, s => inv.CanWear(0, s));
        Assert.True(inv.Armor(0).IsEmpty);
        cursor = S("fiber_hood");
        SlotOps.ClickFiltered(ref inv.ArmorSlot(0), ref cursor, false, items, s => inv.CanWear(0, s));
        Assert.Equal(S("fiber_hood"), inv.Armor(0));
        Assert.True(cursor.IsEmpty);
    }

    [Fact]
    public void ShiftClickEquipsAndDefenseAddsUp()
    {
        var items = TestData.Items;
        var inv = new PlayerInventory(items);
        inv.Add(S("copper_chestplate"));
        inv.Add(S("fiber_sandals"));
        inv.Add(S("copper_chestplate"));
        Assert.True(inv.TryEquip(0));
        Assert.True(inv.TryEquip(1));
        Assert.False(inv.TryEquip(2)); // body slot already taken
        Assert.Equal(items.Get("copper_chestplate").Defense + items.Get("fiber_sandals").Defense, inv.TotalDefense);
        Assert.True(inv.Unequip(PlayerInventory.ArmorIndex(EquipSlot.Feet)));
        Assert.Equal(1, inv.CountOf(items.IdOf("fiber_sandals")));
    }

    [Fact]
    public void ArmourAndFurnaceSlotsSurviveSaving()
    {
        var items = TestData.Items;
        var inv = new PlayerInventory(items);
        inv.Add(S("copper_helmet"));
        inv.TryEquip(0);
        inv.SetSlot(3, S("torch", 12));
        var saved = InventoryPersistence.Save(inv);
        var back = new PlayerInventory(items);
        InventoryPersistence.Load(back, saved);
        Assert.Equal(S("copper_helmet"), back.Armor(0));
        Assert.Equal(S("torch", 12), back[3]);
        // A non-armour item saved into an armour slot is refused.
        var bad = new List<SavedStack> { new() { Slot = PlayerInventory.Size + 2, Item = "dirt", Count = 4 } };
        var other = new PlayerInventory(items);
        InventoryPersistence.Load(other, bad);
        Assert.True(other.Armor(2).IsEmpty);

        var f = new FurnaceState();
        f.Input = S("copper_ore", 3);
        f.Output = S("copper_ingot", 2);
        var fs = StackPersistence.Save(f.Slots, items);
        var g = new FurnaceState();
        StackPersistence.Load(g.Slots, fs, items);
        Assert.Equal(f.Input, g.Input);
        Assert.Equal(f.Output, g.Output);
        Assert.True(g.Fuel.IsEmpty);
    }

    [Fact]
    public void OutputSlotsAreTakeOnly()
    {
        var items = TestData.Items;
        var slot = S("copper_ingot", 5);
        var cursor = S("dirt", 1);
        SlotOps.ClickTakeOnly(ref slot, ref cursor, false, items);
        Assert.Equal(5, slot.Count); // cannot swap or put in
        cursor = S("copper_ingot", 62);
        SlotOps.ClickTakeOnly(ref slot, ref cursor, false, items);
        Assert.Equal(64, cursor.Count);
        Assert.Equal(3, slot.Count);
        cursor = ItemStack.Empty;
        SlotOps.ClickTakeOnly(ref slot, ref cursor, true, items);
        Assert.Equal(2, cursor.Count);
        Assert.Equal(1, slot.Count);
    }
}

public class RecipeBookTests
{
    private static ItemStack S(string name, int n = 1) => new(TestData.Items.IdOf(name), n);
    private static Recipe R(string id) => TestData.Recipes.Recipes.First(r => r.Id == id);

    [Fact]
    public void FillsTheGridFromTheInventory()
    {
        var items = TestData.Items;
        var inv = new PlayerInventory(items);
        inv.Add(S("cobblestone", 32));
        inv.Add(S("stick", 3));
        var grid = new CraftingGrid(TestData.Recipes, 3, 3);
        Assert.True(RecipeBook.HasIngredients(R("stone_pickaxe"), inv, items));
        Assert.True(RecipeBook.Fill(R("stone_pickaxe"), grid, inv, items));
        Assert.Equal("stone_pickaxe", grid.Current?.Id);
        Assert.Equal(29, inv.CountOf(items.IdOf("cobblestone")));
        Assert.Equal(1, inv.CountOf(items.IdOf("stick")));

        // Choosing another recipe returns the grid first.
        Assert.True(RecipeBook.Fill(R("furnace"), grid, inv, items));
        Assert.Equal("furnace", grid.Current?.Id);
        Assert.Equal(24, inv.CountOf(items.IdOf("cobblestone")));
        Assert.Equal(3, inv.CountOf(items.IdOf("stick")));

        // Clicking the same recipe again adds a layer; "all" adds as many as possible.
        Assert.True(RecipeBook.Fill(R("furnace"), grid, inv, items));
        Assert.Equal(2, grid.Cells[0].Count);
        Assert.True(RecipeBook.Fill(R("furnace"), grid, inv, items, all: true));
        Assert.Equal(4, grid.Cells[0].Count);
        Assert.Equal(0, inv.CountOf(items.IdOf("cobblestone")));
    }

    [Fact]
    public void RefusesWhenIngredientsAreMissingOrTheGridIsTooSmall()
    {
        var items = TestData.Items;
        var inv = new PlayerInventory(items);
        inv.Add(S("cobblestone", 7));
        var grid = new CraftingGrid(TestData.Recipes, 3, 3);
        grid.Cells[4] = S("dirt", 2);
        Assert.False(RecipeBook.HasIngredients(R("furnace"), inv, items));
        Assert.False(RecipeBook.Fill(R("furnace"), grid, inv, items));
        Assert.Equal(S("dirt", 2), grid.Cells[4]); // untouched
        var hand = new CraftingGrid(TestData.Recipes, 2, 2);
        inv.Add(S("cobblestone", 1));
        Assert.False(RecipeBook.Fill(R("furnace"), hand, inv, items));
    }

    [Fact]
    public void TagIngredientsUseAnyMatchingItem()
    {
        var items = TestData.Items;
        var inv = new PlayerInventory(items);
        inv.Add(S("pine_planks", 1));
        inv.Add(S("birch_planks", 3));
        var grid = new CraftingGrid(TestData.Recipes, 2, 2);
        Assert.True(RecipeBook.Fill(R("workbench"), grid, inv, items));
        Assert.Equal("workbench", grid.Current?.Id);
        Assert.Equal(0, inv.CountOf(items.IdOf("pine_planks")) + inv.CountOf(items.IdOf("birch_planks")));
        Assert.Contains(R("torch").Cells[0].Candidates(items), id => id == items.IdOf("charcoal"));
    }
}
