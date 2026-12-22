using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.DataSources;
using VecTiles.DataSources.HttpTileDataSource;
using VecTiles.DataSources.MbTiles;
using VecTiles.DataSources.PmTiles;
using VecTiles.DataSources.VersaTiles;
using VecTiles.Styles.MapLibre.Expressions;
using VecTiles.Styles.MapLibre.Json;
using VecTiles.Styles.MapLibre.Json.Converter;
using VecTiles.TileDataSources;

namespace VecTiles.Styles.MapLibre;

/// <summary>
/// Source in JSON format
/// See https://docs.mapbox.com/style-spec/reference/sources/
/// </summary>
public class Source
{
    /// <summary>
    /// Attribution (copyright notice) displayed for the source.
    /// </summary>
    [JsonPropertyName("attribution")]
    public string Attribution { get; set; } = string.Empty;

    /// <summary>
    /// Longitude/latitude bounds limiting which tiles are requested for the source.
    /// </summary>
    [JsonPropertyName("bounds")]
    public float[] Bounds { get; set; } = [-180.0f, -85.051129f, 180.0f, 85.051129f];

    /// <summary>
    /// Size of the tile buffer on each side, in pixels; 0 means no buffer.
    /// </summary>
    [JsonPropertyName("buffer")]
    public int Buffer { get; set; } = 128;

    /// <summary>
    /// Whether point features of a GeoJSON source are clustered.
    /// </summary>
    [JsonPropertyName("cluster")]
    public bool Cluster { get; set; } = false;

    /// <summary>
    /// Zoom level at which point clustering is disabled and points are drawn individually.
    /// </summary>
    [JsonPropertyName("clusterMaxZoom")]
    public float ClusterMaxZoom { get; set; } = 0.0f;

    /// <summary>
    /// Minimum number of points needed to form a cluster.
    /// </summary>
    [JsonPropertyName("clusterMinPoints")]
    public int ClusterMinPoints { get; set; } = 2;

    // clusterProperties

    /// <summary>
    /// Radius of each cluster when clustering point data, in pixels.
    /// </summary>
    [JsonPropertyName("clusterRadius")]
    public int ClusterRadius { get; set; } = 50;

    // data

    /// <summary>
    /// Whether the source data can change dynamically and be reloaded.
    /// </summary>
    [JsonPropertyName("dynamic")]
    public bool Dynamic { get; set; } = false;

    /// <summary>
    /// Encoding of the source tiles. For vector sources 'mvt' (default) or
    /// 'mlt' (MapLibre Tile); for raster-dem sources the vertical encoding of
    /// the terrain ('terrarium' or 'mapbox'). 'maplibre' is accepted as an
    /// alias of 'mlt' (older style specifications). Null when the style file
    /// declares none.
    /// </summary>
    [JsonPropertyName("encoding")]
    public string? Encoding { get; set; }

    /// <summary>
    /// Filter limiting the features of the source that are used.
    /// </summary>
    [JsonConverter(typeof(ExpressionConverter))]
    [JsonPropertyName("filter")]
    public IExpression Filter { get; set; } = Expression.Empty;

    /// <summary>
    /// Whether feature ids are generated for a GeoJSON source that has none.
    /// </summary>
    [JsonPropertyName("generateId")]
    public bool GenerateId { get; set; } = false;

    /// <summary>
    /// Whether per-line metrics (distance, indexes) are computed for a GeoJSON line source.
    /// </summary>
    [JsonPropertyName("lineMetrics")]
    public bool LineMetrics { get; set; } = false;

    /// <summary>
    /// Id of the source, as used by the style layers' "source" property.
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Maximum zoom level of the source; tiles above are upscaled from this level.
    /// </summary>
    [JsonPropertyName("maxzoom")]
    public int MaxZoom { get; set; } = 22;

    /// <summary>
    /// Minimum zoom level of the source; tiles below are downscaled from this level.
    /// </summary>
    [JsonPropertyName("minzoom")]
    public int MinZoom { get; set; } = 0;

    // promoteId

