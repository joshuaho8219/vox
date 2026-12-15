using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using PrimalFrontier.Game.Core;
using PrimalFrontier.Game.Interaction;
using PrimalFrontier.Game.Player;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Game.UI;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Gameplay;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.Storage;
using PrimalFrontier.Voxel.Generation;
using PrimalFrontier.Voxel.Physics;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;
using NVec3 = System.Numerics.Vector3;
using Aabb = PrimalFrontier.Voxel.Physics.Aabb;

namespace PrimalFrontier.Game.World;

/// <summary>
/// One running world: owns the voxel data, streaming, renderer, environment, player and in-game UI.
/// Created by <see cref="Core.GameRoot"/> when a world is opened and freed when returning to the title.
/// </summary>
public partial class WorldSession : Node3D
{
    public enum SessionState
    {
        Loading,
        Playing,
    }

    private const int SpawnAreaRadius = 2;
    private const double AutosaveInterval = 60.0;

    public WorldInfo Info { get; }
    public GameSettings Settings { get; }
    public SessionState State { get; private set; } = SessionState.Loading;
    public PlayerController Player { get; private set; }
    public ChunkStreamer Streamer { get; private set; }
    public EnvironmentController Environment { get; private set; }
    public VoxelWorldData WorldData { get; private set; }
    public WorldGenerator Generator { get; private set; }
    public Hud Hud { get; private set; }
    public WorldEditor Editor { get; private set; }
    public BlockInteraction Interaction { get; private set; }
    public PlayerInventory Inventory { get; private set; }
    public BlockArt Art { get; private set; }
    public HotbarUi Hotbar { get; private set; }
    public ItemEntityManager ItemEntities { get; private set; }
    public InventoryScreen InventoryScreen { get; private set; }
    public HeldItem HeldItem { get; private set; }
    public FurnaceManager Furnaces { get; private set; }
    public LightEmitters Lights { get; private set; }
    public bool InventoryOpen => InventoryScreen != null;
    private ItemRegistry _items;
    public RegionStore Store { get; private set; }
    public bool Creative => Info.IsCreative;
    public bool Paused => _pauseMenu != null;
    public double LoadSeconds { get; private set; }

    /// <summary>Raised once the spawn area is ready and the player can move.</summary>
    public event Action BecamePlayable;

    private readonly Action _quitToTitle;
    private readonly Action _quitGame;
    private BlockRegistry _registry;
    private ChunkRenderer _renderer;
    private BlockMaterials _materials;
    private KeyboardMouseInput _keyboard;
    /// <summary>Whether sprint is toggled on (Ctrl).</summary>
    public bool SprintToggled => _keyboard.SprintToggled;
    private CanvasLayer _ui;
    private LoadingScreen _loading;
    private DebugOverlay _debug;
    private PauseMenu _pauseMenu;
    private int _spawnX, _spawnZ;
    private double _autosaveTimer;
    private double _loadTimer;
    private bool _hudHidden;
    private float _dynamicScale = 1f;

    public WorldSession(WorldInfo info, GameSettings settings, BlockMaterials materials, Action quitToTitle, Action quitGame)
    {
        Info = info;
        Settings = settings;
        _materials = materials;
        _quitToTitle = quitToTitle;
        _quitGame = quitGame;
        Name = "WorldSession";
    }

