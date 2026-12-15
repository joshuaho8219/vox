using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.World;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Voxel.Storage;

/// <summary>
/// Binary encoding of one chunk column. Blocks are written through a per-column palette of block
/// <b>names</b>, so content can be added or reordered without breaking saves; chunks are uniform or
/// run-length encoded; the whole blob is Deflate-compressed.
///
/// Layout (before compression), little endian:
///   u32 magic 'PFC1', u16 version, i32 cx, i32 cz,
///   u16 paletteCount, paletteCount x (u8 length, UTF-8 name),
///   1024 x i16 heightmap, 1024 x u8 biomes, u8 topChunk,
///   16 x chunk: u8 kind (0 = uniform: u16 palette index; 1 = RLE: u32 runCount, runCount x (u16 index, u16 length)).
/// </summary>
public static class ColumnSerializer
{
    public const uint Magic = 0x31434650; // "PFC1"
    public const ushort Version = 1;

    public static byte[] Serialize(ChunkColumn col, BlockRegistry reg)
    {
        // Build the palette from the blocks actually present.
        // Palette: block id -> index, as a flat array (a dictionary lookup per block is ~4x slower).
        var paletteIndex = new ushort[reg.Count];
        Array.Fill(paletteIndex, ushort.MaxValue);
        var palette = new List<ushort>();
        void Use(ushort id)
        {
            if (paletteIndex[id] != ushort.MaxValue) return;
            paletteIndex[id] = (ushort)palette.Count;
            palette.Add(id);
        }
        foreach (var c in col.Chunks)
        {
            if (c.IsUniform)
            {
                Use(c.UniformBlock);
                continue;
            }
            var blocks = c.RawBlocks;
            ushort last = ushort.MaxValue;
            for (int i = 0; i < blocks.Length; i++)
            {
                ushort id = blocks[i];
                if (id == last) continue;
                last = id;
                Use(id);
            }
        }

        using var raw = new MemoryStream();
        using (var w = new BinaryWriter(raw, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Magic);
            w.Write(Version);
            w.Write(col.CX);
            w.Write(col.CZ);
            w.Write((ushort)palette.Count);
            foreach (ushort id in palette)
            {
                byte[] name = Encoding.UTF8.GetBytes(reg[id].Name);
                w.Write((byte)name.Length);
                w.Write(name);
            }
            foreach (short h in col.HeightMap) w.Write(h);
            w.Write(col.Biomes);
            w.Write((byte)col.TopChunk);
            foreach (var c in col.Chunks)
            {
                if (c.IsUniform)
                {
                    w.Write((byte)0);
                    w.Write(paletteIndex[c.UniformBlock]);
                    continue;
                }
                w.Write((byte)1);
                var blocks = c.RawBlocks;
                long countPos = raw.Position;
                w.Write(0u);
                uint runs = 0;
                int i = 0;
                while (i < blocks.Length)
                {
                    ushort id = blocks[i];
                    int len = 1;
                    while (i + len < blocks.Length && blocks[i + len] == id && len < ushort.MaxValue) len++;
                    w.Write(paletteIndex[id]);
                    w.Write((ushort)len);
                    runs++;
                    i += len;
                }
                long end = raw.Position;
                raw.Position = countPos;
                w.Write(runs);
                raw.Position = end;
            }
        }

        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            raw.WriteTo(deflate);
        return compressed.ToArray();
    }

    /// <summary>Decodes a blob. Block names missing from the registry become air (reported via <paramref name="unknown"/>).</summary>
    public static ChunkColumn Deserialize(byte[] blob, BlockRegistry reg, List<string> unknown = null)
    {
        using var input = new MemoryStream(blob);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var r = new BinaryReader(deflate, Encoding.UTF8);
        if (r.ReadUInt32() != Magic) throw new InvalidDataException("Not a column blob");
        ushort version = r.ReadUInt16();
        if (version > Version) throw new InvalidDataException($"Column format {version} is newer than supported {Version}");
        int cx = r.ReadInt32(), cz = r.ReadInt32();
        int paletteCount = r.ReadUInt16();
        var map = new ushort[paletteCount];
        for (int i = 0; i < paletteCount; i++)
        {
            string name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
            if (reg.TryGet(name, out var def)) map[i] = def.Id;
            else
            {
                map[i] = 0;
                unknown?.Add(name);
            }
        }
        var col = new ChunkColumn(cx, cz);
        for (int i = 0; i < col.HeightMap.Length; i++) col.HeightMap[i] = r.ReadInt16();
        byte[] biomes = r.ReadBytes(col.Biomes.Length);
        Array.Copy(biomes, col.Biomes, biomes.Length);
        col.TopChunk = r.ReadByte();
        for (int cy = 0; cy < ChunksPerColumn; cy++)
        {
            byte kind = r.ReadByte();
            if (kind == 0)
            {
                col.Chunks[cy] = new ChunkData(cx, cy, cz, map[r.ReadUInt16()]);
                continue;
            }
            if (kind != 1) throw new InvalidDataException($"Unknown chunk encoding {kind}");
            var chunk = new ChunkData(cx, cy, cz);
            chunk.EnsureArray();
            var blocks = chunk.RawBlocks;
            uint runs = r.ReadUInt32();
            int pos = 0;
            for (uint k = 0; k < runs; k++)
            {
                ushort id = map[r.ReadUInt16()];
                int len = r.ReadUInt16();
                if (pos + len > blocks.Length) throw new InvalidDataException("Run overflows chunk");
                Array.Fill(blocks, id, pos, len);
                pos += len;
            }
            if (pos != blocks.Length) throw new InvalidDataException("Chunk data truncated");
            chunk.Compact();
            col.Chunks[cy] = chunk;
        }
        return col;
    }
}
