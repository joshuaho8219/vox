using System;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Noise;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Voxel.Generation;

/// <summary>
/// Deterministic, thread-safe column generator. The same seed always produces identical columns,
/// regardless of generation order or thread count, because every decision is a pure function of
/// (seed, world position). Features that cross column borders (trees) are evaluated from their
/// origin so every column that overlaps them builds the same blocks.
/// </summary>
public sealed class WorldGenerator
{
    public const int TreeMargin = 4;      // max horizontal tree radius
    public const int TreeMaxHeight = 20;  // max tree height above ground
    private const int TreeCell = 5;

    public long Seed { get; }
    public BlockRegistry Registry { get; }
    public TerrainShaper Shaper { get; }

    private readonly ushort _air, _bedrock, _stone, _dirt, _grass, _sand, _sandstone, _gravel, _clay, _snow, _water;
    private readonly ushort _oakLog, _oakLeaves, _birchLog, _birchLeaves, _pineLog, _pineLeaves;
    private readonly ushort _tallGrass, _fern, _flowerA, _flowerB, _dryShrub, _coalOre, _copperOre;

    public WorldGenerator(long seed, BlockRegistry registry)
    {
        Seed = seed;
        Registry = registry;
        Shaper = new TerrainShaper(seed);
        _air = 0;
        _bedrock = registry.IdOf("bedrock");
        _stone = registry.IdOf("stone");
        _dirt = registry.IdOf("dirt");
        _grass = registry.IdOf("grass");
        _sand = registry.IdOf("sand");
        _sandstone = registry.IdOf("sandstone");
        _gravel = registry.IdOf("gravel");
        _clay = registry.IdOf("clay");
        _snow = registry.IdOf("snow");
        _water = registry.IdOf("water");
        _oakLog = registry.IdOf("oak_log");
        _oakLeaves = registry.IdOf("oak_leaves");
        _birchLog = registry.IdOf("birch_log");
        _birchLeaves = registry.IdOf("birch_leaves");
        _pineLog = registry.IdOf("pine_log");
        _pineLeaves = registry.IdOf("pine_leaves");
        _tallGrass = registry.IdOf("tall_grass");
        _fern = registry.IdOf("fern");
        _flowerA = registry.IdOf("wildflower_amber");
        _flowerB = registry.IdOf("wildflower_violet");
        _dryShrub = registry.IdOf("dry_shrub");
        _coalOre = registry.IdOf("coal_ore");
        _copperOre = registry.IdOf("copper_ore");
    }

    /// <summary>Per-thread scratch buffers so generation does not allocate per column.</summary>
    private sealed class Scratch
    {
        public readonly int[] Heights = new int[34 * 34];
        public readonly TerrainSample[] Samples = new TerrainSample[ChunkSize * ChunkSize];
    }

    [ThreadStatic] private static Scratch _scratch;

