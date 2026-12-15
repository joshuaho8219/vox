using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using PrimalFrontier.Game.Core;
using PrimalFrontier.Game.World;
using PrimalFrontier.Game.UI;
using PrimalFrontier.Voxel.Items;

namespace PrimalFrontier.Game.Testing;

/// <summary>
/// Automated UI walkthrough (run with "-- --menutest"). Presses the real buttons by label:
/// title -> Play -> Create New World (Creative) -> Create World -> (in game) hotbar key, block edit,
/// pause -> Settings -> Done -> Save &amp; Quit to Title -> Play Selected (reopen, verify the edited
/// block, mode and hotbar persisted) -> Save &amp; Quit -> verifies the world is listed -> deletes it -> quits.
/// Screenshots of every screen are written to --out.
/// </summary>
public partial class MenuTest : Node
{
    private readonly GameRoot _root;
    private readonly string _outDir;
    private readonly List<string> _failures = new();
    private int _shot;

    public MenuTest(GameRoot root, Dictionary<string, string> args)
    {
        _root = root;
        Name = "MenuTest";
        _outDir = args.TryGetValue("out", out var o) && o.Length > 0 ? o : ProjectSettings.GlobalizePath("user://menutest");
        System.IO.Directory.CreateDirectory(_outDir);
    }

    public override void _Ready() => Run();

    private async void Run()
    {
        try
        {
            await Frames(10);
            await Shot("title");
            Press("Settings");
            await Frames(5);
            await Shot("settings_graphics");
            Press("Done");
            await Frames(3);
            Press("Play");
            await Frames(5);
            await Shot("world_select");
            Press("Create New World");
            await Frames(3);
            var name = Find<LineEdit>(_root, l => l.Text == "New World");
            if (name == null) throw new Exception("World name field not found");
            name.Text = "Menu Test World";
            var seed = Find<LineEdit>(_root, l => l.PlaceholderText.StartsWith("Leave blank"));
            seed.Text = "menu-test-seed";
            var mode = Find<OptionButton>(_root, o => o.Name == "GameMode");
            if (mode == null) throw new Exception("Game mode option not found");
            mode.Select(1);
            mode.EmitSignal(OptionButton.SignalName.ItemSelected, 1);
            await Frames(2);
            await Shot("create_world");
            Press("Create World");

            var deadline = Time.GetTicksMsec() + 120_000;
            while (_root.Session == null || _root.Session.State != WorldSession.SessionState.Playing)
            {
                if (Time.GetTicksMsec() > deadline) throw new Exception("World never became playable");
                await Frames(1);
            }
            var session = _root.Session;
            session.IsAutomated = true;
            await Frames(30);
            if (!session.Creative || !session.Inventory.Infinite || session.Inventory[0].IsEmpty)
                _failures.Add("Creative world did not start in Creative with a filled hotbar");
            // Select hotbar slot 4 through the real input path, then edit the world.
            Input.ParseInputEvent(new InputEventAction { Action = InputSetup.HotbarSlot(3), Pressed = true });
            await Frames(2);
            Input.ParseInputEvent(new InputEventAction { Action = InputSetup.HotbarSlot(3), Pressed = false });
            if (session.Inventory.Selected != 3) _failures.Add($"Hotbar key did not select slot 4 (selected {session.Inventory.Selected + 1})");
            var feet = session.Player.Feet;
            var marker = new Vector3I(Mathf.FloorToInt(feet.X) + 2, Mathf.FloorToInt(feet.Y) + 3, Mathf.FloorToInt(feet.Z));
            ushort planks = GameContent.Blocks.IdOf("oak_planks");
            session.Editor.SetBlock(marker.X, marker.Y, marker.Z, planks);

            // Sprint is a toggle on Ctrl; Ctrl used as the Ctrl+Q modifier does not toggle it.
            async Task Tap(string action, bool pressed)
            {
                Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = pressed });
                await Frames(2);
            }
            await Tap(InputSetup.Sprint, true);
            await Tap(InputSetup.Sprint, false);
            bool afterTap = session.SprintToggled;
            await Tap(InputSetup.Sprint, true);
            await Tap(InputSetup.Sprint, false);
            bool afterSecondTap = session.SprintToggled;
            await Tap(InputSetup.Sprint, true);
            await Tap(InputSetup.DropItem, true);
            await Tap(InputSetup.DropItem, false);
            await Tap(InputSetup.Sprint, false);
            if (!afterTap || afterSecondTap || session.SprintToggled)
                _failures.Add($"Sprint toggle wrong: tap {afterTap}, second tap {afterSecondTap}, after Ctrl+Q {session.SprintToggled}");
            session.ItemEntities.Clear(); // the Ctrl+Q stack

