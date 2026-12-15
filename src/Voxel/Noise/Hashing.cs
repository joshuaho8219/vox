using System.Runtime.CompilerServices;

namespace PrimalFrontier.Voxel.Noise;

/// <summary>
/// Deterministic integer hashing used by world generation. Never use string.GetHashCode or
/// System.Random for anything that must be identical across runs or machines.
/// </summary>
public static class Hashing
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong SplitMix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Hash(long seed, int x, int y, int z)
    {
        ulong h = SplitMix((ulong)seed);
        h = SplitMix(h ^ (uint)x);
        h = SplitMix(h ^ ((ulong)(uint)y << 21));
        h = SplitMix(h ^ ((ulong)(uint)z << 42) ^ (uint)z);
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Hash(long seed, int x, int z) => Hash(seed, x, 0x5bd1e995, z);

    /// <summary>Uniform float in [0,1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ToUnit(ulong h) => (h >> 40) * (1.0f / (1 << 24));

    public static float Unit(long seed, int x, int y, int z) => ToUnit(Hash(seed, x, y, z));

    public static float Unit(long seed, int x, int z) => ToUnit(Hash(seed, x, z));

    /// <summary>Stable 64-bit FNV-1a hash of a string (used to turn text seeds into numbers).</summary>
    public static long StableStringHash(string s)
    {
        ulong h = 14695981039346656037UL;
        foreach (char c in s)
        {
            h ^= c;
            h *= 1099511628211UL;
        }
        return (long)SplitMix(h);
    }

    /// <summary>Parses a user-entered seed: integers are used verbatim, any other text is hashed.</summary>
    public static long ParseSeed(string text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0) return 0;
        return long.TryParse(text, out long v) ? v : StableStringHash(text);
    }
}

/// <summary>Small deterministic PRNG (xorshift64*), safe to create per job.</summary>
public struct DeterministicRandom
{
    private ulong _state;

    public DeterministicRandom(ulong seed)
    {
        _state = Hashing.SplitMix(seed) | 1UL;
    }

    public ulong NextULong()
    {
        _state ^= _state >> 12;
        _state ^= _state << 25;
        _state ^= _state >> 27;
        return _state * 2685821657736338717UL;
    }

    public float NextFloat() => Hashing.ToUnit(NextULong());

    /// <summary>Integer in [min, maxExclusive).</summary>
    public int Next(int min, int maxExclusive)
    {
        if (maxExclusive <= min) return min;
        return min + (int)(NextULong() % (ulong)(maxExclusive - min));
    }

    public float Range(float min, float max) => min + (max - min) * NextFloat();
}
