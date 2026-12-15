using PrimalFrontier.Voxel;
using PrimalFrontier.Voxel.Generation;
using PrimalFrontier.Voxel.Meshing;
using PrimalFrontier.Voxel.World;
using Xunit;
using static PrimalFrontier.Voxel.VoxelConstants;

namespace PrimalFrontier.Tests;

public class MeshingTests
{
    private static ChunkColumn[] Neighborhood(System.Func<int, int, ChunkColumn> make)
    {
        var cols = new ChunkColumn[9];
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            cols[(dx + 1) + (dz + 1) * 3] = make(dx, dz);
        return cols;
    }

    private static ChunkColumn EmptyColumn(int cx, int cz)
    {
        var col = new ChunkColumn(cx, cz);
        for (int cy = 0; cy < ChunksPerColumn; cy++) col.Chunks[cy] = new ChunkData(cx, cy, cz);
        return col;
    }

    [Fact]
    public void SingleBlockHasSixQuads()
    {
        var reg = TestData.Registry;
        var cols = Neighborhood((dx, dz) => EmptyColumn(dx, dz));
        cols[4].Chunks[2].Set(10, 10, 10, reg.IdOf("stone"));
        var mesher = new ChunkMesher(reg);
        mesher.LoadNeighborhood(cols, 2);
        mesher.Build(0, 64, 0);
        var opaque = mesher.GetSurface(MeshSurface.Opaque);
        Assert.Equal(24, opaque.VertexCount);
        Assert.Equal(36, opaque.IndexCount);
    }

    [Fact]
    public void FlatLayerIsGreedyMerged()
    {
        var reg = TestData.Registry;
        var cols = Neighborhood((dx, dz) => EmptyColumn(dx, dz));
        ushort stone = reg.IdOf("stone");
        // A full 32x32 floor spanning all 9 columns: only top and bottom faces remain in the centre chunk.
        foreach (var col in cols)
            for (int z = 0; z < ChunkSize; z++)
            for (int x = 0; x < ChunkSize; x++)
                col.Chunks[2].Set(x, 5, z, stone);
        var mesher = new ChunkMesher(reg);
        mesher.LoadNeighborhood(cols, 2);
        mesher.Build(0, 64, 0);
        var opaque = mesher.GetSurface(MeshSurface.Opaque);
        Assert.Equal(2 * 4, opaque.VertexCount); // one merged quad up, one down
    }

    [Fact]
    public void FacesAtChunkBordersAreCulledAgainstNeighbours()
    {
        var reg = TestData.Registry;
        ushort stone = reg.IdOf("stone");
        var cols = Neighborhood((dx, dz) => EmptyColumn(dx, dz));
        cols[4].Chunks[1].Set(31, 0, 0, stone);
        cols[5].Chunks[1].Set(0, 0, 0, stone); // +X neighbour column touches it
        var mesher = new ChunkMesher(reg);
        mesher.LoadNeighborhood(cols, 1);
        mesher.Build(0, 32, 0);
        Assert.Equal(5 * 4, mesher.GetSurface(MeshSurface.Opaque).VertexCount);
    }

    [Fact]
    public void GeneratedTerrainMeshes()
    {
        var reg = TestData.Registry;
        var gen = new WorldGenerator(5, reg);
        var cols = Neighborhood((dx, dz) => gen.GenerateColumn(dx, dz));
        var mesher = new ChunkMesher(reg, 5);
        int totalVerts = 0;
        for (int cy = 0; cy < ChunksPerColumn; cy++)
        {
            if (!ChunkMesher.MightHaveFaces(cols, cy, reg)) continue;
            mesher.LoadNeighborhood(cols, cy);
            mesher.Build(0, cy * ChunkSize, 0);
            for (int s = 0; s < ChunkMesher.SurfaceCount; s++)
            {
                var buf = mesher.GetSurface((MeshSurface)s);
                Assert.Equal(0, buf.IndexCount % 3);
                for (int i = 0; i < buf.IndexCount; i++) Assert.InRange(buf.Indices[i], 0, buf.VertexCount - 1);
                totalVerts += buf.VertexCount;
            }
        }
        Assert.True(totalVerts > 100);
    }
}