    public ChunkColumn GenerateColumn(int cx, int cz)
    {
        var scratch = _scratch ??= new Scratch();
        var col = new ChunkColumn(cx, cz);
        int x0 = cx * ChunkSize;
        int z0 = cz * ChunkSize;

        // 1. Height field with a one-block border (for slopes).
        int minH = int.MaxValue, maxH = int.MinValue;
        for (int lz = -1; lz <= ChunkSize; lz++)
        {
            for (int lx = -1; lx <= ChunkSize; lx++)
            {
                bool inside = lx >= 0 && lz >= 0 && lx < ChunkSize && lz < ChunkSize;
                int h;
                if (inside)
                {
                    var s = Shaper.Sample(x0 + lx, z0 + lz);
                    scratch.Samples[lx | (lz << ChunkShift)] = s;
                    h = s.Height;
                    minH = Math.Min(minH, h);
                    maxH = Math.Max(maxH, h);
                }
                else
                {
                    h = Shaper.Sample(x0 + lx, z0 + lz).Height;
                }
                scratch.Heights[(lx + 1) + (lz + 1) * 34] = h;
            }
        }

        // 2. Allocate chunks: uniform air above everything, uniform stone deep below, arrays in between.
        int topFeature = Math.Max(maxH, SeaLevel) + TreeMaxHeight + 1;
        int bottomDetail = minH - 16;
        for (int cy = 0; cy < ChunksPerColumn; cy++)
        {
            int yb = cy * ChunkSize;
            int yt = yb + ChunkSize - 1;
            if (yb > topFeature) col.Chunks[cy] = new ChunkData(cx, cy, cz, _air);
            else if (cy > 0 && yt < bottomDetail) col.Chunks[cy] = new ChunkData(cx, cy, cz, _stone);
            else
            {
                var c = new ChunkData(cx, cy, cz, _air);
                c.EnsureArray();
                col.Chunks[cy] = c;
            }
        }

        // 3. Terrain fill.
        for (int lz = 0; lz < ChunkSize; lz++)
        {
            for (int lx = 0; lx < ChunkSize; lx++)
            {
                ref var s = ref scratch.Samples[lx | (lz << ChunkShift)];
                int h = s.Height;
                int hi = (lx + 1) + (lz + 1) * 34;
                int slope = Math.Max(
                    Math.Max(Math.Abs(h - scratch.Heights[hi - 1]), Math.Abs(h - scratch.Heights[hi + 1])),
                    Math.Max(Math.Abs(h - scratch.Heights[hi - 34]), Math.Abs(h - scratch.Heights[hi + 34])));
                int wx = x0 + lx, wz = z0 + lz;
                ChooseSurface(in s, slope, wx, wz, out ushort top, out ushort filler, out int fillerDepth, out ushort deep, out int deepDepth);

                col.HeightMap[lx | (lz << ChunkShift)] = (short)h;
                col.Biomes[lx | (lz << ChunkShift)] = (byte)s.Biome;

                int bedrockTop = 1 + (int)(Hashing.Hash(Seed, wx, wz) % 3);
                int columnTop = Math.Max(h, SeaLevel);
                for (int cy = 0; cy < ChunksPerColumn; cy++)
                {
                    var chunk = col.Chunks[cy];
                    if (chunk.IsUniform) continue;
                    int yb = cy * ChunkSize;
                    if (yb > columnTop) break;
                    var arr = chunk.RawBlocks;
                    int yEnd = Math.Min(ChunkSize - 1, columnTop - yb);
                    for (int ly = 0; ly <= yEnd; ly++)
                    {
                        int y = yb + ly;
                        ushort id;
                        if (y < bedrockTop) id = _bedrock;
                        else if (y < h - fillerDepth - deepDepth) id = _stone;
                        else if (y < h - fillerDepth) id = deep;
                        else if (y < h) id = filler;
                        else if (y == h) id = top;
                        else id = _water; // h < y <= SeaLevel
                        arr[ChunkData.Index(lx, ly, lz)] = id;
                    }
                }
            }
        }

        PlaceOres(col, maxH);
        PlacePlants(col, scratch);
        PlaceTrees(col);

        // 4. Finalise.
        col.TopChunk = 0;
        for (int cy = 0; cy < ChunksPerColumn; cy++)
        {
            var chunk = col.Chunks[cy];
            chunk.Compact();
            if (!chunk.IsEmpty) col.TopChunk = cy;
        }
        return col;
    }

    private void ChooseSurface(in TerrainSample s, int slope, int wx, int wz,
        out ushort top, out ushort filler, out int fillerDepth, out ushort deep, out int deepDepth)
    {
        float r = Hashing.Unit(Seed ^ 0x51ED27, wx, wz);
        fillerDepth = 3 + (int)(r * 2f);
        deep = _stone;
        deepDepth = 0;
        int h = s.Height;
        switch (s.Biome)
        {
            case SurfaceBiome.Ocean:
                if (h > SeaLevel - 10) { top = _sand; filler = _sand; }
                else if (r < 0.25f) { top = _clay; filler = _clay; fillerDepth = 2; }
                else if (r < 0.6f) { top = _gravel; filler = _gravel; }
                else { top = _sand; filler = _sand; }
                return;
            case SurfaceBiome.Beach:
                top = _sand; filler = _sand; deep = _sandstone; deepDepth = 3;
                return;
            case SurfaceBiome.Desert:
                top = _sand; filler = _sand; fillerDepth = 4 + (int)(r * 3f); deep = _sandstone; deepDepth = 6;
                return;
            case SurfaceBiome.SnowyPeaks:
                if (slope >= 4) { top = _stone; filler = _stone; }
                else { top = _snow; filler = _snow; fillerDepth = 1 + (int)(r * 2f); }
                return;
            case SurfaceBiome.Mountains:
                if (slope >= 3) { top = _stone; filler = _stone; }
                else if (slope == 2 && r < 0.3f) { top = _gravel; filler = _stone; }
                else { top = _grass; filler = _dirt; fillerDepth = 2; }
                return;
            default:
                if (h < SeaLevel)
                {
                    top = h >= SeaLevel - 3 ? _sand : (r < 0.5f ? _dirt : _gravel);
                    filler = top == _sand ? _sand : _dirt;
                }
                else if (slope >= 5)
                {
                    top = _stone; filler = _stone;
                }
                else if (h <= SeaLevel + 1 && s.Continentalness < 0.12f)
                {
                    top = _sand; filler = _sand;
                }
                else
                {
                    top = _grass; filler = _dirt;
                }
                return;
        }
    }

