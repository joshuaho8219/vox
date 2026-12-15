using System;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Noise;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Voxel.Meshing;

public enum MeshSurface
{
    Opaque = 0,
    Leaves = 1,
    Plants = 2,
    Water = 3,
}

/// <summary>
/// Builds render meshes for one chunk using greedy meshing with hidden-face culling and per-vertex
/// ambient occlusion. Faces only merge when their texture layer and AO pattern are compatible, so
/// greedy merging never changes the shading. Not thread-safe: use one instance per worker thread.
/// </summary>
public sealed class ChunkMesher
{
    public const int Padded = ChunkSize + 2;
    private const int PaddedArea = Padded * Padded;
    public const int SurfaceCount = 4;

    /// <summary>Brightness for 0..3 unoccluded neighbours.</summary>
    private static readonly float[] AoCurve = { 0.38f, 0.6f, 0.8f, 1.0f };

    // Face axis tables, indexed by BlockFace (PosX, NegX, PosY, NegY, PosZ, NegZ).
    private static readonly int[] FaceAxis = { 0, 0, 1, 1, 2, 2 };
    private static readonly int[] FaceSign = { 1, -1, 1, -1, 1, -1 };
    private static readonly int[] AxisU = { 2, 0, 0 };
    private static readonly int[] AxisV = { 1, 2, 1 };
    // Sign of (e_u x e_v) . e_d for each axis; used to pick clockwise winding.
    private static readonly int[] CrossSign = { -1, -1, 1 };

    private readonly BlockRegistry _reg;
    private readonly ushort[] _vol = new ushort[Padded * Padded * Padded];
    private readonly int[] _mask = new int[ChunkSize * ChunkSize];
    private readonly MeshBuffers[] _surfaces;
    private readonly long _seed;
    private readonly ushort _belowWorld;

    public MeshBuffers GetSurface(MeshSurface s) => _surfaces[(int)s];