            // Inventory screen through the real key binding; take a tool from the creative catalogue.
            Input.ParseInputEvent(new InputEventAction { Action = InputSetup.Inventory, Pressed = true });
            await Frames(2);
            Input.ParseInputEvent(new InputEventAction { Action = InputSetup.Inventory, Pressed = false });
            if (!session.InventoryOpen) throw new Exception("E did not open the inventory");
            ushort pickaxe = GameContent.Items.IdOf("copper_pickaxe");
            session.InventoryScreen.Click(InventoryScreen.Area.Catalogue, pickaxe - 1, false, true); // shift-click: straight into the inventory
            await Frames(3);
            await Shot("creative_inventory");
            Input.ParseInputEvent(new InputEventAction { Action = InputSetup.Inventory, Pressed = true });
            await Frames(2);
            Input.ParseInputEvent(new InputEventAction { Action = InputSetup.Inventory, Pressed = false });
            if (session.InventoryOpen) throw new Exception("E did not close the inventory");
            if (session.Inventory.CountOf(pickaxe) != 1) _failures.Add("Catalogue shift-click did not add the pickaxe");
            // A furnace with ore, fuel and a fire, and worn armour, must survive save & reload.
            var furnacePos = new Vector3I(marker.X, marker.Y + 1, marker.Z);
            session.Editor.SetBlock(furnacePos.X, furnacePos.Y, furnacePos.Z, GameContent.Blocks.OrientFacing(GameContent.Blocks.IdOf("furnace"), 1));
            var fs = session.Furnaces.GetOrCreate(furnacePos);
            fs.Input = new ItemStack(GameContent.Items.IdOf("copper_ore"), 5);
            fs.Fuel = new ItemStack(GameContent.Items.IdOf("coal"), 2);
            session.Inventory.ArmorSlot(0) = new ItemStack(GameContent.Items.IdOf("copper_helmet"), 1);
                        // A dropped item a few blocks away (out of pickup range) must survive save & reload.
            session.ItemEntities.Spawn(new ItemStack(GameContent.Items.IdOf("flint"), 3),
                new System.Numerics.Vector3(feet.X + 6, feet.Y + 4, feet.Z), System.Numerics.Vector3.Zero, 60);
            await Frames(10);
            await Shot("in_game");
            _root.Session.SetPaused(true);
            await Frames(5);
            await Shot("pause_menu");
            Press("Settings");
            await Frames(5);
            await Shot("pause_settings");
            Press("Done");
            await Frames(3);
            Press("Save & Quit to Title");
            await Frames(10);

