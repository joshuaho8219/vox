using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PrimalFrontier.Voxel.Noise;

namespace PrimalFrontier.Voxel.Textures;

/// <summary>Description of one procedural texture from data/textures.json.</summary>
public sealed class TextureSpec
{
    public string Name = "";
    public string Style = "noise";
    public (byte R, byte G, byte B)[] Palette = Array.Empty<(byte, byte, byte)>();
    public (byte R, byte G, byte B)[] Palette2 = Array.Empty<(byte, byte, byte)>();
    public float Scale = 2f;
    public float Pebbles;
    public int Seed;
}

/// <summary>
/// Generates the game's original pixel-art block textures procedurally (RGBA8, tileable).
/// Engine independent so it can be unit tested and used by tools.
/// </summary>
public sealed class TextureGenerator
{
    public int Size { get; }
    private readonly Dictionary<string, TextureSpec> _specs = new(StringComparer.Ordinal);

    public TextureGenerator(string texturesJson)
    {
        using var doc = JsonDocument.Parse(texturesJson, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        Size = doc.RootElement.TryGetProperty("size", out var sz) ? sz.GetInt32() : 32;
        foreach (var prop in doc.RootElement.GetProperty("textures").EnumerateObject())
        {
            var el = prop.Value;
            var spec = new TextureSpec { Name = prop.Name };
            if (el.TryGetProperty("style", out var st)) spec.Style = st.GetString();
            if (el.TryGetProperty("palette", out var p)) spec.Palette = ParsePalette(p);
            if (el.TryGetProperty("palette2", out var p2)) spec.Palette2 = ParsePalette(p2);
            if (el.TryGetProperty("scale", out var sc)) spec.Scale = sc.GetSingle();
            if (el.TryGetProperty("pebbles", out var pb)) spec.Pebbles = pb.GetSingle();
            if (el.TryGetProperty("seed", out var sd)) spec.Seed = sd.GetInt32();
            _specs[spec.Name] = spec;
        }
    }

    public bool Has(string name) => _specs.ContainsKey(StripModifier(name, out _));

    private static string StripModifier(string name, out bool rotate90)
    {
        rotate90 = name.EndsWith("@r90", StringComparison.Ordinal);
        return rotate90 ? name[..^4] : name;
    }

    /// <summary>Rotates an RGBA square image 90 degrees clockwise.</summary>
    public static byte[] Rotate90(byte[] src, int size)
    {
        var dst = new byte[src.Length];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int si = (y * size + x) * 4;
            int dx = size - 1 - y, dy = x;
            int di = (dy * size + dx) * 4;
            dst[di] = src[si];
            dst[di + 1] = src[si + 1];
            dst[di + 2] = src[si + 2];
            dst[di + 3] = src[si + 3];
        }
        return dst;
    }

