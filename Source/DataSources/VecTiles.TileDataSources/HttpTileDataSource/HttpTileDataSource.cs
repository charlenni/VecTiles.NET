using System.Net;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;

namespace VecTiles.DataSources.HttpTileDataSource;

/// <summary>
/// Tile data source that fetches tiles from an HTTP(S) tile server.
/// </summary>
public class HttpTileDataSource : ITileDataSource
{
    /// <summary>
    /// Number of tiles held in the byte cache. The cache avoids refetching a tile for every
    /// request; above the max zoom of the source every visible overzoom tile requests the
    /// bytes of its ancestor tile, so the cache should hold several screens of data tiles.
    /// Vector tiles of 512x512 pixels weigh roughly 0.1 to 0.5 MB, so the cache stays in the
    /// range of tens of megabytes.
    /// </summary>
    public const int DefaultTileCacheCapacity = 256;

    private readonly string _urlTemplate;
    private readonly HttpClientHandler _httpHandler;
    private readonly HttpClient _httpClient;
    private readonly LruCache<Tile, byte[]?> _tileCache;

    /// <summary>
    /// Initializes a new instance of the <see cref="HttpTileDataSource"/> class for the given tile source URL.
    /// </summary>
    /// <param name="sources">List of possible tile source URLs; the first one is used.</param>
    /// <param name="minZoom">Minimum zoom level supported by the source.</param>
    /// <param name="maxZoom">Maximum zoom level supported by the source.</param>
    /// <param name="tileCacheCapacity">Number of tiles held in the byte cache
    /// (see <see cref="DefaultTileCacheCapacity"/>).</param>
    public HttpTileDataSource(string[] sources, int minZoom, int maxZoom, int tileCacheCapacity = DefaultTileCacheCapacity)
    {
        _urlTemplate = sources[0];
        // Compression is a responsibility of the transport: servers that answer with a
        // 'Content-Encoding' header get their responses decompressed here, so tile
        // converters always receive uncompressed data
        if (OperatingSystem.IsBrowser())
        {
            // In .NET WASM, HttpClientHandler.AutomaticDecompression is not supported;
            // the browser's fetch API handles decompression automatically.
            _httpHandler = new HttpClientHandler { AllowAutoRedirect = true };
            _httpClient = new HttpClient(_httpHandler);
        }
        else
        {
            _httpHandler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
            };
            _httpClient = new HttpClient(_httpHandler);
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"user-agent-of-{Path.GetFileNameWithoutExtension(System.AppDomain.CurrentDomain.FriendlyName)}");
        }
        // Expose the zoom range of the source: the overzoom fallback of the
        // VectorTileDataSource relies on it
        MinZoom = minZoom;
        MaxZoom = maxZoom;
        // Expose the tile URL templates: consumers like the tile converter factory derive
        // the tile format (e.g. MLT tiles) from them
        Sources = sources;
        _tileCache = new LruCache<Tile, byte[]?>(tileCacheCapacity);
    }

    /// <summary>
    /// Gets the tile URL templates of this source.
    /// </summary>
    public IReadOnlyList<string> Sources { get; }

    /// <summary>
    /// Gets or sets the tile encoding declared for this source, e.g. the
    /// 'encoding' entry of the TileJSON ('mlt' for MapLibre tile data).
    /// Consumers like the tile converter factory derive the tile format from
    /// it; HTTP response headers don't carry the tile format (tiles are
    /// usually served as 'application/octet-stream').
    /// </summary>
    public string? TileEncoding { get; set; }

    /// <inheritdoc/>
    public string Name => _urlTemplate;

    /// <summary>
    /// Gets or sets the attribution text of the tile source.
    /// </summary>
    public string Attribution { get; set; } = string.Empty;

    /// <inheritdoc/>
    public int MinZoom { get; set; }

    /// <inheritdoc/>
    public int MaxZoom { get; set; }

    /// <inheritdoc/>
    public SourceType SourceType { get; set; }

    /// <inheritdoc/>
    public Scheme Scheme { get; set; }

    /// <inheritdoc/>
    public Task<byte[]?> GetBytesAsync(string source)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public async Task<byte[]?> GetTileAsync(Tile tile)
    {
        if (_tileCache.TryGet(tile, out var cached))
        {
            return cached;
        }

        try
        {
            var url = _urlTemplate
                .Replace("{z}", tile.Zoom.ToString())
                .Replace("{x}", tile.X.ToString())
                .Replace("{y}", tile.Y.ToString());

            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseContentRead).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _tileCache.Add(tile, null);
                return null;
            }

            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

            // Cache also the miss (null): sparse tiles answered with 404 are looked up
            // repeatedly by the overzoom fallback of the VectorTileDataSource
            _tileCache.Add(tile, data);

            return data;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // Tile doesn't exist on the server, e.g. zoom level above the server's maxzoom
            _tileCache.Add(tile, null);
            return null;
        }
    }
}
