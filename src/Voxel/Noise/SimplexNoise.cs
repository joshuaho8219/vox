using System;
using System.Runtime.CompilerServices;

namespace PrimalFrontier.Voxel.Noise;

/// <summary>
/// Seeded 2D/3D simplex gradient noise (after Gustavson's reference implementation).
/// Output is roughly in [-1, 1]. Instances are immutable and thread-safe.
/// </summary>
public sealed class SimplexNoise
{
    private const float F2 = 0.36602540378f; // 0.5*(sqrt(3)-1)
    private const float G2 = 0.2113248654f;  // (3-sqrt(3))/6
    private const float F3 = 1f / 3f;
    private const float G3 = 1f / 6f;

    private static readonly sbyte[] Grad3 =
    {
        1, 1, 0, -1, 1, 0, 1, -1, 0, -1, -1, 0,
        1, 0, 1, -1, 0, 1, 1, 0, -1, -1, 0, -1,
        0, 1, 1, 0, -1, 1, 0, 1, -1, 0, -1, -1,
    };

    private readonly byte[] _perm = new byte[512];
    private readonly byte[] _permMod12 = new byte[512];

    public SimplexNoise(long seed)
    {
        var p = new byte[256];
        for (int i = 0; i < 256; i++) p[i] = (byte)i;
        var rng = new DeterministicRandom((ulong)seed);
        for (int i = 255; i > 0; i--)
        {
            int j = (int)(rng.NextULong() % (ulong)(i + 1));
            (p[i], p[j]) = (p[j], p[i]);
        }
        for (int i = 0; i < 512; i++)
        {
            _perm[i] = p[i & 255];
            _permMod12[i] = (byte)(_perm[i] % 12);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FastFloor(float x)
    {
        int xi = (int)x;
        return x < xi ? xi - 1 : xi;
    }

    public float Sample(float x, float y)
    {
        float s = (x + y) * F2;
        int i = FastFloor(x + s);
        int j = FastFloor(y + s);
        float t = (i + j) * G2;
        float x0 = x - (i - t);
        float y0 = y - (j - t);
        int i1, j1;
        if (x0 > y0) { i1 = 1; j1 = 0; } else { i1 = 0; j1 = 1; }
        float x1 = x0 - i1 + G2;
        float y1 = y0 - j1 + G2;
        float x2 = x0 - 1f + 2f * G2;
        float y2 = y0 - 1f + 2f * G2;
        int ii = i & 255;
        int jj = j & 255;

        float n = 0f;
        float t0 = 0.5f - x0 * x0 - y0 * y0;
        if (t0 > 0)
        {
            int g = _permMod12[ii + _perm[jj]] * 3;
            t0 *= t0;
            n += t0 * t0 * (Grad3[g] * x0 + Grad3[g + 1] * y0);
        }
        float t1 = 0.5f - x1 * x1 - y1 * y1;
        if (t1 > 0)
        {
            int g = _permMod12[ii + i1 + _perm[jj + j1]] * 3;
            t1 *= t1;
            n += t1 * t1 * (Grad3[g] * x1 + Grad3[g + 1] * y1);
        }
        float t2 = 0.5f - x2 * x2 - y2 * y2;
        if (t2 > 0)
        {
            int g = _permMod12[ii + 1 + _perm[jj + 1]] * 3;
            t2 *= t2;
            n += t2 * t2 * (Grad3[g] * x2 + Grad3[g + 1] * y2);
        }
        return 70f * n;
    }

    public float Sample(float x, float y, float z)
    {
        float s = (x + y + z) * F3;
        int i = FastFloor(x + s);
        int j = FastFloor(y + s);
        int k = FastFloor(z + s);
        float t = (i + j + k) * G3;
        float x0 = x - (i - t);
        float y0 = y - (j - t);
        float z0 = z - (k - t);
        int i1, j1, k1, i2, j2, k2;
        if (x0 >= y0)
        {
            if (y0 >= z0) { i1 = 1; j1 = 0; k1 = 0; i2 = 1; j2 = 1; k2 = 0; }
            else if (x0 >= z0) { i1 = 1; j1 = 0; k1 = 0; i2 = 1; j2 = 0; k2 = 1; }
            else { i1 = 0; j1 = 0; k1 = 1; i2 = 1; j2 = 0; k2 = 1; }
        }
        else
        {
            if (y0 < z0) { i1 = 0; j1 = 0; k1 = 1; i2 = 0; j2 = 1; k2 = 1; }
            else if (x0 < z0) { i1 = 0; j1 = 1; k1 = 0; i2 = 0; j2 = 1; k2 = 1; }
            else { i1 = 0; j1 = 1; k1 = 0; i2 = 1; j2 = 1; k2 = 0; }
        }
        float x1 = x0 - i1 + G3, y1 = y0 - j1 + G3, z1 = z0 - k1 + G3;
        float x2 = x0 - i2 + 2f * G3, y2 = y0 - j2 + 2f * G3, z2 = z0 - k2 + 2f * G3;
        float x3 = x0 - 1f + 3f * G3, y3 = y0 - 1f + 3f * G3, z3 = z0 - 1f + 3f * G3;
        int ii = i & 255, jj = j & 255, kk = k & 255;

        float n = 0f;
        float t0 = 0.6f - x0 * x0 - y0 * y0 - z0 * z0;
        if (t0 > 0)
        {
            int g = _permMod12[ii + _perm[jj + _perm[kk]]] * 3;
            t0 *= t0;
            n += t0 * t0 * (Grad3[g] * x0 + Grad3[g + 1] * y0 + Grad3[g + 2] * z0);
        }
        float t1 = 0.6f - x1 * x1 - y1 * y1 - z1 * z1;
        if (t1 > 0)
        {
            int g = _permMod12[ii + i1 + _perm[jj + j1 + _perm[kk + k1]]] * 3;
            t1 *= t1;
            n += t1 * t1 * (Grad3[g] * x1 + Grad3[g + 1] * y1 + Grad3[g + 2] * z1);
        }
        float t2 = 0.6f - x2 * x2 - y2 * y2 - z2 * z2;
        if (t2 > 0)
        {
            int g = _permMod12[ii + i2 + _perm[jj + j2 + _perm[kk + k2]]] * 3;
            t2 *= t2;
            n += t2 * t2 * (Grad3[g] * x2 + Grad3[g + 1] * y2 + Grad3[g + 2] * z2);
        }
        float t3 = 0.6f - x3 * x3 - y3 * y3 - z3 * z3;
        if (t3 > 0)
        {
            int g = _permMod12[ii + 1 + _perm[jj + 1 + _perm[kk + 1]]] * 3;
            t3 *= t3;
            n += t3 * t3 * (Grad3[g] * x3 + Grad3[g + 1] * y3 + Grad3[g + 2] * z3);
        }
        return 32f * n;
    }
}

/// <summary>Fractal Brownian motion layered on <see cref="SimplexNoise"/>.</summary>
public sealed class FractalNoise
{
    private readonly SimplexNoise[] _octaves;
    private readonly float[] _offsets; // per-octave x/y/z offsets so lattice points never line up with the origin
    private readonly float _frequency;
    private readonly float _lacunarity;
    private readonly float _gain;
    private readonly float _normalizer;
    public bool Ridged { get; }

    public FractalNoise(long seed, int octaves, float frequency, float lacunarity = 2f, float gain = 0.5f, bool ridged = false)
    {
        _octaves = new SimplexNoise[Math.Max(1, octaves)];
        _offsets = new float[_octaves.Length * 3];
        for (int i = 0; i < _octaves.Length; i++)
        {
            ulong octaveSeed = Hashing.SplitMix((ulong)seed + (ulong)i * 0x632BE59BD9B4E019UL);
            _octaves[i] = new SimplexNoise((long)octaveSeed);
            var rng = new DeterministicRandom(octaveSeed ^ 0xD1B54A32D192ED03UL);
            for (int k = 0; k < 3; k++) _offsets[i * 3 + k] = rng.Range(-1000f, 1000f);
        }
        _frequency = frequency;
        _lacunarity = lacunarity;
        _gain = gain;
        Ridged = ridged;
        float amp = 1f, total = 0f;
        for (int i = 0; i < _octaves.Length; i++) { total += amp; amp *= gain; }
        _normalizer = 1f / total;
    }

    /// <summary>Returns a value roughly in [-1,1] (ridged: [0,1]).</summary>
    public float Sample(float x, float z)
    {
        float freq = _frequency, amp = 1f, sum = 0f;
        for (int i = 0; i < _octaves.Length; i++)
        {
            float n = _octaves[i].Sample(x * freq + _offsets[i * 3], z * freq + _offsets[i * 3 + 2]);
            if (Ridged)
            {
                n = 1f - MathF.Abs(n);
                n *= n;
            }
            sum += n * amp;
            freq *= _lacunarity;
            amp *= _gain;
        }
        return sum * _normalizer;
    }

    public float Sample(float x, float y, float z)
    {
        float freq = _frequency, amp = 1f, sum = 0f;
        for (int i = 0; i < _octaves.Length; i++)
        {
            float n = _octaves[i].Sample(x * freq + _offsets[i * 3], y * freq + _offsets[i * 3 + 1], z * freq + _offsets[i * 3 + 2]);
            if (Ridged)
            {
                n = 1f - MathF.Abs(n);
                n *= n;
            }
            sum += n * amp;
            freq *= _lacunarity;
            amp *= _gain;
        }
        return sum * _normalizer;
    }
}