    public override void _Ready()
    {
        _registry = GameContent.Blocks;
        Generator = new WorldGenerator(Info.Seed, _registry);
        WorldData = new VoxelWorldData();

        Environment = new EnvironmentController { Name = "Environment", TimeOfDay = Info.TimeOfDay, DayNumber = Info.DayNumber };
        AddChild(Environment);

        _renderer = new ChunkRenderer { Name = "Chunks" };
        _renderer.Init(_materials);
        AddChild(_renderer);

        string regionFolder = WorldStorage.RegionFolder(Info);
        if (regionFolder != null) Store = new RegionStore(regionFolder, _registry);
        Streamer = new ChunkStreamer(WorldData, Generator, _renderer, WorkerPool.DefaultThreadCount(), Store);
        _items = GameContent.Items;
        Art = new BlockArt(_registry, _materials, _items);

        Editor = new WorldEditor { Name = "Editor" };
        Editor.Init(WorldData, Streamer, _registry, Art);
        Editor.BlockLanded = (x, y, z) => PushPlayerOutOf(x, y, z);
        AddChild(Editor);

        Inventory = new PlayerInventory(_items) { Infinite = Creative };

        _keyboard = new KeyboardMouseInput { Settings = Settings, Enabled = false };
        Player = new PlayerController { Name = "Player" };
        Player.Init(WorldData, _registry, Settings, _keyboard);
        Player.CanFly = Creative;
        AddChild(Player);

        ItemEntities = new ItemEntityManager { Name = "ItemEntities" };
        ItemEntities.Init(WorldData, _registry, _items, Art, Player, Inventory);
        AddChild(ItemEntities);
        Furnaces = new FurnaceManager { Name = "Furnaces" };
        Furnaces.Init(GameContent.Smelting, _items, _registry, WorldData, () => Player.Position);
        AddChild(Furnaces);
        Lights = new LightEmitters { Name = "Lights" };
        Lights.Init(WorldData, _registry, () => Player.Position);
        AddChild(Lights);
        LoadInventory();

        Interaction = new BlockInteraction { Name = "Interaction", Enabled = false };
        Interaction.Init(Editor, Player, Inventory, _registry, _items, Art, Creative);
        Interaction.DropSink = (stack, pos) => ItemEntities.SpawnFromBlock(stack, pos.X, pos.Y, pos.Z);
        Interaction.ToolBroke += item => Hud.ShowMessage($"Your {_items[item].DisplayName} broke", 2.5);
        Interaction.StationUsed += OpenStation;
        Interaction.BlockBroken += OnBlockBroken;
        AddChild(Interaction);

        HeldItem = new HeldItem { Name = "HeldItem" };
        HeldItem.Init(Inventory, Art, Player);
        Player.Camera.AddChild(HeldItem);
        Interaction.Swung += HeldItem.Swing;

        if (Info.HasPlayerPosition)
        {
            _spawnX = Mathf.FloorToInt(Info.PlayerX);
            _spawnZ = Mathf.FloorToInt(Info.PlayerZ);
            Player.Teleport(new NVec3(Info.PlayerX, Info.PlayerY, Info.PlayerZ), Info.PlayerYaw, Info.PlayerPitch);
        }
        else
        {
            var (sx, sz, sy) = Generator.FindSpawnColumn();
            _spawnX = sx;
            _spawnZ = sz;
            Player.Teleport(new NVec3(sx + 0.5f, sy + 1, sz + 0.5f), 0f, -5f);
        }

        _ui = new CanvasLayer { Name = "UI", Layer = 10 };
        AddChild(_ui);
        Hud = new Hud { Name = "Hud" };
        _ui.AddChild(Hud);
        Hotbar = new HotbarUi { Name = "Hotbar", Creative = Creative };
        Hotbar.Init(Inventory, _items, Art);
        Hud.AddChild(Hotbar);
        _debug = new DebugOverlay { Name = "Debug", Visible = false, SessionInfo = BuildDebugInfo };
        _ui.AddChild(_debug);
        _loading = new LoadingScreen { Name = "Loading" };
        _ui.AddChild(_loading);
        Hud.Visible = false;

        Settings.Changed += ApplySettings;
        ApplySettings();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GD.Print($"[World] Opening '{Info.Name}' seed={Info.Seed} ({Info.SeedText}) spawn column {_spawnX},{_spawnZ}, {Streamer.WorkerThreads} worker threads");
    }

