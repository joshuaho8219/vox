using System;
using System.Collections.Generic;
using Godot;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.Meshing;
using PrimalFrontier.Voxel.Textures;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Game.Rendering;

/// <summary>
/// Per-block derived art: isometric inventory icons (rendered in software from the block textures,
/// so they always match mods and texture overrides), particle colours and single-block meshes built
/// with the real chunk mesher (for falling blocks and held items).
/// </summary>
public sealed class BlockArt : IDisposable
{
    public const int IconSize = 64;

    private readonly BlockRegistry _reg;
    private readonly BlockMaterials _materials;
    private readonly Dictionary<ushort, ImageTexture> _icons = new();
    private readonly Dictionary<ushort, ArrayMesh> _meshes = new();
    private readonly Dictionary<ushort, Color> _colors = new();
    private readonly Dictionary<ushort, ImageTexture> _itemIcons = new();
    private ItemRegistry _items;
    private ChunkMesher _mesher;

    public BlockArt(BlockRegistry reg, BlockMaterials materials, ItemRegistry items = null)
    {
        _reg = reg;
        _materials = materials;
        _items = items;
    }

    /// <summary>Inventory icon for any item: the isometric block icon for block items, a pixel-art sprite otherwise.</summary>
    public Texture2D ItemIcon(ushort item)
    {
        if (item == 0 || _items == null) return null;
        var def = _items[item];
        if (def.IsBlock) return Icon(ShownBlock(def.Block));
        if (_itemIcons.TryGetValue(item, out var tex)) return tex;
        Image img = null;
        string overridePath = $"user://mods/items/{def.Name}.png";
        if (FileAccess.FileExists(overridePath))
        {
            img = Image.LoadFromFile(ProjectSettings.GlobalizePath(overridePath));
            if (img != null && !img.IsEmpty()) img.Convert(Image.Format.Rgba8);
            else img = null;
        }
        img ??= Image.CreateFromData(ItemIconGenerator.Size, ItemIconGenerator.Size, false, Image.Format.Rgba8,
            ItemIconGenerator.Generate(def.Icon, def.Name));
        tex = ImageTexture.CreateFromImage(img);
        img.Dispose();
        _itemIcons[item] = tex;
        return tex;
    }

    /// <summary>
    /// A 3D representation of an item roughly <paramref name="size"/> metres across, centred on the
    /// origin: a small block for block items (cross plants and others as a sprite).
    /// </summary>
    public Node3D CreateItemVisual(ushort item, float size)
    {
        var def = _items[item];
        if (def.IsBlock && _reg.RenderOf[def.Block] is BlockRenderType.Cube or BlockRenderType.Leaves)
        {
            return new MeshInstance3D
            {
                Mesh = BlockMesh(ShownBlock(def.Block)),
                Scale = Vector3.One * size,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            };
        }
        var icon = ItemIcon(item);
        return new Sprite3D
        {
            Texture = icon,
            PixelSize = size * 1.4f / Math.Max(1, icon.GetWidth()),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
            Shaded = true,
            DoubleSided = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
        };
    }

    /// <summary>Blocks with a front (furnace) are shown front-first: the variant facing south (+Z), the icon's left face.</summary>
    private ushort ShownBlock(ushort block) => _reg.OrientFacing(block, 2);

    private byte[] Pixels(ushort id, BlockFace face)
    {
        string name = _reg[id].FaceTextures[(int)face];
        return name != null && _materials.Pixels.TryGetValue(name, out var px) ? px : null;
    }

    /// <summary>Average colour of the block's side texture (particles, map).</summary>
    public Color ParticleColor(ushort id)
    {
        if (_colors.TryGetValue(id, out var c)) return c;
        var px = Pixels(id, BlockFace.PosX) ?? Pixels(id, BlockFace.PosY);
        if (px == null) c = Colors.Gray;
        else
        {
            var (r, g, b) = TextureGenerator.AverageColor(px);
            c = Color.Color8(r, g, b);
        }
        _colors[id] = c;
        return c;
    }

    public Texture2D Icon(ushort id)
    {
        if (id == 0) return null;
        if (_icons.TryGetValue(id, out var tex)) return tex;
        var img = Image.CreateFromData(IconSize, IconSize, false, Image.Format.Rgba8, RenderIcon(id));
        tex = ImageTexture.CreateFromImage(img);
        img.Dispose();
        _icons[id] = tex;
        return tex;
    }

