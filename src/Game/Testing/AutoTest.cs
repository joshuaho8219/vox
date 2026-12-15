using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Godot;
using PrimalFrontier.Game.Core;
using PrimalFrontier.Game.Player;
using PrimalFrontier.Game.World;
using PrimalFrontier.Voxel.Generation;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Game.Testing;

/// <summary>
/// Automated in-engine acceptance test (run with "-- --autotest"). Creates a seeded world, waits for
/// spawn, drives the player through the landscape with scripted input, takes screenshots, records
/// performance, checks the player never falls through terrain, verifies deterministic regeneration
/// and quits with exit code 0 (pass) or 1 (fail). A JSON report is written to --out.
/// </summary>
public partial class AutoTest : Node
{
    private readonly Dictionary<string, string> _args;
    private WorldSession _session;
    private readonly ScriptedInput _input = new();
    private readonly List<string> _failures = new();
    private readonly List<string> _screenshots = new();
    private readonly List<double> _frameTimes = new();
    private string _outDir;
    private double _duration;
    private double _t;
    private double _sinceSpawn = -1;
    private bool _finished;
    private System.Numerics.Vector3 _spawnPos;
    private float _maxDistance;
    private int _jumps;
    private int _frozenFrames;
    private int _shotIndex;
    private double _nextShot;
    private double _stuckTimer;
    private float _belowSurfaceWorst;
    private int _peakColumns;
    private string _determinism = "not run";

