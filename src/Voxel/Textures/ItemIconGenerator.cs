using System;
using PrimalFrontier.Voxel.Items;
using PrimalFrontier.Voxel.Noise;

namespace PrimalFrontier.Voxel.Textures;

/// <summary>
/// Draws 32x32 pixel-art icons for non-block items from an <see cref="ItemIconSpec"/>: tools
/// (pickaxe, axe, shovel) on a diagonal handle, and material shapes (stick, shard, fiber, lump).
/// Output is RGBA8, deterministic, with a dark outline so icons read on any background.
/// </summary>
public static class ItemIconGenerator
{
    public const int Size = 32;

    private sealed class Canvas
    {
        public readonly byte[] Px = new byte[Size * Size * 4];

        public void Set(int x, int y, (byte R, byte G, byte B) c)
        {
            if ((uint)x >= Size || (uint)y >= Size) return;
            int i = (y * Size + x) * 4;
            Px[i] = c.R;
            Px[i + 1] = c.G;
            Px[i + 2] = c.B;
            Px[i + 3] = 255;
        }

        public bool Opaque(int x, int y) => (uint)x < Size && (uint)y < Size && Px[(y * Size + x) * 4 + 3] > 0;
    }

    private static (byte, byte, byte) Pick((byte R, byte G, byte B)[] pal, int index, (byte, byte, byte) fallback) =>
        pal.Length == 0 ? fallback : pal[Math.Clamp(index, 0, pal.Length - 1)];

