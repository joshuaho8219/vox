using System;
using Godot;
using PrimalFrontier.Voxel.Noise;

namespace PrimalFrontier.Game.Interaction;

/// <summary>Target outline, crack overlay (10 procedural stages) and break particles.</summary>
public partial class SelectionVisuals : Node3D
{
    public const int CrackStages = 10;

    private MeshInstance3D _outline;
    private MeshInstance3D _crack;
    private readonly StandardMaterial3D[] _crackMaterials = new StandardMaterial3D[CrackStages];
    private StandardMaterial3D _particleMaterial;
    private BoxMesh _particleMesh;

    public override void _Ready()
    {
        var outlineMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.02f, 0.02f, 0.02f, 0.75f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        _outline = new MeshInstance3D { Name = "Outline", Mesh = BuildOutline(), MaterialOverride = outlineMat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_outline);

        var crackImages = BuildCrackImages(32);
        for (int i = 0; i < CrackStages; i++)
        {
            _crackMaterials[i] = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoTexture = ImageTexture.CreateFromImage(crackImages[i]),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
            crackImages[i].Dispose();
        }
        _crack = new MeshInstance3D { Name = "Crack", Mesh = BuildCube(1.006f), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_crack);

        _particleMaterial = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f };
        _particleMesh = new BoxMesh { Size = new Vector3(0.09f, 0.09f, 0.09f), Material = _particleMaterial };
    }

    /// <summary>Shows the outline around a box (block-local min/max, in world space).</summary>
    public void ShowOutline(Vector3 min, Vector3 max)
    {
        const float grow = 0.004f;
        _outline.Visible = true;
        _outline.Position = min - Vector3.One * grow;
        _outline.Scale = max - min + Vector3.One * grow * 2;
    }

    public void HideOutline() => _outline.Visible = false;

    /// <summary>progress 0..1; &lt;= 0 hides the overlay.</summary>
    public void ShowCrack(Vector3I block, float progress)
    {
        if (progress <= 0f)
        {
            _crack.Visible = false;
            return;
        }
        int stage = Math.Clamp((int)(progress * CrackStages), 0, CrackStages - 1);
        _crack.Visible = true;
        _crack.MaterialOverride = _crackMaterials[stage];
        _crack.Position = new Vector3(block.X + 0.5f, block.Y + 0.5f, block.Z + 0.5f);
    }

    public void Burst(Vector3 center, Color color, int amount = 28)
    {
        var p = new CpuParticles3D
        {
            Mesh = _particleMesh,
            Amount = amount,
            Lifetime = 0.9,
            OneShot = true,
            Explosiveness = 1f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.35f, 0.35f, 0.35f),
            Direction = Vector3.Up,
            Spread = 75f,
            InitialVelocityMin = 1.5f,
            InitialVelocityMax = 3.5f,
            Gravity = new Vector3(0, -16f, 0),
            ScaleAmountMin = 0.6f,
            ScaleAmountMax = 1.3f,
            Color = color,
            Position = center,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(p);
        p.Emitting = true;
        GetTree().CreateTimer(1.4).Timeout += p.QueueFree;
    }

    private static ArrayMesh BuildOutline()
    {
        var corners = new Vector3[8];
        for (int i = 0; i < 8; i++) corners[i] = new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
        int[] edges = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };
        var verts = new Vector3[edges.Length];
        for (int i = 0; i < edges.Length; i++) verts[i] = corners[edges[i]];
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
        return mesh;
    }

    /// <summary>A cube centred on the origin whose six faces each map the full 0..1 texture.</summary>
    private static ArrayMesh BuildCube(float size)
    {
        float h = size * 0.5f;
        var verts = new System.Collections.Generic.List<Vector3>();
        var uvs = new System.Collections.Generic.List<Vector2>();
        var normals = new System.Collections.Generic.List<Vector3>();
        var indices = new System.Collections.Generic.List<int>();
        Vector3[] n = { Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward };
        foreach (var normal in n)
        {
            var u = normal.Y != 0 ? Vector3.Right : normal.Cross(Vector3.Up).Normalized();
            var v = normal.Cross(u);
            int b = verts.Count;
            for (int c = 0; c < 4; c++)
            {
                float su = c == 1 || c == 2 ? 1 : -1;
                float sv = c >= 2 ? 1 : -1;
                verts.Add((normal + u * su + v * sv) * h);
                uvs.Add(new Vector2((su + 1) * 0.5f, (sv + 1) * 0.5f));
                normals.Add(normal);
            }
            indices.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Crack stages: a fixed set of branching random-walk cracks revealed progressively.</summary>
    private static Image[] BuildCrackImages(int size)
    {
        var rng = new DeterministicRandom(0xC0FFEE);
        var pixels = new System.Collections.Generic.List<(int x, int y)>();
        var seen = new bool[size * size];
        void Walk(float x, float y, float angle, int length, int depth)
        {
            for (int i = 0; i < length; i++)
            {
                int ix = (int)x, iy = (int)y;
                if (ix < 0 || iy < 0 || ix >= size || iy >= size) return;
                if (!seen[iy * size + ix])
                {
                    seen[iy * size + ix] = true;
                    pixels.Add((ix, iy));
                }
                angle += rng.Range(-0.6f, 0.6f);
                x += MathF.Cos(angle);
                y += MathF.Sin(angle);
                if (depth < 2 && rng.NextFloat() < 0.08f) Walk(x, y, angle + rng.Range(-1.4f, 1.4f), length / 2, depth + 1);
            }
        }
        for (int k = 0; k < 7; k++)
        {
            float a = k / 7f * MathF.Tau + rng.Range(-0.3f, 0.3f);
            Walk(size / 2f + rng.Range(-3, 3), size / 2f + rng.Range(-3, 3), a, size / 2 + rng.Next(0, size / 3), 0);
        }
        var images = new Image[CrackStages];
        for (int s = 0; s < CrackStages; s++)
        {
            var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
            int count = (int)(pixels.Count * (s + 1) / (float)CrackStages);
            for (int i = 0; i < count; i++) img.SetPixel(pixels[i].x, pixels[i].y, new Color(0.05f, 0.04f, 0.03f, 0.8f));
            images[s] = img;
        }
        return images;
    }
}
