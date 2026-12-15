using System;
using System.Collections.Generic;
using Godot;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Game.Rendering;

/// <summary>
/// Real-time lights for light-emitting blocks (torches) until voxel light propagation arrives
/// (Phase 7): chunks around the player are scanned for emitters (re-scanned only when a chunk's
/// version changes, a few per frame) and the nearest ones get a pooled, flickering OmniLight3D.
/// </summary>
public partial class LightEmitters : Node3D
{
    public const int MaxLights = 16;
    private const int ScanRadius = 1;         // chunks around the player's chunk
    private const int ScansPerFrame = 3;

    private sealed class ChunkEmitters
    {
        public ChunkData Chunk;
        public int Version;
        public readonly List<(Vector3I Pos, byte Level)> Emitters = new();
    }

    private readonly Dictionary<(int, int, int), ChunkEmitters> _cache = new();
    private readonly List<OmniLight3D> _lights = new();
    private readonly List<(float D, Vector3I Pos, byte Level)> _candidates = new();
    private VoxelWorldData _world;
    private BlockRegistry _blocks;
    private Func<Vector3> _playerPosition;
    private float _time;
    private byte[] _emission;

    public int KnownEmitters { get; private set; }
    public int ActiveLights { get; private set; }

    public void Init(VoxelWorldData world, BlockRegistry blocks, Func<Vector3> playerPosition)
    {
        _world = world;
        _blocks = blocks;
        _playerPosition = playerPosition;
        _emission = new byte[blocks.Count];
        for (int i = 0; i < blocks.Count; i++) _emission[i] = blocks[(ushort)i].LightEmission;
    }

    public override void _Process(double delta)
    {
        if (_world == null) return;
        _time += (float)delta;
        var p = _playerPosition();
        int pcx = Mathf.FloorToInt(p.X) >> ChunkShift, pcy = Mathf.FloorToInt(p.Y) >> ChunkShift, pcz = Mathf.FloorToInt(p.Z) >> ChunkShift;
        int scans = 0;
        _candidates.Clear();
        int known = 0;
        for (int cy = pcy - ScanRadius; cy <= pcy + ScanRadius; cy++)
        {
            if (cy < 0 || cy >= ChunksPerColumn) continue;
            for (int cz = pcz - ScanRadius; cz <= pcz + ScanRadius; cz++)
            for (int cx = pcx - ScanRadius; cx <= pcx + ScanRadius; cx++)
            {
                if (!_world.TryGetColumn(cx, cz, out var col)) continue;
                var chunk = col.Chunks[cy];
                if (chunk == null) continue;
                var key = (cx, cy, cz);
                _cache.TryGetValue(key, out var entry);
                bool stale = entry == null || entry.Chunk != chunk || entry.Version != chunk.Version;
                if (stale && scans < ScansPerFrame)
                {
                    entry ??= new ChunkEmitters();
                    Scan(chunk, entry);
                    _cache[key] = entry;
                    scans++;
                }
                else if (entry == null || entry.Chunk != chunk) continue; // scanned on a later frame
                foreach (var (pos, level) in entry.Emitters)
                {
                    known++;
                    float d = p.DistanceTo(new Vector3(pos.X + 0.5f, pos.Y + 0.5f, pos.Z + 0.5f));
                    if (d < 48f) _candidates.Add((d, pos, level));
                }
            }
        }
        KnownEmitters = known;
        if (_cache.Count > 256) PruneCache(pcx, pcy, pcz);
        _candidates.Sort((a, b) => a.D.CompareTo(b.D));
        int n = Math.Min(MaxLights, _candidates.Count);
        while (_lights.Count < n)
        {
            var l = new OmniLight3D { LightColor = new Color(1f, 0.72f, 0.42f), ShadowEnabled = false, Name = "EmitterLight" };
            AddChild(l);
            _lights.Add(l);
        }
        for (int i = 0; i < _lights.Count; i++)
        {
            var l = _lights[i];
            if (i >= n)
            {
                l.Visible = false;
                continue;
            }
            var (_, pos, level) = _candidates[i];
            float seed = (pos.X * 0.37f + pos.Z * 0.91f + pos.Y * 0.13f) % 6.28f;
            float flicker = 0.9f + 0.07f * MathF.Sin(_time * 11f + seed) + 0.03f * MathF.Sin(_time * 23f + seed * 2f);
            l.Visible = true;
            l.Position = new Vector3(pos.X + 0.5f, pos.Y + 0.75f, pos.Z + 0.5f);
            l.OmniRange = level * 0.6f;
            l.OmniAttenuation = 1.3f;
            l.LightEnergy = 1.1f * flicker;
        }
        ActiveLights = n;
    }

    private void Scan(ChunkData chunk, ChunkEmitters entry)
    {
        entry.Chunk = chunk;
        entry.Version = chunk.Version;
        entry.Emitters.Clear();
        int ox = chunk.CX * ChunkSize, oy = chunk.CY * ChunkSize, oz = chunk.CZ * ChunkSize;
        if (chunk.IsUniform)
        {
            // A chunk full of one emitting block is not a thing; skip uniform chunks.
            return;
        }
        var blocks = chunk.RawBlocks;
        for (int i = 0; i < blocks.Length; i++)
        {
            byte level = _emission[blocks[i]];
            if (level == 0) continue;
            int x = i & ChunkMask, z = (i >> ChunkShift) & ChunkMask, y = i >> (ChunkShift * 2);
            entry.Emitters.Add((new Vector3I(ox + x, oy + y, oz + z), level));
        }
    }

    private void PruneCache(int pcx, int pcy, int pcz)
    {
        var remove = new List<(int, int, int)>();
        foreach (var key in _cache.Keys)
            if (Math.Abs(key.Item1 - pcx) > 4 || Math.Abs(key.Item2 - pcy) > 4 || Math.Abs(key.Item3 - pcz) > 4) remove.Add(key);
        foreach (var k in remove) _cache.Remove(k);
    }
}