    /// <summary>Average opaque colour of a texture (used for particles and map colours).</summary>
    public static (byte R, byte G, byte B) AverageColor(byte[] rgba)
    {
        long r = 0, g = 0, b = 0, n = 0;
        for (int i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] < 128) continue;
            r += rgba[i]; g += rgba[i + 1]; b += rgba[i + 2]; n++;
        }
        if (n == 0) return (128, 128, 128);
        return ((byte)(r / n), (byte)(g / n), (byte)(b / n));
    }

    private static (byte, byte, byte)[] ParsePalette(JsonElement arr)
    {
        var list = new List<(byte, byte, byte)>();
        foreach (var c in arr.EnumerateArray()) list.Add(ParseHex(c.GetString()));
        return list.ToArray();
    }

    public static (byte, byte, byte) ParseHex(string hex)
    {
        hex = hex.TrimStart('#');
        int v = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    /// <summary>Generates RGBA8 pixels (row-major, top row first). Unknown names give a magenta checkerboard.</summary>
    public byte[] Generate(string name)
    {
        string baseName = StripModifier(name, out bool rotate);
        if (rotate) return Rotate90(Generate(baseName), Size);
        var img = new Canvas(Size);
        if (!_specs.TryGetValue(name, out var spec))
        {
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                img.Set(x, y, ((x / 4 + y / 4) & 1) == 0 ? ((byte)255, (byte)0, (byte)255) : ((byte)20, (byte)20, (byte)20));
            return img.Pixels;
        }
        var ctx = new Ctx(spec, Size);
        switch (spec.Style)
        {
            case "noise": Noise(ctx, img); break;
            case "stone": Stone(ctx, img); break;
            case "cobble": Cobble(ctx, img); break;
            case "pebbles": PebbleStyle(ctx, img); break;
            case "grass_top": GrassTop(ctx, img); break;
            case "grass_side": GrassSide(ctx, img); break;
            case "log_side": LogSide(ctx, img); break;
            case "log_top": LogTop(ctx, img); break;
            case "birch_side": BirchSide(ctx, img); break;
            case "leaves": Leaves(ctx, img, false); break;
            case "needles": Leaves(ctx, img, true); break;
            case "planks": Planks(ctx, img); break;
            case "layers": Layers(ctx, img); break;
            case "water": Water(ctx, img); break;
            case "cross_grass": CrossGrass(ctx, img); break;
            case "fern": Fern(ctx, img); break;
            case "flower": Flower(ctx, img); break;
            case "shrub": Shrub(ctx, img); break;
            case "ore": Ore(ctx, img); break;
            case "workbench_top": WorkbenchTop(ctx, img); break;
            case "workbench_side": WorkbenchSide(ctx, img); break;
            case "furnace_front": FurnaceFront(ctx, img); break;
            case "torch": Torch(ctx, img); break;
            default: Noise(ctx, img); break;
        }
        return img.Pixels;
    }

    // ------------------------------------------------------------------ helpers

    private sealed class Canvas
    {
        public readonly int Size;
        public readonly byte[] Pixels;

        public Canvas(int size)
        {
            Size = size;
            Pixels = new byte[size * size * 4];
        }

        public void Set(int x, int y, (byte R, byte G, byte B) c, byte a = 255)
        {
            x = ((x % Size) + Size) % Size;
            y = ((y % Size) + Size) % Size;
            int i = (y * Size + x) * 4;
            Pixels[i] = c.R;
            Pixels[i + 1] = c.G;
            Pixels[i + 2] = c.B;
            Pixels[i + 3] = a;
        }

        public byte Alpha(int x, int y)
        {
            x = ((x % Size) + Size) % Size;
            y = ((y % Size) + Size) % Size;
            return Pixels[(y * Size + x) * 4 + 3];
        }

        public void Clear()
        {
            Array.Clear(Pixels);
        }
    }

    private sealed class Ctx
    {
        public readonly TextureSpec Spec;
        public readonly int Size;
        public DeterministicRandom Rng;
        private readonly long _seed;

        public Ctx(TextureSpec spec, int size)
        {
            Spec = spec;
            Size = size;
            _seed = 0x7E47_0000L + spec.Seed * 7919L;
            Rng = new DeterministicRandom((ulong)_seed);
        }

        public (byte, byte, byte) Pal(float t) => PalOf(Spec.Palette, t);
        public (byte, byte, byte) Pal2(float t) => PalOf(Spec.Palette2.Length > 0 ? Spec.Palette2 : Spec.Palette, t);

        public static (byte, byte, byte) PalOf((byte, byte, byte)[] p, float t)
        {
            if (p.Length == 0) return (255, 0, 255);
            int i = (int)MathF.Floor(Math.Clamp(t, 0f, 0.9999f) * p.Length);
            return p[i];
        }

        /// <summary>Tileable value noise in [0,1], with <paramref name="cells"/> lattice cells across the texture.</summary>
        public float Value(float x, float y, int cells, int salt = 0)
        {
            float fx = x / Size * cells, fy = y / Size * cells;
            int ix = (int)MathF.Floor(fx), iy = (int)MathF.Floor(fy);
            float tx = fx - ix, ty = fy - iy;
            tx = tx * tx * (3 - 2 * tx);
            ty = ty * ty * (3 - 2 * ty);
            float a = Lattice(ix, iy, cells, salt), b = Lattice(ix + 1, iy, cells, salt);
            float c = Lattice(ix, iy + 1, cells, salt), d = Lattice(ix + 1, iy + 1, cells, salt);
            return a + (b - a) * tx + (c - a) * ty + (a - b - c + d) * tx * ty;
        }

        private float Lattice(int x, int y, int cells, int salt)
        {
            x = ((x % cells) + cells) % cells;
            y = ((y % cells) + cells) % cells;
            return Hashing.Unit(_seed + salt * 131, x, y, cells);
        }

        public float Fbm(float x, float y, int baseCells, int octaves = 3, int salt = 0)
        {
            float sum = 0, amp = 1, norm = 0;
            int cells = baseCells;
            for (int i = 0; i < octaves; i++)
            {
                sum += Value(x, y, cells, salt + i) * amp;
                norm += amp;
                amp *= 0.5f;
                cells *= 2;
            }
            return sum / norm;
        }

        public float Pixel(int x, int y, int salt = 0) => Hashing.Unit(_seed + 977 + salt, x, y, 3);
    }

    // ------------------------------------------------------------------ styles

    private static void Noise(Ctx c, Canvas img)
    {
        int cells = Math.Max(2, (int)(c.Spec.Scale * 2));
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float v = c.Fbm(x, y, cells, 3) * 0.7f + c.Pixel(x, y) * 0.3f;
            v = (v - 0.5f) * 1.6f + 0.5f;
            img.Set(x, y, c.Pal(v));
        }
        if (c.Spec.Pebbles > 0)
        {
            int count = (int)(c.Spec.Pebbles * c.Size * c.Size);
            for (int i = 0; i < count; i++)
            {
                int px = c.Rng.Next(0, c.Size), py = c.Rng.Next(0, c.Size);
                bool dark = c.Rng.NextFloat() < 0.5f;
                img.Set(px, py, c.Pal(dark ? 0.05f : 0.95f));
                img.Set(px + 1, py, c.Pal(dark ? 0.2f : 0.8f));
            }
        }
    }

    private static void Stone(Ctx c, Canvas img)
    {
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float v = c.Fbm(x * 0.7f, y * 1.4f, 4, 3) * 0.75f + c.Pixel(x, y) * 0.25f;
            v = (v - 0.5f) * 1.7f + 0.55f;
            img.Set(x, y, c.Pal(v));
        }
        // Hairline cracks.
        int cracks = 3 + c.Rng.Next(0, 3);
        for (int k = 0; k < cracks; k++)
        {
            int x = c.Rng.Next(0, c.Size), y = c.Rng.Next(0, c.Size);
            int len = c.Rng.Next(4, 10);
            int dir = c.Rng.Next(0, 2);
            for (int i = 0; i < len; i++)
            {
                img.Set(x, y, c.Pal(0.02f));
                img.Set(x, y + 1, c.Pal(0.75f)); // subtle lit lip under the crack
                if (dir == 0) { x++; if (c.Rng.NextFloat() < 0.4f) y += c.Rng.NextFloat() < 0.5f ? -1 : 1; }
                else { y++; if (c.Rng.NextFloat() < 0.5f) x += c.Rng.NextFloat() < 0.5f ? -1 : 1; }
            }
        }
    }

    private static void Cobble(Ctx c, Canvas img)
    {
        int n = 9;
        var px = new float[n];
        var py = new float[n];
        var shade = new float[n];
        for (int i = 0; i < n; i++)
        {
            px[i] = c.Rng.Range(0, c.Size);
            py[i] = c.Rng.Range(0, c.Size);
            shade[i] = c.Rng.Range(0.35f, 0.95f);
        }
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float d1 = float.MaxValue, d2 = float.MaxValue;
            int best = 0;
            for (int i = 0; i < n; i++)
            {
                float dx = MathF.Abs(x + 0.5f - px[i]);
                float dy = MathF.Abs(y + 0.5f - py[i]);
                dx = MathF.Min(dx, c.Size - dx);
                dy = MathF.Min(dy, c.Size - dy);
                float d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < d1) { d2 = d1; d1 = d; best = i; }
                else if (d < d2) d2 = d;
            }
            float edge = d2 - d1;
            float v;
            if (edge < 1.2f) v = 0.02f;
            else
            {
                v = shade[best] + (c.Pixel(x, y) - 0.5f) * 0.25f;
                // Rounded stones: lighter towards the centre/top-left.
                v += MathF.Min(edge, 6f) / 6f * 0.15f - 0.05f;
            }
            img.Set(x, y, c.Pal(v));
        }
    }

    private static void PebbleStyle(Ctx c, Canvas img)
    {
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
            img.Set(x, y, c.Pal(0.15f + c.Pixel(x, y) * 0.25f));
        int pebbles = 34;
        for (int i = 0; i < pebbles; i++)
        {
            int cx = c.Rng.Next(0, c.Size), cy = c.Rng.Next(0, c.Size);
            int r = c.Rng.Next(1, 4);
            float tone = c.Rng.Range(0.35f, 1f);
            for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                if (x * x + y * y > r * r + 1) continue;
                float t = tone + (x + y < 0 ? 0.12f : -0.1f);
                img.Set(cx + x, cy + y, c.Pal(t));
            }
        }
    }

    private static void GrassTop(Ctx c, Canvas img)
    {
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float v = c.Fbm(x, y, 4, 3) * 0.6f + c.Pixel(x, y) * 0.4f;
            img.Set(x, y, c.Pal((v - 0.5f) * 1.5f + 0.5f));
        }
        for (int i = 0; i < 70; i++)
        {
            int x = c.Rng.Next(0, c.Size), y = c.Rng.Next(0, c.Size);
            bool light = c.Rng.NextFloat() < 0.6f;
            img.Set(x, y, c.Pal(light ? 0.95f : 0.05f));
            img.Set(x, y + 1, c.Pal(light ? 0.75f : 0.2f));
        }
    }

    private static void GrassSide(Ctx c, Canvas img)
    {
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float v = c.Fbm(x, y, 6, 3) * 0.7f + c.Pixel(x, y) * 0.3f;
            img.Set(x, y, c.Pal2((v - 0.5f) * 1.6f + 0.5f));
        }
        for (int x = 0; x < c.Size; x++)
        {
            float n = c.Value(x, 0, 8, 5);
            int depth = 4 + (int)(n * 4f) + (c.Pixel(x, 7) < 0.25f ? 2 : 0);
            for (int y = 0; y < depth; y++)
            {
                float v = 1f - (float)y / depth * 0.7f + (c.Pixel(x, y, 3) - 0.5f) * 0.35f;
                img.Set(x, y, c.Pal(v));
            }
            // Shadow line where turf meets soil.
            img.Set(x, depth, c.Pal2(0.0f));
        }
    }

    private static void LogSide(Ctx c, Canvas img)
    {
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float stripe = c.Value(x, 0, 16, 1);
            float v = stripe * 0.65f + c.Value(x, y, 8, 2) * 0.2f + c.Pixel(x, y) * 0.15f;
            if (c.Value(x, y * 0.25f, 16, 4) > 0.78f) v -= 0.35f; // deep grooves
            img.Set(x, y, c.Pal(v));
        }
    }

    private static void LogTop(Ctx c, Canvas img)
    {
        float centre = c.Size / 2f;
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float dx = x + 0.5f - centre, dy = y + 0.5f - centre;
            float edge = MathF.Max(MathF.Abs(dx), MathF.Abs(dy));
            if (edge > centre - 2.2f)
            {
                img.Set(x, y, c.Pal2(c.Pixel(x, y)));
                continue;
            }
            float d = MathF.Sqrt(dx * dx + dy * dy) + c.Value(x, y, 4) * 2.5f;
            float ring = 0.5f + 0.5f * MathF.Sin(d * 1.35f);
            float v = ring * 0.75f + c.Pixel(x, y) * 0.25f;
            img.Set(x, y, c.Pal(v));
        }
    }

    private static void BirchSide(Ctx c, Canvas img)
    {
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float v = c.Value(x, y, 4) * 0.5f + c.Pixel(x, y) * 0.5f;
            img.Set(x, y, c.Pal(v * 0.9f + 0.1f));
        }
        int marks = 9;
        for (int i = 0; i < marks; i++)
        {
            int x = c.Rng.Next(0, c.Size), y = c.Rng.Next(0, c.Size);
            int len = c.Rng.Next(2, 7);
            for (int k = 0; k < len; k++)
            {
                img.Set(x + k, y, c.Pal2(c.Rng.NextFloat()));
                if (c.Rng.NextFloat() < 0.3f) img.Set(x + k, y + 1, c.Pal2(0.9f));
            }
        }
    }

    private static void Leaves(Ctx c, Canvas img, bool needles)
    {
        img.Clear();
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float cluster = c.Fbm(x, y, 8, 2);
            float p = c.Pixel(x, y);
            bool hole = needles ? (cluster < 0.3f && p < 0.6f) : (cluster < 0.34f && p < 0.75f) || p < 0.07f;
            if (hole) continue;
            float v = cluster * 0.6f + p * 0.4f;
            // Highlights on the upper-left of each cluster, shade lower-right.
            float n2 = c.Fbm(x + 1, y + 1, 8, 2);
            v += (cluster - n2) * 2.2f;
            img.Set(x, y, c.Pal(v));
        }
        if (needles)
        {
            for (int i = 0; i < 46; i++)
            {
                int x = c.Rng.Next(0, c.Size), y = c.Rng.Next(0, c.Size);
                int len = c.Rng.Next(2, 5);
                int dir = c.Rng.NextFloat() < 0.5f ? 1 : -1;
                for (int k = 0; k < len; k++) img.Set(x + k * dir, y + k, c.Pal(0.85f - k * 0.15f));
            }
        }
    }

    private static void Planks(Ctx c, Canvas img)
    {
        int plankH = c.Size / 4;
        for (int y = 0; y < c.Size; y++)
        {
            int plank = y / plankH;
            float tone = 0.35f + Hashing.Unit(c.Spec.Seed, plank, 9) * 0.35f;
            int seamX = (int)(Hashing.Unit(c.Spec.Seed, plank, 3) * c.Size);
            for (int x = 0; x < c.Size; x++)
            {
                float grain = c.Value(x * 0.25f, y * 3f, 8, plank) * 0.35f + c.Pixel(x, y) * 0.12f;
                float v = tone + grain - 0.15f;
                if (y % plankH == plankH - 1) v = 0.02f;           // seam between planks
                else if (y % plankH == 0) v += 0.18f;               // lit top edge
                if (x == seamX && y % plankH != plankH - 1) v = 0.08f; // butt joint
                img.Set(x, y, c.Pal(v));
            }
        }
    }

    private static void Layers(Ctx c, Canvas img)
    {
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float band = c.Value(0, y + c.Value(x, 0, 4) * 2f, 8, 1);
            float v = band * 0.7f + c.Pixel(x, y) * 0.3f;
            if (y == 0 || y == c.Size - 1) v += 0.2f;
            img.Set(x, y, c.Pal(v));
        }
    }

    private static void Water(Ctx c, Canvas img)
    {
        for (int y = 0; y < c.Size; y++)
        for (int x = 0; x < c.Size; x++)
        {
            float v = c.Fbm(x, y, 4, 3);
            img.Set(x, y, c.Pal(v), 200);
        }
    }

    private static void CrossGrass(Ctx c, Canvas img)
    {
        img.Clear();
        int blades = 13;
        for (int b = 0; b < blades; b++)
        {
            float x = c.Rng.Range(2, c.Size - 2);
            int h = c.Rng.Next(c.Size / 2, c.Size - 1);
            float lean = c.Rng.Range(-0.35f, 0.35f);
            for (int k = 0; k < h; k++)
            {
                int y = c.Size - 1 - k;
                float t = (float)k / h;
                float bx = x + lean * k * t;
                int ix = (int)bx;
                if (ix < 0 || ix >= c.Size) break;
                img.Set(ix, y, c.Pal(t * 0.85f + c.Pixel(ix, y) * 0.15f));
                if (k < h * 0.4f && ix + 1 < c.Size) img.Set(ix + 1, y, c.Pal(t * 0.6f));
            }
        }
    }

    private static void Fern(Ctx c, Canvas img)
    {
        img.Clear();
        int fronds = 5;
        for (int f = 0; f < fronds; f++)
        {
            float baseX = c.Size / 2f + c.Rng.Range(-3, 3);
            float angle = -1.2f + f * 0.6f + c.Rng.Range(-0.15f, 0.15f);
            int len = c.Rng.Next(16, 28);
            for (int k = 0; k < len; k++)
            {
                float t = (float)k / len;
                float x = baseX + MathF.Sin(angle) * k * (0.6f + t * 0.5f);
                float y = c.Size - 1 - MathF.Cos(angle) * k + t * t * 6f;
                int ix = (int)x, iy = (int)y;
                if ((uint)ix >= c.Size || (uint)iy >= c.Size) continue;
                img.Set(ix, iy, c.Pal(0.3f + t * 0.5f));
                int leaflet = (int)((1f - t) * 3f) + 1;
                if (k % 2 == 0)
                {
                    for (int l = 1; l <= leaflet; l++)
                    {
                        if ((uint)(ix + l) < c.Size) img.Set(ix + l, iy - l / 2, c.Pal(0.5f + t * 0.5f));
                        if ((uint)(ix - l) < c.Size) img.Set(ix - l, iy - l / 2, c.Pal(0.4f + t * 0.5f));
                    }
                }
            }
        }
    }

    private static void Flower(Ctx c, Canvas img)
    {
        img.Clear();
        int stemX = c.Size / 2 + c.Rng.Next(-2, 3);
        int top = c.Size / 3;
        for (int y = top; y < c.Size; y++)
        {
            int x = stemX + (int)(MathF.Sin(y * 0.3f) * 1.2f);
            img.Set(x, y, c.Pal(0.2f));
        }
        // Leaves.
        for (int k = 0; k < 5; k++)
        {
            img.Set(stemX + 1 + k, c.Size - 8 - k / 2, c.Pal(0.8f));
            img.Set(stemX - 1 - k, c.Size - 12 - k / 2, c.Pal(0.7f));
        }
        // Petals.
        int cy = top - 1;
        for (int y = -4; y <= 4; y++)
        for (int x = -4; x <= 4; x++)
        {
            float d = MathF.Sqrt(x * x + y * y);
            if (d > 4.3f) continue;
            float petal = MathF.Abs(MathF.Sin(MathF.Atan2(y, x) * 2.5f));
            if (d > 2 && petal < 0.35f) continue;
            float v = d < 1.5f ? 0.98f : 0.25f + petal * 0.6f - d * 0.04f;
            img.Set(stemX + x, cy + y, d < 1.5f ? ((byte)240, (byte)214, (byte)120) : c.Pal2(v));
        }
    }

    private static void Shrub(Ctx c, Canvas img)
    {
        img.Clear();
        void Branch(float x, float y, float angle, int len, int depth, ref DeterministicRandom rng)
        {
            for (int k = 0; k < len; k++)
            {
                x += MathF.Sin(angle);
                y -= MathF.Cos(angle);
                int ix = (int)x, iy = (int)y;
                if ((uint)ix < img.Size && (uint)iy < img.Size) img.Set(ix, iy, Ctx.PalOf(c.Spec.Palette, 0.2f + depth * 0.25f));
            }
            if (depth >= 3) return;
            Branch(x, y, angle - rng.Range(0.3f, 0.7f), (int)(len * 0.7f), depth + 1, ref rng);
            Branch(x, y, angle + rng.Range(0.3f, 0.7f), (int)(len * 0.7f), depth + 1, ref rng);
        }
        var r = c.Rng;
        Branch(c.Size / 2f, c.Size - 1, 0, 9, 0, ref r);
    }

    private static void Ore(Ctx c, Canvas img)
    {
        Stone(c, img);
        int clusters = 6;
        for (int i = 0; i < clusters; i++)
        {
            int cx = c.Rng.Next(2, c.Size - 2), cy = c.Rng.Next(2, c.Size - 2);
            int pts = c.Rng.Next(4, 9);
            for (int k = 0; k < pts; k++)
            {
                int x = cx + c.Rng.Next(-2, 3), y = cy + c.Rng.Next(-2, 3);
                img.Set(x, y, c.Pal2(c.Rng.NextFloat()));
                img.Set(x + 1, y, c.Pal2(c.Rng.Range(0.0f, 0.5f)));
                img.Set(x, y + 1, c.Pal(0.0f));
            }
        }
    }

    /// <summary>Planks with a dark frame and a cross of clamping battens: the workbench surface.</summary>
    private static void WorkbenchTop(Ctx c, Canvas img)
    {
        Planks(c, img);
        int n = c.Size;
        for (int i = 0; i < n; i++)
        {
            for (int k = 0; k < 2; k++)
            {
                img.Set(i, k, c.Pal2(0.1f));
                img.Set(i, n - 1 - k, c.Pal2(0.1f));
                img.Set(k, i, c.Pal2(0.1f));
                img.Set(n - 1 - k, i, c.Pal2(0.1f));
            }
        }
        // A carved grid (3x3 crafting) inside the frame.
        for (int i = 4; i < n - 4; i++)
        {
            foreach (int g in new[] { n / 3, 2 * n / 3 })
            {
                img.Set(i, g, c.Pal(0.05f));
                img.Set(g, i, c.Pal(0.05f));
            }
        }
        // Iron corner brackets.
        foreach (var (cx, cy) in new[] { (2, 2), (n - 5, 2), (2, n - 5), (n - 5, n - 5) })
            for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
                img.Set(cx + x, cy + y, c.Pal2(x == 1 && y == 1 ? 0.95f : 0.6f));
    }

    /// <summary>Plank side with two legs and a cross rail.</summary>
    private static void WorkbenchSide(Ctx c, Canvas img)
    {
        Planks(c, img);
        int n = c.Size;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            bool top = y < 4;
            bool leg = x < 4 || x >= n - 4;
            bool rail = y >= n / 2 && y < n / 2 + 3;
            if (top) img.Set(x, y, c.Pal(y == 0 ? 0.95f : 0.75f - y * 0.1f));
            else if (leg) img.Set(x, y, c.Pal(x == 0 || x == n - 1 ? 0.05f : 0.55f + c.Pixel(x, y) * 0.2f));
            else if (rail) img.Set(x, y, c.Pal(y == n / 2 ? 0.8f : 0.45f));
            else
            {
                // Shadowed underside between the legs: hang a saw silhouette for character.
                img.Set(x, y, c.Pal(0.12f + c.Pixel(x, y) * 0.1f));
            }
        }
        for (int x = 8; x < n - 9; x++) img.Set(x, 8 + (x - 8) / 6, c.Pal2(0.75f)); // saw blade
        for (int y = 7; y < 12; y++) img.Set(n - 9, y, c.Pal(0.85f));            // saw handle
    }

    /// <summary>Cobblestone with a dark arched mouth and a grate.</summary>
    private static void FurnaceFront(Ctx c, Canvas img)
    {
        Cobble(c, img);
        int n = c.Size;
        float cx = (n - 1) / 2f;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = x - cx;
            bool mouth = y >= 14 && y <= 26 && MathF.Abs(dx) <= 8 && !(y < 18 && dx * dx + (y - 18) * (y - 18) * 1.6f > 64);
            bool rim = !mouth && y >= 12 && y <= 28 && MathF.Abs(dx) <= 10 && !(y < 18 && dx * dx + (y - 18) * (y - 18) * 1.6f > 100);
            if (mouth) img.Set(x, y, c.Pal2(y > 23 ? 0.25f : 0.0f));
            else if (rim) img.Set(x, y, c.Pal(0.05f + (y & 1) * 0.1f));
            if (mouth && y == 23) img.Set(x, y, c.Pal(0.5f)); // grate bar
            if (mouth && y > 23 && (x & 1) == 0) img.Set(x, y, c.Pal(0.35f));
        }
        // Lintel stone above the mouth.
        for (int x = (int)cx - 7; x <= (int)cx + 8; x++)
        {
            img.Set(x, 8, c.Pal(0.95f));
            img.Set(x, 9, c.Pal(0.7f));
            img.Set(x, 10, c.Pal(0.02f));
        }
    }

    /// <summary>A stick with a wrapped head and a flame (transparent background, cross-rendered).</summary>
    private static void Torch(Ctx c, Canvas img)
    {
        img.Clear();
        int n = c.Size;
        int x0 = n / 2 - 1;
        for (int y = 12; y < n; y++)
        for (int x = x0; x < x0 + 3; x++)
            img.Set(x, y, c.Pal(x == x0 ? 0.1f : x == x0 + 1 ? 0.45f : 0.3f));
        for (int y = 10; y < 14; y++)
        for (int x = x0 - 1; x < x0 + 4; x++)
            img.Set(x, y, c.Pal(((x + y) & 1) == 0 ? 0.65f : 0.85f));
        // Flame: palette2 from deep orange (0) to white-yellow (1).
        for (int y = 2; y < 11; y++)
        for (int x = x0 - 2; x < x0 + 5; x++)
        {
            float dx = (x - (x0 + 1)) / 3.2f, dy = (y - 8f) / 5.5f;
            float d = dx * dx + dy * dy * (y < 8 ? 1.4f : 3f);
            if (d > 1f) continue;
            img.Set(x, y, c.Pal2(1f - d));
        }
    }
}
