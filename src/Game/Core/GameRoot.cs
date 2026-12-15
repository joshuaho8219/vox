using System;
using System.Collections.Generic;
using Godot;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Game.Testing;
using PrimalFrontier.Game.UI;
using PrimalFrontier.Game.World;

namespace PrimalFrontier.Game.Core;

/// <summary>
/// Application root: loads content and settings, and switches between the title screen and a
/// running <see cref="WorldSession"/>. Command-line flags (after "--"):
///   --autotest [--seed=TEXT] [--duration=SECONDS] [--out=DIR] [--render-distance=N] [--preset=low|medium|high|ultra]
/// </summary>
public partial class GameRoot : Node
{
    public GameSettings Settings { get; private set; }
    public WorldSession Session { get; private set; }

    private CanvasLayer _menuLayer;
    private MainMenu _menu;
    private BlockMaterials _materials;
    private Dictionary<string, string> _args;

    public override void _Ready()
    {
        _args = ParseArgs(OS.GetCmdlineUserArgs());
        InputSetup.RegisterDefaults();
        GameContent.Load();
        Settings = GameSettings.Load();
        GetTree().AutoAcceptQuit = false;

        if (_args.ContainsKey("autotest") || _args.ContainsKey("menutest"))
        {
            // Tests must not depend on (or overwrite) whatever the local player configured.
            GameSettings.PersistenceEnabled = false;
            Settings = new GameSettings();
            if (_args.ContainsKey("menutest")) Settings.RenderDistance = 6;
            if (_args.TryGetValue("preset", out var preset) && Enum.TryParse<GraphicsPreset>(preset, true, out var p))
                Settings.ApplyPreset(p);
            if (_args.TryGetValue("render-distance", out var rd) && int.TryParse(rd, out int rdv))
                Settings.RenderDistance = rdv;
            Settings.VSync = false;
            Settings.Clamp();
        }
        Settings.ApplyDisplay();
        Settings.ApplyViewport(GetViewport());
        DisplayServer.WindowSetTitle("Primal Frontier");

        _menuLayer = new CanvasLayer { Name = "Menu", Layer = 20 };
        AddChild(_menuLayer);

        if (_args.ContainsKey("autotest"))
        {
            var harness = new AutoTest(_args);
            AddChild(harness);
            string seed = _args.TryGetValue("seed", out var s) ? s : "primal";
            var info = MainMenu.CreateWorldInfo("autotest", seed);
            info.Folder = "_autotest";
            WorldStorage.Delete(info); // start from unmodified terrain every run
            StartWorld(info);
            harness.Attach(Session);
        }
        else
        {
            ShowMenu();
            if (_args.ContainsKey("menutest")) AddChild(new MenuTest(this, _args));
        }
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in args)
        {
            string t = a.TrimStart('-');
            int eq = t.IndexOf('=');
            if (eq < 0) d[t] = "";
            else d[t[..eq]] = t[(eq + 1)..];
        }
        return d;
    }

    private void ShowMenu()
    {
        _menu = new MainMenu(Settings, StartWorld) { Name = "MainMenu" };
        _menuLayer.AddChild(_menu);
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public void StartWorld(WorldInfo info)
    {
        _menu?.QueueFree();
        _menu = null;
        _materials ??= new BlockMaterials();
        info.LastPlayedUtc = DateTime.UtcNow;
        Session = new WorldSession(info, Settings, _materials, ReturnToTitle, Quit);
        AddChild(Session);
    }

    public void ReturnToTitle()
    {
        if (Session != null)
        {
            Session.QueueFree();
            Session = null;
        }
        ShowMenu();
    }

    private bool IsTestRun => _args.ContainsKey("autotest") || _args.ContainsKey("menutest");

    public void Quit(int exitCode = 0)
    {
        if (Session != null && !Session.IsAutomated) Session.SaveWorld();
        if (!IsTestRun) Settings.Save();
        GetTree().Quit(exitCode);
    }

    /// <summary>
    /// Tears the world down (stopping worker threads and freeing GPU resources) and lets a few frames
    /// pass before quitting, so the engine never shuts down with streaming work or meshes in flight.
    /// </summary>
    private async void ShutdownThenQuit(int exitCode)
    {
        if (_quitting) return;
        _quitting = true;
        if (Session != null)
        {
            Session.QueueFree();
            Session = null;
        }
        _menu?.QueueFree();
        _menu = null;
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetTree().Quit(exitCode);
    }

    private bool _quitting;

    private void Quit() => Quit(0);

    public override void _ExitTree()
    {
        _menu = null;
        Session = null;
        _materials = null;
        UiTheme.Release();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            if (Session != null && !Session.IsAutomated) Session.SaveWorld();
            if (!IsTestRun) Settings.Save();
            ShutdownThenQuit(0);
        }
    }
}