    private byte[] RenderIcon(ushort id)
    {
        var def = _reg[id];
        int ts = _materials.TextureSize;
        var dst = new byte[IconSize * IconSize * 4];
        if (def.Render == BlockRenderType.Cross)
        {
            var px = Pixels(id, BlockFace.PosX);
            if (px == null) return dst;
            for (int y = 0; y < IconSize; y++)
            for (int x = 0; x < IconSize; x++)
            {
                int si = ((y * ts / IconSize) * ts + x * ts / IconSize) * 4;
                int di = (y * IconSize + x) * 4;
                if (px[si + 3] < 128) continue;
                dst[di] = px[si];
                dst[di + 1] = px[si + 1];
                dst[di + 2] = px[si + 2];
                dst[di + 3] = 255;
            }
            return dst;
        }

        // Isometric cube: top rhombus plus the south (+Z, left) and east (+X, right) faces.
        var top = Pixels(id, BlockFace.PosY);
        var left = Pixels(id, BlockFace.PosZ);
        var right = Pixels(id, BlockFace.PosX);
        bool liquid = def.Render == BlockRenderType.Liquid;
        const float s = IconSize / 64f;
        DrawFace(dst, top, ts, new Vector2(32, 3) * s, new Vector2(28, 14) * s, new Vector2(-28, 14) * s, 1.0f, liquid);
        DrawFace(dst, left, ts, new Vector2(4, 17) * s, new Vector2(28, 14) * s, new Vector2(0, 32) * s, 0.78f, liquid);
        DrawFace(dst, right, ts, new Vector2(32, 31) * s, new Vector2(28, -14) * s, new Vector2(0, 32) * s, 0.6f, liquid);
        return dst;
    }

    /// <summary>Fills the parallelogram origin + u*a + v*b (u,v in [0,1)) with the texture, by inverse mapping.</summary>
    private static void DrawFace(byte[] dst, byte[] tex, int ts, Vector2 origin, Vector2 a, Vector2 b, float shade, bool translucent)
    {
        if (tex == null) return;
        float det = a.X * b.Y - a.Y * b.X;
        if (Math.Abs(det) < 1e-5f) return;
        for (int y = 0; y < IconSize; y++)
        for (int x = 0; x < IconSize; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f) - origin;
            float u = (p.X * b.Y - p.Y * b.X) / det;
            float v = (a.X * p.Y - a.Y * p.X) / det;
            if (u < 0 || u >= 1 || v < 0 || v >= 1) continue;
            int tx = Math.Min(ts - 1, (int)(u * ts));
            int ty = Math.Min(ts - 1, (int)(v * ts));
            int si = (ty * ts + tx) * 4;
            if (!translucent && tex[si + 3] < 128) continue;
            int di = (y * IconSize + x) * 4;
            dst[di] = (byte)(tex[si] * shade);
            dst[di + 1] = (byte)(tex[si + 1] * shade);
            dst[di + 2] = (byte)(tex[si + 2] * shade);
            dst[di + 3] = translucent ? (byte)210 : (byte)255;
        }
    }

    /// <summary>A unit block mesh centred on the origin, meshed exactly like terrain (same textures, rotation and shading).</summary>
    public ArrayMesh BlockMesh(ushort id)
    {
        if (_meshes.TryGetValue(id, out var mesh)) return mesh;
        _mesher ??= new ChunkMesher(_reg, 0);
        var cols = new ChunkColumn[9];
        for (int i = 0; i < 9; i++)
        {
            var col = new ChunkColumn(i % 3 - 1, i / 3 - 1);
            for (int cy = 0; cy < ChunksPerColumn; cy++) col.Chunks[cy] = new ChunkData(col.CX, cy, col.CZ);
            cols[i] = col;
        }
        cols[4].Chunks[1].Set(1, 1, 1, id);
        _mesher.LoadNeighborhood(cols, 1);
        _mesher.Build(0, ChunkSize, 0);
        mesh = new ArrayMesh();
        int surfaceIndex = 0;
        var offset = new Vector3(1.5f, 1.5f, 1.5f);
        for (int s = 0; s < ChunkMesher.SurfaceCount; s++)
        {
            var b = _mesher.GetSurface((MeshSurface)s);
            if (b.IsEmpty) continue;
            int n = b.VertexCount;
            var verts = new Vector3[n];
            var normals = new Vector3[n];
            var uv = new Vector2[n];
            var uv2 = new Vector2[n];
            var colors = new Color[n];
            for (int i = 0; i < n; i++)
            {
                verts[i] = new Vector3(b.Positions[i * 3], b.Positions[i * 3 + 1], b.Positions[i * 3 + 2]) - offset;
                normals[i] = new Vector3(b.Normals[i * 3], b.Normals[i * 3 + 1], b.Normals[i * 3 + 2]);
                uv[i] = new Vector2(b.UVs[i * 2], b.UVs[i * 2 + 1]);
                uv2[i] = new Vector2(b.UV2s[i * 2], b.UV2s[i * 2 + 1]);
                colors[i] = new Color(b.Colors[i * 4], b.Colors[i * 4 + 1], b.Colors[i * 4 + 2], b.Colors[i * 4 + 3]);
            }
            var indices = new int[b.IndexCount];
            Array.Copy(b.Indices, indices, b.IndexCount);
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.TexUV] = uv;
            arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
            arrays[(int)Mesh.ArrayType.Color] = colors;
            arrays[(int)Mesh.ArrayType.Index] = indices;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            arrays.Dispose();
            mesh.SurfaceSetMaterial(surfaceIndex++, _materials.For((MeshSurface)s));
        }
        _meshes[id] = mesh;
        return mesh;
    }

    public void Dispose()
    {
        foreach (var t in _icons.Values) t.Dispose();
        foreach (var t in _itemIcons.Values) t.Dispose();
        _itemIcons.Clear();
        foreach (var m in _meshes.Values) m.Dispose();
        _icons.Clear();
        _meshes.Clear();
    }
}
