using System;
using PrimalFrontier.Voxel.Noise;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Voxel.Generation;

/// <summary>Surface category chosen per column (a precursor of the Phase 6 biome system).</summary>
public enum SurfaceBiome : byte
{
    Ocean = 0,
    Beach = 1,
    Grassland = 2,
    TemperateForest = 3,
    BirchForest = 4,
    BorealForest = 5,
    Desert = 6,
    Mountains = 7,
    SnowyPeaks = 8,
}

/// <summary>Climate and shape values for one x,z position. Pure function of seed and position.</summary>
public struct TerrainSample
{
    public int Height;
    public float Continentalness;
    public float Erosion;
    public float PeaksValleys;
    public float Temperature; // ~ -1 cold .. 1 hot (altitude adjusted)
    public float Humidity;    // ~ -1 dry .. 1 wet
    public float Forest;      // tree density factor 0..1
    public SurfaceBiome Biome;
}

/// <summary>
/// Multi-layer noise terrain: continentalness decides ocean vs land, erosion flattens or roughens,
/// ridged "peaks" noise builds mountain ranges, and detail noise adds hills. All methods are pure and thread-safe.
/// </summary>
public sealed class TerrainShaper
{
    private readonly FractalNoise _continental;
    private readonly FractalNoise _erosion;
    private readonly FractalNoise _peaks;
    private readonly FractalNoise _hills;
    private readonly FractalNoise _detail;
    private readonly FractalNoise _warpX;
    private readonly FractalNoise _warpZ;
    private readonly FractalNoise _temperature;
    private readonly FractalNoise _humidity;
    private readonly FractalNoise _forest;

    // (noise value, height offset from sea level) control points.
    private static readonly float[] ContinentX = { -1.0f, -0.55f, -0.30f, -0.16f, -0.06f, 0.05f, 0.25f, 0.5f, 1.0f };
    private static readonly float[] ContinentY = { -48f, -38f, -20f, -6f, 1f, 5f, 14f, 26f, 40f };

    public TerrainShaper(long seed)
    {
        long S(int i) => (long)Hashing.SplitMix((ulong)seed ^ (0xA24BAED4963EE407UL * (ulong)(i + 1)));
        _continental = new FractalNoise(S(1), 5, 1f / 1600f, 2f, 0.5f);
        _erosion = new FractalNoise(S(2), 4, 1f / 900f, 2f, 0.5f);
        _peaks = new FractalNoise(S(3), 5, 1f / 520f, 2.05f, 0.47f, ridged: true);
        _hills = new FractalNoise(S(4), 4, 1f / 180f, 2f, 0.5f);
        _detail = new FractalNoise(S(5), 3, 1f / 40f, 2f, 0.5f);
        _warpX = new FractalNoise(S(6), 3, 1f / 400f);
        _warpZ = new FractalNoise(S(7), 3, 1f / 400f);
        _temperature = new FractalNoise(S(8), 4, 1f / 2200f);
        _humidity = new FractalNoise(S(9), 4, 1f / 1800f);
        _forest = new FractalNoise(S(10), 3, 1f / 260f);
    }

    public static float Spline(float x, float[] xs, float[] ys)
    {
        if (x <= xs[0]) return ys[0];
        for (int i = 1; i < xs.Length; i++)
        {
            if (x <= xs[i])
            {
                float t = (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
                t = t * t * (3f - 2f * t); // smooth segments
                return ys[i - 1] + (ys[i] - ys[i - 1]) * t;
            }
        }
        return ys[^1];
    }

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public TerrainSample Sample(int x, int z)
    {
        float wx = x + _warpX.Sample(x, z) * 60f;
        float wz = z + _warpZ.Sample(x, z) * 60f;

        float c = _continental.Sample(wx, wz) * 1.35f;
        float e = _erosion.Sample(wx, wz);
        float pv = _peaks.Sample(wx, wz); // 0..1, ridges near 1
        float hills = _hills.Sample(wx, wz);
        float detail = _detail.Sample(x, z);

        float baseOffset = Spline(c, ContinentX, ContinentY);

        // Inland factor: mountains and hills only rise away from coasts.
        float inland = SmoothStep(-0.05f, 0.35f, c);
        // Low erosion => rugged. Map e in [-1,1] to ruggedness in [0,1].
        float rugged = SmoothStep(0.35f, -0.45f, e);

        float mountain = MathF.Pow(Math.Max(0f, pv - 0.25f) / 0.75f, 1.6f) * 175f * rugged * inland;
        float hillAmp = (8f + 22f * rugged) * SmoothStep(-0.2f, 0.15f, c);
        float hillH = hills * hillAmp;
        float detailH = detail * (1.5f + 3f * rugged) * SmoothStep(-0.25f, 0.0f, c);

        float h = SeaLevel + baseOffset + mountain + hillH + detailH;
        int height = (int)MathF.Floor(Math.Clamp(h, 8f, WorldHeight - 40f));

        float altitude = Math.Max(0, height - SeaLevel);
        float temp = _temperature.Sample(x, z) * 1.2f - altitude / 150f;
        float hum = _humidity.Sample(x, z) * 1.2f;
        float forest = Math.Clamp(_forest.Sample(x, z) * 0.9f + 0.35f + hum * 0.35f, 0f, 1f);

        var s = new TerrainSample
        {
            Height = height,
            Continentalness = c,
            Erosion = e,
            PeaksValleys = pv,
            Temperature = temp,
            Humidity = hum,
            Forest = forest,
        };
        s.Biome = ClassifyBiome(in s);
        return s;
    }

    private static SurfaceBiome ClassifyBiome(in TerrainSample s)
    {
        if (s.Height < SeaLevel - 1) return SurfaceBiome.Ocean;
        if (s.Height <= SeaLevel + 2 && s.Continentalness < 0.05f) return SurfaceBiome.Beach;
        if (s.Height > SeaLevel + 125 || (s.Height > SeaLevel + 85 && s.Temperature < -0.55f)) return SurfaceBiome.SnowyPeaks;
        if (s.Height > SeaLevel + 75) return SurfaceBiome.Mountains;
        if (s.Temperature > 0.45f && s.Humidity < -0.1f) return SurfaceBiome.Desert;
        if (s.Temperature < -0.35f) return SurfaceBiome.BorealForest;
        if (s.Forest < 0.42f) return SurfaceBiome.Grassland;
        if (s.Humidity > 0.25f && s.Temperature < 0.1f) return SurfaceBiome.BirchForest;
        return SurfaceBiome.TemperateForest;
    }
}
