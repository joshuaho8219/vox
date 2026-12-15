using System;
using Godot;
using PrimalFrontier.Game.Core;

namespace PrimalFrontier.Game.Rendering;

/// <summary>
/// Owns the WorldEnvironment, sun and moon lights and the procedural sky. Runs the day/night cycle
/// (default 40 real minutes per day) and applies graphics settings that live on the environment.
/// </summary>
public partial class EnvironmentController : Node3D
{
    public const float DefaultDayLengthSeconds = 40f * 60f;

    /// <summary>0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset.</summary>
    public float TimeOfDay { get; set; } = 0.3f;
    public float DayLengthSeconds { get; set; } = DefaultDayLengthSeconds;
    public int DayNumber { get; set; }
    public bool TimeFrozen { get; set; }

    private WorldEnvironment _worldEnv;
    private Godot.Environment _env;
    private DirectionalLight3D _sun;
    private DirectionalLight3D _moon;
    private ShaderMaterial _skyMat;
    private Vector2 _cloudOffset;
    private int _renderDistanceBlocks = 384;

    // Palette keyframes over the day (time, zenith, horizon, sun color, ambient).
    private static readonly (float T, Color Zenith, Color Horizon)[] SkyKeys =
    {
        (0.00f, new Color(0.015f, 0.025f, 0.06f), new Color(0.05f, 0.07f, 0.12f)),
        (0.20f, new Color(0.02f, 0.035f, 0.08f), new Color(0.08f, 0.09f, 0.16f)),
        (0.25f, new Color(0.17f, 0.25f, 0.45f), new Color(0.78f, 0.55f, 0.42f)),
        (0.32f, new Color(0.24f, 0.45f, 0.78f), new Color(0.66f, 0.78f, 0.9f)),
        (0.50f, new Color(0.2f, 0.42f, 0.8f), new Color(0.64f, 0.78f, 0.93f)),
        (0.68f, new Color(0.24f, 0.45f, 0.78f), new Color(0.68f, 0.77f, 0.88f)),
        (0.75f, new Color(0.18f, 0.22f, 0.42f), new Color(0.85f, 0.52f, 0.36f)),
        (0.80f, new Color(0.02f, 0.035f, 0.08f), new Color(0.08f, 0.09f, 0.16f)),
        (1.00f, new Color(0.015f, 0.025f, 0.06f), new Color(0.05f, 0.07f, 0.12f)),
    };

    public override void _Ready()
    {
        _skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
        var sky = new Sky
        {
            SkyMaterial = _skyMat,
            ProcessMode = Sky.ProcessModeEnum.Automatic,
            RadianceSize = Sky.RadianceSizeEnum.Size64,
        };
        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = sky,
            // Ambient light is driven manually so the sky shader can animate without re-baking radiance.
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 1.0f,
            TonemapWhite = 6.0f,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Depth,
            FogSkyAffect = 0.0f,
            FogDepthCurve = 1.6f,
            GlowEnabled = true,
            GlowIntensity = 0.35f,
            GlowBloom = 0.04f,
            GlowHdrThreshold = 1.1f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight,
            SsaoEnabled = true,
            SsaoRadius = 1.2f,
            SsaoIntensity = 1.4f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 0.97f,
            AdjustmentContrast = 1.03f,
        };
        _worldEnv = new WorldEnvironment { Environment = _env };
        AddChild(_worldEnv);

