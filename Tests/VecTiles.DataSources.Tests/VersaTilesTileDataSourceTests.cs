using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using VecTiles.Common.Enums;
using VecTiles.Common.Primitives;
using VecTiles.DataSources.VersaTiles;
using VecTiles.Tests;

namespace VecTiles.DataSources.Tests;

/// <summary>
/// Tests for the VersaTiles tile data source against containers that are built in memory
/// according to the VersaTiles container format specification v02
/// (see https://github.com/versatiles-org/versatiles-spec/blob/main/v02/readme.md).
/// </summary>
public class VersaTilesTileDataSourceTests : IClassFixture<VersaTilesContainerFixture>
{
    private readonly VersaTilesContainerFixture _fixture;

    public VersaTilesTileDataSourceTests(VersaTilesContainerFixture fixture)
    {
        _fixture = fixture;
    }

    private string GzipContainerPath => _fixture.GzipContainerPath;

    private string BrotliContainerPath => _fixture.BrotliContainerPath;

    [Fact]
    public void ConstructorReadsHeaderOfContainer()
    {
        using var dataSource = new VersaTilesTileDataSource("versatiles://file://" + GzipContainerPath);

        Assert.Equal(4, dataSource.MinZoom);
        Assert.Equal(12, dataSource.MaxZoom);
        Assert.Equal(SourceType.Vector, dataSource.SourceType);
        Assert.Equal(Scheme.Xyz, dataSource.Scheme);
        Assert.Equal(VersaTilesCompression.Gzip, dataSource.Header.Precompression);
        Assert.Equal(VersaTilesTileFormat.Mvt, dataSource.Header.TileFormat);
        Assert.Equal(8.0, dataSource.Header.MinLongitude);
        Assert.Equal(47.0, dataSource.Header.MinLatitude);
        Assert.Equal(9.0, dataSource.Header.MaxLongitude);
        Assert.Equal(48.0, dataSource.Header.MaxLatitude);
        Assert.Equal("VersaTiles Test", dataSource.Name);
        Assert.Equal("(c) Test", dataSource.Attribution);
    }