    /// <summary>
    /// Names of the raster layers to use from the source.
    /// </summary>
    [JsonPropertyName("rasterLayers")]
    public string RasterLayers { get; set; } = string.Empty;

    /// <summary>
    /// Tile coordinate scheme of the source; xyz or tms.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    [JsonPropertyName("scheme")]
    public Scheme Scheme { get; set; } = Scheme.Xyz;

    /// <summary>
    /// Type of the source, e.g. vector, raster, or geojson.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    [JsonPropertyName("type")]
    public SourceType SourceType { get; set; }

    /// <summary>
    /// Tile URL templates, e.g. "https://example.com/{z}/{x}/{y}.pbf".
    /// </summary>
    [JsonPropertyName("tiles")]
    public IList<string>? Tiles { get; set; }

    /// <summary>
    /// Tile size of the source, in pixels; 512 (MapLibre/OMT) or 256.
    /// </summary>
    [JsonPropertyName("tileSize")]
    public int TileSize { get; set; } = 512;

    /// <summary>
    /// URL pointing to a TileJSON resource describing the source.
    /// </summary>
    [JsonPropertyName("url")]
    public string? Url { get; set; }

    /// <summary>
    /// Alternative tile URL templates used instead of "tiles".
    /// </summary>
    [JsonPropertyName("urls")]
    public string[] Urls { get; set; } = [];

    /// <summary>
    /// Whether the source data is volatile and can change between loads.
    /// </summary>
    [JsonPropertyName("volatile")]
    public bool Volatile { get; set; } = false;

    /// <summary>
    /// Name of the source, as assigned by its key in the style file's "sources" dictionary.
    /// </summary>
    public string Name { get; internal set; } = string.Empty;

    /// <summary>
    /// The tile data source created from this source description, or null until
    /// <see cref="CreateAsync"/> has run successfully.
    /// </summary>
    public ITileDataSource? DataSource { get; internal set; }

    /// <summary>
    /// Sets the tile data source from outside of <see cref="CreateAsync"/> (e.g. a Mapsforge
    /// map file given to the tile source independently of the style file replaces the vector
    /// data source the style declares).
    /// </summary>
    /// <param name="dataSource">The tile data source of this source.</param>
    public void SetDataSource(ITileDataSource? dataSource)
    {
        DataSource = dataSource;
    }

    /// <summary>
    /// Factory for the tile converter that wraps a created vector data source,
    /// because which converter is needed depends on the tile data format (a
    /// mapsforge map file provides raw mapsforge tiles that must be converted
    /// into the MapLibre schema first, ordinary MVT sources are
    /// converted with the identity tags converter). The consumer of the style
    /// file provides the factory, the style layer itself stays independent of
    /// the converters.
    /// Not part of the style source specification.
    /// </summary>
    [JsonIgnore]
    public Func<ITileDataSource, ITileConverter>? VectorTileConverterFactory { get; set; }

    /// <summary>
    /// Center of the underlying tile data source as longitude/latitude, e.g. read
    /// from the metadata of an MBTiles file, empty if the data source provides none.
    /// Not part of the style source specification.
    /// </summary>
    [JsonIgnore]
    public float[] Center { get; internal set; } = [];

    /// <summary>
    /// Zoom level of the underlying tile data source, e.g. read from the metadata
    /// of an MBTiles file, null if the data source provides none.
    /// Not part of the style source specification.
    /// </summary>
    [JsonIgnore]
    public float? Zoom { get; internal set; }

    /// <summary>
    /// Resolves the relative file URLs of the source (mbtiles://, mapsforge://,
    /// file://) and scheme-less relative paths against the given base
    /// directory, so they can point to files that live next to the style file.
    /// </summary>
    /// <param name="baseDirectory">Directory the relative URLs are resolved against.</param>
    internal void ResolveRelativeUrls(string baseDirectory)
    {
        Url = ResolveRelativeUrl(Url, baseDirectory);

        if (Tiles != null)
        {
            for (var i = 0; i < Tiles.Count; i++)
                Tiles[i] = ResolveRelativeUrl(Tiles[i], baseDirectory) ?? Tiles[i];
        }
    }