    public override void _ExitTree()
    {
        Settings.Changed -= ApplySettings;
        Streamer?.Dispose();
        Streamer = null;
        Art?.Dispose();
        Art = null;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void ApplySettings()
    {
        Streamer.SetRenderDistance(Settings.RenderDistance);
        Environment.ApplySettings(Settings);
        _renderer.SetShadowCasting(Settings.Shadows != ShadowQuality.Off);
        _materials.SetAnimatedFoliage(Settings.AnimatedFoliage);
        Settings.ApplyDisplay();
        Settings.ApplyViewport(GetViewport());
        _dynamicScale = Settings.ResolutionScale;
        Player.ApplyCameraSettings();
        Hud.ShowFps = Settings.ShowFps;
    }

    public override void _Process(double delta)
    {
        if (Streamer == null) return;
        Streamer.Update(Player.Position, new Vector3(Player.Velocity.X, Player.Velocity.Y, Player.Velocity.Z));

        if (State == SessionState.Loading)
        {
            _loadTimer += delta;
            UpdateLoading();
            return;
        }

        Info.PlayTimeSeconds += delta;
        Hud.SetUnderwater(Player.HeadInWater);
        Hud.SetCrosshairVisible(Player.CameraMode == CameraMode.FirstPerson);
        _autosaveTimer += delta;
        if (_autosaveTimer >= AutosaveInterval)
        {
            _autosaveTimer = 0;
            SaveWorld();
        }
        if (Settings.DynamicResolution) UpdateDynamicResolution(delta);
    }

    private void UpdateLoading()
    {
        int scx = _spawnX >> ChunkShift, scz = _spawnZ >> ChunkShift;
        int total = (2 * SpawnAreaRadius + 1) * (2 * SpawnAreaRadius + 1);
        int ready = 0;
        for (int dz = -SpawnAreaRadius; dz <= SpawnAreaRadius; dz++)
        for (int dx = -SpawnAreaRadius; dx <= SpawnAreaRadius; dx++)
            if (WorldData.HasColumn(scx + dx, scz + dz)) ready++;
        bool generated = ready == total;
        bool meshed = generated && Streamer.IsAreaMeshed(scx, scz, SpawnAreaRadius - 1);
        float progress = ready / (float)total * 0.7f + (meshed ? 0.3f : 0f);
        _loading.SetProgress(generated ? "Building terrain meshes" : $"Generating terrain ({ready}/{total} columns)", progress);
        if (!meshed) return;

        PlaceAtSafeSpawn();
        Player.Flying = Creative && Info.PlayerFlying;
        State = SessionState.Playing;
        LoadSeconds = _loadTimer;
        _loading.QueueFree();
        _loading = null;
        Hud.Visible = true;
        SetPaused(false);
        Hud.ShowMessage(Creative ? $"{Info.Name} — Creative" : Info.Name, 3.5);
        GD.Print($"[World] Spawn area ready after {_loadTimer:0.00}s at {Player.Feet}");
        BecamePlayable?.Invoke();
    }

    /// <summary>Puts the player on the highest solid, non-foliage block near the spawn column, with headroom.</summary>
    private void PlaceAtSafeSpawn()
    {
        var feet = Player.Feet;
        int fx = Mathf.FloorToInt(feet.X), fz = Mathf.FloorToInt(feet.Z);
        if (Info.HasPlayerPosition)
        {
            // Saved position: only nudge upward if something now occupies it.
            var phys = new VoxelPhysics(WorldData, _registry);
            var box = Aabb.FromFeet(feet, PlayerController.Width, PlayerController.StandHeight);
            int guard = 0;
            while (phys.Overlaps(box) && guard++ < WorldHeight)
            {
                feet.Y += 1;
                box = Aabb.FromFeet(feet, PlayerController.Width, PlayerController.StandHeight);
            }
            Player.Teleport(feet);
            return;
        }
        for (int r = 0; r <= 8; r++)
        {
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                int x = fx + dx, z = fz + dz;
                int top = TopSolid(x, z, out ushort block);
                if (top < 0) continue;
                var render = _registry.RenderOf[block];
                if (render == BlockRenderType.Leaves || render == BlockRenderType.Liquid) continue;
                if (top < SeaLevel) continue;
                Player.Teleport(new NVec3(x + 0.5f, top + 1, z + 0.5f));
                return;
            }
        }
        int fallback = TopSolid(fx, fz, out _);
        Player.Teleport(new NVec3(fx + 0.5f, Math.Max(fallback, SeaLevel) + 1, fz + 0.5f));
    }

    private int TopSolid(int x, int z, out ushort block)
    {
        for (int y = WorldHeight - 3; y >= 0; y--)
        {
            ushort id = WorldData.GetBlock(x, y, z);
            if (_registry.SolidOf[id] || _registry.RenderOf[id] == BlockRenderType.Liquid)
            {
                block = id;
                bool headroom = !_registry.SolidOf[WorldData.GetBlock(x, y + 1, z)] && !_registry.SolidOf[WorldData.GetBlock(x, y + 2, z)];
                return headroom ? y : -1;
            }
        }
        block = 0;
        return -1;
    }