    [Fact]
    public void ConstructorAcceptsBareFilePath()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath);

        Assert.Equal(GzipContainerPath, dataSource.Source);
        Assert.Equal(12, dataSource.MaxZoom);
    }

    [Fact]
    public void ConstructorThrowsForMissingFile()
    {
        Assert.Throws<FileNotFoundException>(
            () => new VersaTilesTileDataSource("versatiles://file:///does/not/exist.versatiles"));
    }

    [Fact]
    public void ConstructorThrowsForNonVersaTilesFile()
    {
        Assert.Throws<InvalidDataException>(() => new VersaTilesTileDataSource(_fixture.InvalidFilePath));
    }

    [Fact]
    public void ConstructorThrowsWhenZoomRangeDoesNotIntersect()
    {
        Assert.Throws<ArgumentException>(() => new VersaTilesTileDataSource(GzipContainerPath, 13, 22));
    }

    [Fact]
    public void ConstructorRestrictsZoomRange()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath, 5, 10);

        Assert.Equal(5, dataSource.MinZoom);
        Assert.Equal(10, dataSource.MaxZoom);
    }

    [Fact]
    public async Task GetTileAsyncReturnsTileData()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath);

        var data = await dataSource.GetTileAsync(new Tile(536, 358, 10));

        Assert.NotNull(data);
        Assert.NotEmpty(data);
        Assert.Equal(VersaTilesContainerFixture.Blob1, data);
    }

    [Fact]
    public async Task GetTileAsyncReturnsSharedBlobForAllReferencingTiles()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath);

        var first = await dataSource.GetTileAsync(new Tile(536, 358, 10));
        var second = await dataSource.GetTileAsync(new Tile(537, 358, 10));

        // Both tiles reference the same blob in the tile index
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task GetTileAsyncReturnsDecompressedTile()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath);

        var data = await dataSource.GetTileAsync(new Tile(536, 358, 10));

        Assert.NotNull(data);
        // The tiles of the container are gzip compressed: without decompression they
        // would start with the gzip magic number 0x1f8b
        Assert.NotEqual(0x1f, data[0]);
    }

    [Fact]
    public async Task GetTileAsyncReadsTilesOfDifferentBlocks()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath);

        // Tiles of three different blocks: block column 2/row 1 at zoom level 10,
        // block column 5/row 3 at zoom level 12 and block column 0/row 0 at zoom level 4
        var tile10 = await dataSource.GetTileAsync(new Tile(536, 358, 10));
        var tile12 = await dataSource.GetTileAsync(new Tile(1293, 968, 12));
        var tile4 = await dataSource.GetTileAsync(new Tile(8, 5, 4));

        Assert.NotNull(tile10);
        Assert.NotNull(tile12);
        Assert.NotNull(tile4);
        Assert.Equal(VersaTilesContainerFixture.Blob1, tile10);
        Assert.Equal(VersaTilesContainerFixture.Blob2, tile12);
        Assert.Equal(VersaTilesContainerFixture.Blob3, tile4);
    }

    [Fact]
    public async Task GetTileAsyncReturnsNullForTileWithoutBlob()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath);

        // The tile lies within the tile range of the block, but its tile index entry has length 0
        var data = await dataSource.GetTileAsync(new Tile(538, 358, 10));

        Assert.Null(data);
    }

    [Fact]
    public async Task GetTileAsyncReturnsNullForTileOutsideOfBlocks()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath);

        // A tile of a block that is not stored, a tile outside of the tile range of
        // a stored block and a tile above the maximum zoom of the container
        var unknownBlock = await dataSource.GetTileAsync(new Tile(0, 0, 10));
        var outsideRange = await dataSource.GetTileAsync(new Tile(535, 358, 10));
        var aboveMaxZoom = await dataSource.GetTileAsync(new Tile(0, 0, 13));

        Assert.Null(unknownBlock);
        Assert.Null(outsideRange);
        Assert.Null(aboveMaxZoom);
    }

    [Fact]
    public async Task GetTileAsyncDecompressesBrotliPrecompressedTiles()
    {
        using var dataSource = new VersaTilesTileDataSource(BrotliContainerPath);

        Assert.Equal(VersaTilesCompression.Brotli, dataSource.Header.Precompression);

        var data = await dataSource.GetTileAsync(new Tile(536, 358, 10));

        Assert.NotNull(data);
        Assert.Equal(VersaTilesContainerFixture.Blob1, data);
    }

    [Fact]
    public void CenterComesFromMetadata()
    {
        using var dataSource = new VersaTilesTileDataSource(GzipContainerPath);

        Assert.Equal(8.5f, dataSource.Center[0], 4);
        Assert.Equal(47.3f, dataSource.Center[1], 4);
        Assert.Equal(10f, dataSource.CenterZoom);
    }

    [Fact]
    public void CenterFallsBackToMidpointOfBoundingBox()
    {
        var path = _fixture.WriteContainer(
            "no-center.versatiles", VersaTilesTileFormat.Mvt, VersaTilesCompression.Gzip,
            VersaTilesContainerFixture.BoundingBox,
            metadataJson: "{\"name\":\"No Center\"}",
            blocks: [VersaTilesContainerFixture.BlockA]);

        using var dataSource = new VersaTilesTileDataSource(path);

        Assert.Equal(8.5f, dataSource.Center[0], 4);
        Assert.Equal(47.5f, dataSource.Center[1], 4);
        Assert.Null(dataSource.CenterZoom);
    }

    [Fact]
    public void HeaderRejectsReservedTileFormat()
    {
        var header = new byte[VersaTilesHeader.Length];
        Encoding.ASCII.GetBytes(VersaTilesHeader.Magic).CopyTo(header, 0);
        header[14] = 0x99;

        Assert.Throws<InvalidDataException>(() => VersaTilesHeader.Parse(header));
    }

    [Fact]
    public void HeaderRejectsReservedPrecompression()
    {
        var header = new byte[VersaTilesHeader.Length];
        Encoding.ASCII.GetBytes(VersaTilesHeader.Magic).CopyTo(header, 0);
        header[15] = 9;

        Assert.Throws<InvalidDataException>(() => VersaTilesHeader.Parse(header));
    }

    [Fact]
    public void HeaderRejectsInvalidZoomRange()
    {
        var header = new byte[VersaTilesHeader.Length];
        Encoding.ASCII.GetBytes(VersaTilesHeader.Magic).CopyTo(header, 0);
        header[16] = 10;
        header[17] = 5;

        Assert.Throws<InvalidDataException>(() => VersaTilesHeader.Parse(header));
    }

    [Fact]
    public void BlockIndexRejectsDuplicateEntries()
    {
        var entry = new byte[VersaTilesBlockIndex.EntryLength];
        entry[0] = 10;
        BinaryPrimitives.WriteUInt32BigEndian(entry.AsSpan(1), 2);
        BinaryPrimitives.WriteUInt32BigEndian(entry.AsSpan(5), 1);

        var data = CompressBrotli([.. entry, .. entry]);

        Assert.Throws<InvalidDataException>(() => VersaTilesBlockIndex.Deserialize(data));
    }

    [Fact]
    public void BlockIndexRejectsInvalidTileRange()
    {
        var entry = new byte[VersaTilesBlockIndex.EntryLength];
        entry[0] = 10;
        BinaryPrimitives.WriteUInt32BigEndian(entry.AsSpan(1), 2);
        BinaryPrimitives.WriteUInt32BigEndian(entry.AsSpan(5), 1);
        entry[9] = 26; // col_min
        entry[11] = 24; // col_max below col_min

        Assert.Throws<InvalidDataException>(() =>
            VersaTilesBlockIndex.Deserialize(CompressBrotli(entry)));
    }

    private static byte[] CompressBrotli(byte[] data)
    {
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionMode.Compress))
            brotli.Write(data);
        return output.ToArray();
    }
}