    /// <summary>Thick line with per-pixel shading from a palette (index 0 = darkest).</summary>
    private static void Line(Canvas c, float x0, float y0, float x1, float y1, float width, (byte, byte, byte)[] pal, int lightIndex)
    {
        float dx = x1 - x0, dy = y1 - y0;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1e-4f) return;
        float nx = -dy / len, ny = dx / len;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float px = x + 0.5f - x0, py = y + 0.5f - y0;
            float t = (px * dx + py * dy) / (len * len);
            if (t < 0 || t > 1) continue;
            float d = px * nx + py * ny;
            if (MathF.Abs(d) > width * 0.5f) continue;
            // Lit on one side of the stroke.
            int shade = d < -width * 0.15f ? lightIndex : d > width * 0.2f ? lightIndex - 2 : lightIndex - 1;
            c.Set(x, y, Pick(pal, shade, (128, 128, 128)));
        }
    }

    private static void FillPolygon(Canvas c, (float X, float Y)[] pts, (byte, byte, byte)[] pal, long seed)
    {
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (var p in pts)
        {
            minY = Math.Min(minY, p.Y);
            maxY = Math.Max(maxY, p.Y);
        }
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float px = x + 0.5f, py = y + 0.5f;
            bool inside = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                if ((pts[i].Y > py) != (pts[j].Y > py) &&
                    px < (pts[j].X - pts[i].X) * (py - pts[i].Y) / (pts[j].Y - pts[i].Y) + pts[i].X)
                    inside = !inside;
            }
            if (!inside) continue;
            // Lighter toward the top-left, with a little per-pixel grain.
            float k = 1f - (py - minY) / Math.Max(1f, maxY - minY);
            float grain = (Hashing.Hash(seed, x, y, 0) & 0xFF) / 255f * 0.9f;
            int idx = (int)MathF.Round(k * (pal.Length - 1) * 0.8f + grain);
            c.Set(x, y, Pick(pal, idx, (128, 128, 128)));
        }
    }

    private static void Outline(Canvas c)
    {
        var copy = (byte[])c.Px.Clone();
        bool OpaqueIn(int x, int y) => (uint)x < Size && (uint)y < Size && copy[(y * Size + x) * 4 + 3] > 0;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            if (OpaqueIn(x, y)) continue;
            if (OpaqueIn(x + 1, y) || OpaqueIn(x - 1, y) || OpaqueIn(x, y + 1) || OpaqueIn(x, y - 1))
            {
                int i = (y * Size + x) * 4;
                c.Px[i] = 18;
                c.Px[i + 1] = 16;
                c.Px[i + 2] = 14;
                c.Px[i + 3] = 230;
            }
        }
    }

    public static byte[] Generate(ItemIconSpec spec, string name)
    {
        var c = new Canvas();
        long seed = Hashing.StableStringHash(name ?? "");
        var head = spec?.Colors ?? Array.Empty<(byte, byte, byte)>();
        var handle = spec != null && spec.Handle.Length > 0 ? spec.Handle : new (byte, byte, byte)[] { (76, 52, 32), (122, 86, 56), (155, 122, 76) };
        int hl = handle.Length - 1;
        switch (spec?.Shape ?? "lump")
        {
            case "stick":
                Line(c, 7, 26, 25, 6, 3f, head.Length > 0 ? head : handle, (head.Length > 0 ? head.Length : handle.Length) - 1);
                break;
            case "pickaxe":
                Line(c, 6, 27, 22, 10, 3f, handle, hl);
                FillPolygon(c, new[] { (5f, 9f), (12f, 4f), (21f, 3f), (29f, 7f), (28f, 12f), (20f, 9f), (13f, 10f), (7f, 14f) }, head, seed);
                break;
            case "axe":
                Line(c, 7, 28, 21, 7, 3f, handle, hl);
                FillPolygon(c, new[] { (17f, 4f), (24f, 2f), (30f, 8f), (29f, 17f), (24f, 15f), (20f, 11f) }, head, seed);
                break;
            case "shovel":
                Line(c, 5, 28, 18, 13, 3f, handle, hl);
                FillPolygon(c, new[] { (16f, 12f), (19f, 6f), (25f, 3f), (29f, 7f), (26f, 13f), (20f, 16f) }, head, seed);
                break;
            case "shard":
                FillPolygon(c, new[] { (8f, 20f), (13f, 7f), (22f, 4f), (26f, 12f), (23f, 22f), (15f, 27f) }, head, seed);
                break;
            case "fiber":
                for (int k = 0; k < 4; k++)
                {
                    float off = k * 3.5f;
                    float prevX = 8 + off, prevY = 27;
                    for (int s = 1; s <= 8; s++)
                    {
                        float y = 27 - s * 2.6f;
                        float x = 8 + off + MathF.Sin(s * 0.9f + k) * 2.2f + s * 0.6f;
                        Line(c, prevX, prevY, x, y, 1.6f, head, head.Length - 1 - (k & 1));
                        prevX = x;
                        prevY = y;
                    }
                }
                break;
            case "ingot":
                FillPolygon(c, new[] { (4f, 19f), (10f, 12f), (28f, 12f), (28f, 18f), (22f, 25f), (4f, 25f) }, head, seed);
                Line(c, 10, 12.6f, 27.5f, 12.6f, 1.2f, head, head.Length - 1); // lit top edge
                break;
            case "helmet":
                FillPolygon(c, new[] { (6f, 22f), (7f, 12f), (12f, 6f), (20f, 6f), (25f, 12f), (26f, 22f), (21f, 22f), (21f, 16f), (11f, 16f), (11f, 22f) }, head, seed);
                break;
            case "chestplate":
                FillPolygon(c, new[] { (4f, 7f), (11f, 4f), (13f, 8f), (19f, 8f), (21f, 4f), (28f, 7f), (26f, 14f), (23f, 13f), (23f, 28f), (9f, 28f), (9f, 13f), (6f, 14f) }, head, seed);
                break;
            case "leggings":
                FillPolygon(c, new[] { (8f, 4f), (24f, 4f), (25f, 28f), (19f, 28f), (17f, 12f), (15f, 12f), (13f, 28f), (7f, 28f) }, head, seed);
                break;
            case "boots":
                FillPolygon(c, new[] { (5f, 10f), (11f, 10f), (11f, 21f), (15f, 22f), (15f, 27f), (3f, 27f), (4f, 21f) }, head, seed);
                FillPolygon(c, new[] { (18f, 10f), (24f, 10f), (24f, 21f), (28f, 22f), (28f, 27f), (16f, 27f), (17f, 21f) }, head, seed + 1);
                break;
            default: // lump
                FillPolygon(c, new[] { (7f, 16f), (10f, 8f), (18f, 5f), (25f, 9f), (27f, 18f), (22f, 26f), (12f, 26f) }, head, seed);
                break;
        }
        if (spec?.Binding is { } bind && spec.Shape is "pickaxe" or "axe" or "shovel")
        {
            // Lashing where head meets handle.
            int bx = spec.Shape == "pickaxe" ? 16 : spec.Shape == "axe" ? 18 : 17;
            int by = spec.Shape == "pickaxe" ? 12 : spec.Shape == "axe" ? 11 : 15;
            for (int i = -2; i <= 2; i++)
            {
                c.Set(bx + i, by - i, bind);
                c.Set(bx + i + 1, by - i, bind);
            }
        }
        Outline(c);
        return c.Px;
    }
}