    /// <summary>
    /// Resolves a single source URL with a file based scheme, or a scheme-less
    /// relative path (e.g. "tiles.json" next to the style file), against a base
    /// directory. Absolute paths and URLs of other schemes are returned unchanged.
    /// </summary>
    /// <param name="url">The source URL to resolve, may be null.</param>
    /// <param name="baseDirectory">Directory the relative URLs are resolved against.</param>
    /// <returns>The resolved URL, or the unchanged input.</returns>
    private static string? ResolveRelativeUrl(string? url, string baseDirectory)
    {
        if (string.IsNullOrEmpty(url))
            return url;

        // ResolveRelativeUrls is only called for file based styles, so a URL
        // without a scheme is a path relative to the style file. Scheme-less
        // URLs are not understood by the data sources and byte sources
        // themselves, so they must be resolved here.
        if (!url.StartsWith("//", StringComparison.Ordinal) && !url.Contains("://", StringComparison.Ordinal))
        {
            var resolvedPath = baseDirectory.Length > 0 ? Path.Combine(baseDirectory, url) : url;

            return DefaultTileDataSourceFactory.FileScheme + "://" + resolvedPath;
        }

        var separatorIndex = url.IndexOf("://", StringComparison.Ordinal);
        if (separatorIndex <= 0)
            return url;

        var scheme = url.Substring(0, separatorIndex);
        if (scheme is not (DefaultTileDataSourceFactory.FileScheme or DefaultTileDataSourceFactory.MbTilesScheme or DefaultTileDataSourceFactory.MapsforgeScheme or DefaultTileDataSourceFactory.PmTilesScheme or DefaultTileDataSourceFactory.VersaTilesScheme))
            return url;

        var path = url.Substring(separatorIndex + 3);

        if (scheme is DefaultTileDataSourceFactory.PmTilesScheme or DefaultTileDataSourceFactory.VersaTilesScheme)
        {
            // A pmtiles or versatiles source is 'pmtiles://file://path' or
            // 'versatiles://file://path' or 'pmtiles://http(s)://url' / 'versatiles://http(s)://url';
            // only the file variant is resolved against the base directory. The scheme is kept,
            // so the data source factory can route the URL to the matching data source.
            if (!path.StartsWith(DefaultTileDataSourceFactory.FileScheme + "://", StringComparison.Ordinal))
                return url;

            path = path.Substring(DefaultTileDataSourceFactory.FileScheme.Length + 3);

            // Absolute paths and paths relative to the working directory are
            // resolved by the data source itself
            if (Path.IsPathRooted(path) || File.Exists(path))
                return url;

            var resolvedPath = baseDirectory.Length > 0
                ? Path.Combine(baseDirectory, path)
                : path;

            // Only use the resolved path when it exists, otherwise keep the
            // original URL, e.g. when the path is relative to the working
            // directory of an application running from a different directory
            return File.Exists(resolvedPath)
                ? $"{scheme}://{resolvedPath}"
                : url;
        }

        if (Path.IsPathRooted(path))
            return url;

        // A path that exists relative to the working directory is resolved by the
        // data source itself and is kept unchanged, so such a path is not doubled
        // with the directory of the style file
        if (File.Exists(path) || Directory.Exists(path))
            return url;

        return $"{scheme}://{(baseDirectory.Length > 0 ? baseDirectory.TrimEnd('/') + "/" : string.Empty)}{path}";
    }

