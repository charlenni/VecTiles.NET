using BenchmarkDotNet.Attributes;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Converters.MVT;
using VecTiles.DataSources.MbTiles;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia;
using VecTiles.Styles.MapLibre;
using VecTiles.TileDataSources;

namespace VecTiles.Renderers.Benchmarks;

/// <summary>
/// Benchmarks for overzoom tiles (the zoom of the screen lies above the max
/// zoom of the data source): a descendant of the Zuerich data tile at zoom 14
/// is loaded and rendered while the ancestor tile was already loaded, like
/// when the user zooms into an overzoom region. The zoom difference to the
/// data tile is a parameter, so the per-step cost of zooming in can be read
/// from the table. The parent tile is decoded once in the global setup (by
/// rendering one child), so the benchmark measures the steady state of the
/// decode cache of the tile converter.
///
/// <c>LoadChildWithCachedParent</c> isolates the tile load: fetch of the
/// ancestor tile bytes plus derivation of the child tile from the cached
/// decode. <c>LoadChildDecodingParent</c> measures the same child without the
/// decode cache (a fresh converter per call), which is what every overzoom
/// tile cost before the decode cache existed - the difference of both rows is
/// the saving of the cache. <c>RenderChildWithCachedParent</c> covers the full
/// path: load, style evaluation and tessellation of the child tile.
/// </summary>
[MemoryDiagnoser]
public class OverzoomRenderBenchmarks
{
    private const string _path = "Files/OpenMapTiles/";

    /// <summary>
    /// The Zuerich data tile at the max zoom of the MBTiles source; the
    /// benchmark children are its descendants along the zoom-in path towards
    /// the tile (137291, 91799, 18) of <see cref="RenderBenchmarks"/>.
    /// </summary>
    private static readonly Tile _parent = new(8580, 5737, 14);

    private static readonly Tile[] _children =
    [
        new Tile(17161, 11474, 15),
        new Tile(34322, 22949, 16),
        new Tile(68645, 45899, 17),
        new Tile(137291, 91799, 18),
    ];

    private IVectorTileDataSource? _warmDataSource;
    private ITileDataSource? _rawDataSource;
    private Renderer? _renderer;

    // The renderer variant that takes the vector geometry of overzoom
    // children from the rendered ancestor tile: the child render then only
    // evaluates styles, creates the symbol layers and tessellates the
    // fallback geometry (layers that only became visible above the ancestor)
    private Renderer? _rendererWithAncestorGeometry;

    // The ancestor cache of the variant above (mirrors the tile cache of the
    // tile source in the app)
    private readonly Dictionary<ulong, IRenderedTile> _ancestorCache = new();

    /// <summary>
    /// Zoom difference between the benchmark child and the data tile; 4 is the
    /// tile (137291, 91799, 18) already used by <see cref="RenderBenchmarks"/>.
    /// </summary>
    [Params(1, 2, 3, 4)]
    public int ZoomDifference { get; set; }

    /// <summary>
    /// The benchmark child: a descendant of the data tile at the parametrized
    /// zoom difference.
    /// </summary>
    public Tile Child => _children[ZoomDifference - 1];

