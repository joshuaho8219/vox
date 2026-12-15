using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Godot;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Generation;
using PrimalFrontier.Voxel.Meshing;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Game.World;

/// <summary>
/// Streams the world around the player: schedules asynchronous column generation and chunk meshing
/// in priority order (nearest first, biased toward the direction of travel), uploads finished meshes
/// within a per-frame time budget and unloads columns that fall out of range.
/// Main-thread only, except for the job bodies which run on <see cref="WorkerPool"/>.
/// </summary>
public sealed class ChunkStreamer : IDisposable
{
    private sealed class ColumnState
    {
        public ChunkColumn Data;
        public readonly int[] MeshedVersion = new int[ChunksPerColumn];
        public readonly bool[] MeshInFlight = new bool[ChunksPerColumn];
        public bool NeedsMesh = true;

        public ColumnState(ChunkColumn data)
        {
            Data = data;
            Array.Fill(MeshedVersion, -1);
        }
    }

    private readonly VoxelWorldData _world;
    private readonly WorldGenerator _generator;
    private readonly BlockRegistry _registry;
    private readonly ChunkRenderer _renderer;
    private readonly WorkerPool _pool;
    private readonly Dictionary<long, ColumnState> _states = new();
    private readonly HashSet<long> _genInFlight = new();
    private readonly ConcurrentQueue<ChunkColumn> _genResults = new();
    private readonly ConcurrentQueue<ChunkMeshResult> _meshResults = new();
    private readonly ThreadLocal<ChunkMesher> _meshers;

    private (int X, int Z)[] _order = Array.Empty<(int, int)>();
    private int _orderRadius = -1;
    private int _playerCX = int.MinValue, _playerCZ = int.MinValue;
    private Vector2 _travelDir;
    private int _meshInFlight;

    public int RenderDistance { get; private set; } = 12;
    public double UploadBudgetMs { get; set; } = 4.0;
    public int MaxGenInFlight { get; set; }
    public int MaxMeshInFlight { get; set; }

    // Statistics for the debug overlay.
    public int LoadedColumns => _states.Count;
    public int GenInFlight => _genInFlight.Count;
    public int MeshInFlight => _meshInFlight;
    public int PendingUploads => _meshResults.Count;
    public long ColumnsGenerated { get; private set; }
    public long ChunksMeshed { get; private set; }
    public double AvgGenMs => _genCount > 0 ? _genTicks / (double)_genCount / Stopwatch.Frequency * 1000.0 : 0;
    public double AvgMeshMs => _meshCount > 0 ? _meshTicks / (double)_meshCount / Stopwatch.Frequency * 1000.0 : 0;
    private long _genTicks, _genCount, _meshTicks, _meshCount;

    public VoxelWorldData World => _world;

    public ChunkStreamer(VoxelWorldData world, WorldGenerator generator, ChunkRenderer renderer, int threads)
    {
        _world = world;
        _generator = generator;
        _registry = generator.Registry;
        _renderer = renderer;
        _pool = new WorkerPool(threads);
        MaxGenInFlight = _pool.ThreadCount * 2;
        MaxMeshInFlight = _pool.ThreadCount * 3;
        _meshers = new ThreadLocal<ChunkMesher>(() => new ChunkMesher(_registry, generator.Seed));
    }

    public int WorkerThreads => _pool.ThreadCount;

    public void SetRenderDistance(int chunks)
    {
        chunks = Math.Clamp(chunks, 2, 32);
        if (chunks == RenderDistance && _orderRadius >= 0) return;
        RenderDistance = chunks;
        _orderRadius = -1;
        _playerCX = int.MinValue; // force reprioritisation and unload pass
    }

    private int GenRadius => RenderDistance + 1;
    private int UnloadRadius => RenderDistance + 3;

    /// <summary>True once the column and all its neighbours are generated (collision-safe).</summary>
    public bool IsAreaReady(int cx, int cz, int radius)
    {
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
            if (!_states.ContainsKey(ColumnKey(cx + dx, cz + dz))) return false;
        return true;
    }

