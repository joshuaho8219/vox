using System;
using Godot;
using PrimalFrontier.Game.Core;

namespace PrimalFrontier.Game.UI;

/// <summary>Settings screen shared by the main menu and the pause menu. Changes apply immediately.</summary>
public partial class SettingsPanel : CenterContainer
{
    private readonly GameSettings _s;
    private readonly Action _onBack;
    private bool _refreshing;

    private OptionButton _preset, _shadows, _aa, _maxFps;
    private HSlider _renderDistance, _resScale, _fov, _sensitivity;
    private Label _renderDistanceValue, _resScaleValue, _fovValue, _sensValue;
    private CheckBox _ssao, _glow, _volFog, _foliage, _vsync, _fullscreen, _dynRes, _invertY, _bobbing, _showFps;

    private static readonly int[] FpsOptions = { 0, 30, 60, 120, 144, 240 };

    public SettingsPanel(GameSettings settings, Action onBack)
    {
        _s = settings;
        _onBack = onBack;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(720, 560) };
        panel.AddThemeStyleboxOverride("panel", UiTheme.Panel(14, null, 24));
        AddChild(panel);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 14);
        panel.AddChild(root);
        root.AddChild(UiTheme.Title("Settings", 28));

        var tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 430) };
        root.AddChild(tabs);

        // ---------------- Graphics
        var g = Page(tabs, "Graphics");
        _preset = Options(g, "Quality preset", new[] { "Low", "Medium", "High", "Ultra", "Custom" }, i =>
        {
            if (i == (int)GraphicsPreset.Custom) { _s.Preset = GraphicsPreset.Custom; return; }
            _s.ApplyPreset((GraphicsPreset)i);
            Refresh();
            Changed(false);
        });
        (_renderDistance, _renderDistanceValue) = Slider(g, "Render distance", 2, 32, 1, v => { _s.RenderDistance = (int)v; Changed(); }, v => $"{v:0} chunks");
        _shadows = Options(g, "Shadows", new[] { "Off", "Low", "Medium", "High" }, i => { _s.Shadows = (ShadowQuality)i; Changed(); });
        _aa = Options(g, "Anti-aliasing", new[] { "Off", "FXAA", "MSAA 2x", "MSAA 4x" }, i => { _s.AntiAliasing = (AntiAliasing)i; Changed(); });
        (_resScale, _resScaleValue) = Slider(g, "Resolution scale", 50, 100, 5, v => { _s.ResolutionScale = (float)v / 100f; Changed(); }, v => $"{v:0}%");
        _dynRes = Check(g, "Dynamic resolution (targets 60 FPS)", v => { _s.DynamicResolution = v; Changed(); });
        _ssao = Check(g, "Ambient occlusion (SSAO)", v => { _s.Ssao = v; Changed(); });
        _glow = Check(g, "Bloom", v => { _s.Glow = v; Changed(); });
        _volFog = Check(g, "Volumetric fog", v => { _s.VolumetricFog = v; Changed(); });
        _foliage = Check(g, "Animated foliage and water", v => { _s.AnimatedFoliage = v; Changed(); });

        // ---------------- Display
        var d = Page(tabs, "Display");
        _fullscreen = Check(d, "Fullscreen", v => { _s.Fullscreen = v; Changed(false); });
        _vsync = Check(d, "V-Sync", v => { _s.VSync = v; Changed(false); });
        _maxFps = Options(d, "Frame rate limit", new[] { "Unlimited", "30", "60", "120", "144", "240" }, i => { _s.MaxFps = FpsOptions[i]; Changed(false); });
        _showFps = Check(d, "Always show FPS counter", v => { _s.ShowFps = v; Changed(false); });

        // ---------------- Camera & controls
        var c = Page(tabs, "Camera & Controls");
        (_fov, _fovValue) = Slider(c, "Field of view", 50, 120, 1, v => { _s.FieldOfView = (float)v; Changed(false); }, v => $"{v:0}°");
        (_sensitivity, _sensValue) = Slider(c, "Mouse sensitivity", 1, 100, 1, v => { _s.MouseSensitivity = (float)v / 200f; Changed(false); }, v => $"{v:0}");
        _invertY = Check(c, "Invert mouse Y", v => { _s.InvertY = v; Changed(false); });
        _bobbing = Check(c, "View bobbing", v => { _s.ViewBobbing = v; Changed(false); });
        c.AddChild(UiTheme.Caption("Key bindings are listed in CONTROLS.md. Rebinding arrives with the Phase 19 UI pass."));

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 10);
        root.AddChild(buttons);
        buttons.AddChild(UiTheme.MenuButton("Reset to defaults", ResetDefaults, 200));
        buttons.AddChild(UiTheme.MenuButton("Done", () =>
        {
            _s.Save();
            _onBack?.Invoke();
        }, 160));

        Refresh();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed(InputSetup.Pause))
        {
            GetViewport().SetInputAsHandled();
            _s.Save();
            _onBack?.Invoke();
        }
    }

    private void ResetDefaults()
    {
        var def = new GameSettings();
        foreach (var p in typeof(GameSettings).GetProperties())
            if (p.CanWrite) p.SetValue(_s, p.GetValue(def));
        Refresh();
        Changed(false);
    }

    private void Changed(bool graphics = true)
    {
        if (_refreshing) return;
        if (graphics && _s.Preset != GraphicsPreset.Custom)
        {
            _s.Preset = GraphicsPreset.Custom;
            _refreshing = true;
            _preset.Selected = (int)GraphicsPreset.Custom;
            _refreshing = false;
        }
        _s.NotifyChanged();
    }

    private void Refresh()
    {
        _refreshing = true;
        _preset.Selected = (int)_s.Preset;
        _renderDistance.Value = _s.RenderDistance;
        _renderDistanceValue.Text = $"{_s.RenderDistance} chunks";
        _shadows.Selected = (int)_s.Shadows;
        _aa.Selected = (int)_s.AntiAliasing;
        _resScale.Value = Mathf.Round(_s.ResolutionScale * 100f);
        _resScaleValue.Text = $"{_resScale.Value:0}%";
        _dynRes.ButtonPressed = _s.DynamicResolution;
        _ssao.ButtonPressed = _s.Ssao;
        _glow.ButtonPressed = _s.Glow;
        _volFog.ButtonPressed = _s.VolumetricFog;
        _foliage.ButtonPressed = _s.AnimatedFoliage;
        _fullscreen.ButtonPressed = _s.Fullscreen;
        _vsync.ButtonPressed = _s.VSync;
        _maxFps.Selected = Math.Max(0, Array.IndexOf(FpsOptions, _s.MaxFps));
        _showFps.ButtonPressed = _s.ShowFps;
        _fov.Value = _s.FieldOfView;
        _fovValue.Text = $"{_s.FieldOfView:0}°";
        _sensitivity.Value = Mathf.Round(_s.MouseSensitivity * 200f);
        _sensValue.Text = $"{_sensitivity.Value:0}";
        _invertY.ButtonPressed = _s.InvertY;
        _bobbing.ButtonPressed = _s.ViewBobbing;
        _refreshing = false;
    }

    // ------------------------------------------------------------ row builders

    private static VBoxContainer Page(TabContainer tabs, string name)
    {
        var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        tabs.AddChild(scroll);
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(box);
        return box;
    }

    private static HBoxContainer Row(VBoxContainer page, string label)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        var l = new Label { Text = label, CustomMinimumSize = new Vector2(250, 0), VerticalAlignment = VerticalAlignment.Center };
        row.AddChild(l);
        page.AddChild(row);
        return row;
    }

    private OptionButton Options(VBoxContainer page, string label, string[] items, Action<int> onSelect)
    {
        var row = Row(page, label);
        var ob = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        foreach (var it in items) ob.AddItem(it);
        ob.ItemSelected += i =>
        {
            if (!_refreshing) onSelect((int)i);
        };
        row.AddChild(ob);
        return ob;
    }

    private (HSlider, Label) Slider(VBoxContainer page, string label, double min, double max, double step, Action<double> onChange, Func<double, string> format)
    {
        var row = Row(page, label);
        var sl = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            CustomMinimumSize = new Vector2(260, 24),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        var value = new Label { CustomMinimumSize = new Vector2(90, 0) };
        sl.ValueChanged += v =>
        {
            value.Text = format(v);
            if (!_refreshing) onChange(v);
        };
        row.AddChild(sl);
        row.AddChild(value);
        return (sl, value);
    }

    private CheckBox Check(VBoxContainer page, string label, Action<bool> onToggle)
    {
        var cb = new CheckBox { Text = label };
        cb.Toggled += v =>
        {
            if (!_refreshing) onToggle(v);
        };
        page.AddChild(cb);
        return cb;
    }
}
