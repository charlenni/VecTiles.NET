using VecTiles.Common.Primitives;
using VecTiles.Converters.MVT;
using VecTiles.Converters.MVT.Pbf;
using VecTiles.DataSources.MbTiles;
using VecTiles.TileDataSources;

using VecTiles.Tests;

namespace VecTiles.Converters.Tests;

/// <summary>
/// Integration tests for <see cref="MvtTileConverter" /> using a real MVT MBTiles file.
/// </summary>
public class MVTConverterTests
{
    readonly string _path = Path.Combine(RepoData.DataFiles, "zurich.mbtiles");

    /// <summary>
    /// Verifies that a Zurich MBTiles tile converted by <see cref="MvtTileConverter" />
    /// yields the expected layers, features and attributes.
    /// </summary>
    [Fact]
    public async Task VectorTileConverterTest()
    {
        var dataSource = new MbTilesTileDataSource(_path, determineZoomLevelsFromTilesTable: true, determineTileRangeFromTilesTable: true);
        var tileConverter = new MvtTileConverter();
        var vectorDataSource = new VectorTileDataSource(dataSource, tileConverter);

        Assert.True(dataSource.Version == "3.15.0");

        var tile = new Tile(8580, 5738, 14);

        var vectorTile = await vectorDataSource.GetVectorTileAsync(tile);

        Assert.NotNull(vectorTile);
        Assert.True(vectorTile.TileId == 183498457);
        Assert.True(vectorTile.IsEmpty == false);
        Assert.True(vectorTile.Layers.Count == 13);
        Assert.True(vectorTile.Layers[10].Name == "water");
        Assert.True(vectorTile.Layers[10].Features.Count == 24);
        Assert.True(vectorTile.Layers[10].Features[0].Attributes.Count == 3);
        Assert.True(vectorTile.Layers[10].Features[0].Attributes.GetNames()[1] == "class");
        Assert.True(vectorTile.Layers[10].Features[0].Attributes.GetValues()[1].ToString() == "lake");
    }

    /// <summary>
    /// Serializes a pbf tile with point features at the given layer coordinates
    /// (default extent) to its binary MVT representation.
    /// </summary>
    private static byte[] BuildPointTileData(params (long X, long Y)[] points)
    {
        static uint ZigZag(long value) => (uint)((value << 1) ^ (value >> 31));

        var layer = new PbfLayer { Name = "test", Version = 2, Extent = 4096 };

        // The geometry command cursor starts at the origin for every feature
        foreach (var (x, y) in points)
        {
            layer.Features.Add(new PbfFeature
            {
                Type = PbfGeomType.Point,
                Geometry = { 9, ZigZag(x), ZigZag(y) },
            });
        }

        var tile = new PbfTile();
        tile.Layers.Add(layer);

        using var stream = new MemoryStream();
        ProtoBuf.Serializer.Serialize(stream, tile);
        return stream.ToArray();
    }

    /// <summary>
    /// Overzoom children of the same data tile are derived from one shared decode: each
    /// child only gets the features of its own tile area, and repeated conversion of the
    /// same child is stable.
    /// </summary>
    [Fact]
    public async Task OverzoomChildrenAreDerivedFromSharedDecode()
    {
        var converter = new MvtTileConverter();
        var providedTile = new Tile(2, 1, 14);

        // Raw layer coordinates: (32, 32) in the 512-space of the parent tile and
        // (448, 448) in it; only one of them lies in each quarter of the parent tile
        var data = BuildPointTileData((256, 256), (3584, 3584));

        var topLeft = await converter.Convert(new Tile(4, 2, 15), providedTile, data);
        var bottomRight = await converter.Convert(new Tile(5, 3, 15), providedTile, data);

        Assert.NotNull(topLeft);
        var topLeftPoint = (NetTopologySuite.Geometries.Point)Assert.Single(topLeft.Layers[0].Features).Geometry;
        Assert.Equal(64, topLeftPoint.Coordinate.X, 6);
        Assert.Equal(64, topLeftPoint.Coordinate.Y, 6);

        Assert.NotNull(bottomRight);
        var bottomRightPoint = (NetTopologySuite.Geometries.Point)Assert.Single(bottomRight.Layers[0].Features).Geometry;
        Assert.Equal(384, bottomRightPoint.Coordinate.X, 6);
        Assert.Equal(384, bottomRightPoint.Coordinate.Y, 6);

        // Repeated conversion of the same child (cache hit on the decoded data tile)
        var repeated = await converter.Convert(new Tile(4, 2, 15), providedTile, data);
        Assert.NotNull(repeated);
        var repeatedPoint = (NetTopologySuite.Geometries.Point)Assert.Single(repeated.Layers[0].Features).Geometry;
        Assert.Equal(64, repeatedPoint.Coordinate.X, 6);
        Assert.Equal(64, repeatedPoint.Coordinate.Y, 6);
    }

    /// <summary>
    /// The conversion of a tile at the zoom of the data is not affected by the overzoom
    /// cache of the converter.
    /// </summary>
    [Fact]
    public async Task DirectConversionIsUnaffectedByOverzoomCache()
    {
        var converter = new MvtTileConverter();
        var tile = new Tile(2, 1, 14);
        var data = BuildPointTileData((256L, 256L));

        var vectorTile = await converter.Convert(tile, tile, data);

        Assert.NotNull(vectorTile);
        Assert.Equal(tile.Id, vectorTile.TileId);
        var point = (NetTopologySuite.Geometries.Point)vectorTile.Layers[0].Features[0].Geometry;
        Assert.Equal(32, point.Coordinate.X, 6);
        Assert.Equal(32, point.Coordinate.Y, 6);
    }
}
