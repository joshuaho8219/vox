using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Godot;
using PrimalFrontier.Game.Core;
using PrimalFrontier.Game.Player;
using PrimalFrontier.Game.World;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Game.UI;
using PrimalFrontier.Voxel.Generation;
using PrimalFrontier.Voxel.Storage;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Game.Testing;

/// <summary>
/// Automated in-engine acceptance test (run with "-- --autotest"). Creates a seeded world, waits for
/// spawn, drives the player through the landscape with scripted input, takes screenshots, records
/// performance, checks the player never falls through terrain, verifies deterministic regeneration
/// and quits with exit code 0 (pass) or 1 (fail). A JSON report is written to --out.
/// </summary>
public partial class AutoTest : Node
{
    private readonly Dictionary<string, string> _args;
    private WorldSession _session;
    private readonly ScriptedInput _input = new();
    private readonly List<string> _failures = new();
    private readonly List<string> _screenshots = new();
    private readonly List<double> _frameTimes = new();
    private string _outDir;
    private double _duration;
    private double _t;
    private double _sinceSpawn = -1;
    private bool _finished;
    private System.Numerics.Vector3 _spawnPos;
    private float _maxDistance;
    private int _jumps;
    private int _frozenFrames;
    private int _shotIndex;
    private double _nextShot;
    private double _stuckTimer;
    private float _belowSurfaceWorst;
    private int _peakColumns;
    private string _determinism = "not run";
    private bool _editPhase;
    private double _walkStart = double.MaxValue;
    private readonly Dictionary<string, object> _edit = new();

