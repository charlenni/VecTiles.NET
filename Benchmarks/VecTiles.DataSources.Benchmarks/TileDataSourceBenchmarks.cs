using BenchmarkDotNet.Attributes;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.DataSources.MbTiles;
using VecTiles.DataSources.PmTiles;
using VecTiles.DataSources.VersaTiles;

namespace VecTiles.DataSources.Benchmarks;

/// <summary>
/// Paths of the container files and the benchmark tile set shared by all
/// data source container benchmarks.
/// </summary>
/// <remarks>
/// The benchmark containers follow the naming convention
/// <c>zuerich-{compression}-mvt.{extension}</c>; they were all created from the
/// same MBTiles file and contain MVT vector tiles for zoom levels 0 to 14.
/// The zstd containers are excluded: the data sources do not support zstd
/// decompression yet, and the PMTiles zstd file actually holds gzip compressed
/// tiles, so it is identical to the gzip file. The MBTiles container is only
/// benchmarked with its gzip variant, because the file with the 'none'
/// compression metadata also stores all tiles gzip compressed.
/// </remarks>
internal static class ContainerFiles
{
    // Tiles of the Zuerich region that exist in all containers
    // (all contain MVT vector tiles for zoom levels 0 to 14).
    internal static readonly Tile[] Tiles =
    [
        new Tile(67, 44, 7),
        new Tile(536, 358, 10),
        new Tile(4290, 2868, 13),
        new Tile(8580, 5737, 14),
    ];

    private static readonly Lazy<string> _repoRoot = new(() =>
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "VecTiles.NET.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException(
                $"Repository root (VecTiles.NET.slnx) not found walking up from '{AppContext.BaseDirectory}'");
    });

    internal static string MbTilesPath => Path.Combine(_repoRoot.Value, "Files", "Benchmarks", "zuerich-gzip-mvt.mbtiles");

    internal static string PmTilesPath(string compression) =>
        Path.Combine(_repoRoot.Value, "Files", "Benchmarks", $"zuerich-{compression}-mvt.pmtiles");

    internal static string VersaTilesPath(string compression) =>
        Path.Combine(_repoRoot.Value, "Files", "Benchmarks", $"zuerich-{compression}-mvt.versatiles");

    /// <summary>
    /// Verifies that every benchmark tile is available in the container, so all
    /// benchmarks read the same tiles.
    /// </summary>
    internal static void VerifyTiles(string source, Func<Tile, Task<byte[]?>> getTile)
    {
        foreach (var tile in Tiles)
        {
            if (getTile(tile).GetAwaiter().GetResult() is null)
            {
                throw new InvalidOperationException($"Tile {tile} is not available in {source}");
            }
        }
    }
}

/// <summary>
/// Benchmarks for the tile data source containers: reads the same Zuerich tiles
/// from MBTiles (SQLite), PMTiles and VersaTiles containers of the supported
/// compressions, so all variants can be compared in a single table. The
/// container and its compression are selected together by the
/// <see cref="Container"/> parameter, because not every combination exists
/// (MBTiles files only come in none and gzip, and the 'none' MBTiles file of
/// the benchmark set also stores its tiles gzip compressed); the zstd
/// containers are excluded, because the data sources do not support zstd
/// decompression yet. Each container is opened in the global setup, which also
/// verifies that every benchmark tile is available; the benchmark measures the
/// time and allocations to fetch one tile through
/// <c>ITileDataSource.GetTileAsync</c>. All data sources decompress container
/// compression themselves, so all benchmarks measure the same: the delivery of
/// uncompressed MVT tile data for a tile coordinate.
/// </summary>
[MemoryDiagnoser]
public class TileDataSourceBenchmarks
{
    private ITileDataSource? _dataSource;

    /// <summary>
    /// The container and its compression to read from, matched by the file name
    /// of the container.
    /// </summary>
    [Params("mbtiles-gzip", "pmtiles-none", "pmtiles-gzip", "pmtiles-brotli",
        "versatiles-none", "versatiles-gzip", "versatiles-brotli")]
    public string Container { get; set; } = "pmtiles-gzip";

    /// <summary>
    /// Index into the benchmark tile set; the same tile is read from every container.
    /// </summary>
    [Params(0, 1, 2, 3)]
    public int TileIndex { get; set; }

    /// <summary>
    /// The tile read by the benchmark, selected by <see cref="TileIndex"/>.
    /// </summary>
    public Tile Tile => ContainerFiles.Tiles[TileIndex];

    /// <summary>
    /// Opens the selected container and checks that every benchmark tile is
    /// available in it.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var source = Container switch
        {
            "mbtiles-gzip" => ContainerFiles.MbTilesPath,
            "pmtiles-none" => ContainerFiles.PmTilesPath("none"),
            "pmtiles-gzip" => ContainerFiles.PmTilesPath("gzip"),
            "pmtiles-brotli" => ContainerFiles.PmTilesPath("brotli"),
            "versatiles-none" => ContainerFiles.VersaTilesPath("none"),
            "versatiles-gzip" => ContainerFiles.VersaTilesPath("gzip"),
            "versatiles-brotli" => ContainerFiles.VersaTilesPath("brotli"),
            _ => throw new ArgumentException($"Unknown container '{Container}'", nameof(Container))
        };

        _dataSource = Container switch
        {
            "mbtiles-gzip" => new MbTilesTileDataSource(source),
            "pmtiles-none" or "pmtiles-gzip" or "pmtiles-brotli" => new PmTilesTileDataSource(source),
            _ => new VersaTilesTileDataSource(source)
        };

        ContainerFiles.VerifyTiles(source, _dataSource.GetTileAsync);
    }

    /// <summary>
    /// Releases the resources of the container opened by the setup.
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => (_dataSource as IDisposable)?.Dispose();

    /// <summary>
    /// Reads one benchmark tile from the selected container.
    /// </summary>
    [Benchmark]
    public Task<byte[]?> GetTile() => _dataSource!.GetTileAsync(Tile);
}