    private void PlaceOres(ChunkColumn col, int maxH)
    {
        for (int cy = 0; cy < ChunksPerColumn; cy++)
        {
            var chunk = col.Chunks[cy];
            if (chunk.IsUniform) continue; // deep uniform stone gets ores in the Phase 6 cave/ore pass
            if (cy * ChunkSize > maxH) break;
            var rng = new DeterministicRandom(Hashing.Hash(Seed ^ 0x0E5, col.CX, cy, col.CZ));
            int veins = rng.Next(2, 6);
            var arr = chunk.RawBlocks;
            for (int v = 0; v < veins; v++)
            {
                int vx = rng.Next(0, ChunkSize), vy = rng.Next(0, ChunkSize), vz = rng.Next(0, ChunkSize);
                ushort ore = rng.NextFloat() < 0.65f ? _coalOre : _copperOre;
                int size = rng.Next(3, 9);
                for (int i = 0; i < size; i++)
                {
                    int px = vx + rng.Next(-1, 2), py = vy + rng.Next(-1, 2), pz = vz + rng.Next(-1, 2);
                    if ((uint)px >= ChunkSize || (uint)py >= ChunkSize || (uint)pz >= ChunkSize) continue;
                    int idx = ChunkData.Index(px, py, pz);
                    if (arr[idx] == _stone) arr[idx] = ore;
                    vx = px; vy = py; vz = pz;
                }
            }
        }
    }

    private void PlacePlants(ChunkColumn col, Scratch scratch)
    {
        int x0 = col.CX * ChunkSize, z0 = col.CZ * ChunkSize;
        for (int lz = 0; lz < ChunkSize; lz++)
        {
            for (int lx = 0; lx < ChunkSize; lx++)
            {
                int h = col.HeightMap[lx | (lz << ChunkShift)];
                int y = h + 1;
                if (y >= WorldHeight || y <= SeaLevel) continue;
                ushort ground = col.GetLocal(lx, h, lz);
                var biome = (SurfaceBiome)col.Biomes[lx | (lz << ChunkShift)];
                float r = Hashing.Unit(Seed ^ 0x9A55, x0 + lx, z0 + lz);
                ushort plant = 0;
                if (ground == _grass)
                {
                    float grassChance = biome switch
                    {
                        SurfaceBiome.Grassland => 0.38f,
                        SurfaceBiome.TemperateForest => 0.22f,
                        SurfaceBiome.BirchForest => 0.28f,
                        SurfaceBiome.BorealForest => 0.12f,
                        SurfaceBiome.Mountains => 0.14f,
                        _ => 0.1f,
                    };
                    if (r < grassChance) plant = _tallGrass;
                    else if (r < grassChance + 0.035f && biome is SurfaceBiome.TemperateForest or SurfaceBiome.BorealForest) plant = _fern;
                    else if (r < grassChance + 0.02f) plant = ((Hashing.Hash(Seed, x0 + lx, z0 + lz) >> 7) & 1) == 0 ? _flowerA : _flowerB;
                }
                else if (ground == _sand && biome == SurfaceBiome.Desert && r < 0.012f)
                {
                    plant = _dryShrub;
                }
                if (plant != 0)
                {
                    var chunk = col.Chunks[y >> ChunkShift];
                    chunk.EnsureArray();
                    chunk.SetRaw(ChunkData.Index(lx, y & ChunkMask, lz), plant);
                }
            }
        }
    }

    // ---------------------------------------------------------------- Trees

    private enum TreeKind { None, Oak, Birch, Pine }

