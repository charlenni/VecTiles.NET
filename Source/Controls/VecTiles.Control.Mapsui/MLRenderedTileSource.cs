using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using BruTile;
using BruTile.Cache;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia;
using VecTiles.Renderers.Skia.Primitives;
using VecTiles.Styles.MapLibre;
using MapsuiLogger = Mapsui.Logging.Logger;

namespace VecTiles.Controls.Mapsui;

/// <summary>
/// A tile source that renders vector tile data according to a loaded MapLibre style file.
/// </summary>
public class MLRenderedTileSource : IRenderedTileSource, IFontChecker, IStyleProvider
{
    /// <summary>
    /// Default lower bound of the rendered tile cache: when the upper bound
    /// is exceeded, tiles are evicted down to this count.
    /// </summary>
    public const int DefaultMinCachedTiles = 200;

    /// <summary>
    /// Default upper bound of the rendered tile cache. Every cached tile
    /// holds the native resources of its layer renderers.
    /// </summary>
    public const int DefaultMaxCachedTiles = 300;

    private readonly Renderer _renderer;
    private readonly RenderedTileCache _cache;
    private readonly StyleFile _styleFile;

    // The ancestor renders currently in flight, keyed by tile id: the
    // parallel fetch of sibling overzoom tiles must not render the same
    // ancestor once per sibling (the first child triggers the render, the
    // others wait for it)
    private readonly ConcurrentDictionary<ulong, Task<bool>> _ancestorRenders = new();

    // The tile renders currently in flight, keyed by tile index: the fetch
    // passes of consecutive viewport changes overlap while zooming, and the
    // parallel fetch of the same tile must not render it once per pass (the
    // first pass triggers the render, the others wait for it)
    private readonly ConcurrentDictionary<TileIndex, Task<bool>> _tileRenders = new();