    /// <summary>
    /// Creates the actual tile data source from the source description, resolving a
    /// TileJSON reference if necessary and wrapping vector data with the
    /// MVT tile converter.
    /// </summary>
    /// <returns>A task that completes when the data source has been created.</returns>
    public async Task CreateAsync()
    {
        string sourceUrl = string.Empty;

        if (!string.IsNullOrEmpty(Url))
            sourceUrl = Url;
        else if (Tiles != null && Tiles.Count > 0)
            sourceUrl = Tiles[0];

        if (string.IsNullOrEmpty(sourceUrl))
        {
            // Sources without a tile URL cannot become tile data sources; e.g. a geojson
            // source provides its data inline. Its DataSource stays null.
            return;
        }

        // If the source points to a TileJSON instead of a tile template,
        // resolve the actual tile urls, zoom range and attribution from it.
        // A TileJSON is recognized by the missing tile placeholders, not by
        // its file extension: e.g. the vector source of the OpenFreeMap
        // styles points to 'https://tiles.openfreemap.org/backup_planet',
        // which has no extension at all.
        if (IsHttpUrl(sourceUrl) && !IsTileTemplate(sourceUrl))
        {
            try
            {
                sourceUrl = await ResolveTileJson(sourceUrl).ConfigureAwait(false) ?? sourceUrl;
            }
            catch (Exception)
            {
                // An http(s) URL without placeholders that is not a TileJSON:
                // keep it as tile template (e.g. a rendered tile endpoint
                // without template placeholders).
            }
        }
        else if (sourceUrl.EndsWith(".json", StringComparison.InvariantCultureIgnoreCase))
        {
            sourceUrl = await ResolveTileJson(sourceUrl).ConfigureAwait(false);
        }

        Console.WriteLine($"CreateAsync: sourceUrl = '{sourceUrl}'");
        var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource([sourceUrl], MinZoom, MaxZoom);
        Console.WriteLine($"CreateAsync: dataSource = {dataSource?.GetType().Name ?? "null"}");

        if (dataSource == null)
            return;

        // The tile format of the source: the 'encoding' entry of the source
        // (vector sources: 'mvt' or 'mlt') declares it explicitly and wins
        // over the native declarations of the data sources. An HTTP source
        // falls back to the 'encoding' entry of its TileJSON.
        if (dataSource is HttpTileDataSource httpTileDataSource)
            httpTileDataSource.TileEncoding =
                !string.IsNullOrWhiteSpace(Encoding) ? Encoding : _tileEncoding;
        else if (dataSource is PmTilesTileDataSource pmTilesTileDataSource
                 && !string.IsNullOrWhiteSpace(Encoding))
            pmTilesTileDataSource.TileEncoding = Encoding;
        else if (dataSource is VersaTilesTileDataSource versaTilesTileDataSource
                 && !string.IsNullOrWhiteSpace(Encoding))
            versaTilesTileDataSource.TileEncoding = Encoding;

        if (dataSource is MbTilesTileDataSource mbTiles)
        {
            Center = mbTiles.Center;
            Zoom ??= mbTiles.CenterZoom;
        }
        else if (dataSource is PmTilesTileDataSource pmTiles)
        {
            Center = pmTiles.Center;
            Zoom ??= pmTiles.CenterZoom;
        }
        else if (dataSource is VersaTilesTileDataSource versaTiles)
        {
            Center = versaTiles.Center;
            Zoom ??= versaTiles.CenterZoom;
        }

        if (!string.IsNullOrEmpty(dataSource.Attribution))
            Attribution = dataSource.Attribution;
        
        if (SourceType == SourceType.Vector)
        {
            Console.WriteLine($"CreateAsync: creating vector converter for {dataSource.GetType().Name}");
            var converter = VectorTileConverterFactory?.Invoke(dataSource)
                ?? throw new InvalidOperationException(
                    $"Vector source '{Name}' is missing a {nameof(VectorTileConverterFactory)}.");
            Console.WriteLine($"CreateAsync: converter = {converter.GetType().Name}");
            dataSource = new VectorTileDataSource(dataSource, converter);
            Console.WriteLine($"CreateAsync: VectorTileDataSource created");
        }
        
        DataSource = dataSource;
    }

