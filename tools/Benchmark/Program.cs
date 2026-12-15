// CPU benchmark for the engine-independent voxel core: world generation and chunk meshing throughput.
// Usage: dotnet run -c Release --project tools/Benchmark [radius]
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PrimalFrontier.Voxel;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Generation;
using PrimalFrontier.Voxel.Meshing;
using PrimalFrontier.Voxel.World;

int radius = args.Length > 0 ? int.Parse(args[0]) : 8;
string dataDir = Path.Combine(AppContext.BaseDirectory, "data");
var reg = BlockRegistry.FromJson(File.ReadAllText(Path.Combine(dataDir, "blocks.json")));
var gen = new WorldGenerator(12345, reg);
var coords = (from z in Enumerable.Range(-radius, 2 * radius + 1) from x in Enumerable.Range(-radius, 2 * radius + 1) select (x, z)).ToArray();

// Warm up the JIT.
for (int i = 0; i < 4; i++) gen.GenerateColumn(100 + i, 100);

var sw = Stopwatch.StartNew();
var columns = new ConcurrentDictionary<(int, int), ChunkColumn>();
foreach (var c in coords.Take(64)) columns[c] = gen.GenerateColumn(c.x, c.z);
double singleGen = sw.Elapsed.TotalMilliseconds / 64;

sw.Restart();
Parallel.ForEach(coords, c => columns[c] = gen.GenerateColumn(c.x, c.z));
double parGen = sw.Elapsed.TotalMilliseconds;

int meshed = 0, skipped = 0;
long verts = 0, arrays = 0;
sw.Restart();
var mesher = new ChunkMesher(reg, 12345);
var hood = new ChunkColumn[9];
foreach (var (x, z) in coords)
{
    if (Math.Abs(x) == radius || Math.Abs(z) == radius) continue;
    for (int dz = -1; dz <= 1; dz++)
    for (int dx = -1; dx <= 1; dx++)
        hood[(dx + 1) + (dz + 1) * 3] = columns[(x + dx, z + dz)];
    var col = hood[4];
    foreach (var ch in col.Chunks) if (!ch.IsUniform) arrays++;
    for (int cy = 0; cy <= col.TopChunk; cy++)
    {
        if (!ChunkMesher.MightHaveFaces(hood, cy, reg)) { skipped++; continue; }
        mesher.LoadNeighborhood(hood, cy);
        mesher.Build(x * 32, cy * 32, z * 32);
        for (int s = 0; s < ChunkMesher.SurfaceCount; s++) verts += mesher.GetSurface((MeshSurface)s).VertexCount;
        meshed++;
    }
}
double meshMs = sw.Elapsed.TotalMilliseconds;
long memory = columns.Values.Sum(c => c.MemoryBytes);

Console.WriteLine($"Columns: {coords.Length} ({2 * radius + 1}x{2 * radius + 1}), threads {Environment.ProcessorCount}");
Console.WriteLine($"Generation: {singleGen:0.00} ms/column single-threaded; {parGen:0} ms for all in parallel ({parGen / coords.Length:0.00} ms/column effective)");
Console.WriteLine($"Meshing: {meshed} chunks in {meshMs:0} ms single-threaded = {meshMs / Math.Max(1, meshed):0.00} ms/chunk ({skipped} skipped as faceless), {verts / Math.Max(1, meshed)} verts/chunk avg");
Console.WriteLine($"Voxel memory: {memory / 1048576.0:0.0} MB total, {memory / coords.Length / 1024.0:0} KB/column, {arrays / (double)Math.Max(1, coords.Length - 8 * radius):0.00} array chunks/column");

// Save format: encode/decode cost and size of generated columns (worst case: every column edited).
var sample = columns.Values.Take(64).ToArray();
sw.Restart();
long bytes = 0;
var blobs = new List<byte[]>();
foreach (var c in sample)
{
    var b = PrimalFrontier.Voxel.Storage.ColumnSerializer.Serialize(c, reg);
    bytes += b.Length;
    blobs.Add(b);
}
double serMs = sw.Elapsed.TotalMilliseconds / sample.Length;
sw.Restart();
foreach (var b in blobs) PrimalFrontier.Voxel.Storage.ColumnSerializer.Deserialize(b, reg);
double deMs = sw.Elapsed.TotalMilliseconds / sample.Length;
Console.WriteLine($"Save format: {serMs:0.00} ms encode, {deMs:0.00} ms decode per column, {bytes / sample.Length / 1024.0:0.0} KB/column on disk");
