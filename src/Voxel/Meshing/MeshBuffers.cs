using System;

namespace PrimalFrontier.Voxel.Meshing;

/// <summary>
/// Growable, reusable vertex/index storage for one mesh surface. Engine independent: the Godot layer
/// converts the populated ranges into engine arrays. Reused across jobs to avoid GC pressure.
/// </summary>
public sealed class MeshBuffers
{
    public float[] Positions = new float[3 * 1024];
    public float[] Normals = new float[3 * 1024];
    public float[] UVs = new float[2 * 1024];
    public float[] UV2s = new float[2 * 1024];
    public float[] Colors = new float[4 * 1024];
    public int[] Indices = new int[1536];

    public int VertexCount { get; private set; }
    public int IndexCount { get; private set; }

    public bool IsEmpty => IndexCount == 0;

    public void Clear()
    {
        VertexCount = 0;
        IndexCount = 0;
    }

    private void EnsureVertexCapacity(int extra)
    {
        int need = VertexCount + extra;
        if (need * 3 <= Positions.Length) return;
        int cap = Math.Max(need, VertexCount * 2);
        Array.Resize(ref Positions, cap * 3);
        Array.Resize(ref Normals, cap * 3);
        Array.Resize(ref UVs, cap * 2);
        Array.Resize(ref UV2s, cap * 2);
        Array.Resize(ref Colors, cap * 4);
    }

    private void EnsureIndexCapacity(int extra)
    {
        int need = IndexCount + extra;
        if (need <= Indices.Length) return;
        Array.Resize(ref Indices, Math.Max(need, IndexCount * 2));
    }

    public int AddVertex(float x, float y, float z, float nx, float ny, float nz, float u, float v,
        float layer, float shade, float r = 1f, float g = 1f, float b = 1f, float a = 1f)
    {
        EnsureVertexCapacity(1);
        int i = VertexCount++;
        Positions[i * 3] = x;
        Positions[i * 3 + 1] = y;
        Positions[i * 3 + 2] = z;
        Normals[i * 3] = nx;
        Normals[i * 3 + 1] = ny;
        Normals[i * 3 + 2] = nz;
        UVs[i * 2] = u;
        UVs[i * 2 + 1] = v;
        UV2s[i * 2] = layer;
        UV2s[i * 2 + 1] = shade;
        Colors[i * 4] = r;
        Colors[i * 4 + 1] = g;
        Colors[i * 4 + 2] = b;
        Colors[i * 4 + 3] = a;
        return i;
    }

    public void AddTriangle(int a, int b, int c)
    {
        EnsureIndexCapacity(3);
        Indices[IndexCount++] = a;
        Indices[IndexCount++] = b;
        Indices[IndexCount++] = c;
    }
}