    /// <summary>
    /// Indicates whether the URL is a tile URL template with the {z}/{x}/{y}
    /// placeholders, so it can be used directly as tile source URL.
    /// </summary>
    /// <param name="url">The source URL to check.</param>
    /// <returns>True if the URL contains all tile placeholders.</returns>
    private static bool IsTileTemplate(string url) =>
        url.Contains("{z}", StringComparison.OrdinalIgnoreCase)
        && url.Contains("{x}", StringComparison.OrdinalIgnoreCase)
        && url.Contains("{y}", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Indicates whether the URL is an http(s) URL.
    /// </summary>
    /// <param name="url">The URL to check.</param>
    /// <returns>True for http and https URLs.</returns>
    private static bool IsHttpUrl(string url) =>
        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Load a TileJSON and update this source with tile urls, zoom range and attribution.
    /// Returns the first tile url of that TileJSON.
    /// </summary>
    private string? _tileEncoding;

    private async Task<string> ResolveTileJson(string tileJsonUrl)
    {
        var bytes = await ByteDataSource.GetBytesAsync(tileJsonUrl).ConfigureAwait(false)
            ?? throw new ArgumentException($"Could not load TileJSON '{tileJsonUrl}'");

        // Parse manually with JsonNode to avoid reflection-based deserialization,
        // which is not available on AOT platforms (WASM/iOS).
        var node = JsonNode.Parse(bytes) as JsonObject
            ?? throw new ArgumentException($"TileJSON '{tileJsonUrl}' isn't valid");

        var tilesNode = node["tiles"] as JsonArray;
        if (tilesNode is { Count: > 0 })
        {
            var tiles = tilesNode.Select(t => t?.GetValue<string>() ?? string.Empty).ToList();
            Tiles = ResolveTileJsonTileUrls(tiles, tileJsonUrl);
        }

        _tileEncoding = node["encoding"]?.GetValue<string>();

        var minzoom = node["minzoom"]?.GetValue<int>() ?? 0;
        if (minzoom > 0)
            MinZoom = minzoom;

        var maxzoom = node["maxzoom"]?.GetValue<int>() ?? 0;
        if (maxzoom > 0)
            MaxZoom = maxzoom;

        var attribution = node["attribution"]?.GetValue<string>();
        if (!string.IsNullOrEmpty(attribution) && string.IsNullOrEmpty(Attribution))
            Attribution = attribution;

        return Tiles![0];
    }

    /// <summary>
    /// Resolves the tile URLs of a loaded TileJSON. A file based TileJSON may
    /// reference its tiles relative to its own location (scheme-less or with a
    /// file based scheme); those are resolved against the folder of the
    /// TileJSON file. A network TileJSON has absolute tile URLs per
    /// specification, so its entries are left unchanged.
    /// </summary>
    /// <param name="tiles">The tile URLs of the TileJSON.</param>
    /// <param name="tileJsonUrl">URL the TileJSON was loaded from.</param>
    /// <returns>The tile URLs with relative paths resolved.</returns>
    internal static List<string> ResolveTileJsonTileUrls(IEnumerable<string> tiles, string tileJsonUrl)
    {
        var directory = GetFileUrlDirectory(tileJsonUrl);
        if (directory == null)
            return [.. tiles];

        return tiles.Select(t => ResolveRelativeUrl(t, directory) ?? t).ToList();
    }

    /// <summary>
    /// Directory part of a file URL, or null when the URL isn't a file URL
    /// (e.g. a network URL) and relative paths cannot be resolved against it.
    /// </summary>
    /// <param name="url">File URL whose directory is returned.</param>
    /// <returns>The containing directory, without trailing slash.</returns>
    internal static string? GetFileUrlDirectory(string url)
    {
        if (!url.StartsWith(DefaultTileDataSourceFactory.FileScheme + "://", StringComparison.OrdinalIgnoreCase))
            return null;

        var path = url.Substring(DefaultTileDataSourceFactory.FileScheme.Length + 3);
        var lastSeparator = path.LastIndexOf('/');

        return lastSeparator < 0 ? string.Empty : path.Substring(0, lastSeparator);
    }

    private class TileJson
    {
        [JsonPropertyName("attribution")]
        public string Attribution { get; set; } = string.Empty;

        [JsonPropertyName("minzoom")]
        public int Minzoom { get; set; } = 0;

        [JsonPropertyName("maxzoom")]
        public int Maxzoom { get; set; } = 0;

        [JsonPropertyName("tiles")]
        public IList<string>? Tiles { get; set; }

        [JsonPropertyName("encoding")]
        public string? Encoding { get; set; }
    }
}