    private void PlaceTrees(ChunkColumn col)
    {
        int x0 = col.CX * ChunkSize, z0 = col.CZ * ChunkSize;
        int minCellX = FloorDiv(x0 - TreeMargin, TreeCell), maxCellX = FloorDiv(x0 + ChunkSize + TreeMargin, TreeCell);
        int minCellZ = FloorDiv(z0 - TreeMargin, TreeCell), maxCellZ = FloorDiv(z0 + ChunkSize + TreeMargin, TreeCell);
        var writer = new ColumnWriter(col, Registry);
        for (int cellZ = minCellZ; cellZ <= maxCellZ; cellZ++)
        {
            for (int cellX = minCellX; cellX <= maxCellX; cellX++)
            {
                ulong h = Hashing.Hash(Seed ^ 0x7EE5, cellX, cellZ);
                int tx = cellX * TreeCell + (int)(h % TreeCell);
                int tz = cellZ * TreeCell + (int)((h >> 8) % TreeCell);
                if (tx < x0 - TreeMargin || tx >= x0 + ChunkSize + TreeMargin) continue;
                if (tz < z0 - TreeMargin || tz >= z0 + ChunkSize + TreeMargin) continue;
                var kind = DecideTree(tx, tz, Hashing.ToUnit(Hashing.SplitMix(h)), out int groundY);
                if (kind == TreeKind.None) continue;
                var rng = new DeterministicRandom(h ^ 0xC0FFEE);
                switch (kind)
                {
                    case TreeKind.Oak: BuildOak(writer, tx, groundY + 1, tz, ref rng); break;
                    case TreeKind.Birch: BuildBirch(writer, tx, groundY + 1, tz, ref rng); break;
                    case TreeKind.Pine: BuildPine(writer, tx, groundY + 1, tz, ref rng); break;
                }
            }
        }
    }

    private TreeKind DecideTree(int x, int z, float roll, out int groundY)
    {
        var s = Shaper.Sample(x, z);
        groundY = s.Height;
        if (s.Height <= SeaLevel + 1) return TreeKind.None;
        float chance = s.Biome switch
        {
            SurfaceBiome.TemperateForest => 0.55f * s.Forest + 0.15f,
            SurfaceBiome.BirchForest => 0.5f * s.Forest + 0.15f,
            SurfaceBiome.BorealForest => 0.5f * s.Forest + 0.2f,
            SurfaceBiome.Grassland => 0.035f,
            SurfaceBiome.Mountains => 0.12f,
            _ => 0f,
        };
        if (roll >= chance) return TreeKind.None;
        // Reject steep ground: compare with neighbours.
        int hx = Shaper.Sample(x + 1, z).Height, hz = Shaper.Sample(x, z + 1).Height;
        if (Math.Abs(hx - s.Height) > 1 || Math.Abs(hz - s.Height) > 1) return TreeKind.None;
        float pick = Hashing.Unit(Seed ^ 0x3EE, x, z);
        return s.Biome switch
        {
            SurfaceBiome.BorealForest or SurfaceBiome.Mountains => TreeKind.Pine,
            SurfaceBiome.BirchForest => pick < 0.8f ? TreeKind.Birch : TreeKind.Oak,
            SurfaceBiome.TemperateForest => pick < 0.82f ? TreeKind.Oak : TreeKind.Birch,
            _ => TreeKind.Oak,
        };
    }