    /// <summary>True when every non-empty chunk in the area has a current mesh.</summary>
    public bool IsAreaMeshed(int cx, int cz, int radius)
    {
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            if (!_states.TryGetValue(ColumnKey(cx + dx, cz + dz), out var st)) return false;
            if (st.NeedsMesh) return false;
            for (int cy = 0; cy < ChunksPerColumn; cy++) if (st.MeshInFlight[cy]) return false;
        }
        return true;
    }

    public void Update(Vector3 playerPos, Vector3 velocity)
    {
        int pcx = Mathf.FloorToInt(playerPos.X) >> ChunkShift;
        int pcz = Mathf.FloorToInt(playerPos.Z) >> ChunkShift;
        var horizontal = new Vector2(velocity.X, velocity.Z);
        if (horizontal.LengthSquared() > 4f) _travelDir = horizontal.Normalized();

        if (_orderRadius != GenRadius) BuildOrder();
        if (pcx != _playerCX || pcz != _playerCZ)
        {
            _playerCX = pcx;
            _playerCZ = pcz;
            Reprioritise();
            UnloadFarColumns();
        }

        DrainGenerated();
        DispatchGeneration();
        DispatchMeshing();
        UploadMeshes();
    }

    private void BuildOrder()
    {
        int r = GenRadius;
        var list = new List<(int, int)>((2 * r + 1) * (2 * r + 1));
        for (int z = -r; z <= r; z++)
        for (int x = -r; x <= r; x++)
            if (x * x + z * z <= (r + 0.5f) * (r + 0.5f)) list.Add((x, z));
        _order = list.ToArray();
        _orderRadius = r;
        Reprioritise();
    }

    private void Reprioritise()
    {
        var dir = _travelDir;
        Array.Sort(_order, (a, b) => Score(a).CompareTo(Score(b)));

        float Score((int X, int Z) o)
        {
            float d2 = o.X * o.X + o.Z * o.Z;
            // Columns ahead of the player load sooner than those behind.
            float ahead = (o.X * dir.X + o.Z * dir.Y);
            return d2 - ahead * MathF.Sqrt(d2) * 0.6f;
        }
    }

    private void DrainGenerated()
    {
        while (_genResults.TryDequeue(out var col))
        {
            long key = col.Key;
            _genInFlight.Remove(key);
            if (Math.Max(Math.Abs(col.CX - _playerCX), Math.Abs(col.CZ - _playerCZ)) > UnloadRadius) continue;
            if (_states.ContainsKey(key)) continue;
            _world.Add(col);
            _states[key] = new ColumnState(col);
            ColumnsGenerated++;
        }
    }

    private void DispatchGeneration()
    {
        if (_genInFlight.Count >= MaxGenInFlight) return;
        foreach (var (ox, oz) in _order)
        {
            int cx = _playerCX + ox, cz = _playerCZ + oz;
            long key = ColumnKey(cx, cz);
            if (_states.ContainsKey(key) || _genInFlight.Contains(key)) continue;
            _genInFlight.Add(key);
            _pool.Enqueue(() =>
            {
                long t0 = Stopwatch.GetTimestamp();
                var col = _generator.GenerateColumn(cx, cz);
                Interlocked.Add(ref _genTicks, Stopwatch.GetTimestamp() - t0);
                Interlocked.Increment(ref _genCount);
                _genResults.Enqueue(col);
            });
            if (_genInFlight.Count >= MaxGenInFlight) return;
        }
    }

    private readonly ChunkColumn[] _hoodScratch = new ChunkColumn[9];

    private void DispatchMeshing()
    {
        if (_meshInFlight >= MaxMeshInFlight) return;
        int r = RenderDistance;
        foreach (var (ox, oz) in _order)
        {
            if (ox * ox + oz * oz > (r + 0.5f) * (r + 0.5f)) continue;
            int cx = _playerCX + ox, cz = _playerCZ + oz;
            if (!_states.TryGetValue(ColumnKey(cx, cz), out var st) || !st.NeedsMesh) continue;
            if (!GatherNeighborhood(cx, cz, _hoodScratch)) continue;

            bool allDispatched = true;
            var data = st.Data;
            for (int cy = 0; cy <= Math.Min(data.TopChunk + 1, ChunksPerColumn - 1); cy++)
            {
                var chunk = data.Chunks[cy];
                if (st.MeshInFlight[cy] || st.MeshedVersion[cy] == chunk.Version) continue;
                if (!ChunkMesher.MightHaveFaces(_hoodScratch, cy, _registry))
                {
                    st.MeshedVersion[cy] = chunk.Version;
                    continue;
                }
                if (_meshInFlight >= MaxMeshInFlight)
                {
                    allDispatched = false;
                    break;
                }
                var hood = (ChunkColumn[])_hoodScratch.Clone();
                int version = chunk.Version;
                int ccy = cy;
                st.MeshInFlight[cy] = true;
                _meshInFlight++;
                _pool.Enqueue(() => MeshJob(hood, ccy, version));
            }
            if (allDispatched) st.NeedsMesh = false;
            if (_meshInFlight >= MaxMeshInFlight) return;
        }
    }

    private bool GatherNeighborhood(int cx, int cz, ChunkColumn[] hood)
    {
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (!_states.TryGetValue(ColumnKey(cx + dx, cz + dz), out var n)) return false;
            hood[(dx + 1) + (dz + 1) * 3] = n.Data;
        }
        return true;
    }

    private void MeshJob(ChunkColumn[] hood, int cy, int version)
    {
        long t0 = Stopwatch.GetTimestamp();
        var mesher = _meshers.Value;
        var center = hood[4];
        mesher.LoadNeighborhood(hood, cy);
        mesher.Build(center.CX * ChunkSize, cy * ChunkSize, center.CZ * ChunkSize);
        var result = new ChunkMeshResult { CX = center.CX, CY = cy, CZ = center.CZ, Version = version };
        for (int s = 0; s < ChunkMesher.SurfaceCount; s++)
            result.Surfaces[s] = SurfaceArrays.From(mesher.GetSurface((MeshSurface)s));
        Interlocked.Add(ref _meshTicks, Stopwatch.GetTimestamp() - t0);
        Interlocked.Increment(ref _meshCount);
        _meshResults.Enqueue(result);
    }

    private void UploadMeshes()
    {
        long start = Stopwatch.GetTimestamp();
        long budget = (long)(UploadBudgetMs / 1000.0 * Stopwatch.Frequency);
        int uploaded = 0;
        while (_meshResults.TryDequeue(out var result))
        {
            _meshInFlight--;
            if (!_states.TryGetValue(ColumnKey(result.CX, result.CZ), out var st)) continue; // unloaded meanwhile
            st.MeshInFlight[result.CY] = false;
            var chunk = st.Data.Chunks[result.CY];
            if (chunk.Version != result.Version)
            {
                st.NeedsMesh = true; // edited while meshing: rebuild
                continue;
            }
            _renderer.Apply(result);
            st.MeshedVersion[result.CY] = result.Version;
            ChunksMeshed++;
            uploaded++;
            if (Stopwatch.GetTimestamp() - start > budget && uploaded > 0) break;
        }
    }

    private void UnloadFarColumns()
    {
        var remove = new List<long>();
        foreach (var (key, st) in _states)
        {
            int dx = Math.Abs(st.Data.CX - _playerCX), dz = Math.Abs(st.Data.CZ - _playerCZ);
            if (Math.Max(dx, dz) > UnloadRadius) remove.Add(key);
        }
        foreach (long key in remove)
        {
            var st = _states[key];
            _states.Remove(key);
            _world.Remove(st.Data.CX, st.Data.CZ);
            _renderer.RemoveColumn(st.Data.CX, st.Data.CZ);
        }
        // Columns that were meshed but are now outside the render radius keep their mesh until unloaded;
        // fog hides them. Columns re-entering the radius are re-meshed only if they lost their mesh.
    }

    /// <summary>Marks the chunk containing a world position (and any neighbours touching it) for re-meshing.</summary>
    public void MarkDirty(int wx, int wy, int wz)
    {
        int cx = wx >> ChunkShift, cz = wz >> ChunkShift;
        int lx = wx & ChunkMask, lz = wz & ChunkMask, ly = wy & ChunkMask;
        void Mark(int x, int z, int cy, bool forceNeighbour)
        {
            if (!_states.TryGetValue(ColumnKey(x, z), out var st)) return;
            if (forceNeighbour && cy >= 0 && cy < ChunksPerColumn) st.MeshedVersion[cy] = -1;
            st.NeedsMesh = true;
        }
        int ccy = wy >> ChunkShift;
        Mark(cx, cz, ccy, false);
        if (lx == 0) Mark(cx - 1, cz, ccy, true);
        if (lx == ChunkMask) Mark(cx + 1, cz, ccy, true);
        if (lz == 0) Mark(cx, cz - 1, ccy, true);
        if (lz == ChunkMask) Mark(cx, cz + 1, ccy, true);
        if (ly == 0) Mark(cx, cz, ccy - 1, true);
        if (ly == ChunkMask) Mark(cx, cz, ccy + 1, true);
    }

    public void Dispose()
    {
        _pool.Dispose();
        _meshers.Dispose();
    }
}