    public AutoTest(Dictionary<string, string> args)
    {
        _args = args;
        Name = "AutoTest";
        _duration = args.TryGetValue("duration", out var d) && double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out var dv) ? dv : 60.0;
        _outDir = args.TryGetValue("out", out var o) && o.Length > 0 ? o : ProjectSettings.GlobalizePath("user://autotest");
        System.IO.Directory.CreateDirectory(_outDir);
    }

    public void Attach(WorldSession session)
    {
        _session = session;
        session.IsAutomated = true;
        session.BecamePlayable += OnPlayable;
    }

    private void OnPlayable()
    {
        _session.Player.InputSource = _input;
        _spawnPos = _session.Player.Feet;
        _sinceSpawn = 0;
        _nextShot = 2.0;
        GD.Print($"[AutoTest] Playable after {_session.LoadSeconds:0.00}s; spawn {_spawnPos}");
        CheckDeterminism();
    }

    private void CheckDeterminism()
    {
        // Regenerate the spawn column with a fresh generator and compare to the streamed data.
        var p = _session.Player.Feet;
        int cx = (int)MathF.Floor(p.X) >> ChunkShift, cz = (int)MathF.Floor(p.Z) >> ChunkShift;
        if (!_session.WorldData.TryGetColumn(cx, cz, out var live))
        {
            _determinism = "spawn column missing";
            _failures.Add(_determinism);
            return;
        }
        var fresh = new WorldGenerator(_session.Info.Seed, GameContent.Blocks).GenerateColumn(cx, cz);
        for (int cy = 0; cy < ChunksPerColumn; cy++)
        for (int y = 0; y < ChunkSize; y++)
        for (int z = 0; z < ChunkSize; z++)
        for (int x = 0; x < ChunkSize; x++)
        {
            if (live.Chunks[cy].Get(x, y, z) != fresh.Chunks[cy].Get(x, y, z))
            {
                _determinism = $"mismatch at chunk {cx},{cy},{cz} local {x},{y},{z}";
                _failures.Add("Determinism: " + _determinism);
                return;
            }
        }
        _determinism = "identical";
    }

    public override void _Process(double delta)
    {
        if (_session == null || _finished) return;
        _t += delta;
        if (_sinceSpawn < 0)
        {
            if (_t > 120) Fail("World did not become playable within 120 s");
            return;
        }
        _sinceSpawn += delta;
        if (_sinceSpawn > 1.0) _frameTimes.Add(delta);
        _peakColumns = Math.Max(_peakColumns, _session.Streamer.LoadedColumns);

        var player = _session.Player;
        var feet = player.Feet;
        if (player.Frozen) _frozenFrames++;

        // Falling-through check: compare against the generated surface height (Phase 1 has no caves).
        int bx = (int)MathF.Floor(feet.X), bz = (int)MathF.Floor(feet.Z);
        if (_session.WorldData.TryGetColumn(bx >> ChunkShift, bz >> ChunkShift, out var col))
        {
            int surface = col.HeightMap[(bx & ChunkMask) | ((bz & ChunkMask) << ChunkShift)];
            float below = surface + 1 - feet.Y;
            if (!player.InWater && below > _belowSurfaceWorst) _belowSurfaceWorst = below;
            if (below > 1.5f && !player.InWater) Fail($"Player fell below terrain at {feet} (surface {surface})");
        }
        if (feet.Y < 0) Fail("Player fell out of the world");

        _maxDistance = Math.Max(_maxDistance, System.Numerics.Vector3.Distance(new(feet.X, 0, feet.Z), new(_spawnPos.X, 0, _spawnPos.Z)));
        Drive(delta);

        if (_sinceSpawn >= _nextShot) TakeShots();
        if (_sinceSpawn >= _duration) Finish();
    }

    private void Drive(double delta)
    {
        var player = _session.Player;
        double s = _sinceSpawn;
        // Settle for a moment, then sprint across the landscape, turning periodically.
        if (s < 1.5)
        {
            _input.Move = Vector2.Zero;
            return;
        }
        _input.Move = new Vector2(0, 1);
        _input.Sprint = true;
        // Gentle continuous turning plus a larger turn every 12 s so the route covers new ground.
        float turn = (float)(delta * 6.0);
        if ((int)(s / 12.0) % 2 == 1) turn = -turn;
        _input.Look = new Vector2(turn, 0);

        float hSpeed = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
        if (hSpeed < 1.0f && !player.Frozen) _stuckTimer += delta;
        else _stuckTimer = 0;
        bool wantJump = _stuckTimer > 0.15 || player.InWater;
        if (wantJump && player.OnGround && !_input.JumpHeld) _jumps++;
        _input.JumpHeld = wantJump;
        _input.JumpPressed = wantJump;
        if (_stuckTimer > 1.5)
        {
            // Truly blocked (cliff): turn around.
            _input.Look = new Vector2(120, 0);
            _stuckTimer = 0;
        }
        // Look slightly down for nicer screenshots of the terrain.
        player.Pitch = Mathf.Lerp(player.Pitch, -8f, 0.05f);
    }

    private void TakeShots()
    {
        var env = _session.Environment;
        var player = _session.Player;
        string label;
        switch (_shotIndex)
        {
            case 0: label = "spawn_first_person"; break;
            case 1:
                player.CyclePerspective(); // third person back
                label = "third_person";
                break;
            case 2:
                player.CyclePerspective();
                player.CyclePerspective(); // back to first person
                label = "exploring";
                break;
            case 3:
                env.TimeOfDay = 0.735f;
                label = "sunset";
                break;
            case 4:
                env.TimeOfDay = 0.02f;
                label = "night";
                break;
            default:
                env.TimeOfDay = 0.42f;
                label = $"explore_{_shotIndex}";
                break;
        }
        _shotIndex++;
        _nextShot = _sinceSpawn + Math.Max(4.0, _duration / 8.0);
        // Capture after the frame renders with the new state.
        CallDeferred(nameof(Capture), label);
    }

    private async void Capture(string label)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        string path = System.IO.Path.Combine(_outDir, $"{_shotIndex:00}_{label}.png");
        using (var img = _session.GetViewport().GetTexture().GetImage()) img.SavePng(path);
        _screenshots.Add(path);
        GD.Print($"[AutoTest] Screenshot {path}");
    }

    private void Fail(string reason)
    {
        if (_failures.Contains(reason)) return;
        _failures.Add(reason);
        GD.PushError($"[AutoTest] FAIL: {reason}");
        Finish();
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        if (_maxDistance < 30f && _failures.Count == 0 && _sinceSpawn > 20)
            _failures.Add($"Player only travelled {_maxDistance:0.0} m from spawn");

        _frameTimes.Sort();
        double avg = 0;
        foreach (var f in _frameTimes) avg += f;
        avg = _frameTimes.Count > 0 ? avg / _frameTimes.Count : 0;
        double p99 = _frameTimes.Count > 0 ? _frameTimes[(int)(_frameTimes.Count * 0.99)] : 0;
        double worst = _frameTimes.Count > 0 ? _frameTimes[^1] : 0;
        var streamer = _session.Streamer;

        var report = new Dictionary<string, object>
        {
            ["passed"] = _failures.Count == 0,
            ["failures"] = _failures,
            ["seed_text"] = _session.Info.SeedText,
            ["seed"] = _session.Info.Seed,
            ["load_seconds"] = Math.Round(_session.LoadSeconds, 2),
            ["test_seconds"] = Math.Round(_sinceSpawn, 1),
            ["spawn"] = $"{_spawnPos.X:0.0},{_spawnPos.Y:0.0},{_spawnPos.Z:0.0}",
            ["final_position"] = $"{_session.Player.Feet.X:0.0},{_session.Player.Feet.Y:0.0},{_session.Player.Feet.Z:0.0}",
            ["max_distance_from_spawn_m"] = Math.Round(_maxDistance, 1),
            ["distance_travelled_m"] = Math.Round(_session.Player.DistanceTravelled, 1),
            ["jumps"] = _jumps,
            ["frozen_frames_waiting_for_terrain"] = _frozenFrames,
            ["worst_depth_below_surface_m"] = Math.Round(_belowSurfaceWorst, 2),
            ["determinism"] = _determinism,
            ["frames"] = _frameTimes.Count,
            ["avg_fps"] = avg > 0 ? Math.Round(1.0 / avg, 1) : 0,
            ["avg_frame_ms"] = Math.Round(avg * 1000, 2),
            ["p99_frame_ms"] = Math.Round(p99 * 1000, 2),
            ["worst_frame_ms"] = Math.Round(worst * 1000, 2),
            ["render_distance"] = streamer.RenderDistance,
            ["worker_threads"] = streamer.WorkerThreads,
            ["columns_generated"] = streamer.ColumnsGenerated,
            ["chunks_meshed"] = streamer.ChunksMeshed,
            ["peak_loaded_columns"] = _peakColumns,
            ["avg_column_gen_ms"] = Math.Round(streamer.AvgGenMs, 2),
            ["avg_chunk_mesh_ms"] = Math.Round(streamer.AvgMeshMs, 2),
            ["voxel_data_mb"] = Math.Round(_session.WorldData.EstimateMemoryBytes() / 1048576.0, 1),
            ["managed_heap_mb"] = Math.Round(GC.GetTotalMemory(false) / 1048576.0, 1),
            ["process_rss_mb"] = Math.Round(System.Environment.WorkingSet / 1048576.0, 1),
            ["gc_gen2_collections"] = GC.CollectionCount(2),
            ["video_adapter"] = RenderingServer.GetVideoAdapterName(),
            ["rendering_method"] = (string)ProjectSettings.GetSetting("rendering/renderer/rendering_method"),
            ["screenshots"] = _screenshots,
        };
        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        System.IO.File.WriteAllText(System.IO.Path.Combine(_outDir, "report.json"), json);
        GD.Print("[AutoTest] Report:\n" + json);
        GD.Print(_failures.Count == 0 ? "[AutoTest] PASSED" : "[AutoTest] FAILED");
        int code = _failures.Count == 0 ? 0 : 1;
        GetTree().CreateTimer(0.5).Timeout += () => GetNode<GameRoot>("/root/GameRoot").Quit(code);
    }
}