    private void BuildOak(ColumnWriter w, int x, int y, int z, ref DeterministicRandom rng)
    {
        int trunk = rng.Next(5, 9);
        for (int i = 0; i < trunk; i++) w.PlaceLog(x, y + i, z, _oakLog);
        int topY = y + trunk;
        // Main canopy: squashed ellipsoid with ragged edges.
        float rad = rng.Range(2.4f, 3.4f);
        Blob(w, x, topY - 1, z, rad, rad * 0.72f, _oakLeaves, ref rng);
        // Branches with their own leaf clusters.
        int branches = rng.Next(1, 4);
        for (int b = 0; b < branches; b++)
        {
            int dx = rng.Next(-1, 2), dz = rng.Next(-1, 2);
            if (dx == 0 && dz == 0) dx = 1;
            int by = y + trunk - rng.Next(2, 4);
            int len = rng.Next(2, 4);
            int bx = x, bz = z;
            for (int i = 1; i <= len; i++)
            {
                bx = x + dx * i;
                bz = z + dz * i;
                w.PlaceLog(bx, by + i / 2, bz, _oakLog);
                w.PlaceLeaves(bx, by + i / 2 + 1, bz, _oakLeaves); // a later log replaces it if the branch rises
            }
            Blob(w, bx, by + len / 2 + 1, bz, rng.Range(1.6f, 2.3f), rng.Range(1.2f, 1.6f), _oakLeaves, ref rng);
            Cap(w, bx, by + len / 2, bz, _oakLeaves);
        }
        w.PlaceLog(x, topY, z, _oakLog);
        Cap(w, x, topY, z, _oakLeaves);
        // Exposed roots at the base.
        if (rng.NextFloat() < 0.5f)
        {
            int rx = rng.Next(-1, 2), rz = rx == 0 ? (rng.NextFloat() < 0.5f ? -1 : 1) : 0;
            if (w.IsGround(x + rx, y - 1, z + rz)) w.PlaceLog(x + rx, y, z + rz, _oakLog); // never float over a drop
        }
    }

    private void BuildBirch(ColumnWriter w, int x, int y, int z, ref DeterministicRandom rng)
    {
        int trunk = rng.Next(6, 11);
        for (int i = 0; i < trunk; i++) w.PlaceLog(x, y + i, z, _birchLog);
        int top = y + trunk;
        float rad = rng.Range(1.7f, 2.4f);
        Blob(w, x, top - 2, z, rad, rad * 1.6f, _birchLeaves, ref rng);
        Cap(w, x, top - 1, z, _birchLeaves);
        w.PlaceLeaves(x, top + 1, z, _birchLeaves);
    }

    private void BuildPine(ColumnWriter w, int x, int y, int z, ref DeterministicRandom rng)
    {
        int trunk = rng.Next(8, 15);
        for (int i = 0; i < trunk; i++) w.PlaceLog(x, y + i, z, _pineLog);
        int top = y + trunk;
        int leafStart = y + rng.Next(2, 4);
        int layers = top - leafStart + 1;
        float maxR = rng.Range(2.3f, 3.4f);
        for (int ly = leafStart; ly <= top + 1; ly++)
        {
            float t = (float)(ly - leafStart) / layers; // 0 bottom .. 1 top
            float r = maxR * (1f - t) + 0.6f;
            if (((ly - leafStart) & 1) == 1) r *= 0.7f; // alternating tiers
            int ir = (int)MathF.Ceiling(r);
            for (int dz = -ir; dz <= ir; dz++)
            for (int dx = -ir; dx <= ir; dx++)
            {
                float d = MathF.Sqrt(dx * dx + dz * dz);
                bool ragged = d > r - 0.7f && rng.NextFloat() < 0.35f;
                if (d <= r && (!ragged || d == 0)) // the centre always covers the trunk
                    w.PlaceLeaves(x + dx, ly, z + dz, _pineLeaves);
            }
        }
        w.PlaceLeaves(x, top + 2, z, _pineLeaves);
    }

    /// <summary>Guarantees leaves around and above the top log of a trunk or branch (canopies are ragged).</summary>
    private static void Cap(ColumnWriter w, int x, int y, int z, ushort leaves)
    {
        w.PlaceLeaves(x, y + 1, z, leaves);
        w.PlaceLeaves(x + 1, y, z, leaves);
        w.PlaceLeaves(x - 1, y, z, leaves);
        w.PlaceLeaves(x, y, z + 1, leaves);
        w.PlaceLeaves(x, y, z - 1, leaves);
    }

    private static void Blob(ColumnWriter w, int cx, int cy, int cz, float rh, float rv, ushort leaves, ref DeterministicRandom rng)
    {
        int ih = (int)MathF.Ceiling(rh), iv = (int)MathF.Ceiling(rv);
        for (int dy = -iv; dy <= iv; dy++)
        for (int dz = -ih; dz <= ih; dz++)
        for (int dx = -ih; dx <= ih; dx++)
        {
            float d = (dx * dx + dz * dz) / (rh * rh) + (dy * dy) / (rv * rv);
            if (d > 1f) continue;
            // Thin out the outer shell so canopies look organic rather than spherical.
            if (d > 0.62f && rng.NextFloat() < 0.4f) continue;
            w.PlaceLeaves(cx + dx, cy + dy, cz + dz, leaves);
        }
    }