    /// <summary>
    /// Loads the style file, creates the renderer over the style sources and a
    /// separate raw MBTiles source for the uncached variant, and primes the
    /// decode cache of the style source's converter by loading one child.
    /// </summary>
    [GlobalSetup]
    public async Task Setup()
    {
        var styleSource = $"file://{_path}osm-liberty.json";
        var styleFile = StyleFileLoader.Load(styleSource,
            vectorTileConnectionFactory: dataSource => new MvtTileConverter(IdentityTagsConverter.Instance)).Result;

        _rawDataSource = new MbTilesTileDataSource(Path.Combine(_path, "zurich.mbtiles"));

        var vectorSource = styleFile.Sources.Values
            .Select(source => source.DataSource)
            .OfType<IVectorTileDataSource>()
            .FirstOrDefault()
            ?? throw new InvalidOperationException("The style file has no vector source with a data source");

        _warmDataSource = vectorSource;

        var sources = styleFile.Sources
            .Where(s => s.Value.DataSource != null)
            .Select(s => new KeyValuePair<string, ITileDataSource>(s.Key, (ITileDataSource)s.Value.DataSource!));
        var renderFactory = new RenderFactory(styleFile.Layers,
            new PaintFactory(styleFile.Sprites),
            new SymbolFactory(styleFile.Sprites),
            VerticesPipeline.Instance);

        _renderer = new Renderer(sources, styleFile.Layers, renderFactory);
        _rendererWithAncestorGeometry = new Renderer(sources, styleFile.Layers, renderFactory, EnsureAncestorAsync);

        // Prime the decode cache: the first overzoom child decodes the ancestor
        // tile at the max zoom of the source and caches it, so the benchmarks
        // measure the steady state (parent already loaded)
        var primed = await _warmDataSource.GetVectorTileAsync(Child);
        if (primed == null)
        {
            throw new InvalidOperationException($"The overzoom child {Child} rendered to nothing");
        }

        var parentCheck = await _rawDataSource.GetTileAsync(_parent);
        if (parentCheck == null)
        {
            throw new InvalidOperationException($"The parent tile {_parent} is not available in the MBTiles source");
        }

        // Prime the ancestor cache of the ancestor-geometry variant: the
        // benchmark then measures the steady state (the rendered ancestor
        // tile already exists, like in the app after the parent zoom)
        if (!await EnsureAncestorAsync(_parent))
        {
            throw new InvalidOperationException($"The ancestor tile {_parent} could not be rendered");
        }
    }

    /// <summary>
    /// The ancestor hook of the ancestor-geometry variant: renders the
    /// ancestor tile once and keeps it in a dictionary, like the tile cache
    /// of the tile source in the app.
    /// </summary>
    private async Task<bool> EnsureAncestorAsync(Tile ancestor)
    {
        if (_ancestorCache.ContainsKey(ancestor.Id))
        {
            return true;
        }

        var rendered = await _renderer!.Render(ancestor);
        if (rendered == null)
        {
            return false;
        }

        _ancestorCache[ancestor.Id] = rendered;
        return true;
    }

    /// <summary>
    /// Loads the child tile with the cached decode of the parent tile: fetch of
    /// the parent tile bytes plus derivation of the child from the cache.
    /// </summary>
    [Benchmark]
    public Task<VectorTile?> LoadChildWithCachedParent()
    {
        return _warmDataSource!.GetVectorTileAsync(Child);
    }

    /// <summary>
    /// Loads the child tile without a decode cache (fresh converter per call),
    /// like every overzoom tile had to be built before the decode cache: the
    /// full parse of the parent tile per child.
    /// </summary>
    [Benchmark]
    public Task<VectorTile?> LoadChildDecodingParent()
    {
        var uncached = new VectorTileDataSource(_rawDataSource!, new MvtTileConverter(IdentityTagsConverter.Instance));
        return uncached.GetVectorTileAsync(Child);
    }

    /// <summary>
    /// Loads and renders the child tile with the cached decode of the parent
    /// tile: the full tile build including style evaluation and tessellation.
    /// </summary>
    [Benchmark]
    public async Task<IRenderedTile?> RenderChildWithCachedParent()
    {
        return await _renderer!.Render(Child);
    }

    /// <summary>
    /// Loads and renders the child tile when the drawing takes the vector
    /// geometry from the rendered ancestor tile: the child render evaluates
    /// the styles, builds the symbol layers and tessellates only the fallback
    /// geometry (layers that only became visible above the ancestor zoom).
    /// The difference to <see cref="RenderChildWithCachedParent"/> is the
    /// saving of the per-child fill/line tessellation.
    /// </summary>
    [Benchmark]
    public async Task<IRenderedTile?> RenderChildGeometryFromAncestor()
    {
        return await _rendererWithAncestorGeometry!.Render(Child);
    }
}