    public ChunkMesher(BlockRegistry registry, long seed = 0)
    {
        _reg = registry;
        _seed = seed;
        for (ushort i = 0; i < registry.Count; i++)
        {
            if (registry.OpaqueOf[i]) { _belowWorld = i; break; }
        }
        _surfaces = new MeshBuffers[SurfaceCount];
        for (int i = 0; i < SurfaceCount; i++) _surfaces[i] = new MeshBuffers();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int P(int x, int y, int z) => (x + 1) + (z + 1) * Padded + (y + 1) * PaddedArea;

    /// <summary>
    /// Copies the chunk at (center column, cy) plus a one-block border from the 3x3 neighbourhood of
    /// columns (index (dx+1) + (dz+1)*3) into the padded volume.
    /// </summary>
    public void LoadNeighborhood(ChunkColumn[] columns, int cy)
    {
        ushort stone = _belowWorld; // below the world: any opaque block hides bottom faces
        for (int py = 0; py < Padded; py++)
        {
            int wy = cy * ChunkSize + py - 1;
            if (wy < 0)
            {
                Array.Fill(_vol, stone, py * PaddedArea, PaddedArea);
                continue;
            }
            if (wy >= WorldHeight)
            {
                Array.Fill(_vol, (ushort)0, py * PaddedArea, PaddedArea);
                continue;
            }
            int ccy = wy >> ChunkShift;
            int ly = wy & ChunkMask;
            for (int pz = 0; pz < Padded; pz++)
            {
                int lzRaw = pz - 1;
                int dz = lzRaw < 0 ? -1 : (lzRaw >= ChunkSize ? 1 : 0);
                int lz = lzRaw & ChunkMask;
                int rowBase = pz * Padded + py * PaddedArea;
                // Left border, interior row, right border.
                for (int dx = -1; dx <= 1; dx++)
                {
                    var col = columns[(dx + 1) + (dz + 1) * 3];
                    var chunk = col?.Chunks[ccy];
                    if (dx == 0)
                    {
                        if (chunk == null || chunk.IsUniform)
                        {
                            Array.Fill(_vol, chunk?.UniformBlock ?? (ushort)0, rowBase + 1, ChunkSize);
                        }
                        else
                        {
                            Array.Copy(chunk.RawBlocks, ChunkData.Index(0, ly, lz), _vol, rowBase + 1, ChunkSize);
                        }
                    }
                    else
                    {
                        int lx = dx < 0 ? ChunkSize - 1 : 0;
                        _vol[rowBase + (dx < 0 ? 0 : Padded - 1)] = chunk == null ? (ushort)0 : chunk.Get(lx, ly, lz);
                    }
                }
            }
        }
    }

    /// <summary>Clears and rebuilds all surfaces for the chunk previously loaded with <see cref="LoadNeighborhood"/>.</summary>
    public void Build(int chunkWorldX, int chunkWorldY, int chunkWorldZ)
    {
        foreach (var s in _surfaces) s.Clear();
        var render = _reg.RenderOf;
        var opaque = _reg.OpaqueOf;
        var occludes = _reg.OccludesOf;
        var cullsSelf = _reg.CullsSelfOf;
        var blocks = _reg.Blocks;

        bool anyCross = false;
        Span<int> stepD = stackalloc int[3];
        Span<int> stepU = stackalloc int[3];
        Span<int> stepV = stackalloc int[3];
        for (int face = 0; face < 6; face++)
        {
            int d = FaceAxis[face];
            int s = FaceSign[face];
            int u = AxisU[d];
            int v = AxisV[d];
            stepD.Clear(); stepU.Clear(); stepV.Clear();
            stepD[d] = 1; stepU[u] = 1; stepV[v] = 1;
            int offD = stepD[0] + stepD[2] * Padded + stepD[1] * PaddedArea;
            int offN = offD * s;
            int offU = stepU[0] + stepU[2] * Padded + stepU[1] * PaddedArea;
            int offV = stepV[0] + stepV[2] * Padded + stepV[1] * PaddedArea;
            const int offUp = PaddedArea;

            for (int i = 0; i < ChunkSize; i++)
            {
                bool any = false;
                for (int b = 0; b < ChunkSize; b++)
                {
                    for (int a = 0; a < ChunkSize; a++)
                    {
                        int x = d == 0 ? i : (u == 0 ? a : 0);
                        int y = d == 1 ? i : (v == 1 ? b : 0);
                        int z = d == 2 ? i : (u == 2 ? a : (v == 2 ? b : 0));
                        int p = P(x, y, z);
                        ushort blk = _vol[p];
                        int key = 0;
                        var rt = render[blk];
                        if (rt is BlockRenderType.Cube or BlockRenderType.Leaves or BlockRenderType.Liquid)
                        {
                            int np = p + offN;
                            ushort nb = _vol[np];
                            bool hidden = opaque[nb] || (nb == blk && cullsSelf[blk]) ||
                                          (rt == BlockRenderType.Liquid && render[nb] == BlockRenderType.Liquid);
                            if (!hidden)
                            {
                                int layer = blocks[blk].FaceLayers[face];
                                if (rt == BlockRenderType.Liquid)
                                {
                                    int lowered = face == (int)BlockFace.NegY ? 0 :
                                        (render[_vol[p + offUp]] == BlockRenderType.Liquid ? 0 : 1);
                                    key = (layer + 1) | (3 << 12) | (3 << 14) | (3 << 16) | (3 << 18) |
                                          ((int)MeshSurface.Water << 20) | (lowered << 23);
                                }
                                else
                                {
                                    // AO from the 8 blocks surrounding the face in the neighbour plane.
                                    bool o_u0 = occludes[_vol[np - offU]];
                                    bool o_u1 = occludes[_vol[np + offU]];
                                    bool o_v0 = occludes[_vol[np - offV]];
                                    bool o_v1 = occludes[_vol[np + offV]];
                                    bool c00 = occludes[_vol[np - offU - offV]];
                                    bool c10 = occludes[_vol[np + offU - offV]];
                                    bool c11 = occludes[_vol[np + offU + offV]];
                                    bool c01 = occludes[_vol[np - offU + offV]];
                                    int ao0 = Ao(o_u0, o_v0, c00);
                                    int ao1 = Ao(o_u1, o_v0, c10);
                                    int ao2 = Ao(o_u1, o_v1, c11);
                                    int ao3 = Ao(o_u0, o_v1, c01);
                                    int surface = rt == BlockRenderType.Leaves ? (int)MeshSurface.Leaves : (int)MeshSurface.Opaque;
                                    key = (layer + 1) | (ao0 << 12) | (ao1 << 14) | (ao2 << 16) | (ao3 << 18) | (surface << 20);
                                }
                                any = true;
                            }
                        }
                        else if (rt == BlockRenderType.Cross)
                        {
                            anyCross = true;
                        }
                        _mask[a + b * ChunkSize] = key;
                    }
                }
                if (any) GreedyEmit(face, d, u, v, s, i);
            }
        }

        if (anyCross) EmitCrossPlants(chunkWorldX, chunkWorldY, chunkWorldZ);
    }

    private static int Ao(bool side1, bool side2, bool corner)
    {
        if (side1 && side2) return 0;
        return 3 - ((side1 ? 1 : 0) + (side2 ? 1 : 0) + (corner ? 1 : 0));
    }

    private void GreedyEmit(int face, int d, int u, int v, int s, int slice)
    {
        for (int b = 0; b < ChunkSize; b++)
        {
            for (int a = 0; a < ChunkSize;)
            {
                int key = _mask[a + b * ChunkSize];
                if (key == 0) { a++; continue; }
                int ao0 = (key >> 12) & 3, ao1 = (key >> 14) & 3, ao2 = (key >> 16) & 3, ao3 = (key >> 18) & 3;
                bool lowered = ((key >> 23) & 1) != 0;
                bool extendU = ao0 == ao1 && ao3 == ao2;
                bool extendV = ao0 == ao3 && ao1 == ao2 && !(lowered && v == 1);

                int w = 1;
                if (extendU)
                    while (a + w < ChunkSize && _mask[a + w + b * ChunkSize] == key) w++;
                int h = 1;
                if (extendV)
                {
                    while (b + h < ChunkSize)
                    {
                        bool rowOk = true;
                        int row = (b + h) * ChunkSize;
                        for (int k = 0; k < w; k++)
                        {
                            if (_mask[a + k + row] != key) { rowOk = false; break; }
                        }
                        if (!rowOk) break;
                        h++;
                    }
                }

                EmitQuad(face, d, u, v, s, slice, a, b, w, h, key);

                for (int hh = 0; hh < h; hh++)
                    for (int ww = 0; ww < w; ww++)
                        _mask[a + ww + (b + hh) * ChunkSize] = 0;
                a += w;
            }
        }
    }

    private void EmitQuad(int face, int d, int u, int v, int s, int slice, int a, int b, int w, int h, int key)
    {
        int layer = (key & 0xFFF) - 1;
        var surface = (MeshSurface)((key >> 20) & 7);
        bool lowered = ((key >> 23) & 1) != 0;
        var buf = _surfaces[(int)surface];

        Span<float> nrm = stackalloc float[3];
        nrm.Clear();
        nrm[d] = s;

        Span<int> ao = stackalloc int[4];
        ao[0] = (key >> 12) & 3; ao[1] = (key >> 14) & 3; ao[2] = (key >> 16) & 3; ao[3] = (key >> 18) & 3;

        Span<float> pos = stackalloc float[3];
        int baseIndex = buf.VertexCount;
        for (int c = 0; c < 4; c++)
        {
            int cu = (c == 1 || c == 2) ? w : 0;
            int cv = (c == 2 || c == 3) ? h : 0;
            pos.Clear();
            pos[d] = slice + (s > 0 ? 1 : 0);
            pos[u] = a + cu;
            pos[v] = b + cv;
            if (lowered)
            {
                if (face == (int)BlockFace.PosY) pos[1] -= 0.125f;
                else if (v == 1 && cv > 0) pos[1] -= 0.125f;
            }
            float tu, tv;
            if (d == 1) { tu = pos[0]; tv = pos[2]; }
            else if (d == 0) { tu = s > 0 ? -pos[2] : pos[2]; tv = -pos[1]; }
            else { tu = s > 0 ? pos[0] : -pos[0]; tv = -pos[1]; }
            buf.AddVertex(pos[0], pos[1], pos[2], nrm[0], nrm[1], nrm[2], tu, tv, layer, AoCurve[ao[c]]);
        }

        bool clockwiseAsIs = CrossSign[d] * s < 0;
        bool flipDiagonal = ao[0] + ao[2] < ao[1] + ao[3];
        int i0 = baseIndex, i1 = baseIndex + 1, i2 = baseIndex + 2, i3 = baseIndex + 3;
        if (flipDiagonal)
        {
            // Rotate so the split runs along the 1-3 diagonal.
            (i0, i1, i2, i3) = (i1, i2, i3, i0);
        }
        if (clockwiseAsIs)
        {
            buf.AddTriangle(i0, i1, i2);
            buf.AddTriangle(i0, i2, i3);
        }
        else
        {
            buf.AddTriangle(i0, i2, i1);
            buf.AddTriangle(i0, i3, i2);
        }
    }

    private void EmitCrossPlants(int wx0, int wy0, int wz0)
    {
        var render = _reg.RenderOf;
        var blocks = _reg.Blocks;
        var buf = _surfaces[(int)MeshSurface.Plants];
        for (int y = 0; y < ChunkSize; y++)
        for (int z = 0; z < ChunkSize; z++)
        for (int x = 0; x < ChunkSize; x++)
        {
            ushort blk = _vol[P(x, y, z)];
            if (render[blk] != BlockRenderType.Cross) continue;
            ulong h = Hashing.Hash(_seed ^ 0x9147, wx0 + x, wy0 + y, wz0 + z);
            float ox = ((h & 0xFF) / 255f - 0.5f) * 0.3f;
            float oz = (((h >> 8) & 0xFF) / 255f - 0.5f) * 0.3f;
            float height = 0.78f + ((h >> 16) & 0xFF) / 255f * 0.3f;
            float tint = 0.9f + ((h >> 24) & 0xFF) / 255f * 0.2f;
            int layer = blocks[blk].FaceLayers[(int)BlockFace.PosX];
            const float r = 0.45f;
            float cx = x + 0.5f + ox, cz = z + 0.5f + oz;
            // Darken plants under an overhang.
            float shade = _reg.OccludesOf[_vol[P(x, y + 1, z)]] ? 0.7f : 1f;
            for (int q = 0; q < 2; q++)
            {
                float dx = q == 0 ? r : r, dz = q == 0 ? r : -r;
                int i0 = buf.AddVertex(cx - dx, y, cz - dz, 0, 1, 0, 0, 1, layer, shade * 0.75f, tint, tint, tint, 0f);
                int i1 = buf.AddVertex(cx + dx, y, cz + dz, 0, 1, 0, 1, 1, layer, shade * 0.75f, tint, tint, tint, 0f);
                int i2 = buf.AddVertex(cx + dx, y + height, cz + dz, 0, 1, 0, 1, 0, layer, shade, tint, tint, tint, 1f);
                int i3 = buf.AddVertex(cx - dx, y + height, cz - dz, 0, 1, 0, 0, 0, layer, shade, tint, tint, tint, 1f);
                buf.AddTriangle(i0, i1, i2);
                buf.AddTriangle(i0, i2, i3);
            }
        }
    }

    /// <summary>Quick test used by schedulers: does this chunk need a mesh at all?</summary>
    public static bool MightHaveFaces(ChunkColumn[] columns, int cy, BlockRegistry reg)
    {
        var center = columns[4].Chunks[cy];
        if (center.IsEmpty) return false;
        if (!center.IsUniform || !reg.OpaqueOf[center.UniformBlock]) return true;
        // Uniform opaque chunk: only has faces if a face-neighbour is not uniformly opaque.
        bool Solid(ChunkData c) => c != null && c.IsUniform && reg.OpaqueOf[c.UniformBlock];
        if (cy + 1 < ChunksPerColumn && !Solid(columns[4].Chunks[cy + 1])) return true;
        if (cy > 0 && !Solid(columns[4].Chunks[cy - 1])) return true;
        return !Solid(columns[3].Chunks[cy]) || !Solid(columns[5].Chunks[cy]) ||
               !Solid(columns[1].Chunks[cy]) || !Solid(columns[7].Chunks[cy]);
    }
}
