using Godot;

namespace PrimalFrontier.Game.UI;

/// <summary>Minimal Phase 1 HUD: crosshair, underwater tint, FPS readout and transient messages.</summary>
public partial class Hud : Control
{
    private Label _fps;
    private Label _toast;
    private ColorRect _underwater;
    private Crosshair _crosshair;
    private double _toastTime;
    private double _fpsTimer;

    public bool ShowFps { get; set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        _underwater = new ColorRect { Color = new Color(0.05f, 0.2f, 0.35f, 0.38f), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _underwater.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_underwater);

        _crosshair = new Crosshair();
        AddChild(_crosshair);

        _fps = new Label { Position = new Vector2(12, 8), Visible = false };
        _fps.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        _fps.AddThemeConstantOverride("shadow_offset_x", 1);
        _fps.AddThemeConstantOverride("shadow_offset_y", 1);
        AddChild(_fps);

        _toast = new Label { HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
        _toast.AddThemeFontSizeOverride("font_size", 22);
        _toast.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        _toast.AddThemeConstantOverride("shadow_offset_x", 2);
        _toast.AddThemeConstantOverride("shadow_offset_y", 2);
        _toast.AnchorLeft = 0.5f;
        _toast.AnchorRight = 0.5f;
        _toast.OffsetLeft = -300;
        _toast.OffsetRight = 300;
        _toast.OffsetTop = 90;
        _toast.OffsetBottom = 130;
        AddChild(_toast);
    }

    public void SetUnderwater(bool underwater) => _underwater.Visible = underwater;

    public void SetCrosshairVisible(bool visible) => _crosshair.Visible = visible;

    public void ShowMessage(string text, double seconds = 3.0)
    {
        _toast.Text = text;
        _toast.Visible = true;
        _toast.Modulate = Colors.White;
        _toastTime = seconds;
    }

    public override void _Process(double delta)
    {
        if (_toastTime > 0)
        {
            _toastTime -= delta;
            if (_toastTime < 0.6) _toast.Modulate = new Color(1, 1, 1, (float)Mathf.Max(0, _toastTime / 0.6));
            if (_toastTime <= 0) _toast.Visible = false;
        }
        _fps.Visible = ShowFps;
        if (ShowFps)
        {
            _fpsTimer -= delta;
            if (_fpsTimer <= 0)
            {
                _fpsTimer = 0.25;
                _fps.Text = $"{Engine.GetFramesPerSecond():0} FPS";
            }
        }
    }
}

/// <summary>Small outlined crosshair drawn in code (stays crisp at any resolution).</summary>
public partial class Crosshair : Control
{
    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.Center);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var outline = new Color(0, 0, 0, 0.55f);
        var fill = new Color(1, 1, 1, 0.9f);
        const float len = 7f, gap = 3f, w = 2f;
        void Bar(Rect2 r)
        {
            DrawRect(r.Grow(1f), outline);
            DrawRect(r, fill);
        }
        Bar(new Rect2(-w / 2, -gap - len, w, len));
        Bar(new Rect2(-w / 2, gap, w, len));
        Bar(new Rect2(-gap - len, -w / 2, len, w));
        Bar(new Rect2(gap, -w / 2, len, w));
    }
}