/// <summary>
/// Tests for the VersaTiles tile data source against the Zuerich.versatiles test container
/// (MVT vector tiles, brotli precompressed, zoom levels 0 to 14).
/// </summary>
public class VersaTilesContainerTests
{
    private static string ContainerPath => Path.Combine(RepoData.VersaTilesFiles, "zuerich.versatiles");

    [Fact]
    public void ConstructorReadsHeaderOfContainer()
    {
        using var dataSource = new VersaTilesTileDataSource("versatiles://file://" + ContainerPath);

        Assert.Equal(0, dataSource.MinZoom);
        Assert.Equal(14, dataSource.MaxZoom);
        Assert.Equal(SourceType.Vector, dataSource.SourceType);
        Assert.Equal(Scheme.Xyz, dataSource.Scheme);
        Assert.Equal(VersaTilesCompression.Brotli, dataSource.Header.Precompression);
        Assert.Equal(VersaTilesTileFormat.Mvt, dataSource.Header.TileFormat);
        Assert.Equal(8.169, dataSource.Header.MinLongitude, 3);
        Assert.Equal(47.156, dataSource.Header.MinLatitude, 3);
        Assert.Equal(8.9009, dataSource.Header.MaxLongitude, 3);
        Assert.Equal(47.575, dataSource.Header.MaxLatitude, 3);
        Assert.False(string.IsNullOrEmpty(dataSource.Name));
    }

    [Fact]
    public void ConstructorAcceptsBareFilePath()
    {
        using var dataSource = new VersaTilesTileDataSource(ContainerPath);

        Assert.Equal(ContainerPath, dataSource.Source);
        Assert.Equal(14, dataSource.MaxZoom);
    }

    [Fact]
    public void FactoryCreatesVersaTilesSource()
    {
        using var dataSource = Assert.IsType<VersaTilesTileDataSource>(
            DefaultTileDataSourceFactory.CreateTileDataSource(["versatiles://" + ContainerPath]));

        Assert.Equal(14, dataSource.MaxZoom);
    }

    [Fact]
    public void ConstructorThrowsForMissingFile()
    {
        Assert.Throws<FileNotFoundException>(
            () => new VersaTilesTileDataSource("versatiles://file:///does/not/exist.versatiles"));
    }

    [Fact]
    public void ConstructorThrowsForNonVersaTilesFile()
    {
        var notVersaTiles = Path.Combine(RepoData.VersaTilesFiles, "versatiles-en-style.json");

        Assert.Throws<InvalidDataException>(() => new VersaTilesTileDataSource(notVersaTiles));
    }

    [Fact]
    public void ConstructorThrowsWhenZoomRangeDoesNotIntersect()
    {
        Assert.Throws<ArgumentException>(() => new VersaTilesTileDataSource(ContainerPath, 15, 22));
    }

    [Theory]
    [InlineData(10, 536, 358)] // Zurich main station area
    [InlineData(14, 8580, 5734)]
    public async Task GetTileAsyncReturnsTileData(int zoom, int x, int y)
    {
        using var dataSource = new VersaTilesTileDataSource(ContainerPath);

        var data = await dataSource.GetTileAsync(new Tile(x, y, zoom));

        Assert.NotNull(data);
        Assert.True(data.Length > 0);
    }

    [Theory]
    [InlineData(10, 536, 358)]
    [InlineData(14, 8580, 5734)]
    public async Task GetTileAsyncReturnsDecompressedMvtTile(int zoom, int x, int y)
    {
        using var dataSource = new VersaTilesTileDataSource(ContainerPath);

        var data = await dataSource.GetTileAsync(new Tile(x, y, zoom));

        Assert.NotNull(data);
        // The tiles of the test container are brotli compressed: brotli streams start
        // with a byte holding a window size of at least 22 bits (0x1b for the highest
        // quality), a plain MVT tile starts with a protobuf field tag of a layer message
        Assert.True(data[0] > 0);
        Assert.NotEqual(0x1b, data[0]);
    }

    [Fact]
    public async Task GetTileAsyncReturnsNullForTileOutsideOfContainer()
    {
        using var dataSource = new VersaTilesTileDataSource(ContainerPath);

        // Tile in the Gulf of Guinea, far outside of the Zurich container
        var data = await dataSource.GetTileAsync(new Tile(0, 0, 10));

        Assert.Null(data);
    }

    [Fact]
    public async Task GetTileAsyncReturnsNullForTileAboveMaxZoom()
    {
        using var dataSource = new VersaTilesTileDataSource(ContainerPath);

        var data = await dataSource.GetTileAsync(new Tile(0, 0, 15));

        Assert.Null(data);
    }

    [Fact]
    public void CenterLiesWithinTheBoundingBoxOfTheHeader()
    {
        using var dataSource = new VersaTilesTileDataSource(ContainerPath);

        if (dataSource.Center.Length == 0)
        {
            // The container provides no center; the data source leaves it empty
            Assert.Null(dataSource.CenterZoom);
            return;
        }

        Assert.InRange(dataSource.Center[0], 8.169f, 8.9009f);
        Assert.InRange(dataSource.Center[1], 47.156f, 47.575f);
    }
}
