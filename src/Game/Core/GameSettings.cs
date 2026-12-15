using System;
using System.Text.Json;
using Godot;

namespace PrimalFrontier.Game.Core;

public enum GraphicsPreset
{
    Low = 0,
    Medium = 1,
    High = 2,
    Ultra = 3,
    Custom = 4,
}

public enum ShadowQuality
{
    Off = 0,
    Low = 1,
    Medium = 2,
    High = 3,
}

public enum AntiAliasing
{
    Off = 0,
    Fxaa = 1,
    Msaa2 = 2,
    Msaa4 = 3,
}

/// <summary>Player-facing settings persisted to user://settings.json.</summary>
public sealed class GameSettings
{
    private const string Path = "user://settings.json";

    // Graphics
    public GraphicsPreset Preset { get; set; } = GraphicsPreset.High;
    public int RenderDistance { get; set; } = 12;
    public ShadowQuality Shadows { get; set; } = ShadowQuality.Medium;
    public bool Ssao { get; set; } = true;
    public bool Glow { get; set; } = true;
    public bool VolumetricFog { get; set; }
    public AntiAliasing AntiAliasing { get; set; } = AntiAliasing.Fxaa;
    public float ResolutionScale { get; set; } = 1f;
    public bool DynamicResolution { get; set; }
    public bool VSync { get; set; } = true;
    public int MaxFps { get; set; } = 0;
    public bool Fullscreen { get; set; }
    public bool AnimatedFoliage { get; set; } = true;

    // Camera / gameplay
    public float FieldOfView { get; set; } = 75f;
    public float MouseSensitivity { get; set; } = 0.12f;
    public bool InvertY { get; set; }
    public bool ViewBobbing { get; set; } = true;
    public bool CameraShake { get; set; } = true;
    public bool ShowFps { get; set; }

    public event Action Changed;

    public void NotifyChanged() => Changed?.Invoke();

    public void ApplyPreset(GraphicsPreset preset)
    {
        Preset = preset;
        switch (preset)
        {
            case GraphicsPreset.Low:
                RenderDistance = 6; Shadows = ShadowQuality.Off; Ssao = false; Glow = false; VolumetricFog = false;
                AntiAliasing = AntiAliasing.Off; ResolutionScale = 0.8f; AnimatedFoliage = false;
                break;
            case GraphicsPreset.Medium:
                RenderDistance = 10; Shadows = ShadowQuality.Low; Ssao = false; Glow = true; VolumetricFog = false;
                AntiAliasing = AntiAliasing.Fxaa; ResolutionScale = 1f; AnimatedFoliage = true;
                break;
            case GraphicsPreset.High:
                RenderDistance = 12; Shadows = ShadowQuality.Medium; Ssao = true; Glow = true; VolumetricFog = false;
                AntiAliasing = AntiAliasing.Fxaa; ResolutionScale = 1f; AnimatedFoliage = true;
                break;
            case GraphicsPreset.Ultra:
                RenderDistance = 16; Shadows = ShadowQuality.High; Ssao = true; Glow = true; VolumetricFog = true;
                AntiAliasing = AntiAliasing.Msaa4; ResolutionScale = 1f; AnimatedFoliage = true;
                break;
        }
    }

    public static GameSettings Load()
    {
        try
        {
            if (FileAccess.FileExists(Path))
            {
                string json = GameContent.ReadText(Path);
                var s = JsonSerializer.Deserialize<GameSettings>(json, JsonOptions);
                if (s != null)
                {
                    s.Clamp();
                    return s;
                }
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"[Settings] Could not read settings, using defaults: {e.Message}");
        }
        return new GameSettings();
    }

    /// <summary>Disabled during automated test runs so tests never overwrite the player's settings.</summary>
    public static bool PersistenceEnabled { get; set; } = true;

    public void Save()
    {
        if (!PersistenceEnabled) return;
        using var f = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
        if (f == null)
        {
            GD.PushWarning($"[Settings] Cannot write {Path}: {FileAccess.GetOpenError()}");
            return;
        }
        f.StoreString(JsonSerializer.Serialize(this, JsonOptions));
    }

    public void Clamp()
    {
        RenderDistance = Math.Clamp(RenderDistance, 2, 32);
        ResolutionScale = Math.Clamp(ResolutionScale, 0.5f, 1f);
        FieldOfView = Math.Clamp(FieldOfView, 50f, 120f);
        MouseSensitivity = Math.Clamp(MouseSensitivity, 0.01f, 1f);
        MaxFps = Math.Clamp(MaxFps, 0, 500);
    }

    /// <summary>Applies the window / frame pacing related settings.</summary>
    public void ApplyDisplay()
    {
        DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = MaxFps;
        var mode = DisplayServer.WindowGetMode();
        bool isFull = mode is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if (Fullscreen != isFull && DisplayServer.GetName() != "headless")
            DisplayServer.WindowSetMode(Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
    }

    /// <summary>Applies per-viewport quality settings (anti-aliasing, resolution scale).</summary>
    public void ApplyViewport(Viewport vp)
    {
        vp.Msaa3D = AntiAliasing switch
        {
            AntiAliasing.Msaa2 => Viewport.Msaa.Msaa2X,
            AntiAliasing.Msaa4 => Viewport.Msaa.Msaa4X,
            _ => Viewport.Msaa.Disabled,
        };
        vp.ScreenSpaceAA = AntiAliasing == AntiAliasing.Fxaa ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        vp.Scaling3DScale = ResolutionScale;
        vp.Scaling3DMode = UpscaleMode(ResolutionScale);
    }

    /// <summary>FSR 1 needs the Forward+ renderer; Mobile/Compatibility fall back to bilinear scaling.</summary>
    public static Viewport.Scaling3DModeEnum UpscaleMode(float scale)
    {
        if (scale >= 0.99f || !IsForwardPlus) return Viewport.Scaling3DModeEnum.Bilinear;
        return Viewport.Scaling3DModeEnum.Fsr;
    }

    private static bool? _forwardPlus;

    public static bool IsForwardPlus => _forwardPlus ??= DetectForwardPlus();

    private static bool DetectForwardPlus()
    {
        string method = (string)ProjectSettings.GetSetting("rendering/renderer/rendering_method", "forward_plus");
        var args = OS.GetCmdlineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--rendering-method" && i + 1 < args.Length) method = args[i + 1];
            else if (args[i].StartsWith("--rendering-method=")) method = args[i]["--rendering-method=".Length..];
        }
        // Command-line overrides are not reflected in ProjectSettings, so they are parsed above.
        return method == "forward_plus";
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}
