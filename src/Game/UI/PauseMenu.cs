using System;
using Godot;
using PrimalFrontier.Game.Core;

namespace PrimalFrontier.Game.UI;

/// <summary>In-game pause menu. The world keeps streaming in the background while paused.</summary>
public partial class PauseMenu : Control
{
    private readonly GameSettings _settings;
    private readonly Action _resume;
    private readonly Action _saveAndQuitToTitle;
    private readonly Action _saveAndQuitGame;
    private Control _content;

    public PauseMenu(GameSettings settings, Action resume, Action saveAndQuitToTitle, Action saveAndQuitGame)
    {
        _settings = settings;
        _resume = resume;
        _saveAndQuitToTitle = saveAndQuitToTitle;
        _saveAndQuitGame = saveAndQuitGame;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.45f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        ShowMain();
    }

    private void Swap(Control c)
    {
        _content?.QueueFree();
        _content = c;
        AddChild(c);
    }

    public void ShowMain()
    {
        var (root, box) = UiTheme.CenteredPanel(new Vector2(380, 0));
        var title = UiTheme.Title("Paused", 30);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(title);
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        var resume = UiTheme.MenuButton("Resume", () => _resume());
        box.AddChild(resume);
        box.AddChild(UiTheme.MenuButton("Settings", () => Swap(new SettingsPanel(_settings, ShowMain))));
        box.AddChild(UiTheme.MenuButton("Save & Quit to Title", () => _saveAndQuitToTitle()));
        box.AddChild(UiTheme.MenuButton("Save & Quit Game", () => _saveAndQuitGame()));
        Swap(root);
        resume.CallDeferred(Control.MethodName.GrabFocus);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed(InputSetup.Pause) && _content is not SettingsPanel)
        {
            GetViewport().SetInputAsHandled();
            _resume();
        }
    }
}
