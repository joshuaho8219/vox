using Godot;

namespace PrimalFrontier.Game.UI;

public partial class LoadingScreen : Control
{
    private Label _status;
    private ProgressBar _bar;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
        var bg = new ColorRect { Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_background.gdshader") } };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);
        var (root, box) = UiTheme.CenteredPanel(new Vector2(520, 0));
        AddChild(root);
        box.AddChild(UiTheme.Title("Entering the frontier…", 26));
        _status = UiTheme.Caption("Preparing world");
        box.AddChild(_status);
        _bar = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, CustomMinimumSize = new Vector2(0, 20), ShowPercentage = false };
        box.AddChild(_bar);
    }

    public void SetProgress(string status, float progress)
    {
        if (_status == null) return;
        _status.Text = status;
        _bar.Value = Mathf.Clamp(progress, 0f, 1f);
    }
}
