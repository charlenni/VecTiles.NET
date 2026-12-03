using BenchmarkDotNet.Attributes;
using VecTiles.Common.Primitives;
using VecTiles.DataSources.MbTiles;
using VecTiles.DataSources.PmTiles;
using VecTiles.DataSources.VersaTiles;

namespace VecTiles.DataSources.Benchmarks;

/// <summary>
/// Paths of the container files and the benchmark tile set shared by all
/// data source container benchmarks.
/// </summary>
internal static class ContainerFiles
{
    // Tiles of the Zuerich region that exist in all three containers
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

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "VecTiles.NET.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException(
                $"Repository root (VecTiles.NET.sln) not found walking up from '{AppContext.BaseDirectory}'");
    });

    internal static string MbTilesPath => Path.Combine(_repoRoot.Value, "Files", "OpenMapTiles", "zurich.mbtiles");
    internal static string PmTilesPath => Path.Combine(_repoRoot.Value, "Files", "Protomaps", "zuerich.pmtiles");
    internal static string VersaTilesPath => Path.Combine(_repoRoot.Value, "Files", "VersaTiles", "zuerich.versatiles");
}

/// <summary>
/// Benchmarks for the tile data source containers: reads exactly the same
/// vector tiles from an MBTiles (SQLite), a PMTiles and a VersaTiles container
/// of the Zuerich region. Each container is opened once in the global setup,
/// which also verifies that every benchmark tile is available in each
/// container; the benchmarks measure the time and allocations to fetch the
/// tile bytes through <c>ITileDataSource.GetTileAsync</c>.
/// </summary>
[MemoryDiagnoser]
public class TileDataSourceBenchmarks
{
    private MbTilesTileDataSource _mbTiles = null!;
    private PmTilesTileDataSource _pmTiles = null!;
    private VersaTilesTileDataSource _versaTiles = null!;

    /// <summary>
    /// The tile read in the single tile benchmarks, selected by <see cref="TileIndex"/>.
    /// </summary>
    public Tile Tile => ContainerFiles.Tiles[TileIndex];

    /// <summary>
    /// Index into the benchmark tile set; the same tile is read from every container.
    /// </summary>
    [Params(0, 1, 2, 3)]
    public int TileIndex { get; set; }

    /// <summary>
    /// Opens all three containers and checks that every benchmark tile is
    /// available in each of them, so all benchmarks read the same tiles.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _mbTiles = new MbTilesTileDataSource(ContainerFiles.MbTilesPath);
        _pmTiles = new PmTilesTileDataSource(ContainerFiles.PmTilesPath);
        _versaTiles = new VersaTilesTileDataSource(ContainerFiles.VersaTilesPath);

        foreach (var tile in ContainerFiles.Tiles)
        {
            if (_mbTiles.GetTileAsync(tile).GetAwaiter().GetResult() is null)
            {
                throw new InvalidOperationException($"Tile {tile} is not available in {ContainerFiles.MbTilesPath}");
            }

            if (_pmTiles.GetTileAsync(tile).GetAwaiter().GetResult() is null)
            {
                throw new InvalidOperationException($"Tile {tile} is not available in {ContainerFiles.PmTilesPath}");
            }

            if (_versaTiles.GetTileAsync(tile).GetAwaiter().GetResult() is null)
            {
                throw new InvalidOperationException($"Tile {tile} is not available in {ContainerFiles.VersaTilesPath}");
            }
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _pmTiles.Dispose();
        _versaTiles.Dispose();
    }

    /// <summary>
    /// Reads one benchmark tile from the MBTiles (SQLite) container.
    /// </summary>
    [Benchmark]
    public Task<byte[]?> MbTiles() => _mbTiles.GetTileAsync(Tile);

    /// <summary>
    /// Reads one benchmark tile from the PMTiles container.
    /// </summary>
    [Benchmark]
    public Task<byte[]?> PmTiles() => _pmTiles.GetTileAsync(Tile);

    /// <summary>
    /// Reads one benchmark tile from the VersaTiles container.
    /// </summary>
    [Benchmark]
    public Task<byte[]?> VersaTiles() => _versaTiles.GetTileAsync(Tile);
}

/// <summary>
/// Benchmarks that read the whole benchmark tile set (four Zuerich tiles of
/// the zoom levels 7, 10, 13 and 14) once per operation from each container.
/// </summary>
[MemoryDiagnoser]
public class TileDataSourceBatchBenchmarks
{
    private MbTilesTileDataSource _mbTiles = null!;
    private PmTilesTileDataSource _pmTiles = null!;
    private VersaTilesTileDataSource _versaTiles = null!;

    /// <summary>
    /// Opens all three containers and checks that every benchmark tile is
    /// available in each of them, so all benchmarks read the same tiles.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _mbTiles = new MbTilesTileDataSource(ContainerFiles.MbTilesPath);
        _pmTiles = new PmTilesTileDataSource(ContainerFiles.PmTilesPath);
        _versaTiles = new VersaTilesTileDataSource(ContainerFiles.VersaTilesPath);

        foreach (var tile in ContainerFiles.Tiles)
        {
            if (_mbTiles.GetTileAsync(tile).GetAwaiter().GetResult() is null ||
                _pmTiles.GetTileAsync(tile).GetAwaiter().GetResult() is null ||
                _versaTiles.GetTileAsync(tile).GetAwaiter().GetResult() is null)
            {
                throw new InvalidOperationException(
                    $"Tile {tile} is not available in all three containers; "
                    + "the containers must cover the same tiles for the benchmarks.");
            }
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _pmTiles.Dispose();
        _versaTiles.Dispose();
    }

    /// <summary>
    /// Reads all benchmark tiles once from the MBTiles (SQLite) container.
    /// </summary>
    [Benchmark]
    public async Task<int> MbTilesAllTiles()
    {
        var bytes = 0;

        foreach (var tile in ContainerFiles.Tiles)
        {
            bytes += (await _mbTiles.GetTileAsync(tile).ConfigureAwait(false))?.Length ?? 0;
        }

        return bytes;
    }

    /// <summary>
    /// Reads all benchmark tiles once from the PMTiles container.
    /// </summary>
    [Benchmark]
    public async Task<int> PmTilesAllTiles()
    {
        var bytes = 0;

        foreach (var tile in ContainerFiles.Tiles)
        {
            bytes += (await _pmTiles.GetTileAsync(tile).ConfigureAwait(false))?.Length ?? 0;
        }

        return bytes;
    }

    /// <summary>
    /// Reads all benchmark tiles once from the VersaTiles container.
    /// </summary>
    [Benchmark]
    public async Task<int> VersaTilesAllTiles()
    {
        var bytes = 0;

        foreach (var tile in ContainerFiles.Tiles)
        {
            bytes += (await _versaTiles.GetTileAsync(tile).ConfigureAwait(false))?.Length ?? 0;
        }

        return bytes;
    }
}
