using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.World;

namespace PrimalFrontier.Voxel.Storage;

/// <summary>
/// Persists player-modified columns in region files of 32x32 columns ("r.{rx}.{rz}.pfr").
/// Only columns that were edited are stored; everything else regenerates from the seed.
/// Thread-safe: worker threads load columns while the main thread saves; files are written
/// atomically (temporary file + rename) so a crash never leaves a half-written region.
///
/// Region file: u32 magic 'PFRG', u16 version, u32 count, count x (u16 local index, u32 length, bytes).
/// </summary>
public sealed class RegionStore
{
    public const int RegionShift = 5; // 32x32 columns per region
    public const uint Magic = 0x47524650; // "PFRG"
    public const ushort Version = 1;

    private sealed class Region
    {
        public readonly Dictionary<int, byte[]> Blobs = new();
        public bool Dirty;
    }

    private readonly string _directory;
    private readonly BlockRegistry _registry;
    private readonly Dictionary<long, Region> _regions = new();
    private readonly object _lock = new();
    private readonly object _flushLock = new();

    public int SavedColumns { get; private set; }
    public int RegionsWritten { get; private set; }
    public List<string> Warnings { get; } = new();

    public RegionStore(string directory, BlockRegistry registry)
    {
        _directory = directory;
        _registry = registry;
        Directory.CreateDirectory(directory);
    }

    public string Folder => _directory;

    private static long Key(int rx, int rz) => ((long)rx << 32) | (uint)rz;

    private string PathOf(int rx, int rz) => Path.Combine(_directory, $"r.{rx}.{rz}.pfr");

    private Region GetRegion(int rx, int rz)
    {
        long key = Key(rx, rz);
        if (_regions.TryGetValue(key, out var region)) return region;
        region = new Region();
        string path = PathOf(rx, rz);
        if (File.Exists(path))
        {
            try
            {
                using var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8);
                if (r.ReadUInt32() != Magic) throw new InvalidDataException("bad magic");
                ushort version = r.ReadUInt16();
                if (version > Version) throw new InvalidDataException($"region version {version} unsupported");
                uint count = r.ReadUInt32();
                for (uint i = 0; i < count; i++)
                {
                    int index = r.ReadUInt16();
                    int length = r.ReadInt32();
                    region.Blobs[index] = r.ReadBytes(length);
                }
            }
            catch (Exception e)
            {
                Warnings.Add($"Region {path} unreadable ({e.Message}); its columns will regenerate");
                region.Blobs.Clear();
            }
        }
        _regions[key] = region;
        return region;
    }

    private static int LocalIndex(int cx, int cz) => (cx & 31) | ((cz & 31) << 5);

    /// <summary>Returns the saved column, or null if it was never modified (generate it instead).</summary>
    public ChunkColumn TryLoadColumn(int cx, int cz)
    {
        byte[] blob;
        lock (_lock)
        {
            var region = GetRegion(cx >> RegionShift, cz >> RegionShift);
            if (!region.Blobs.TryGetValue(LocalIndex(cx, cz), out blob)) return null;
        }
        try
        {
            var unknown = new List<string>();
            var col = ColumnSerializer.Deserialize(blob, _registry, unknown);
            if (unknown.Count > 0)
                lock (_lock) Warnings.Add($"Column {cx},{cz}: unknown blocks {string.Join(", ", unknown)} replaced by air");
            return col;
        }
        catch (Exception e)
        {
            lock (_lock) Warnings.Add($"Column {cx},{cz} corrupt ({e.Message}); regenerating");
            return null;
        }
    }

    /// <summary>Encodes the column now (call on the thread that owns it) and marks its region for writing.</summary>
    public void SaveColumn(ChunkColumn col)
    {
        byte[] blob = ColumnSerializer.Serialize(col, _registry);
        lock (_lock)
        {
            var region = GetRegion(col.CX >> RegionShift, col.CZ >> RegionShift);
            region.Blobs[LocalIndex(col.CX, col.CZ)] = blob;
            region.Dirty = true;
            SavedColumns++;
        }
    }

    public bool HasPendingWrites
    {
        get
        {
            lock (_lock)
            {
                foreach (var r in _regions.Values) if (r.Dirty) return true;
                return false;
            }
        }
    }

    /// <summary>Writes every dirty region to disk. Safe to call from any thread.</summary>
    public void Flush()
    {
        lock (_flushLock)
        {
            var snapshot = new List<(int rx, int rz, KeyValuePair<int, byte[]>[] blobs)>();
            lock (_lock)
            {
                foreach (var (key, region) in _regions)
                {
                    if (!region.Dirty) continue;
                    region.Dirty = false;
                    var blobs = new KeyValuePair<int, byte[]>[region.Blobs.Count];
                    int i = 0;
                    foreach (var kv in region.Blobs) blobs[i++] = kv;
                    snapshot.Add(((int)(key >> 32), (int)(key & 0xFFFFFFFFL), blobs));
                }
            }
            if (snapshot.Count > 0) Directory.CreateDirectory(_directory);
            foreach (var (rx, rz, blobs) in snapshot)
            {
                string path = PathOf(rx, rz);
                string tmp = path + ".tmp";
                using (var w = new BinaryWriter(File.Create(tmp), Encoding.UTF8))
                {
                    w.Write(Magic);
                    w.Write(Version);
                    w.Write((uint)blobs.Length);
                    foreach (var (index, blob) in blobs)
                    {
                        w.Write((ushort)index);
                        w.Write(blob.Length);
                        w.Write(blob);
                    }
                }
                File.Move(tmp, path, overwrite: true);
                lock (_lock) RegionsWritten++;
            }
        }
    }
}