        _sun = new DirectionalLight3D
        {
            Name = "Sun",
            ShadowEnabled = true,
            ShadowBias = 0.04f,
            ShadowNormalBias = 1.2f,
            ShadowBlur = 1.2f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 140f,
            DirectionalShadowBlendSplits = true,
            LightAngularDistance = 0.6f,
        };
        AddChild(_sun);
        _moon = new DirectionalLight3D
        {
            Name = "Moon",
            ShadowEnabled = false,
            LightColor = new Color(0.55f, 0.65f, 0.95f),
            LightEnergy = 0.0f,
            SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
        };
        AddChild(_moon);
        UpdateSky(0);
    }

    public void ApplySettings(GameSettings s)
    {
        _renderDistanceBlocks = s.RenderDistance * Voxel.VoxelConstants.ChunkSize;
        _env.FogDepthBegin = _renderDistanceBlocks * 0.45f;
        _env.FogDepthEnd = _renderDistanceBlocks * 0.98f;
        _env.SsaoEnabled = s.Ssao;
        _env.GlowEnabled = s.Glow;
        _env.VolumetricFogEnabled = s.VolumetricFog;
        if (s.VolumetricFog)
        {
            _env.VolumetricFogDensity = 0.004f;
            _env.VolumetricFogLength = 96f;
            _env.VolumetricFogAnisotropy = 0.6f;
            _env.VolumetricFogDetailSpread = 2f;
        }
        switch (s.Shadows)
        {
            case ShadowQuality.Off:
                _sun.ShadowEnabled = false;
                break;
            case ShadowQuality.Low:
                _sun.ShadowEnabled = true;
                _sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
                _sun.DirectionalShadowMaxDistance = 70f;
                RenderingServer.DirectionalShadowAtlasSetSize(2048, true);
                RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.Hard);
                break;
            case ShadowQuality.Medium:
                _sun.ShadowEnabled = true;
                _sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
                _sun.DirectionalShadowMaxDistance = 130f;
                RenderingServer.DirectionalShadowAtlasSetSize(4096, true);
                RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.SoftLow);
                break;
            case ShadowQuality.High:
                _sun.ShadowEnabled = true;
                _sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
                _sun.DirectionalShadowMaxDistance = 220f;
                RenderingServer.DirectionalShadowAtlasSetSize(8192, true);
                RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.SoftMedium);
                break;
        }
    }

    public override void _Process(double delta)
    {
        if (!TimeFrozen && DayLengthSeconds > 0)
        {
            TimeOfDay += (float)(delta / DayLengthSeconds);
            if (TimeOfDay >= 1f)
            {
                TimeOfDay -= 1f;
                DayNumber++;
            }
        }
        UpdateSky(delta);
    }

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private void UpdateSky(double delta)
    {
        float t = TimeOfDay;
        // Sun travels east->west on a tilted arc.
        float angle = (t - 0.25f) * Mathf.Tau; // 0 at sunrise, PI/2 at noon
        var sunDir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0.28f).Normalized();
        var moonDir = -sunDir;
        float sunHeight = sunDir.Y;

        float day = SmoothStep(-0.08f, 0.22f, sunHeight);
        float night = 1f - SmoothStep(-0.22f, 0.02f, sunHeight);
        float sunset = SmoothStep(0.35f, 0.0f, MathF.Abs(sunHeight)) * SmoothStep(-0.25f, -0.02f, sunHeight + 0.15f);

        // Lights point *from* the body toward the scene.
        OrientLight(_sun, sunDir);
        OrientLight(_moon, moonDir);
        var sunColor = new Color(1f, 0.95f, 0.86f).Lerp(new Color(1f, 0.58f, 0.32f), sunset);
        _sun.LightColor = sunColor;
        _sun.LightEnergy = 1.25f * SmoothStep(-0.03f, 0.18f, sunHeight);
        _sun.Visible = sunHeight > -0.05f;
        _moon.LightEnergy = 0.1f * SmoothStep(0.0f, 0.25f, moonDir.Y) * night;
        _moon.Visible = moonDir.Y > -0.05f && night > 0.01f;

        SampleSky(t, out var zenith, out var horizon);
        _skyMat.SetShaderParameter("zenith_color", zenith);
        _skyMat.SetShaderParameter("horizon_color", horizon);
        _skyMat.SetShaderParameter("ground_color", horizon.Darkened(0.45f));
        _skyMat.SetShaderParameter("sun_dir", sunDir);
        _skyMat.SetShaderParameter("moon_dir", moonDir);
        _skyMat.SetShaderParameter("sunset_amount", sunset);
        _skyMat.SetShaderParameter("night_amount", night);
        _skyMat.SetShaderParameter("moon_phase", (DayNumber % 8) / 8f);
        _skyMat.SetShaderParameter("star_rotation", t * Mathf.Tau);
        _cloudOffset += new Vector2(0.004f, 0.0015f) * (float)delta;
        _skyMat.SetShaderParameter("cloud_offset", _cloudOffset);
        _skyMat.SetShaderParameter("cloud_color", new Color(1f, 1f, 1f).Lerp(new Color(0.12f, 0.14f, 0.2f), night));

        // Ambient (sky fill) light and fog follow the sky.
        var ambientDay = new Color(0.62f, 0.7f, 0.82f);
        var ambientNight = new Color(0.22f, 0.27f, 0.42f);
        _env.AmbientLightColor = ambientNight.Lerp(ambientDay, day).Lerp(new Color(0.85f, 0.6f, 0.5f), sunset * 0.35f);
        _env.AmbientLightEnergy = 0.55f + 0.25f * day;
        _env.FogLightColor = horizon.Lerp(zenith, 0.15f);
        _env.FogLightEnergy = 1.0f;
        _env.FogDensity = 1.0f;
    }

    private static void OrientLight(DirectionalLight3D light, Vector3 towardBody)
    {
        // A DirectionalLight3D shines along its local -Z axis.
        var forward = -towardBody;
        var up = MathF.Abs(forward.Y) > 0.99f ? Vector3.Forward : Vector3.Up;
        light.Basis = Basis.LookingAt(forward, up);
    }

    private static void SampleSky(float t, out Color zenith, out Color horizon)
    {
        for (int i = 1; i < SkyKeys.Length; i++)
        {
            if (t <= SkyKeys[i].T)
            {
                var a = SkyKeys[i - 1];
                var b = SkyKeys[i];
                float k = (t - a.T) / (b.T - a.T);
                zenith = a.Zenith.Lerp(b.Zenith, k);
                horizon = a.Horizon.Lerp(b.Horizon, k);
                return;
            }
        }
        zenith = SkyKeys[0].Zenith;
        horizon = SkyKeys[0].Horizon;
    }

    public string DescribeTime()
    {
        float hours = TimeOfDay * 24f;
        int h = (int)hours;
        int m = (int)((hours - h) * 60f);
        return $"Day {DayNumber + 1}, {h:00}:{m:00}";
    }
}
