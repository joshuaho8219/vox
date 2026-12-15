using System;
using System.Collections.Generic;
using Godot;
using PrimalFrontier.Game.Core;
using PrimalFrontier.Voxel.Noise;

namespace PrimalFrontier.Game.UI;

/// <summary>Title screen with world selection, world creation and settings.</summary>
public partial class MainMenu : Control
{
    private readonly GameSettings _settings;
    private readonly Action<WorldInfo> _startWorld;
    private Control _current;
    private List<WorldInfo> _worlds = new();

    public MainMenu(GameSettings settings, Action<WorldInfo> startWorld)
    {
        _settings = settings;
        _startWorld = startWorld;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
        var bg = new ColorRect { Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_background.gdshader") } };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        bg.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(bg);

        var version = UiTheme.Caption($"Primal Frontier v{ProjectSettings.GetSetting("application/config/version")} · Phase 3 build", 13);
        version.AnchorTop = 1;
        version.AnchorBottom = 1;
        version.OffsetLeft = 16;
        version.OffsetTop = -32;
        version.OffsetBottom = -10;
        AddChild(version);
        ShowTitle();
    }

    private void Show(Control screen)
    {
        _current?.QueueFree();
        _current = screen;
        AddChild(screen);
    }

    public void ShowTitle()
    {
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 12);
        center.AddChild(box);

        var title = UiTheme.Title("PRIMAL FRONTIER", 64);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.6f));
        title.AddThemeConstantOverride("shadow_offset_x", 3);
        title.AddThemeConstantOverride("shadow_offset_y", 4);
        box.AddChild(title);
        var subtitle = UiTheme.Caption("Survive. Build. Tame the wild.", 18);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(subtitle);
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 28) });

        var buttons = new VBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        var holder = new CenterContainer();
        holder.AddChild(buttons);
        box.AddChild(holder);
        var play = UiTheme.MenuButton("Play", ShowWorldSelect, 320);
        buttons.AddChild(play);
        buttons.AddChild(UiTheme.MenuButton("Settings", ShowSettings, 320));
        buttons.AddChild(UiTheme.MenuButton("Quit", () => GetTree().Quit(), 320));
        Show(center);
        play.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void ShowSettings() => Show(new SettingsPanel(_settings, ShowTitle));

    private void ShowWorldSelect()
    {
        _worlds = WorldStorage.ListWorlds();
        var (root, box) = UiTheme.CenteredPanel(new Vector2(640, 520));
        box.AddChild(UiTheme.Title("Select World", 28));

        var list = new ItemList { CustomMinimumSize = new Vector2(0, 320), SizeFlagsVertical = SizeFlags.ExpandFill };
        foreach (var w in _worlds)
        {
            string played = w.LastPlayedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            list.AddItem($"{w.Name}   —   seed {w.SeedText}  ·  {w.GameMode}  ·  {played}");
        }
        box.AddChild(list);
        if (_worlds.Count == 0) box.AddChild(UiTheme.Caption("No worlds yet. Create one to begin."));
        else list.Select(0);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        box.AddChild(row);
        var playBtn = UiTheme.MenuButton("Play Selected", () =>
        {
            var sel = list.GetSelectedItems();
            if (sel.Length > 0) _startWorld(_worlds[sel[0]]);
        }, 170);
        playBtn.Disabled = _worlds.Count == 0;
        row.AddChild(playBtn);
        row.AddChild(UiTheme.MenuButton("Create New World", ShowCreateWorld, 200));
        var del = UiTheme.MenuButton("Delete", () =>
        {
            var sel = list.GetSelectedItems();
            if (sel.Length == 0) return;
            var world = _worlds[sel[0]];
            var dlg = new ConfirmationDialog
            {
                Title = "Delete world",
                DialogText = $"Permanently delete \"{world.Name}\"?\nThis cannot be undone.",
                OkButtonText = "Delete",
            };
            dlg.Confirmed += () =>
            {
                WorldStorage.Delete(world);
                ShowWorldSelect();
            };
            AddChild(dlg);
            dlg.PopupCentered();
        }, 110);
        del.Disabled = _worlds.Count == 0;
        row.AddChild(del);
        row.AddChild(UiTheme.MenuButton("Back", ShowTitle, 100));
        list.ItemActivated += i => _startWorld(_worlds[(int)i]);
        Show(root);
    }

    private void ShowCreateWorld()
    {
        var (root, box) = UiTheme.CenteredPanel(new Vector2(560, 0));
        box.AddChild(UiTheme.Title("Create New World", 28));

        box.AddChild(UiTheme.Caption("World name"));
        var name = new LineEdit { Text = "New World", MaxLength = 40 };
        box.AddChild(name);
        box.AddChild(UiTheme.Caption("Seed"));
        var seed = new LineEdit { PlaceholderText = "Leave blank for a random seed", MaxLength = 64 };
        box.AddChild(seed);
        var hint = UiTheme.Caption("Numbers are used as-is; any text is turned into a seed. The same seed always generates the same world.", 13);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        hint.CustomMinimumSize = new Vector2(500, 0);
        box.AddChild(hint);
        box.AddChild(UiTheme.Caption("Game mode"));
        var mode = new OptionButton { Name = "GameMode" };
        mode.AddItem(WorldInfo.Survival);
        mode.AddItem(WorldInfo.Creative);
        mode.Selected = 0;
        box.AddChild(mode);
        var modeHint = UiTheme.Caption(ModeDescription(WorldInfo.Survival), 13);
        modeHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        modeHint.CustomMinimumSize = new Vector2(500, 0);
        box.AddChild(modeHint);
        mode.ItemSelected += i => modeHint.Text = ModeDescription(mode.GetItemText((int)i));
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 10);
        box.AddChild(row);
        row.AddChild(UiTheme.MenuButton("Back", ShowWorldSelect, 120));
        row.AddChild(UiTheme.MenuButton("Create World", () =>
        {
            var info = CreateWorldInfo(name.Text, seed.Text, mode.GetItemText(mode.Selected));
            WorldStorage.Save(info);
            _startWorld(info);
        }, 180));
        Show(root);
        name.CallDeferred(Control.MethodName.GrabFocus);
    }

    private static string ModeDescription(string mode) => mode == WorldInfo.Creative
        ? "Creative: unlimited blocks, instant breaking, double-tap Space to fly, middle-click to pick blocks."
        : "Survival: gather blocks by breaking them; harder blocks take longer to break.";

    public static WorldInfo CreateWorldInfo(string name, string seedText, string gameMode = WorldInfo.Survival)
    {
        seedText = (seedText ?? "").Trim();
        if (seedText.Length == 0)
        {
            var rng = new RandomNumberGenerator();
            rng.Randomize();
            long random = ((long)rng.Randi() << 31) ^ rng.Randi();
            seedText = random.ToString();
        }
        name = string.IsNullOrWhiteSpace(name) ? "New World" : name.Trim();
        return new WorldInfo
        {
            Name = name,
            SeedText = seedText,
            Seed = Hashing.ParseSeed(seedText),
            GameMode = gameMode == WorldInfo.Creative ? WorldInfo.Creative : WorldInfo.Survival,
            CreatedUtc = DateTime.UtcNow,
            LastPlayedUtc = DateTime.UtcNow,
        };
    }
}
