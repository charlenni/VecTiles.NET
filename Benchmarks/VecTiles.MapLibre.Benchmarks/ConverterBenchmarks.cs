using BenchmarkDotNet.Attributes;
using VecTiles.Common.Primitives;
using VecTiles.Converters.MLT;
using VecTiles.Converters.MVT;
using VecTiles.DataSources.MbTiles;
using VecTiles.DataSources.PmTiles;

namespace VecTiles.MapLibre.Benchmarks;

/// <summary>
/// Benchmarks comparing MVT and MLT vector tile conversion: reads the same
/// Zuerich tiles as raw MVT from an OpenMapTiles MBTiles container and as raw
/// MLT from a MapLibre Tiles PMTiles container in the global setup and converts
/// them with the <see cref="MvtTileConverter"/> and the <see cref="MltTileConverter"/>
/// into transcoded <c>VectorTile</c>s.
/// </summary>
/// <remarks>
/// The MVT and MLT sources are different providers (OpenMapTiles vs. MapLibre
/// Tiles), so the tile contents are similar but not identical; the comparison
/// measures the conversion cost per format for equivalent Zuerich tiles.
/// </remarks>
[MemoryDiagnoser]
public class ConverterBenchmarks
{
    // Zuerich tiles that exist in both the MVT (OpenMapTiles) and the MLT
    // (MapLibre Tiles) source; both contain vector tiles for zoom levels 0 to 14.
    private static readonly Tile[] _tiles =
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

    private static string MvtSourcePath => Path.Combine(_repoRoot.Value, "Files", "Benchmarks", "zuerich-gzip-mvt.mbtiles");
    private static string MltSourcePath => Path.Combine(_repoRoot.Value, "Files", "Benchmarks", "zuerich-gzip-mlt.mbtiles");

    private readonly MvtTileConverter _mvtConverter = new();
    private readonly MltTileConverter _mltConverter = new();

    private byte[]?[] _mvtData = new byte[]?[_tiles.Length];
    private byte[]?[] _mltData = new byte[]?[_tiles.Length];

    /// <summary>
    /// Index into the benchmark tile set; the same Zuerich tile is converted
    /// from MVT and from MLT.
    /// </summary>
    [Params(0, 1, 2, 3)]
    public int TileIndex { get; set; }

    /// <summary>
    /// Reads the raw tile data of all benchmark tiles from both sources and
    /// checks that every tile is available in each of them.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var mvtSource = new MbTilesTileDataSource(MvtSourcePath);
        var mltSource = new MbTilesTileDataSource(MltSourcePath);

        for (var i = 0; i < _tiles.Length; i++)
        {
            _mvtData[i] = mvtSource.GetTileAsync(_tiles[i]).GetAwaiter().GetResult()
                ?? throw new InvalidOperationException($"Tile {_tiles[i]} is not available in {MvtSourcePath}");
            _mltData[i] = mltSource.GetTileAsync(_tiles[i]).GetAwaiter().GetResult()
                ?? throw new InvalidOperationException($"Tile {_tiles[i]} is not available in {MltSourcePath}");
        }
    }

    /// <summary>
    /// Converts the prefetched raw MVT data of one benchmark tile into a
    /// <c>VectorTile</c> with the MVT tile converter.
    /// </summary>
    [Benchmark]
    public Task<VectorTile?> ConvertMvtTile() =>
        _mvtConverter.Convert(_tiles[TileIndex], _tiles[TileIndex], _mvtData[TileIndex]!);

    /// <summary>
    /// Converts the prefetched raw MLT data of one benchmark tile into a
    /// <c>VectorTile</c> with the MLT tile converter.
    /// </summary>
    [Benchmark]
    public Task<VectorTile?> ConvertMltTile() =>
        _mltConverter.Convert(_tiles[TileIndex], _tiles[TileIndex], _mltData[TileIndex]!);
}