            // Reopen the world: the edited block, game mode and hotbar selection must persist.
            Press("Play");
            await Frames(5);
            var reopenList = Find<ItemList>(_root, _ => true);
            int index = -1;
            for (int i = 0; reopenList != null && i < reopenList.ItemCount; i++)
                if (reopenList.GetItemText(i).StartsWith("Menu Test World")) index = i;
            if (index < 0) throw new Exception("World not listed for reopening");
            reopenList.Select(index);
            Press("Play Selected");
            deadline = Time.GetTicksMsec() + 120_000;
            while (_root.Session == null || _root.Session.State != WorldSession.SessionState.Playing)
            {
                if (Time.GetTicksMsec() > deadline) throw new Exception("Reopened world never became playable");
                await Frames(1);
            }
            session = _root.Session;
            session.IsAutomated = true;
            await Frames(10);
            ushort found = session.WorldData.GetBlock(marker.X, marker.Y, marker.Z);
            if (found != planks) _failures.Add($"Placed block was not persisted (found {GameContent.Blocks[found].Name} at {marker})");
            if (!session.Creative) _failures.Add("Game mode not persisted");
            if (session.Inventory.Selected != 3) _failures.Add($"Hotbar selection not persisted ({session.Inventory.Selected + 1})");
            if (session.Inventory.CountOf(GameContent.Items.IdOf("copper_pickaxe")) != 1) _failures.Add("Inventory (copper pickaxe) not persisted");
            bool flintFound = false;
            foreach (var en in session.ItemEntities.Entities)
                if (en.Stack.Item == GameContent.Items.IdOf("flint") && en.Stack.Count == 3) flintFound = true;
            if (!flintFound) _failures.Add($"Dropped item not persisted ({session.ItemEntities.Count} entities)");
            var furnaceBlock = GameContent.Blocks[session.WorldData.GetBlock(furnacePos.X, furnacePos.Y, furnacePos.Z)];
            if (furnaceBlock.Station != "furnace" || furnaceBlock.Facing != 1) _failures.Add($"Furnace block not persisted ({furnaceBlock.Name})");
            if (!session.Furnaces.TryGet(furnacePos, out var fsBack) || fsBack.Input.Item != GameContent.Items.IdOf("copper_ore")
                || !(fsBack.IsBurning || fsBack.Fuel.Count == 2))
                _failures.Add("Furnace contents not persisted");
            if (session.Inventory.Armor(0).Item != GameContent.Items.IdOf("copper_helmet")) _failures.Add("Worn armour not persisted");
            GD.Print($"[MenuTest] Reopened world: block at {marker} = {GameContent.Blocks[found].Name}, mode {session.Info.GameMode}, slot {session.Inventory.Selected + 1}");
            await Shot("reopened_world");
            session.SetPaused(true);
            await Frames(3);
            Press("Save & Quit to Title");
            await Frames(10);
            Press("Play");
            await Frames(5);
            var list = Find<ItemList>(_root, _ => true);
            bool listed = false;
            for (int i = 0; list != null && i < list.ItemCount; i++)
                if (list.GetItemText(i).StartsWith("Menu Test World")) { listed = true; list.Select(i); }
            if (!listed) _failures.Add("Saved world was not listed after Save & Quit");
            await Shot("world_list_after_save");
            var saved = WorldStorage.ListWorlds().Find(w => w.Name == "Menu Test World");
            if (saved == null || !saved.HasPlayerPosition) _failures.Add("World metadata/player position not saved");
            else GD.Print($"[MenuTest] Saved player position {saved.PlayerX:0.0},{saved.PlayerY:0.0},{saved.PlayerZ:0.0}");
            if (saved != null) WorldStorage.Delete(saved);
        }
        catch (Exception e)
        {
            _failures.Add(e.Message);
        }
        string verdict = _failures.Count == 0 ? "PASSED" : "FAILED: " + string.Join("; ", _failures);
        System.IO.File.WriteAllText(System.IO.Path.Combine(_outDir, "result.txt"), verdict + "\n");
        GD.Print("[MenuTest] " + verdict);
        _root.Quit(_failures.Count == 0 ? 0 : 1);
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Shot(string label)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        string path = System.IO.Path.Combine(_outDir, $"{_shot++:00}_{label}.png");
        using (var img = GetViewport().GetTexture().GetImage()) img.SavePng(path);
        GD.Print($"[MenuTest] Screenshot {path}");
    }

    private void Press(string text)
    {
        var b = Find<Button>(_root, x => x.Text == text && x.IsVisibleInTree() && !x.Disabled);
        if (b == null) throw new Exception($"Button '{text}' not found");
        b.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private static T Find<T>(Node n, Func<T, bool> pred) where T : Node
    {
        if (n is T t && !t.IsQueuedForDeletion() && pred(t)) return t;
        foreach (var c in n.GetChildren())
        {
            var r = Find(c, pred);
            if (r != null) return r;
        }
        return null;
    }
}
