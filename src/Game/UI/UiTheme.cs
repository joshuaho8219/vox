using Godot;

namespace PrimalFrontier.Game.UI;

/// <summary>
/// The game's interface style: translucent dark panels, rounded corners, warm accent colour.
/// Built in code so every screen shares one theme.
/// </summary>
public static class UiTheme
{
    public static readonly Color PanelColor = new(0.06f, 0.07f, 0.075f, 0.84f);
    public static readonly Color PanelBorder = new(1f, 1f, 1f, 0.08f);
    public static readonly Color Accent = new(0.85f, 0.62f, 0.3f);
    public static readonly Color AccentDim = new(0.55f, 0.4f, 0.2f);
    public static readonly Color Text = new(0.93f, 0.91f, 0.87f);
    public static readonly Color TextDim = new(0.68f, 0.66f, 0.62f);

    private static Theme _theme;

    public static Theme Theme => _theme ??= Build();

    /// <summary>Drops the cached theme before engine shutdown (static RefCounted references crash Godot's C# teardown).</summary>
    public static void Release()
    {
        _theme?.Dispose();
        _theme = null;
    }

    public static StyleBoxFlat Panel(float radius = 12, Color? color = null, int pad = 18)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = color ?? PanelColor,
            BorderColor = PanelBorder,
            ShadowColor = new Color(0, 0, 0, 0.35f),
            ShadowSize = 10,
        };
        sb.SetBorderWidthAll(1);
        sb.SetCornerRadiusAll((int)radius);
        sb.SetContentMarginAll(pad);
        return sb;
    }

    private static StyleBoxFlat ButtonBox(Color bg, Color border, int borderWidth = 1)
    {
        var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
        sb.SetBorderWidthAll(borderWidth);
        sb.SetCornerRadiusAll(8);
        sb.ContentMarginLeft = 16;
        sb.ContentMarginRight = 16;
        sb.ContentMarginTop = 9;
        sb.ContentMarginBottom = 9;
        return sb;
    }

    private static Theme Build()
    {
        var t = new Theme { DefaultFontSize = 17 };

        t.SetStylebox("normal", "Button", ButtonBox(new Color(1, 1, 1, 0.06f), new Color(1, 1, 1, 0.1f)));
        t.SetStylebox("hover", "Button", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.22f), Accent));
        t.SetStylebox("pressed", "Button", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.38f), Accent));
        t.SetStylebox("focus", "Button", ButtonBox(new Color(0, 0, 0, 0), new Color(Accent, 0.7f)));
        t.SetStylebox("disabled", "Button", ButtonBox(new Color(1, 1, 1, 0.02f), new Color(1, 1, 1, 0.05f)));
        t.SetColor("font_color", "Button", Text);
        t.SetColor("font_hover_color", "Button", Colors.White);
        t.SetColor("font_pressed_color", "Button", Colors.White);
        t.SetColor("font_disabled_color", "Button", new Color(Text, 0.35f));

        t.SetStylebox("panel", "Panel", Panel());
        t.SetStylebox("panel", "PanelContainer", Panel());
        t.SetColor("font_color", "Label", Text);

        var field = ButtonBox(new Color(0, 0, 0, 0.35f), new Color(1, 1, 1, 0.12f));
        t.SetStylebox("normal", "LineEdit", field);
        t.SetStylebox("focus", "LineEdit", ButtonBox(new Color(0, 0, 0, 0.45f), Accent));
        t.SetColor("font_color", "LineEdit", Text);
        t.SetColor("font_placeholder_color", "LineEdit", new Color(Text, 0.4f));
        t.SetColor("caret_color", "LineEdit", Accent);

        t.SetStylebox("normal", "OptionButton", ButtonBox(new Color(1, 1, 1, 0.06f), new Color(1, 1, 1, 0.1f)));
        t.SetStylebox("hover", "OptionButton", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.2f), Accent));
        t.SetStylebox("pressed", "OptionButton", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.3f), Accent));
        t.SetStylebox("focus", "OptionButton", ButtonBox(new Color(0, 0, 0, 0), new Color(Accent, 0.7f)));

        var popup = Panel(8, new Color(0.08f, 0.09f, 0.1f, 0.97f), 6);
        t.SetStylebox("panel", "PopupMenu", popup);
        t.SetStylebox("hover", "PopupMenu", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.3f), new Color(0, 0, 0, 0), 0));
        t.SetColor("font_color", "PopupMenu", Text);
        t.SetColor("font_hover_color", "PopupMenu", Colors.White);

        var track = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.12f) };
        track.SetCornerRadiusAll(3);
        track.ContentMarginTop = 3;
        track.ContentMarginBottom = 3;
        var fill = new StyleBoxFlat { BgColor = Accent };
        fill.SetCornerRadiusAll(3);
        fill.ContentMarginTop = 3;
        fill.ContentMarginBottom = 3;
        t.SetStylebox("slider", "HSlider", track);
        t.SetStylebox("grabber_area", "HSlider", fill);
        t.SetStylebox("grabber_area_highlight", "HSlider", fill);
        t.SetIcon("grabber", "HSlider", Circle(16, Text));
        t.SetIcon("grabber_highlight", "HSlider", Circle(16, Colors.White));

        var bar = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.1f) };
        bar.SetCornerRadiusAll(5);
        var barFill = new StyleBoxFlat { BgColor = Accent };
        barFill.SetCornerRadiusAll(5);
        t.SetStylebox("background", "ProgressBar", bar);
        t.SetStylebox("fill", "ProgressBar", barFill);
        t.SetColor("font_color", "ProgressBar", Text);

        t.SetStylebox("panel", "TabContainer", Panel(10, new Color(0, 0, 0, 0.18f), 14));
        t.SetStylebox("tab_selected", "TabContainer", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.3f), Accent));
        t.SetStylebox("tab_unselected", "TabContainer", ButtonBox(new Color(1, 1, 1, 0.04f), new Color(1, 1, 1, 0.08f)));
        t.SetStylebox("tab_hovered", "TabContainer", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.15f), AccentDim));
        t.SetColor("font_selected_color", "TabContainer", Colors.White);
        t.SetColor("font_unselected_color", "TabContainer", TextDim);

        t.SetStylebox("panel", "ItemList", Panel(8, new Color(0, 0, 0, 0.3f), 8));
        t.SetStylebox("selected", "ItemList", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.28f), Accent));
        t.SetStylebox("selected_focus", "ItemList", ButtonBox(new Color(0.85f, 0.62f, 0.3f, 0.34f), Accent));
        t.SetStylebox("hovered", "ItemList", ButtonBox(new Color(1, 1, 1, 0.06f), new Color(0, 0, 0, 0), 0));
        t.SetStylebox("focus", "ItemList", new StyleBoxEmpty());
        t.SetColor("font_color", "ItemList", Text);
        t.SetColor("font_selected_color", "ItemList", Colors.White);
        t.SetConstant("v_separation", "ItemList", 8);

        t.SetColor("font_color", "CheckBox", Text);
        t.SetColor("font_hover_color", "CheckBox", Colors.White);
        t.SetColor("font_pressed_color", "CheckBox", Text);
        t.SetStylebox("normal", "CheckBox", new StyleBoxEmpty());
        t.SetStylebox("hover", "CheckBox", new StyleBoxEmpty());
        t.SetStylebox("pressed", "CheckBox", new StyleBoxEmpty());
        t.SetStylebox("focus", "CheckBox", new StyleBoxEmpty());
        t.SetIcon("checked", "CheckBox", Check(true));
        t.SetIcon("unchecked", "CheckBox", Check(false));

        t.SetStylebox("panel", "AcceptDialog", Panel());
        return t;
    }

    private static ImageTexture Circle(int size, Color color)
    {
        var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        float r = size / 2f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = new Vector2(x + 0.5f - r, y + 0.5f - r).Length();
            float a = Mathf.Clamp(r - d, 0f, 1f);
            img.SetPixel(x, y, new Color(color, a));
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static ImageTexture Check(bool on)
    {
        const int s = 20;
        var img = Image.CreateEmpty(s, s, false, Image.Format.Rgba8);
        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            bool border = x < 2 || y < 2 || x >= s - 2 || y >= s - 2;
            bool inner = x >= 5 && y >= 5 && x < s - 5 && y < s - 5;
            Color c = new(0, 0, 0, 0);
            if (border) c = new Color(1, 1, 1, 0.45f);
            else if (on && inner) c = Accent;
            else c = new Color(0, 0, 0, 0.35f);
            img.SetPixel(x, y, c);
        }
        return ImageTexture.CreateFromImage(img);
    }

    // ------------------------------------------------------------ small widget helpers

    public static Label Title(string text, int size = 30)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", Text);
        return l;
    }

    public static Label Caption(string text, int size = 15)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", TextDim);
        return l;
    }

    public static Button MenuButton(string text, System.Action onPressed, int minWidth = 280)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(minWidth, 46) };
        b.Pressed += onPressed;
        return b;
    }

    /// <summary>Centered panel with a vertical stack, filling the parent.</summary>
    public static (CenterContainer Root, VBoxContainer Box) CenteredPanel(Vector2 minSize)
    {
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer { CustomMinimumSize = minSize };
        panel.AddThemeStyleboxOverride("panel", Panel(14, null, 26));
        center.AddChild(panel);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        panel.AddChild(box);
        return (center, box);
    }
}
