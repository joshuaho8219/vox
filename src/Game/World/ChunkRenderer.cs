using System.Collections.Generic;
using Godot;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Voxel.Meshing;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Game.World;

/// <summary>Engine-ready arrays for one mesh surface, produced on a worker thread.</summary>
public sealed class SurfaceArrays
{
    public Vector3[] Vertices;
    public Vector3[] Normals;
    public Vector2[] UV;
    public Vector2[] UV2;
    public Color[] Colors;
    public int[] Indices;

    public static SurfaceArrays From(MeshBuffers b)
    {
        if (b.IsEmpty) return null;
        int n = b.VertexCount;
        var s = new SurfaceArrays
        {
            Vertices = new Vector3[n],
            Normals = new Vector3[n],
            UV = new Vector2[n],
            UV2 = new Vector2[n],
            Colors = new Color[n],
            Indices = new int[b.IndexCount],
        };
        for (int i = 0; i < n; i++)
        {
            s.Vertices[i] = new Vector3(b.Positions[i * 3], b.Positions[i * 3 + 1], b.Positions[i * 3 + 2]);
            s.Normals[i] = new Vector3(b.Normals[i * 3], b.Normals[i * 3 + 1], b.Normals[i * 3 + 2]);
            s.UV[i] = new Vector2(b.UVs[i * 2], b.UVs[i * 2 + 1]);
            s.UV2[i] = new Vector2(b.UV2s[i * 2], b.UV2s[i * 2 + 1]);
            s.Colors[i] = new Color(b.Colors[i * 4], b.Colors[i * 4 + 1], b.Colors[i * 4 + 2], b.Colors[i * 4 + 3]);
        }
        System.Array.Copy(b.Indices, s.Indices, b.IndexCount);
        return s;
    }
}

public sealed class ChunkMeshResult
{
    public int CX, CY, CZ;
    public int Version;
    public int Stamp;
    public readonly SurfaceArrays[] Surfaces = new SurfaceArrays[ChunkMesher.SurfaceCount];

    public bool IsEmpty
    {
        get
        {
            foreach (var s in Surfaces) if (s != null) return false;
            return true;
        }
    }

    public int VertexCount
    {
        get
        {
            int n = 0;
            foreach (var s in Surfaces) n += s?.Vertices.Length ?? 0;
            return n;
        }
    }
}

/// <summary>
/// Turns mesh results into scene nodes. MeshInstance3D nodes are pooled and reused as chunks stream
/// in and out; there is never one node per block.
/// </summary>
public partial class ChunkRenderer : Node3D
{
    private readonly Dictionary<(int, int, int), MeshInstance3D> _active = new();
    private readonly Stack<MeshInstance3D> _pool = new();
    private BlockMaterials _materials;
    private bool _castShadows = true;

    public int ActiveMeshes => _active.Count;
    public long TotalVertices { get; private set; }
    private readonly Dictionary<(int, int, int), int> _vertexCounts = new();

    public void Init(BlockMaterials materials) => _materials = materials;

    public void SetShadowCasting(bool enabled)
    {
        _castShadows = enabled;
        foreach (var mi in _active.Values)
            mi.CastShadow = enabled ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
    }

    public void Apply(ChunkMeshResult result)
    {
        var key = (result.CX, result.CY, result.CZ);
        if (result.IsEmpty)
        {
            Remove(result.CX, result.CY, result.CZ);
            return;
        }
        var mesh = new ArrayMesh();
        int surfaceIndex = 0;
        for (int s = 0; s < result.Surfaces.Length; s++)
        {
            var arrays = result.Surfaces[s];
            if (arrays == null) continue;
            var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = arrays.Vertices;
            a[(int)Mesh.ArrayType.Normal] = arrays.Normals;
            a[(int)Mesh.ArrayType.TexUV] = arrays.UV;
            a[(int)Mesh.ArrayType.TexUV2] = arrays.UV2;
            a[(int)Mesh.ArrayType.Color] = arrays.Colors;
            a[(int)Mesh.ArrayType.Index] = arrays.Indices;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
            a.Dispose();
            mesh.SurfaceSetMaterial(surfaceIndex, _materials.For((MeshSurface)s));
            surfaceIndex++;
        }

        if (!_active.TryGetValue(key, out var mi))
        {
            mi = _pool.Count > 0 ? _pool.Pop() : CreateInstance();
            mi.Position = new Vector3(result.CX * ChunkSize, result.CY * ChunkSize, result.CZ * ChunkSize);
            mi.Visible = true;
            _active[key] = mi;
        }
        mi.CastShadow = _castShadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        mi.Mesh = mesh;
        // The MeshInstance3D now owns a reference; drop the managed wrapper immediately so thousands of
        // finalizable RefCounted wrappers do not pile up (and are not finalized during engine teardown).
        mesh.Dispose();

        int verts = result.VertexCount;
        if (_vertexCounts.TryGetValue(key, out int old)) TotalVertices -= old;
        _vertexCounts[key] = verts;
        TotalVertices += verts;
    }

    private MeshInstance3D CreateInstance()
    {
        var mi = new MeshInstance3D { GIMode = GeometryInstance3D.GIModeEnum.Disabled };
        AddChild(mi);
        return mi;
    }

    public void Remove(int cx, int cy, int cz)
    {
        var key = (cx, cy, cz);
        if (!_active.Remove(key, out var mi)) return;
        mi.Mesh = null;
        mi.Visible = false;
        _pool.Push(mi);
        if (_vertexCounts.Remove(key, out int old)) TotalVertices -= old;
    }

    public void RemoveColumn(int cx, int cz)
    {
        for (int cy = 0; cy < ChunksPerColumn; cy++) Remove(cx, cy, cz);
    }

    public bool HasMesh(int cx, int cy, int cz) => _active.ContainsKey((cx, cy, cz));
}