    public AutoTest(Dictionary<string, string> args)
    {
        _args = args;
        Name = "AutoTest";
        _duration = args.TryGetValue("duration", out var d) && double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out var dv) ? dv : 60.0;
        _outDir = args.TryGetValue("out", out var o) && o.Length > 0 ? o : ProjectSettings.GlobalizePath("user://autotest");
        System.IO.Directory.CreateDirectory(_outDir);
    }

    public void Attach(WorldSession session)
    {
        _session = session;
        session.IsAutomated = true;
        session.BecamePlayable += OnPlayable;
    }

    private void OnPlayable()
    {
        _session.Player.InputSource = _input;
        _spawnPos = _session.Player.Feet;
        _sinceSpawn = 0;
        _nextShot = double.MaxValue;
        GD.Print($"[AutoTest] Playable after {_session.LoadSeconds:0.00}s; spawn {_spawnPos}");
        CheckDeterminism();
        _editPhase = true;
        RunEditTest();
    }

    private void CheckDeterminism()
    {
        // Regenerate the spawn column with a fresh generator and compare to the streamed data.
        var p = _session.Player.Feet;
        int cx = (int)MathF.Floor(p.X) >> ChunkShift, cz = (int)MathF.Floor(p.Z) >> ChunkShift;
        if (!_session.WorldData.TryGetColumn(cx, cz, out var live))
        {
            _determinism = "spawn column missing";
            _failures.Add(_determinism);
            return;
        }
        var fresh = new WorldGenerator(_session.Info.Seed, GameContent.Blocks).GenerateColumn(cx, cz);
        for (int cy = 0; cy < ChunksPerColumn; cy++)
        for (int y = 0; y < ChunkSize; y++)
        for (int z = 0; z < ChunkSize; z++)
        for (int x = 0; x < ChunkSize; x++)
        {
            if (live.Chunks[cy].Get(x, y, z) != fresh.Chunks[cy].Get(x, y, z))
            {
                _determinism = $"mismatch at chunk {cx},{cy},{cz} local {x},{y},{z}";
                _failures.Add("Determinism: " + _determinism);
                return;
            }
        }
        _determinism = "identical";
    }

    public override void _Process(double delta)
    {
        if (_session == null || _finished) return;
        _t += delta;
        if (_sinceSpawn < 0)
        {
            if (_t > 120) Fail("World did not become playable within 120 s");
            return;
        }
        _sinceSpawn += delta;
        if (_sinceSpawn > 1.0) _frameTimes.Add(delta);
        _peakColumns = Math.Max(_peakColumns, _session.Streamer.LoadedColumns);

        var player = _session.Player;
        var feet = player.Feet;
        if (player.Frozen) _frozenFrames++;

        // Falling-through check: compare against the generated surface height (Phase 1 has no caves).
        int bx = (int)MathF.Floor(feet.X), bz = (int)MathF.Floor(feet.Z);
        // (Skipped during the editing test: its floating platform raises the height map above the player.)
        if (!_editPhase && _session.WorldData.TryGetColumn(bx >> ChunkShift, bz >> ChunkShift, out var col))
        {
            int surface = col.HeightMap[(bx & ChunkMask) | ((bz & ChunkMask) << ChunkShift)];
            float below = surface + 1 - feet.Y;
            if (!player.InWater && below > _belowSurfaceWorst) _belowSurfaceWorst = below;
            if (below > 1.5f && !player.InWater) Fail($"Player fell below terrain at {feet} (surface {surface})");
        }
        if (feet.Y < 0) Fail("Player fell out of the world");

        _maxDistance = Math.Max(_maxDistance, System.Numerics.Vector3.Distance(new(feet.X, 0, feet.Z), new(_spawnPos.X, 0, _spawnPos.Z)));
        Drive(delta);

        if (_sinceSpawn >= _nextShot) TakeShots();
        if (_editPhase && _sinceSpawn >= _duration + 240) Fail("The editing scenario did not finish within the time limit");
        else if (!_editPhase && (_sinceSpawn >= _duration + (_walkStart < double.MaxValue ? _walkStart : 0) || _sinceSpawn >= _duration + 240)) Finish();
    }

    private void Drive(double delta)
    {
        var player = _session.Player;
        if (_editPhase)
        {
            _input.Move = Vector2.Zero;
            _input.Sprint = false;
            return;
        }
        double s = _sinceSpawn - _walkStart;
        // Settle for a moment, then sprint across the landscape, turning periodically.
        if (s < 1.5)
        {
            _input.Move = Vector2.Zero;
            return;
        }
        _input.Move = new Vector2(0, 1);
        _input.Sprint = true;
        // Gentle continuous turning plus a larger turn every 12 s so the route covers new ground.
        float turn = (float)(delta * 6.0);
        if ((int)(s / 12.0) % 2 == 1) turn = -turn;
        _input.Look = new Vector2(turn, 0);

        float hSpeed = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
        if (hSpeed < 1.0f && !player.Frozen) _stuckTimer += delta;
        else _stuckTimer = 0;
        bool wantJump = _stuckTimer > 0.15 || player.InWater;
        if (wantJump && player.OnGround && !_input.JumpHeld) _jumps++;
        _input.JumpHeld = wantJump;
        _input.JumpPressed = wantJump;
        if (_stuckTimer > 1.5)
        {
            // Truly blocked (cliff): turn around.
            _input.Look = new Vector2(120, 0);
            _stuckTimer = 0;
        }
        // Look slightly down for nicer screenshots of the terrain.
        player.Pitch = Mathf.Lerp(player.Pitch, -8f, 0.05f);
    }

    // ------------------------------------------------------------------ block editing test

    private SignalAwaiter NextFrame() => ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await NextFrame();
    }

    /// <summary>Waits until the condition holds; returns false on timeout (seconds of game time).</summary>
    private async System.Threading.Tasks.Task<bool> Until(Func<bool> condition, double timeout)
    {
        double start = _t;
        while (!condition())
        {
            if (_t - start > timeout || _finished) return false;
            await NextFrame();
        }
        return true;
    }

    private void Aim(Vector3 point)
    {
        var p = _session.Player;
        var eye = p.EyePosition;
        var d = new Vector3(point.X - eye.X, point.Y - eye.Y, point.Z - eye.Z);
        p.Yaw = Mathf.RadToDeg(MathF.Atan2(-d.X, -d.Z));
        p.Pitch = Mathf.RadToDeg(MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()));
    }

    private void Check(string name, bool ok, string detail = "")
    {
        _edit[name] = ok ? "ok" : $"FAILED {detail}".Trim();
        if (!ok) _failures.Add($"Edit test '{name}' failed {detail}".Trim());
        GD.Print($"[AutoTest] edit check {name}: {(ok ? "ok" : "FAILED " + detail)}");
    }

    /// <summary>Holds attack on the aimed block until it breaks; returns the (frame-clamped) seconds it took, or -1 on timeout.</summary>
    private async System.Threading.Tasks.Task<double> BreakAimed(double timeout, string shotLabel = null)
    {
        var inter = _session.Interaction;
        int broken = inter.BlocksBroken;
        double held = 0;
        bool shot = shotLabel == null;
        _input.AttackHeld = true;
        while (inter.BlocksBroken == broken)
        {
            if (held > timeout || _finished)
            {
                _input.AttackHeld = false;
                return -1;
            }
            await NextFrame();
            held += Math.Min(GetProcessDeltaTime(), 0.1);
            if (!shot && inter.BreakProgress > 0.5f)
            {
                shot = true;
                CallDeferred(nameof(Capture), shotLabel);
            }
        }
        _input.AttackHeld = false;
        return held;
    }

    private static bool Near(double measured, double expected) => measured >= expected * 0.9 && measured <= expected + 0.35;

    private async System.Threading.Tasks.Task Use()
    {
        _input.UseHeld = true;
        await Frames(2);
        _input.UseHeld = false;
        await Frames(2);
    }

    private int HotbarSlotOf(ushort item)
    {
        var inv = _session.Inventory;
        for (int i = 0; i < PlayerInventory.Size; i++)
        {
            if (inv[i].Item != item || inv[i].IsEmpty) continue;
            if (i >= PlayerInventory.HotbarSize) inv.SwapWithHotbar(i, 9);
            return i >= PlayerInventory.HotbarSize ? 9 : i;
        }
        return -1;
    }

    private async System.Threading.Tasks.Task RunStationTest(int sx, int py, int sz, List<Vector3I> placedByTest)
    {
        var s = _session;
        var reg = GameContent.Blocks;
        var items = GameContent.Items;
        var ed = s.Editor;
        var inv = s.Inventory;
        ushort Item(string n) => items.IdOf(n);
        // Clear the earlier checks' blocks so nothing stands between the eye and the stations.
        ed.SetBlock(sx, py + 1, sz - 1, 0);
        ed.SetBlock(sx, py + 2, sz - 1, 0);
        ed.SetBlock(sx, py + 2, sz - 2, 0);
        s.ItemEntities.Clear();
        inv.Clear();
        inv.SetSlot(0, new ItemStack(Item("oak_planks"), 4));
        inv.SetSlot(1, new ItemStack(Item("cobblestone"), 16));
        inv.SetSlot(2, new ItemStack(Item("stick"), 4));
        inv.SetSlot(3, new ItemStack(Item("copper_ore"), 2));
        inv.SetSlot(4, new ItemStack(Item("coal"), 3));
        inv.SetSlot(5, new ItemStack(Item("fiber_tunic"), 1));

        // Recipe book in the inventory: workbench from planks; shift-click armour to wear it.
        s.OpenInventory();
        await Frames(2);
        var screen = s.InventoryScreen;
        int cell = screen.BookCellOf("workbench");
        bool filled = cell >= 0 && screen.ClickBook(cell, false);
        Check("book_fills_grid", filled && screen.Crafting.Current?.Id == "workbench", $"cell {cell}, current {screen.Crafting.Current?.Id}");
        screen.Click(InventoryScreen.Area.Output, 0, false, true);
        Check("crafted_workbench", inv.CountOf(Item("workbench")) == 1, $"workbenches {inv.CountOf(Item("workbench"))}");
        screen.Click(InventoryScreen.Area.Inventory, 5, false, true);
        Check("armor_equipped", inv.Armor(1).Item == Item("fiber_tunic") && inv.TotalDefense > 0, $"body {inv.Armor(1)}, defense {inv.TotalDefense}");
        await Frames(2);
        await CaptureNow("inventory_armor_book");
        s.CloseInventory();
        await Frames(2);

        // Workbench: place it, right-click to open, craft a furnace and a stone pickaxe from the book.
        inv.Selected = HotbarSlotOf(Item("workbench"));
        Aim(new Vector3(sx + 1.5f, py + 1f, sz - 0.5f));
        await Frames(3);
        await Use();
        var benchPos = new Vector3I(sx + 1, py + 1, sz - 1);
        Check("place_workbench", ed.GetBlock(benchPos.X, benchPos.Y, benchPos.Z) == reg.IdOf("workbench"), $"block {ed.GetBlock(benchPos.X, benchPos.Y, benchPos.Z)}");
        placedByTest.Add(benchPos);
        Aim(new Vector3(sx + 1.5f, py + 1.5f, sz - 0.5f));
        await Frames(3);
        await Use();
        screen = s.InventoryScreen;
        Check("workbench_opens", screen?.ScreenMode == InventoryScreen.Mode.Workbench, $"screen {screen?.ScreenMode.ToString() ?? "none"}");
        if (screen != null)
        {
            screen.ClickBook(screen.BookCellOf("furnace"), false);
            Check("book_furnace", screen.Crafting.Current?.Id == "furnace", $"current {screen.Crafting.Current?.Id}");
            screen.Click(InventoryScreen.Area.Output, 0, false, true);
            screen.ClickBook(screen.BookCellOf("stone_pickaxe"), false);
            await Frames(2);
            await CaptureNow("workbench");
            screen.Click(InventoryScreen.Area.Output, 0, false, true);
            Check("crafted_at_workbench", inv.CountOf(Item("furnace")) == 1 && inv.CountOf(Item("stone_pickaxe")) == 1,
                $"furnaces {inv.CountOf(Item("furnace"))}, stone pickaxes {inv.CountOf(Item("stone_pickaxe"))}");
            s.CloseInventory();
        }
        await Frames(2);

        // Furnace: placed facing the player (who looks north), so its front faces south.
        inv.Selected = HotbarSlotOf(Item("furnace"));
        Aim(new Vector3(sx - 0.5f, py + 1f, sz - 1.5f));
        await Frames(3);
        await Use();
        var furnacePos = new Vector3I(sx - 1, py + 1, sz - 2);
        ushort fb = ed.GetBlock(furnacePos.X, furnacePos.Y, furnacePos.Z);
        Check("furnace_faces_player", reg[fb].Station == "furnace" && reg[fb].Facing == 2, $"block {reg[fb].Name}");
        placedByTest.Add(furnacePos);
        Aim(new Vector3(sx - 0.5f, py + 1.5f, sz - 1.5f));
        await Frames(3);
        await Use();
        screen = s.InventoryScreen;
        Check("furnace_opens", screen?.ScreenMode == InventoryScreen.Mode.Furnace, $"screen {screen?.ScreenMode.ToString() ?? "none"}");
        FurnaceState furnace = screen?.Furnace;
        if (screen != null)
        {
            screen.Click(InventoryScreen.Area.Inventory, 3, false, true); // copper ore -> input
            int coal = Enumerable.Range(0, PlayerInventory.Size).First(i => inv[i].Item == Item("coal"));
            screen.Cursor = inv.TakeFromSlot(coal, 1);                     // one coal -> fuel
            screen.Click(InventoryScreen.Area.Furnace, FurnaceState.FuelSlot, false, false);
            Check("furnace_loaded", furnace.Input.Item == Item("copper_ore") && (furnace.IsBurning || furnace.Fuel.Item == Item("coal")),
                $"input {furnace.Input}, fuel {furnace.Fuel}");
            await Frames(8);
            await CaptureNow("furnace_screen");
            s.CloseInventory();
        }
        await Frames(2);
        bool smelted = furnace != null && await Until(() => furnace.Output.Count >= 1, 16);
        Check("smelted_copper", smelted && furnace.Output.Item == Item("copper_ingot") && s.Furnaces.Burning == 1,
            $"output {furnace?.Output}, burning {s.Furnaces.Burning}");
        await Frames(4);
        await CaptureNow("furnace_lit");
        var saved = s.Furnaces.Save();
        Check("furnace_saved", saved.Count == 1 && saved[0].Slots.Any(x => x.Item == "copper_ingot"), $"saved {saved.Count}");
        await Use();
        screen = s.InventoryScreen;
        if (screen != null)
        {
            screen.Click(InventoryScreen.Area.Furnace, FurnaceState.OutputSlot, false, true);
            s.CloseInventory();
        }
        Check("ingot_collected", inv.CountOf(Item("copper_ingot")) >= 1, $"ingots {inv.CountOf(Item("copper_ingot"))}");
        await Frames(2);

        // Torches: crafted from the book (coal over stick), placed, lit with a real light.
        s.OpenInventory();
        await Frames(2);
        screen = s.InventoryScreen;
        screen.ClickBook(screen.BookCellOf("torch"), false);
        screen.Click(InventoryScreen.Area.Output, 0, false, true);
        s.CloseInventory();
        Check("crafted_torches", inv.CountOf(Item("torch")) == 4, $"torches {inv.CountOf(Item("torch"))}");
        inv.Selected = HotbarSlotOf(Item("torch"));
        Aim(new Vector3(sx + 1.5f, py + 1f, sz + 1.5f));
        await Frames(3);
        await Use();
        var torchPos = new Vector3I(sx + 1, py + 1, sz + 1);
        Check("place_torch", ed.GetBlock(torchPos.X, torchPos.Y, torchPos.Z) == reg.IdOf("torch"), $"block {ed.GetBlock(torchPos.X, torchPos.Y, torchPos.Z)}");
        placedByTest.Add(torchPos);
        bool lit = await Until(() => s.Lights.ActiveLights >= 1, 4);
        Check("torch_light", lit, $"emitters {s.Lights.KnownEmitters}, lights {s.Lights.ActiveLights}");
        float time = s.Environment.TimeOfDay;
        s.Environment.TimeOfDay = 0.0f;
        s.Player.Yaw = 180f; // look south over the torch
        s.Player.Pitch = -35f;
        await Frames(10);
        await CaptureNow("torch_night");
        s.Environment.TimeOfDay = time;

        // Breaking a furnace spills what it holds (one ore is still inside) and drops the furnace.
        inv.Selected = HotbarSlotOf(Item("stone_pickaxe"));
        Aim(new Vector3(sx - 0.5f, py + 1.5f, sz - 1.5f));
        await Frames(3);
        int entities = s.ItemEntities.Count;
        double held = await BreakAimed(10);
        await Frames(1); // before the 0.4 s pickup delay ends
        Check("furnace_spills", held > 0 && !s.Furnaces.TryGet(furnacePos, out _) && s.ItemEntities.Count >= entities + 2,
            $"held {held:0.00}, furnace entry {s.Furnaces.TryGet(furnacePos, out _)}, new entities {s.ItemEntities.Count - entities}");
        s.ItemEntities.Clear(); // the spilled items would otherwise be collected during later checks
        inv.Clear();
    }

    private async void RunEditTest()
    {
        var s = _session;
        var reg = GameContent.Blocks;
        var items = GameContent.Items;
        var ed = s.Editor;
        var inv = s.Inventory;
        var inter = s.Interaction;
        ushort stone = reg.IdOf("stone"), dirt = reg.IdOf("dirt"), sand = reg.IdOf("sand");
        ushort dirtItem = items.IdOf("dirt"), cobbleItem = items.IdOf("cobblestone"), logItem = items.IdOf("oak_log");
        ushort pickaxe = items.IdOf("flint_pickaxe");
        try
        {
            await Frames(5);
            // A floating stone platform 30 blocks above spawn gives every check known geometry.
            int sx = (int)MathF.Floor(_spawnPos.X), sz = (int)MathF.Floor(_spawnPos.Z);
            int py = (int)MathF.Floor(_spawnPos.Y) + 30;
            var placedByTest = new List<Vector3I>();
            void Put(int x, int y, int z, ushort id)
            {
                ed.SetBlock(x, y, z, id);
                placedByTest.Add(new Vector3I(x, y, z));
            }
            for (int dz = -3; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
                Put(sx + dx, py, sz + dz, stone);
            Put(sx, py + 1, sz - 1, dirt);       // hand-break target (drop lands on the platform)
            Put(sx + 1, py + 1, sz - 1, stone);  // stone by hand: slow, no drop
            Put(sx - 1, py + 1, sz - 1, stone);  // stone with the crafted pickaxe
            Put(sx, py + 2, sz - 2, stone);      // eye-level wall for the side placement
            s.Player.Teleport(new System.Numerics.Vector3(sx + 0.5f, py + 1, sz + 0.5f), 0f, 0f);
            Check("platform_built", ed.GetBlock(sx, py, sz) == stone);
            await Until(() => s.Player.OnGround, 5);
            await Frames(3);

            // 1. Dirt by hand: hardness x 1.5 s, drops an item entity that the player picks up.
            Aim(new Vector3(sx + 0.5f, py + 1.5f, sz - 0.5f));
            await Frames(3);
            Check("target_dirt", inter.HasTarget && inter.Target.Block == dirt, $"target {inter.Target.X},{inter.Target.Y},{inter.Target.Z} block {inter.Target.Block}");
            float expected = inter.BreakTime(dirt);
            int entitiesBefore = s.ItemEntities.Count;
            double held = await BreakAimed(10, "breaking_cracks");
            _edit["dirt_break_expected_s"] = Math.Round(expected, 2);
            _edit["dirt_break_measured_s"] = Math.Round(held, 2);
            Check("break_dirt", ed.GetBlock(sx, py + 1, sz - 1) == 0 && Near(held, expected), $"held {held:0.00}s expected {expected:0.00}s");
            Check("drop_spawned", s.ItemEntities.Count == entitiesBefore + 1, $"entities {s.ItemEntities.Count - entitiesBefore}");
            bool picked = await Until(() => inv.CountOf(dirtItem) == 1, 5);
            Check("drop_picked_up", picked && s.ItemEntities.Count == entitiesBefore, $"dirt in inventory {inv.CountOf(dirtItem)}, entities {s.ItemEntities.Count}");

            // 2. Stone by hand is slow (wrong tool) and drops nothing.
            Aim(new Vector3(sx + 1.5f, py + 1.5f, sz - 0.5f));
            await Frames(3);
            var handStone = inter.Harvest(stone);
            entitiesBefore = s.ItemEntities.Count;
            held = await BreakAimed(20);
            await Frames(10);
            _edit["stone_by_hand_expected_s"] = Math.Round(handStone.Seconds, 2);
            _edit["stone_by_hand_measured_s"] = Math.Round(held, 2);
            Check("stone_by_hand_no_drop", !handStone.Drops && Near(held, handStone.Seconds) && s.ItemEntities.Count == entitiesBefore,
                $"held {held:0.00}s expected {handStone.Seconds:0.00}s, new entities {s.ItemEntities.Count - entitiesBefore}");

            // 3. Craft a flint pickaxe through the real inventory screen (2x2 hand crafting).
            inv.Clear();
            inv.SetSlot(0, new ItemStack(items.IdOf("flint"), 2));
            inv.SetSlot(1, new ItemStack(items.IdOf("stick"), 1));
            inv.SetSlot(2, new ItemStack(items.IdOf("plant_fiber"), 1));
            s.OpenInventory();
            await Frames(2);
            var screen = s.InventoryScreen;
            Check("inventory_opens", screen != null);
            if (screen != null)
            {
                screen.Click(InventoryScreen.Area.Inventory, 0, false, false); // pick up both flint
                screen.Click(InventoryScreen.Area.Craft, 0, true, false);      // one into each top cell
                screen.Click(InventoryScreen.Area.Craft, 1, true, false);
                screen.Click(InventoryScreen.Area.Inventory, 1, false, false); // stick
                screen.Click(InventoryScreen.Area.Craft, 2, false, false);
                screen.Click(InventoryScreen.Area.Inventory, 2, false, false); // fiber
                screen.Click(InventoryScreen.Area.Craft, 3, false, false);
                Check("recipe_matches", screen.Crafting.Output.Item == pickaxe, $"output {screen.Crafting.Output}");
                await Frames(2);
                await CaptureNow("inventory_crafting");
                screen.Click(InventoryScreen.Area.Output, 0, false, false);    // take the pickaxe
                screen.Click(InventoryScreen.Area.Inventory, 0, false, false); // put it in slot 1
                Check("crafted_pickaxe", inv[0].Item == pickaxe && screen.Cursor.IsEmpty && screen.Crafting.Cells.All(c => c.IsEmpty),
                    $"slot0 {inv[0]}, cursor {screen.Cursor}");
                s.CloseInventory();
            }
            await Frames(2);
            Check("inventory_closes", s.InventoryScreen == null && inter.Enabled);

            // 4. Stone with the pickaxe: hardness x 1.5 / speed, drops cobblestone, wears the tool.
            inv.Selected = 0;
            Aim(new Vector3(sx - 0.5f, py + 1.5f, sz - 0.5f));
            await Frames(3);
            var pickStone = inter.Harvest(stone);
            held = await BreakAimed(10);
            _edit["stone_with_pickaxe_expected_s"] = Math.Round(pickStone.Seconds, 2);
            _edit["stone_with_pickaxe_measured_s"] = Math.Round(held, 2);
            Check("stone_with_pickaxe", pickStone.Drops && Near(held, pickStone.Seconds), $"held {held:0.00}s expected {pickStone.Seconds:0.00}s");
            Check("tool_wear", inv[0].Item == pickaxe && inv[0].Damage == 1, $"slot0 {inv[0]}");
            picked = await Until(() => inv.CountOf(cobbleItem) == 1, 5);
            Check("cobblestone_collected", picked, $"cobblestone {inv.CountOf(cobbleItem)}");

            // 5. Placing on a top face consumes the item.
            if (inv.CountOf(cobbleItem) == 0) inv.Add(cobbleItem, 1); // keep the scenario going after a pickup failure
            int cobbleSlot = Enumerable.Range(0, PlayerInventory.HotbarSize).First(i => inv[i].Item == cobbleItem);
            inv.Selected = cobbleSlot;
            Aim(new Vector3(sx + 0.5f, py + 1f, sz - 0.5f));
            await Frames(3);
            _input.UseHeld = true;
            await Frames(2);
            _input.UseHeld = false;
            await Frames(2);
            Check("place_block", ed.GetBlock(sx, py + 1, sz - 1) == reg.IdOf("cobblestone"), $"block {ed.GetBlock(sx, py + 1, sz - 1)}");
            Check("place_consumed", inv.CountOf(cobbleItem) == 0, $"cobblestone left {inv.CountOf(cobbleItem)}");
            CallDeferred(nameof(Capture), "placed_block");

            // 6. Placing into the player's own cell is refused.
            inv.Add(cobbleItem, 5);
            inv.Selected = cobbleSlot;
            Aim(new Vector3(sx + 0.5f, py + 1f, sz + 0.5f));
            await Frames(3);
            _input.UseHeld = true;
            await Frames(2);
            _input.UseHeld = false;
            Check("no_place_inside_player", ed.GetBlock(sx, py + 1, sz) == 0 && inv.CountOf(cobbleItem) == 5, $"block {ed.GetBlock(sx, py + 1, sz)} count {inv.CountOf(cobbleItem)}");

            // 7. Logs placed against a north/south face lie along Z.
            inv.Add(logItem, 2);
            inv.Selected = Enumerable.Range(0, PlayerInventory.HotbarSize).First(i => inv[i].Item == logItem);
            Aim(new Vector3(sx + 0.5f, py + 2.6f, sz - 1f));
            await Frames(3);
            _input.UseHeld = true;
            await Frames(2);
            _input.UseHeld = false;
            ushort placedLog = ed.GetBlock(sx, py + 2, sz - 1);
            Check("log_axis_z", placedLog == reg.IdOf("oak_log[z]"), $"block {(placedLog == 0 ? "air" : reg[placedLog].Name)}");
            placedByTest.Add(new Vector3I(sx, py + 1, sz - 1));
            placedByTest.Add(new Vector3I(sx, py + 2, sz - 1));

            // 8. Q drops one item as an entity in front of the player.
            entitiesBefore = s.ItemEntities.Count;
            s.DropSelected(false);
            await Frames(1);
            Check("drop_key", inv.CountOf(logItem) == 0 && s.ItemEntities.Count == entitiesBefore + 1,
                $"logs {inv.CountOf(logItem)}, new entities {s.ItemEntities.Count - entitiesBefore}");

            // 5. Unsupported sand falls and lands on the platform.
            long landed = ed.BlocksLanded;
            Put(sx + 2, py + 7, sz + 2, sand);
            bool fell = await Until(() => ed.BlocksLanded > landed, 6);
            Check("sand_falls", fell && ed.GetBlock(sx + 2, py + 1, sz + 2) == sand && ed.GetBlock(sx + 2, py + 7, sz + 2) == 0,
                $"landed {fell}, at platform {ed.GetBlock(sx + 2, py + 1, sz + 2)}");
            placedByTest.Add(new Vector3I(sx + 2, py + 1, sz + 2));

            // 9. Stations: recipe book, workbench, furnace, smelting, armour, torches.
            await RunStationTest(sx, py, sz, placedByTest);

            // 6. Creative: pick block and instant breaking.
            inter.Creative = true;
            inv.Infinite = true;
            inv.Selected = 4;
            Aim(new Vector3(sx - 1.5f, py + 1f, sz - 0.5f));
            await Frames(3);
            _input.PickPressed = true;
            await Frames(2);
            Check("creative_pick", inv.SelectedStack.Item == items.IdOf("stone"), $"selected {inv.SelectedStack}");
            int broken = inter.BlocksBroken;
            entitiesBefore = s.ItemEntities.Count;
            _input.AttackHeld = true;
            await Frames(2);
            _input.AttackHeld = false;
            Check("creative_instant_break", inter.BlocksBroken == broken + 1 && ed.GetBlock(sx - 2, py, sz - 1) == 0 && s.ItemEntities.Count == entitiesBefore,
                $"broken {inter.BlocksBroken - broken}, block {ed.GetBlock(sx - 2, py, sz - 1)}, drops {s.ItemEntities.Count - entitiesBefore}");
            // Creative flight: double-tap jump, hold to rise, touching down ends it.
            var player = s.Player;
            player.CanFly = true;
            _input.JumpPressed = true;
            await Frames(1);
            _input.JumpPressed = true;
            await Frames(1);
            bool flying = player.Flying;
            float y0 = player.Feet.Y;
            _input.JumpHeld = true;
            await Until(() => player.Feet.Y > y0 + 2f, 3);
            _input.JumpHeld = false;
            float rose = player.Feet.Y - y0;
            Check("creative_flight", flying && rose > 2f, $"flying {flying}, rose {rose:0.0} m");
            _input.Crouch = true; // descend
            bool landed2 = await Until(() => player.OnGround, 5);
            _input.Crouch = false;
            Check("flight_ends_on_landing", landed2 && !player.Flying, $"on ground {landed2}, flying {player.Flying}");
            player.CanFly = false;
            inter.Creative = false;
            inv.Infinite = false;
            inv.Clear();
            await Frames(2);

            // 7. Edited columns round-trip through the region files.
            if (s.Store == null) Check("save_round_trip", false, "no region store");
            else
            {
                int unsavedBefore = s.Streamer.UnsavedColumns;
                s.Streamer.SaveAll();
                var reopened = new RegionStore(s.Store.Folder, reg);
                int cx = sx >> ChunkShift, cz = (sz - 1) >> ChunkShift;
                var col = reopened.TryLoadColumn(cx, cz);
                bool same = col != null;
                if (same && s.WorldData.TryGetColumn(cx, cz, out var live))
                {
                    for (int y = py - 1; y <= py + 8 && same; y++)
                    for (int z = 0; z < ChunkSize && same; z++)
                    for (int x = 0; x < ChunkSize && same; x++)
                        same = live.GetLocal(x, y, z) == col.GetLocal(x, y, z);
                }
                _edit["unsaved_columns_before_save"] = unsavedBefore;
                Check("save_round_trip", same && unsavedBefore > 0 && s.Streamer.UnsavedColumns == 0,
                    $"loaded {col != null}, unsaved before {unsavedBefore} after {s.Streamer.UnsavedColumns}");
            }

            // Clean up so the exploration run starts from the normal terrain.
            foreach (var p in placedByTest) ed.SetBlock(p.X, p.Y, p.Z, 0);
            s.ItemEntities.Clear();
            await Frames(2);
            s.Player.Teleport(_spawnPos, 0f, -5f);
        }
        catch (Exception e)
        {
            Check("edit_test_exception", false, e.Message);
            GD.PushError(e.ToString());
        }
        _input.AttackHeld = _input.UseHeld = false;
        _editPhase = false;
        _walkStart = _sinceSpawn;
        _nextShot = _sinceSpawn + 2.0;
        GD.Print($"[AutoTest] Edit test finished after {_sinceSpawn:0.0}s");
    }

    private void TakeShots()
    {
        var env = _session.Environment;
        var player = _session.Player;
        string label;
        switch (_shotIndex)
        {
            case 0: label = "spawn_first_person"; break;
            case 1:
                player.CyclePerspective(); // third person back
                label = "third_person";
                break;
            case 2:
                player.CyclePerspective();
                player.CyclePerspective(); // back to first person
                label = "exploring";
                break;
            case 3:
                env.TimeOfDay = 0.735f;
                label = "sunset";
                break;
            case 4:
                env.TimeOfDay = 0.02f;
                label = "night";
                break;
            default:
                env.TimeOfDay = 0.42f;
                label = $"explore_{_shotIndex}";
                break;
        }
        _shotIndex++;
        _nextShot = _sinceSpawn + Math.Max(4.0, _duration / 8.0);
        // Capture after the frame renders with the new state.
        CallDeferred(nameof(Capture), label);
    }

    private async System.Threading.Tasks.Task CaptureNow(string label)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        string path = System.IO.Path.Combine(_outDir, $"{_shotIndex:00}_{label}.png");
        using (var img = _session.GetViewport().GetTexture().GetImage()) img.SavePng(path);
        _screenshots.Add(path);
    }

    private async void Capture(string label)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        string path = System.IO.Path.Combine(_outDir, $"{_shotIndex:00}_{label}.png");
        using (var img = _session.GetViewport().GetTexture().GetImage()) img.SavePng(path);
        _screenshots.Add(path);
        GD.Print($"[AutoTest] Screenshot {path}");
    }

    private void Fail(string reason)
    {
        if (_failures.Contains(reason)) return;
        _failures.Add(reason);
        GD.PushError($"[AutoTest] FAIL: {reason}");
        Finish();
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        if (_maxDistance < 30f && _failures.Count == 0 && _sinceSpawn - _walkStart > 20)
            _failures.Add($"Player only travelled {_maxDistance:0.0} m from spawn");

        _frameTimes.Sort();
        double avg = 0;
        foreach (var f in _frameTimes) avg += f;
        avg = _frameTimes.Count > 0 ? avg / _frameTimes.Count : 0;
        double p99 = _frameTimes.Count > 0 ? _frameTimes[(int)(_frameTimes.Count * 0.99)] : 0;
        double worst = _frameTimes.Count > 0 ? _frameTimes[^1] : 0;
        var streamer = _session.Streamer;

        var report = new Dictionary<string, object>
        {
            ["passed"] = _failures.Count == 0,
            ["failures"] = _failures,
            ["seed_text"] = _session.Info.SeedText,
            ["seed"] = _session.Info.Seed,
            ["load_seconds"] = Math.Round(_session.LoadSeconds, 2),
            ["test_seconds"] = Math.Round(_sinceSpawn, 1),
            ["spawn"] = $"{_spawnPos.X:0.0},{_spawnPos.Y:0.0},{_spawnPos.Z:0.0}",
            ["final_position"] = $"{_session.Player.Feet.X:0.0},{_session.Player.Feet.Y:0.0},{_session.Player.Feet.Z:0.0}",
            ["max_distance_from_spawn_m"] = Math.Round(_maxDistance, 1),
            ["distance_travelled_m"] = Math.Round(_session.Player.DistanceTravelled, 1),
            ["jumps"] = _jumps,
            ["frozen_frames_waiting_for_terrain"] = _frozenFrames,
            ["worst_depth_below_surface_m"] = Math.Round(_belowSurfaceWorst, 2),
            ["determinism"] = _determinism,
            ["edit_test"] = _edit,
            ["frames"] = _frameTimes.Count,
            ["avg_fps"] = avg > 0 ? Math.Round(1.0 / avg, 1) : 0,
            ["avg_frame_ms"] = Math.Round(avg * 1000, 2),
            ["p99_frame_ms"] = Math.Round(p99 * 1000, 2),
            ["worst_frame_ms"] = Math.Round(worst * 1000, 2),
            ["render_distance"] = streamer.RenderDistance,
            ["worker_threads"] = streamer.WorkerThreads,
            ["columns_generated"] = streamer.ColumnsGenerated,
            ["chunks_meshed"] = streamer.ChunksMeshed,
            ["peak_loaded_columns"] = _peakColumns,
            ["avg_column_gen_ms"] = Math.Round(streamer.AvgGenMs, 2),
            ["avg_chunk_mesh_ms"] = Math.Round(streamer.AvgMeshMs, 2),
            ["voxel_data_mb"] = Math.Round(_session.WorldData.EstimateMemoryBytes() / 1048576.0, 1),
            ["managed_heap_mb"] = Math.Round(GC.GetTotalMemory(false) / 1048576.0, 1),
            ["process_rss_mb"] = Math.Round(System.Environment.WorkingSet / 1048576.0, 1),
            ["gc_gen2_collections"] = GC.CollectionCount(2),
            ["video_adapter"] = RenderingServer.GetVideoAdapterName(),
            ["rendering_method"] = (string)ProjectSettings.GetSetting("rendering/renderer/rendering_method"),
            ["screenshots"] = _screenshots,
        };
        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        System.IO.File.WriteAllText(System.IO.Path.Combine(_outDir, "report.json"), json);
        GD.Print("[AutoTest] Report:\n" + json);
        GD.Print(_failures.Count == 0 ? "[AutoTest] PASSED" : "[AutoTest] FAILED");
        int code = _failures.Count == 0 ? 0 : 1;
        GetTree().CreateTimer(0.5).Timeout += () => GetNode<GameRoot>("/root/GameRoot").Quit(code);
    }
}
