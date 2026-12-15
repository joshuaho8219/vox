using System;
using System.Text;
using Godot;

namespace PrimalFrontier.Game.UI;

/// <summary>F3 overlay: performance, position, streaming and memory statistics.</summary>
public partial class DebugOverlay : PanelContainer
{
    private Label _left;
    private double _timer;
    private readonly double[] _frameTimes = new double[120];
    private int _frameIndex;

    /// <summary>Supplies the session-specific lines (position, chunks...).</summary>
    public Func<string> SessionInfo { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Position = new Vector2(10, 10);
        AddThemeStyleboxOverride("panel", UiTheme.Panel(8, new Color(0, 0, 0, 0.55f), 10));
        _left = new Label();
        _left.AddThemeFontSizeOverride("font_size", 14);
        _left.AddThemeConstantOverride("line_spacing", 1);
        AddChild(_left);
    }

    public override void _Process(double delta)
    {
        _frameTimes[_frameIndex] = delta;
        _frameIndex = (_frameIndex + 1) % _frameTimes.Length;
        _timer -= delta;
        if (_timer > 0 || !Visible) return;
        _timer = 0.25;

        double worst = 0, sum = 0;
        foreach (double ft in _frameTimes)
        {
            worst = Math.Max(worst, ft);
            sum += ft;
        }
        double avg = sum / _frameTimes.Length;

        var sb = new StringBuilder();
        sb.AppendLine($"Primal Frontier {ProjectSettings.GetSetting("application/config/version")}  ·  {RenderingServer.GetVideoAdapterName()}");
        sb.AppendLine($"FPS {Engine.GetFramesPerSecond():0}   frame {avg * 1000:0.0} ms avg / {worst * 1000:0.0} ms worst (2 s)");
        sb.AppendLine($"Draw calls {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0}   primitives {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1000:0}k   objects {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame):0}");
        if (SessionInfo != null) sb.Append(SessionInfo());
        long managed = GC.GetTotalMemory(false);
        double staticMem = Performance.GetMonitor(Performance.Monitor.MemoryStatic);
        double video = Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed);
        sb.AppendLine($"Memory: managed {managed / 1048576.0:0} MB  engine {staticMem / 1048576.0:0} MB  video {video / 1048576.0:0} MB  GC gen0/1/2 {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}");
        sb.Append($"Process RSS {System.Environment.WorkingSet / 1048576.0:0} MB   nodes {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount):0}");
        _left.Text = sb.ToString();
    }
}