    private static int FloorDiv(int a, int b) => (int)Math.Floor((double)a / b);

    /// <summary>Clipped block writer for features that may extend outside the column being generated.</summary>
    private readonly struct ColumnWriter
    {
        private readonly ChunkColumn _col;
        private readonly int _x0, _z0;
        private readonly bool[] _solid;
        private readonly bool[] _replaceable;
        private readonly BlockRenderType[] _render;

        public ColumnWriter(ChunkColumn col, BlockRegistry reg)
        {
            _col = col;
            _x0 = col.CX * ChunkSize;
            _z0 = col.CZ * ChunkSize;
            _solid = reg.SolidOf;
            _replaceable = reg.ReplaceableOf;
            _render = reg.RenderOf;
        }

        private bool Locate(int x, int y, int z, out ChunkData chunk, out int index)
        {
            int lx = x - _x0, lz = z - _z0;
            if ((uint)lx >= ChunkSize || (uint)lz >= ChunkSize || (uint)y >= WorldHeight)
            {
                chunk = null;
                index = 0;
                return false;
            }
            chunk = _col.Chunks[y >> ChunkShift];
            chunk.EnsureArray();
            index = ChunkData.Index(lx, y & ChunkMask, lz);
            return true;
        }

        public void PlaceLog(int x, int y, int z, ushort id)
        {
            if (!Locate(x, y, z, out var chunk, out int idx)) return;
            ushort cur = chunk.RawBlocks[idx];
            if (cur == 0 || !_solid[cur] || _render[cur] == BlockRenderType.Leaves || _replaceable[cur])
                chunk.SetRaw(idx, id);
        }

        /// <summary>Solid, non-leaf terrain at this position (false outside the column: that column decides).</summary>
        public bool IsGround(int x, int y, int z)
        {
            if (!Locate(x, y, z, out var chunk, out int idx)) return false;
            ushort cur = chunk.RawBlocks[idx];
            return cur != 0 && _solid[cur] && _render[cur] != BlockRenderType.Leaves;
        }

        public void PlaceLeaves(int x, int y, int z, ushort id)
        {
            if (!Locate(x, y, z, out var chunk, out int idx)) return;
            ushort cur = chunk.RawBlocks[idx];
            if (cur == 0 || (_replaceable[cur] && _render[cur] != BlockRenderType.Liquid))
                chunk.SetRaw(idx, id);
        }
    }

    // ---------------------------------------------------------------- Spawn

    /// <summary>
    /// Finds a dry, gently sloped land position near the origin (deterministic for a seed).
    /// Returns the x,z and the terrain surface height.
    /// </summary>
    public (int X, int Z, int SurfaceY) FindSpawnColumn()
    {
        // Spiral outward in 24-block steps.
        int step = 24;
        for (int ring = 0; ring < 200; ring++)
        {
            for (int i = -ring; i <= ring; i++)
            {
                foreach (var (dx, dz) in RingOffsets(ring, i))
                {
                    int x = dx * step, z = dz * step;
                    var s = Shaper.Sample(x, z);
                    if (s.Height < SeaLevel + 3 || s.Height > SeaLevel + 60) continue;
                    if (s.Biome is SurfaceBiome.Ocean or SurfaceBiome.Beach or SurfaceBiome.SnowyPeaks or SurfaceBiome.Desert) continue;
                    int hx = Shaper.Sample(x + 2, z).Height, hz = Shaper.Sample(x, z + 2).Height;
                    if (Math.Abs(hx - s.Height) > 2 || Math.Abs(hz - s.Height) > 2) continue;
                    return (x, z, s.Height);
                }
            }
        }
        var fallback = Shaper.Sample(0, 0);
        return (0, 0, Math.Max(fallback.Height, SeaLevel));
    }

    private static (int, int)[] RingOffsets(int ring, int i)
    {
        if (ring == 0) return i == 0 ? new[] { (0, 0) } : Array.Empty<(int, int)>();
        if (i == -ring || i == ring)
        {
            var list = new (int, int)[ring * 2 + 1];
            for (int k = -ring; k <= ring; k++) list[k + ring] = (k, i);
            return list;
        }
        return new[] { (-ring, i), (ring, i) };
    }
}