    // ------------------------------------------------------------ input & pause

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion motion) _keyboard.HandleMouseMotion(motion);
        else _keyboard.HandleEvent(e); // toggles only while enabled; always tracks releases
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (State != SessionState.Playing) return;
        if (InventoryOpen)
        {
            if (e.IsActionPressed(InputSetup.Pause) || e.IsActionPressed(InputSetup.Inventory)) CloseInventory();
            else
            {
                for (int i = 0; i < PlayerInventory.HotbarSize; i++)
                    if (e.IsActionPressed(InputSetup.HotbarSlot(i)) && !InventoryScreen.HandleHotbarKey(i)) Inventory.Selected = i;
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e.IsActionPressed(InputSetup.Pause))
        {
            if (!Paused)
            {
                SetPaused(true);
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (Paused) return;
        if (e is InputEventMouseButton mb && mb.Pressed && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            return;
        }
        for (int i = 0; i < PlayerInventory.HotbarSize; i++)
        {
            if (e.IsActionPressed(InputSetup.HotbarSlot(i)))
            {
                Inventory.Selected = i;
                return;
            }
        }
        if (e.IsActionPressed(InputSetup.Inventory)) OpenInventory();
        else if (e.IsActionPressed(InputSetup.DropItem)) DropSelected(Input.IsKeyPressed(Key.Ctrl));
        else if (e.IsActionPressed(InputSetup.HotbarNext)) Inventory.Selected++;
        else if (e.IsActionPressed(InputSetup.HotbarPrev)) Inventory.Selected--;
        else if (e.IsActionPressed(InputSetup.ToggleDebug)) _debug.Visible = !_debug.Visible;
        else if (e.IsActionPressed(InputSetup.TogglePerspective)) Player.CyclePerspective();
        else if (e.IsActionPressed(InputSetup.ToggleHud))
        {
            _hudHidden = !_hudHidden;
            Hud.Visible = !_hudHidden;
        }
        else if (e.IsActionPressed(InputSetup.Screenshot)) TakeScreenshot();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut && State == SessionState.Playing && !Paused && !IsAutomated)
            SetPaused(true);
    }

    /// <summary>Set by the automated test harness: disables focus-loss pausing.</summary>
    public bool IsAutomated { get; set; }

    public void SetPaused(bool paused)
    {
        if (paused)
        {
            if (_pauseMenu != null) return;
            if (InventoryOpen) CloseInventory();
            _pauseMenu = new PauseMenu(Settings, () => SetPaused(false), SaveAndQuitToTitle, SaveAndQuitGame);
            _ui.AddChild(_pauseMenu);
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _keyboard.Enabled = false;
            Player.ProcessMode = ProcessModeEnum.Disabled;
            Interaction.ProcessMode = ProcessModeEnum.Disabled;
            Editor.ProcessMode = ProcessModeEnum.Disabled;
            Furnaces.ProcessMode = ProcessModeEnum.Disabled;
            Environment.TimeFrozen = true;
        }
        else
        {
            _pauseMenu?.QueueFree();
            _pauseMenu = null;
            if (!IsAutomated) Input.MouseMode = Input.MouseModeEnum.Captured;
            _keyboard.Enabled = !IsAutomated;
            Player.ProcessMode = ProcessModeEnum.Inherit;
            Interaction.ProcessMode = ProcessModeEnum.Inherit;
            Interaction.Enabled = true;
            Editor.ProcessMode = ProcessModeEnum.Inherit;
            Furnaces.ProcessMode = ProcessModeEnum.Inherit;
            Environment.TimeFrozen = false;
        }
    }

    private void SaveAndQuitToTitle()
    {
        SaveWorld();
        _quitToTitle();
    }

    private void SaveAndQuitGame()
    {
        SaveWorld();
        _quitGame();
    }

    public void SaveWorld()
    {
        if (State != SessionState.Playing) return;
        Info.HasPlayerPosition = true;
        Info.PlayerX = Player.Feet.X;
        Info.PlayerY = Player.Feet.Y;
        Info.PlayerZ = Player.Feet.Z;
        Info.PlayerYaw = Player.Yaw;
        Info.PlayerPitch = Player.Pitch;
        Info.PlayerFlying = Player.Flying;
        if (InventoryOpen) InventoryScreen.ReturnItems();
        SaveInventory();
        Editor.SettleFallingBlocks();
        try
        {
            Streamer.SaveAll();
        }
        catch (Exception e)
        {
            GD.PushError($"[World] Saving terrain failed: {e.Message}");
            Hud.ShowMessage("Saving terrain failed — see log", 4);
        }
        if (Store != null)
            foreach (var w in Store.Warnings) GD.PushWarning($"[World] {w}");
        Store?.Warnings.Clear();
        Info.FormatVersion = WorldInfo.CurrentFormat;
        Info.TimeOfDay = Environment.TimeOfDay;
        Info.DayNumber = Environment.DayNumber;
        Info.LastPlayedUtc = DateTime.UtcNow;
        WorldStorage.Save(Info);
    }

    private static readonly string[] CreativeHotbar =
        { "grass", "dirt", "stone", "cobblestone", "oak_planks", "oak_log", "birch_log", "sand", "gravel", "oak_leaves" };

    private void LoadInventory()
    {
        var missing = new List<string>();
        int loaded = InventoryPersistence.Load(Inventory, Info.Inventory.Count > 0 ? Info.Inventory : Info.Hotbar ?? new List<SavedStack>(), missing);
        foreach (var m in missing) GD.PushWarning($"[World] Inventory item '{m}' no longer exists; dropped");
        if (loaded == 0 && Creative && !Info.HasPlayerPosition)
            for (int i = 0; i < CreativeHotbar.Length; i++)
                if (_items.TryGet(CreativeHotbar[i], out var def))
                    Inventory.SetSlot(i, new ItemStack(def.Id, def.MaxStack));
        Inventory.Selected = Info.SelectedSlot;
        var missingFurnace = new List<string>();
        Furnaces.Load(Info.Furnaces, missingFurnace);
        foreach (var m in missingFurnace) GD.PushWarning($"[World] Furnace item '{m}' no longer exists; dropped");
        foreach (var d in Info.DroppedItems)
        {
            if (!_items.TryGet(d.Item, out var def) || d.Count <= 0) continue;
            ItemEntities.Spawn(new ItemStack(def.Id, d.Count, d.Damage), new NVec3(d.X, d.Y, d.Z), NVec3.Zero, 0, d.Age);
        }
    }

    private void SaveInventory()
    {
        Info.Inventory = InventoryPersistence.Save(Inventory);
        Info.Hotbar = null;
        Info.SelectedSlot = Inventory.Selected;
        Info.Furnaces = Furnaces.Save();
        Info.DroppedItems.Clear();
        foreach (var e in ItemEntities.Entities)
        {
            var p = e.State.Position;
            Info.DroppedItems.Add(new SavedItemEntity
            {
                Item = _items[e.Stack.Item].Name, Count = e.Stack.Count, Damage = e.Stack.Damage,
                X = p.X, Y = p.Y, Z = p.Z, Age = e.State.Age,
            });
        }
    }

    // ------------------------------------------------------------ inventory screen and dropping

    public void OpenInventory() => OpenScreen(InventoryScreen.Mode.Inventory, null);

    /// <summary>Opens a station's screen (right-click on a workbench or furnace).</summary>
    public void OpenStation(ushort block, Vector3I pos)
    {
        switch (_registry[block].Station)
        {
            case "workbench":
                OpenScreen(InventoryScreen.Mode.Workbench, null);
                break;
            case "furnace":
                OpenScreen(InventoryScreen.Mode.Furnace, Furnaces.GetOrCreate(pos));
                break;
        }
    }

    private void OpenScreen(InventoryScreen.Mode mode, FurnaceState furnace)
    {
        if (InventoryOpen || Paused || State != SessionState.Playing) return;
        InventoryScreen = new InventoryScreen(Inventory, _items, _registry, GameContent.Recipes, GameContent.Smelting, Art, Creative, ThrowStack, mode, furnace);
        _ui.AddChild(InventoryScreen);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _keyboard.Enabled = false;
        Interaction.Enabled = false;
    }

    public void CloseInventory()
    {
        if (!InventoryOpen) return;
        InventoryScreen.ReturnItems();
        InventoryScreen.QueueFree();
        InventoryScreen = null;
        if (!IsAutomated) Input.MouseMode = Input.MouseModeEnum.Captured;
        _keyboard.Enabled = !IsAutomated;
        Interaction.Enabled = true;
        Interaction.LatchUse();
    }

    /// <summary>A broken furnace spills what it held.</summary>
    private void OnBlockBroken(ushort block, Vector3I pos)
    {
        if (_registry[block].Station != "furnace") return;
        foreach (var stack in Furnaces.Remove(pos))
            ItemEntities.SpawnFromBlock(stack, pos.X, pos.Y, pos.Z);
    }

    /// <summary>Throws a stack forward from the player (Q, or clicking outside the inventory panel).</summary>
    public void ThrowStack(ItemStack stack)
    {
        if (stack.IsEmpty) return;
        ItemEntities.Throw(stack, Player.EyePosition, Interaction.ViewDirection);
    }

    /// <summary>Q drops one item from the selected slot; Ctrl+Q drops the whole stack.</summary>
    public void DropSelected(bool wholeStack)
    {
        var st = Inventory.SelectedStack;
        if (st.IsEmpty) return;
        ThrowStack(Inventory.TakeFromSlot(Inventory.Selected, wholeStack ? st.Count : 1));
        HeldItem.Swing();
    }

    /// <summary>A block landed or was placed inside the player: lift them on top of it instead of trapping them.</summary>
    private void PushPlayerOutOf(int x, int y, int z)
    {
        var phys = new VoxelPhysics(WorldData, _registry);
        var feet = Player.Feet;
        var box = Aabb.FromFeet(feet, PlayerController.Width, PlayerController.StandHeight);
        var cell = new Aabb(new NVec3(x, y, z), new NVec3(x + 1, y + 1, z + 1));
        if (!cell.Intersects(box)) return;
        int guard = 0;
        while (phys.Overlaps(box) && guard++ < 64)
        {
            feet.Y = MathF.Floor(feet.Y) + 1;
            box = Aabb.FromFeet(feet, PlayerController.Width, PlayerController.StandHeight);
        }
        Player.Teleport(feet);
    }

    public string TakeScreenshot(string path = null)
    {
        using var img = GetViewport().GetTexture().GetImage();
        if (path == null)
        {
            DirAccess.MakeDirRecursiveAbsolute("user://screenshots");
            path = $"user://screenshots/{DateTime.Now:yyyyMMdd_HHmmss_fff}.png";
        }
        img.SavePng(path);
        Hud.ShowMessage("Screenshot saved", 1.5);
        return path;
    }

    private void UpdateDynamicResolution(double delta)
    {
        double fps = Engine.GetFramesPerSecond();
        if (fps <= 0) return;
        float max = Settings.ResolutionScale;
        if (fps < 55) _dynamicScale = Math.Max(0.5f, _dynamicScale - 0.25f * (float)delta);
        else if (fps > 68) _dynamicScale = Math.Min(max, _dynamicScale + 0.1f * (float)delta);
        var vp = GetViewport();
        if (Math.Abs(vp.Scaling3DScale - _dynamicScale) > 0.02f)
        {
            vp.Scaling3DScale = _dynamicScale;
            vp.Scaling3DMode = GameSettings.UpscaleMode(_dynamicScale);
        }
    }

    // ------------------------------------------------------------ debug info

    private static string Facing(float yaw)
    {
        // Yaw 0 looks toward -Z (north).
        float a = Mathf.Wrap(-yaw, 0f, 360f);
        string[] names = { "north (-Z)", "east (+X)", "south (+Z)", "west (-X)" };
        return names[(int)MathF.Round(a / 90f) % 4];
    }

    private string BuildDebugInfo()
    {
        var sb = new StringBuilder();
        var p = Player.Feet;
        int bx = Mathf.FloorToInt(p.X), by = Mathf.FloorToInt(p.Y), bz = Mathf.FloorToInt(p.Z);
        sb.AppendLine($"XYZ {p.X:0.000} / {p.Y:0.000} / {p.Z:0.000}   block {bx} {by} {bz}");
        sb.AppendLine($"Chunk {bx >> ChunkShift} {by >> ChunkShift} {bz >> ChunkShift}   local {bx & ChunkMask} {by & ChunkMask} {bz & ChunkMask}");
        sb.AppendLine($"Facing {Facing(Player.Yaw)}  yaw {Player.Yaw:0.0}  pitch {Player.Pitch:0.0}   camera {Player.CameraMode}");
        var v = Player.Velocity;
        sb.AppendLine($"Speed {new Vector2(v.X, v.Z).Length():0.00} m/s  vy {v.Y:0.00}  ground {Player.OnGround}  water {Player.InWater}  crouch {Player.Crouching}  sprint {Player.Sprinting}{(Player.Frozen ? "  [WAITING FOR TERRAIN]" : "")}");
        if (WorldData.TryGetColumn(bx >> ChunkShift, bz >> ChunkShift, out var col))
        {
            int i = (bx & ChunkMask) | ((bz & ChunkMask) << ChunkShift);
            sb.AppendLine($"Surface y {col.HeightMap[i]}   biome {(SurfaceBiome)col.Biomes[i]}   sea level {SeaLevel}");
        }
        var eye = Player.EyePosition;
        var camFwd = -Player.Camera.GlobalTransform.Basis.Z;
        if (VoxelRaycast.Cast(WorldData, eye, new NVec3(camFwd.X, camFwd.Y, camFwd.Z), 8f,
                id => _registry.RenderOf[id] != BlockRenderType.None && _registry.RenderOf[id] != BlockRenderType.Liquid, out var hit))
        {
            sb.AppendLine($"Looking at {_registry[hit.Block].DisplayName} [{_registry[hit.Block].Name}] ({hit.X}, {hit.Y}, {hit.Z}) face {hit.NX},{hit.NY},{hit.NZ}  {hit.Distance:0.0} m");
            var harvest = Interaction.Harvest(hit.Block);
            sb.AppendLine(harvest.Unbreakable ? "Unbreakable" :
                $"Break time {harvest.Seconds:0.00} s with {(Inventory.SelectedItem?.DisplayName ?? "hand")}{(harvest.ToolMatches ? " (right tool)" : "")}{(harvest.Drops ? "" : " — drops nothing")}" +
                (Interaction.BreakProgress > 0 ? $"  breaking {Interaction.BreakProgress * 100:0}%" : ""));
        }
        else
            sb.AppendLine("Looking at -");
        sb.AppendLine($"World '{Info.Name}'  seed {Info.SeedText}  {Environment.DescribeTime()}");
        sb.AppendLine($"Chunks: {Streamer.LoadedColumns} columns loaded ({Streamer.LoadedColumns * ChunksPerColumn} chunks), {_renderer.ActiveMeshes} meshes, {_renderer.TotalVertices / 1000}k verts");
        sb.AppendLine($"Streaming: gen {Streamer.GenInFlight} / mesh {Streamer.MeshInFlight} in flight, {Streamer.PendingUploads} uploads queued, {Streamer.WorkerThreads} threads");
        sb.AppendLine($"Timing: column gen {Streamer.AvgGenMs:0.0} ms  chunk mesh {Streamer.AvgMeshMs:0.00} ms  render distance {Streamer.RenderDistance}  scale {GetViewport().Scaling3DScale:0.00}");
        sb.AppendLine($"Voxel data ≈ {WorldData.EstimateMemoryBytes() / 1048576.0:0} MB");
        sb.AppendLine($"Items: {ItemEntities.Count} dropped in world, {ItemEntities.PickedUp} picked up; holding {Inventory.SelectedItem?.Name ?? "nothing"}  defense {Inventory.TotalDefense:0.#}");
        sb.AppendLine($"Furnaces: {Furnaces.Furnaces.Count} ({Furnaces.Burning} burning, {Furnaces.ItemsSmelted} items smelted)   light emitters {Lights.KnownEmitters} nearby, {Lights.ActiveLights} lights");
        sb.AppendLine($"Mode {Info.GameMode}{(Player.Flying ? " (flying)" : "")}   edits {Editor.TotalEdits}  broken {Interaction.BlocksBroken}  placed {Interaction.BlocksPlaced}  falling {Editor.FallingCount}  updates queued {Editor.Updates.Pending}");
        sb.AppendLine(Store == null
            ? "Saving disabled for this world"
            : $"Save: {Streamer.UnsavedColumns} columns with unsaved edits, {Streamer.ColumnsSaved} column saves, {Store.RegionsWritten} region writes, {Streamer.ColumnsLoadedFromSave} columns loaded from save");
        return sb.ToString();
    }
}