    /// <summary>
    /// Creates a new <see cref="MLRenderedTileSource"/> from a style file source. The blocking
    /// counterpart of <see cref="CreateAsync"/>; the non-blocking alternative is to await
    /// <see cref="CreateAsync"/> instead.
    /// </summary>
    /// <param name="source">Source in URL notation pointing to the MapLibre style file, including to the data sources and sprites it references.</param>
    /// <param name="labelLanguage">Optional language code that rewrites the text fields of the
    /// layers which show a name to prefer the localized name attribute ("name:&lt;language code&gt;")
    /// of the tile data (see <see cref="StyleRewrite.RewriteLabelLanguage"/>). It also activates
    /// the script-aware font resolution of the FontCache (see
    /// <see cref="FontCache.SetLabelLanguage"/>), so the localized labels are drawn with a font
    /// that covers their script.</param>
    /// <param name="tileSourceUrl">Optional TileJSON URL or tile URL template that replaces the
    /// URLs of the vector sources of the style, so the style draws other tile data of the same
    /// schema (see <see cref="StyleRewrite.RewriteTileSourceUrls"/>).</param>
    /// <param name="vertexPipeline">Optional vertex pipeline for the fill and line layers.
    /// The default is the classic vertex pipeline (<see cref="VerticesPipeline.Instance"/>).
    /// Pass <c>MeshPipeline.Instance</c> (VecTiles.Renderers.Skia.Mesh) for the GPU mesh
    /// pipeline (SKMesh with persistent vertex buffers). Only use the mesh pipeline when
    /// the map draws on a GPU-backed surface; on a raster (CPU) surface the mesh draw is
    /// a no-op and fill/line layers would stay empty.</param>
    /// <param name="minCachedTiles">Lower bound of the rendered tile cache:
    /// when the upper bound is exceeded, tiles are evicted down to this
    /// count. Lower values reduce the native memory footprint on
    /// memory-constrained devices (e.g. iOS).</param>
    /// <param name="maxCachedTiles">Upper bound of the rendered tile cache;
    /// every cached tile holds the native resources of its layer renderers.</param>
    /// <returns>The created tile source.</returns>
    public static MLRenderedTileSource Create(string source, string? labelLanguage = null,
        IReadOnlyDictionary<string, string>? tileSourcesUrls = null, IVertexPipeline? vertexPipeline = null,
        int minCachedTiles = DefaultMinCachedTiles, int maxCachedTiles = DefaultMaxCachedTiles)
    {
        return CreateAsync(source, labelLanguage, tileSourcesUrls, vertexPipeline, minCachedTiles, maxCachedTiles).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Loads the style file source asynchronously and creates the tile source from it. The
    /// non-blocking alternative to the <see cref="MLRenderedTileSource(string, string?, IReadOnlyDictionary{string, string}?, IVertexPipeline?)"/>
    /// constructor, which blocks until the style file and its sources and sprites are loaded.
    /// </summary>
    /// <param name="source">Source in URL notation pointing to the MapLibre style file, including to the data sources and sprites it references.</param>
    /// <param name="labelLanguage">Optional language code that rewrites the text fields of the
    /// layers which show a name to prefer the localized name attribute ("name:&lt;language code&gt;")
    /// of the tile data (see <see cref="StyleRewrite.RewriteLabelLanguage"/>). It also activates
    /// the script-aware font resolution of the FontCache (see
    /// <see cref="FontCache.SetLabelLanguage"/>), so the localized labels are drawn with a font
    /// that covers their script.</param>
    /// <param name="tileSourceUrl">Optional TileJSON URL or tile URL template that replaces the
    /// URLs of the vector sources of the style, so the style draws other tile data of the same
    /// schema (see <see cref="StyleRewrite.RewriteTileSourceUrls"/>).</param>
    /// <param name="vertexPipeline">Optional vertex pipeline for the fill and line layers.
    /// The default is the classic vertex pipeline (<see cref="VerticesPipeline.Instance"/>).
    /// Pass <c>MeshPipeline.Instance</c> (VecTiles.Renderers.Skia.Mesh) for the GPU mesh
    /// pipeline (SKMesh with persistent vertex buffers). Only use the mesh pipeline when
    /// the map draws on a GPU-backed surface; on a raster (CPU) surface the mesh draw is
    /// a no-op and fill/line layers would stay empty.</param>
    /// <param name="minCachedTiles">Lower bound of the rendered tile cache:
    /// when the upper bound is exceeded, tiles are evicted down to this
    /// count. Lower values reduce the native memory footprint on
    /// memory-constrained devices (e.g. iOS).</param>
    /// <param name="maxCachedTiles">Upper bound of the rendered tile cache;
    /// every cached tile holds the native resources of its layer renderers.</param>
    /// <returns>A task that completes with the created tile source.</returns>
    public static async Task<MLRenderedTileSource> CreateAsync(string source, string? labelLanguage = null,
        IReadOnlyDictionary<string, string>? tileSourcesUrls = null, IVertexPipeline? vertexPipeline = null,
        int minCachedTiles = DefaultMinCachedTiles, int maxCachedTiles = DefaultMaxCachedTiles)
    {
        var styleFile = await StyleFileLoader.Load(source, vectorTileConnectionFactory: DefaultVectorTileConverterFactory.Factory,
            labelLanguage: labelLanguage, tileSourcesUrls: tileSourcesUrls).ConfigureAwait(false);

        return new MLRenderedTileSource(styleFile, labelLanguage, vertexPipeline ?? VerticesPipeline.Instance,
            minCachedTiles, maxCachedTiles);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MLRenderedTileSource"/> class from a style file source.
    /// Blocks until the style file and its sources and sprites are loaded; the style file load
    /// happens asynchronously, so prefer <see cref="CreateAsync"/> when the caller can await it.
    /// </summary>
    /// <param name="source">Source in URL notation pointing to the MapLibre style file, including to the data sources and sprites it references.</param>
    public MLRenderedTileSource(string source) : this(source, labelLanguage: null, tileSourcesUrls: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MLRenderedTileSource"/> class from a style
    /// file source, with the label language and the tile source of the style rewritten before
    /// it is loaded. Blocks until the style file and its sources and sprites are loaded; the
    /// style file load happens asynchronously, so prefer <see cref="CreateAsync"/> when the
    /// caller can await it.
    /// </summary>
    /// <param name="source">Source in URL notation pointing to the MapLibre style file, including to the data sources and sprites it references.</param>
    /// <param name="labelLanguage">Optional language code that rewrites the text fields of the
    /// layers which show a name to prefer the localized name attribute ("name:&lt;language code&gt;")
    /// of the tile data (see <see cref="StyleRewrite.RewriteLabelLanguage"/>). It also activates
    /// the script-aware font resolution of the FontCache (see
    /// <see cref="FontCache.SetLabelLanguage"/>), so the localized labels are drawn with a font
    /// that covers their script.</param>
    /// <param name="tileSourceUrl">Optional TileJSON URL or tile URL template that replaces the
    /// URLs of the vector sources of the style, so the style draws other tile data of the same
    /// schema (see <see cref="StyleRewrite.RewriteTileSourceUrls"/>).</param>
    /// <param name="vertexPipeline">Optional vertex pipeline for the fill and line layers.
    /// The default is the classic vertex pipeline (<see cref="VerticesPipeline.Instance"/>).
    /// Pass <c>MeshPipeline.Instance</c> (VecTiles.Renderers.Skia.Mesh) for the GPU mesh
    /// pipeline (SKMesh with persistent vertex buffers). Only use the mesh pipeline when
    /// the map draws on a GPU-backed surface; on a raster (CPU) surface the mesh draw is
    /// a no-op and fill/line layers would stay empty.</param>
    /// <param name="minCachedTiles">Lower bound of the rendered tile cache:
    /// when the upper bound is exceeded, tiles are evicted down to this
    /// count. Lower values reduce the native memory footprint on
    /// memory-constrained devices (e.g. iOS).</param>
    /// <param name="maxCachedTiles">Upper bound of the rendered tile cache;
    /// every cached tile holds the native resources of its layer renderers.</param>
    public MLRenderedTileSource(string source, string? labelLanguage = null, IReadOnlyDictionary<string, string>? tileSourcesUrls = null,
        IVertexPipeline? vertexPipeline = null, int minCachedTiles = DefaultMinCachedTiles, int maxCachedTiles = DefaultMaxCachedTiles)
        : this(StyleFileLoader.Load(source, vectorTileConnectionFactory: DefaultVectorTileConverterFactory.Factory,
                labelLanguage: labelLanguage, tileSourcesUrls: tileSourcesUrls).GetAwaiter().GetResult(),
            labelLanguage, vertexPipeline ?? VerticesPipeline.Instance, minCachedTiles, maxCachedTiles)
    {
    }

    private MLRenderedTileSource(StyleFile styleFile, string? labelLanguage, IVertexPipeline vertexPipeline,
        int minCachedTiles, int maxCachedTiles)
    {
        _styleFile = styleFile;

        // The label language activates the script-aware font resolution of
        // the FontCache (see FontCache.SetLabelLanguage), so the labels of
        // the localized style are drawn with an installed font that covers
        // their script (e.g. a CJK font for "zh-cn") instead of tofu
        if (labelLanguage != null)
        {
            FontCache.SetLabelLanguage(labelLanguage);
        }

        var omtStyleFile = _styleFile;
        var minZoom = 0;
        var maxZoom = 24;

        _renderer = new Renderer(omtStyleFile.Sources.Where(s => s.Value.DataSource != null).Select(s => new KeyValuePair<string, ITileDataSource>(s.Key, (ITileDataSource)s.Value.DataSource!)), omtStyleFile.Layers, new RenderFactory(omtStyleFile.Layers, new PaintFactory(omtStyleFile.Sprites), new SymbolFactory(omtStyleFile.Sprites), vertexPipeline), EnsureAncestorRenderedAsync);
        SourceWarnings.ReportSourcesWithoutDataSource(omtStyleFile.Name, omtStyleFile);
        _cache = new RenderedTileCache(minCachedTiles, maxCachedTiles);

        // The missing font check runs in RenderedTileLayer after the font
        // resolvers passed to it were registered (see IFontChecker)

        Schema = new GlobalSphericalMercator512(YAxis.OSM, minZoom, maxZoom);  // Default format in VecTiles.NET
        Name = omtStyleFile.Name;

        foreach (var s in omtStyleFile.Sources)
        {
            if (string.IsNullOrEmpty(s.Value.Attribution))
                continue;
            
            var name = RemoveHtmlTags(s.Value.Attribution);
            var url =  ExtractHtmlUrl(s.Value.Attribution) ?? (s.Value.Url ?? string.Empty);
            var attribution = new Attribution(name, url);
            _attributions.Add(s.Value.Name, attribution);
            break;
        }

        var mostUsedAttributionName = omtStyleFile.Layers.Select(l => l.Source)
                .GroupBy(s => s)
                .MaxBy(s => s.Count())?.Key;

        // The most used source of the style file does not have to provide an attribution
        Attribution = mostUsedAttributionName != null && _attributions.TryGetValue(mostUsedAttributionName, out var mostUsedAttribution)
            ? mostUsedAttribution
            : new Attribution(string.Empty, string.Empty);
    }

    /// <summary>
    /// Tile schema of the rendered tiles, GlobalSphericalMercator with 512x512 tiles.
    /// </summary>
    public ITileSchema Schema { get; private set; }

    /// <summary>
    /// Name of the loaded style file.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Attribution of the most used data source in the style file that provides one.
    /// </summary>
    public Attribution Attribution { get; private set; }

    private Dictionary<string, Attribution> _attributions = new ();
    
    /// <summary>
    /// Attributions of the style file.
    /// </summary>
    public IDictionary<string, Attribution> Attributions => _attributions;

    /// <summary>
    /// Styles of the loaded style file
    /// </summary>
    public LayerStyle[] Styles => _styleFile.Layers;

    /// <inheritdoc />
    IReadOnlyList<ILayerStyle> IStyleProvider.Styles => _styleFile.Layers;

    /// <summary>
    /// Center of the loaded style file as longitude/latitude, empty if not set
    /// </summary>
    public float[] Center => _styleFile.Center;

    /// <summary>
    /// Zoom level of the loaded style file, null if not set
    /// </summary>
    public float? Zoom => _styleFile.Zoom;

    /// <summary>
    /// Clear the cache of rendered tiles, so they are rendered again on next access
    /// </summary>
    public void ClearCache()
    {
        _cache.Clear();
    }

    /// <summary>
    /// Renders the tile for the given tile info, returning a cached tile when available.
    /// A concurrent request of the same tile shares one render task; every
    /// caller takes its own reference from the cache afterwards.
    /// </summary>
    /// <param name="tileInfo">Tile info of the tile to render.</param>
    /// <returns>The rendered tile, or null when it could not be rendered.</returns>
    public async Task<IRenderedTile?> GetTileAsync(TileInfo tileInfo)
    {
        var tile = _cache.Find(tileInfo.Index);

        if (tile != null)
        {
            return tile;
        }

        var renderTask = _tileRenders.GetOrAdd(tileInfo.Index, _ => RenderTileAsync(tileInfo));
        try
        {
            await renderTask.ConfigureAwait(false);
        }
        finally
        {
            // Remove exactly this entry, so a concurrent caller waiting for
            // another task instance is not disturbed
            _tileRenders.TryRemove(new KeyValuePair<TileIndex, Task<bool>>(tileInfo.Index, renderTask));
        }

        return _cache.Find(tileInfo.Index);
    }

    /// <summary>
    /// Renders the tile once (double-checked against the cache, so a render
    /// finished between the outer check and the start of this task is not
    /// repeated). The cache holds its own reference; the callers re-find the
    /// tile there with their own reference.
    /// </summary>
    private async Task<bool> RenderTileAsync(TileInfo tileInfo)
    {
        var cached = _cache.Find(tileInfo.Index);
        if (cached != null)
        {
            cached.Release();
            return true;
        }

        var rendered = await _renderer.Render(tileInfo.ToTile()).ConfigureAwait(false);
        if (rendered == null)
        {
            return false;
        }

        _cache.Add(tileInfo.Index, rendered);
        rendered.Release();
        return true;
    }

    /// <inheritdoc />
    public IRenderedTile? FindRenderedTile(TileIndex index) => _cache.Find(index);

    /// <inheritdoc />
    public void TouchRenderedTile(TileIndex index) => _cache.Touch(index);

    /// <summary>
    /// Makes sure the rendered tile of the given overzoom ancestor exists in
    /// the tile cache (called by the <see cref="Renderer"/> before it skips
    /// the geometry of an overzoom child). Returns false when the ancestor
    /// could not be rendered (the child then keeps its own geometry).
    /// </summary>
    private async Task<bool> EnsureAncestorRenderedAsync(Tile ancestor)
    {
        var cached = _cache.Find(new TileIndex(ancestor.X, ancestor.Y, ancestor.Zoom));
        if (cached != null)
        {
            // Only an existence check here: the drawing resolves its own
            // reference from the cache
            cached.Release();
            return true;
        }

        var renderTask = _ancestorRenders.GetOrAdd(ancestor.Id, _ => RenderAncestorAsync(ancestor));
        try
        {
            return await renderTask.ConfigureAwait(false);
        }
        finally
        {
            // Remove exactly this entry, so a concurrent caller waiting for
            // another task instance is not disturbed
            _ancestorRenders.TryRemove(new KeyValuePair<ulong, Task<bool>>(ancestor.Id, renderTask));
        }
    }

    /// <summary>
    /// Renders the ancestor tile once (double-checked against the cache, so
    /// a render finished between the outer check and the start of this task
    /// is not repeated).
    /// </summary>
    private async Task<bool> RenderAncestorAsync(Tile ancestor)
    {
        var cached = _cache.Find(new TileIndex(ancestor.X, ancestor.Y, ancestor.Zoom));
        if (cached != null)
        {
            cached.Release();
            return true;
        }

        var rendered = await _renderer.Render(ancestor).ConfigureAwait(false);
        if (rendered == null)
        {
            return false;
        }

        // The cache holds its own reference; the creator reference of
        // Render is dropped (the result is only used as an existence flag)
        _cache.Add(new TileIndex(ancestor.X, ancestor.Y, ancestor.Zoom), rendered);
        rendered.Release();
        return true;
    }
    
    /// <summary>
    /// Reports the fonts of the style file that cannot be resolved. Called by
    /// RenderedTileLayer via IFontChecker, after the font resolvers passed to
    /// it were registered.
    /// </summary>
    void IFontChecker.ReportMissingFonts() => ReportMissingFonts(_styleFile);

    private static void ReportMissingFonts(StyleFile styleFile)
    {
        var textFonts = styleFile.Layers
            .Where(l => l.Layout?.TextFont is { Length: > 0 })
            .Select(l => l.Layout.TextFont)
            .ToList();

        var fontNames = textFonts.SelectMany(f => f).ToList();

        // Styles that render text without a text-font use the fallback fonts
        // of TextBuilder, so they must be checked as well
        var textStyleLayers = styleFile.Layers
            .Where(l => l.Layout != null && !l.Layout.TextField.HasOnlyDefault)
            .ToList();

        if (textStyleLayers.Any(l => l.Layout.TextFont is not { Length: > 0 }))
        {
            fontNames.AddRange(TextBuilder.DefaultFontNames);
        }

        if (fontNames.Count == 0)
        {
            return;
        }

        var missing = FontCache.GetMissingFonts(fontNames);

        if (missing.Count == 0)
        {
            return;
        }

        FontCache.ReportMissingFonts(styleFile.Name ?? string.Empty, missing);

        MapsuiLogger.Log(global::Mapsui.Logging.LogLevel.Warning,
            $"Style '{styleFile.Name}': font(s) not found, missing: {string.Join(", ", missing)}. " +
            "Labels are drawn with the system default font instead. " +
            "Install the fonts or register font files via FontCache.AddFontSearchPath/RegisterFontFile/RegisterFontDirectory.");
    }

    private static string RemoveHtmlTags(string input)
    {
        // Entferne alle HTML-Tags mit einem regulären Ausdruck
        var result = Regex.Replace(input, "<.*?>", string.Empty);

        result = Regex.Replace(result, "&copy;", "©");
        
        return result;
    }

    private static string? ExtractHtmlUrl(string input)
    {
        // Regex, um die erste URL im href-Attribut zu finden
        Match match = Regex.Match(input, @"href=""([^""]*)""");

        if (match.Success)
        {
            return match.Groups[1].Value;
        }
        else
        {
            return null;
        }
    }
}
