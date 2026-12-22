using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using VecTiles.Common.Interfaces;
using HttpTileDataSourceClass = VecTiles.DataSources.HttpTileDataSource.HttpTileDataSource;
using VecTiles.DataSources.Mapsforge;
using VecTiles.DataSources.MbTiles;
using VecTiles.DataSources.PmTiles;
using VecTiles.DataSources.VersaTiles;

namespace VecTiles.DataSources;

/// <summary>
/// This class provides a factory for creating ITileDataSource instances. The container
/// format of a source (MBTiles, PMTiles, VersaTiles, Mapsforge) is detected from the
/// first bytes of the source, not from its scheme: the scheme only selects the channel
/// the source is read from (file system, HTTP(S) server, embedded resource). Container
/// files from HTTP(S) servers or embedded resources are materialized in a temporary
/// folder and read from there; a cached file of an earlier run is reused. HTTP(S)
/// sources without a container format are used as slippy tile sources (URL templates
/// with {z}/{x}/{y} placeholders). Throws an exception for sources that are neither a
/// container nor a slippy tile source.
/// </summary>
public static class DefaultTileDataSourceFactory
{
    /// <summary>
    /// Scheme of a source URI that identifies a file in the file system.
    /// </summary>
    public const string FileScheme = "file";
    /// <summary>
    /// Scheme of a source URI that identifies an embedded manifest resource.
    /// </summary>
    public const string EmbeddedScheme = "embedded";
    /// <summary>
    /// Scheme of a source URI that identifies tiles on an unsecured HTTP server.
    /// </summary>
    public const string HttpScheme = "http";
    /// <summary>
    /// Scheme of a source URI that identifies tiles on an HTTPS server.
    /// </summary>
    public const string HttpsScheme = "https";
    /// <summary>
    /// Legacy scheme that named the container format of an MBTiles file. It is stripped
    /// before the format detection, which relies only on the content of the source.
    /// </summary>
    public const string MbTilesScheme = "mbtiles";
    /// <summary>
    /// Legacy scheme that named the container format of a Mapsforge map file. It is
    /// stripped before the format detection, which relies only on the content of the
    /// source.
    /// </summary>
    public const string MapsforgeScheme = "mapsforge";
    /// <summary>
    /// Legacy scheme that named the container format of a PMTiles archive. It is
    /// stripped before the format detection, which relies only on the content of the
    /// source.
    /// </summary>
    public const string PmTilesScheme = "pmtiles";
    /// <summary>
    /// Legacy scheme that named the container format of a VersaTiles container. It is
    /// stripped before the format detection, which relies only on the content of the
    /// source.
    /// </summary>
    public const string VersaTilesScheme = "versatiles";

    /// <summary>
    /// Number of bytes read from the start of a source for the format detection: the
    /// magic of a Mapsforge map file ('mapsforge binary OSM') is the longest at 20 bytes
    /// </summary>
    private const int HeaderLength = 20;

    /// <summary>
    /// File extensions of the supported container formats, used for the names of the
    /// cached container files in the temporary folder
    /// </summary>
    private static readonly string[] ContainerExtensions = [".mbtiles", ".pmtiles", ".versatiles", ".map"];

    /// <summary>
    /// Name of the folder below the temp directory where container files from HTTP(S)
    /// servers and embedded resources are materialized
    /// </summary>
    private const string TempFolderName = "VecTiles";

    // Shared client: a new HttpClient per request exhausts sockets under load
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = true })
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    /// <summary>
    /// The channel a source is read from
    /// </summary>
    private enum Channel
    {
        /// <summary>
        /// A file in the file system
        /// </summary>
        File,

        /// <summary>
        /// A resource on an HTTP(S) server
        /// </summary>
        Http,

        /// <summary>
        /// An embedded manifest resource
        /// </summary>
        Embedded
    }

    /// <summary>
    /// Create a ITileDataSource from provided source list
    /// </summary>
    /// <param name="sources">List of possible sources</param>
    /// <param name="minZoom">Minimum zoom of the source, 0 when unknown</param>
    /// <param name="maxZoom">Maximum zoom of the source, 22 when unknown</param>
    /// <returns>A ITileDataSource when one could created. If not, returns null.</returns>
    /// <exception cref="ArgumentException">Thrown, when source has unknown scheme or no source is given</exception>
    /// <exception cref="FileNotFoundException">Thrown, when a file source does not exist</exception>
    /// <exception cref="InvalidDataException">Thrown, when a source is neither a supported container nor a slippy tile source</exception>
    public static ITileDataSource? CreateTileDataSource(string[] sources, int minZoom = 0, int maxZoom = 22)
    {
        if (sources == null || sources.Length == 0)
            return null;

        // Always use the first one, even if there are more than one
        var source = sources[0];

        var (channel, target) = SplitSource(source);
        Console.WriteLine($"CreateTileDataSource: channel={channel}, target='{target}'");

        // Slippy tile templates cannot be sniffed: requesting a URL with placeholders
        // would yield a meaningless response
        if (channel == Channel.Http && target.Contains('{'))
        {
            Console.WriteLine("CreateTileDataSource: creating HttpTileDataSource");
            return new HttpTileDataSourceClass(sources, minZoom, maxZoom);
        }

        return channel switch
        {
            Channel.File => CreateFromFile(target, minZoom, maxZoom),
            Channel.Http => CreateFromHttp(sources, source, target, minZoom, maxZoom),
            Channel.Embedded => CreateFromEmbedded(target, minZoom, maxZoom),
            _ => throw new ArgumentException($"The channel of the source '{source}' is not supported"),
        };
    }

    /// <summary>
    /// Splits a source into its channel and its target: a file path, an HTTP(S) URL or
    /// an embedded resource URI. The legacy container schemes (mbtiles://, pmtiles://,
    /// versatiles://, mapsforge://) are stripped, the container format is detected from
    /// the content of the source.
    /// </summary>
    /// <param name="source">The source URL or file path</param>
    /// <returns>The channel of the source and its target on that channel</returns>
    /// <exception cref="ArgumentException">Thrown when the source has an unknown scheme</exception>
    private static (Channel Channel, string Target) SplitSource(string source)
    {
        var trimmed = source.Trim();

        // The mapsforge scheme URLs are decoded, following the convention of the
        // MapsforgeTileDataSource: 'mapsforge://' addresses a relative path, 'mapsforge:/'
        // an absolute path
        if (trimmed.StartsWith(MapsforgeScheme + ":", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = Uri.UnescapeDataString(trimmed[(MapsforgeScheme.Length + 1)..]).Trim();

            if (trimmed.StartsWith("//", StringComparison.Ordinal))
                trimmed = trimmed[2..];
        }
        else if (trimmed.StartsWith(MbTilesScheme + "://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[(MbTilesScheme.Length + 3)..];
        }
        else if (trimmed.StartsWith(PmTilesScheme + "://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[(PmTilesScheme.Length + 3)..];
        }
        else if (trimmed.StartsWith(VersaTilesScheme + "://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[(VersaTilesScheme.Length + 3)..];
        }

        if (trimmed.StartsWith(HttpsScheme + "://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith(HttpScheme + "://", StringComparison.OrdinalIgnoreCase))
            return (Channel.Http, trimmed);

        if (trimmed.StartsWith(FileScheme + "://", StringComparison.OrdinalIgnoreCase))
            return (Channel.File, Uri.UnescapeDataString(trimmed[(FileScheme.Length + 3)..]));

        if (trimmed.StartsWith(EmbeddedScheme + "://", StringComparison.OrdinalIgnoreCase))
            return (Channel.Embedded, trimmed);

        // Anything else with a 'scheme://' prefix has an unknown scheme. A source
        // without such a prefix is a plain file path, which also covers Windows
        // paths like 'C:\maps\zuerich.map'
        var schemeEnd = trimmed.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd > 0)
            throw new ArgumentException($"Scheme '{trimmed[..schemeEnd]}' of '{source}' is not supported");

        return (Channel.File, trimmed);
    }

    /// <summary>
    /// Creates the tile data source for a file: the container format is detected from
    /// the first bytes of the file.
    /// </summary>
    /// <param name="path">The path of the file</param>
    /// <param name="minZoom">Minimum zoom of the source, 0 when unknown</param>
    /// <param name="maxZoom">Maximum zoom of the source, 22 when unknown</param>
    /// <returns>The tile data source</returns>
    /// <exception cref="FileNotFoundException">Thrown when the file does not exist</exception>
    /// <exception cref="InvalidDataException">Thrown when the file is not a supported container</exception>
    private static ITileDataSource CreateFromFile(string path, int minZoom, int maxZoom)
    {
        var header = ReadFileHeader(path);

        return MatchContainer(header) is { } extension
            ? CreateContainer(extension, path, minZoom, maxZoom)
            : throw new InvalidDataException(
                $"The file '{path}' is not a supported tile container (MBTiles, PMTiles, VersaTiles, Mapsforge)");
    }

    /// <summary>
    /// Creates the tile data source for an HTTP(S) source: the container format is
    /// detected from the first bytes of the source, read with a range request. A
    /// container is materialized in the temporary folder; anything else is used as a
    /// slippy tile source.
    /// </summary>
    /// <param name="sources">List of possible sources, used for the slippy tile fallback</param>
    /// <param name="source">The source URL, used as cache key of the temporary folder</param>
    /// <param name="url">The URL of the source</param>
    /// <param name="minZoom">Minimum zoom of the source, 0 when unknown</param>
    /// <param name="maxZoom">Maximum zoom of the source, 22 when unknown</param>
    /// <returns>The tile data source</returns>
    private static ITileDataSource CreateFromHttp(string[] sources, string source, string url, int minZoom, int maxZoom)
    {
        // A container of an earlier run is used directly, so the source stays usable
        // when the server is unreachable or does not answer range requests anymore
        foreach (var extension in ContainerExtensions)
        {
            var cachedPath = GetTempFilePath(source, extension);

            if (File.Exists(cachedPath))
                return CreateContainer(extension, cachedPath, minZoom, maxZoom);
        }

        string? fullDownload = null;
        try
        {
            var header = TryReadHttpHeader(url, out fullDownload);

            // The server may not support range requests or may not be reachable:
            // fall back to a slippy tile source, as before the content sniffing
            if (header == null)
                return new HttpTileDataSourceClass(sources, minZoom, maxZoom);

            return MatchContainer(header) is { } extension
                ? CreateContainer(extension, GetLocalContainer(source, fullDownload, extension), minZoom, maxZoom)
                : new HttpTileDataSourceClass(sources, minZoom, maxZoom);
        }
        finally
        {
            // Partial downloads that are not needed: either the container was moved
            // into the temporary folder or the source is not a container at all
            if (fullDownload != null && File.Exists(fullDownload))
                File.Delete(fullDownload);
        }
    }

    /// <summary>
    /// Creates the tile data source for an embedded resource: the container format is
    /// detected from the first bytes of the resource. A container is materialized in
    /// the temporary folder, because the container data sources read from files.
    /// </summary>
    /// <param name="uri">The URI of the embedded resource</param>
    /// <param name="minZoom">Minimum zoom of the source, 0 when unknown</param>
    /// <param name="maxZoom">Maximum zoom of the source, 22 when unknown</param>
    /// <returns>The tile data source</returns>
    /// <exception cref="InvalidDataException">Thrown when the resource is not a supported container</exception>
    private static ITileDataSource CreateFromEmbedded(string uri, int minZoom, int maxZoom)
    {
        var bytes = ByteDataSource.GetBytesAsync(uri).GetAwaiter().GetResult();

        if (MatchContainer(bytes.AsSpan(0, Math.Min(HeaderLength, bytes.Length)).ToArray()) is not { } extension)
            throw new InvalidDataException(
                $"The embedded resource '{uri}' is not a supported tile container (MBTiles, PMTiles, VersaTiles, Mapsforge)");

        var cachedPath = GetTempFilePath(uri, extension);
        if (!File.Exists(cachedPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachedPath)!);
            File.WriteAllBytes(cachedPath, bytes);
        }

        return CreateContainer(extension, cachedPath, minZoom, maxZoom);
    }

    /// <summary>
    /// Detects the container format from the first bytes of a source.
    /// </summary>
    /// <param name="header">The first bytes of the source</param>
    /// <returns>The file extension of the container format, or null when the format is not supported</returns>
    private static string? MatchContainer(byte[] header) =>
        MbTilesTileDataSource.MatchesHeader(header) ? ".mbtiles" :
        PmTilesTileDataSource.MatchesHeader(header) ? ".pmtiles" :
        VersaTilesTileDataSource.MatchesHeader(header) ? ".versatiles" :
        MapsforgeTileDataSource.MatchesHeader(header) ? ".map" :
        null;

    /// <summary>
    /// Creates the tile data source for a container file of the given format.
    /// </summary>
    /// <param name="extension">The file extension of the container format</param>
    /// <param name="path">The path of the container file</param>
    /// <param name="minZoom">Minimum zoom of the source, 0 when unknown</param>
    /// <param name="maxZoom">Maximum zoom of the source, 22 when unknown</param>
    /// <returns>The tile data source</returns>
    private static ITileDataSource CreateContainer(string extension, string path, int minZoom, int maxZoom) =>
        extension switch
        {
            ".mbtiles" => new MbTilesTileDataSource(path),
            ".pmtiles" => new PmTilesTileDataSource(path),
            ".versatiles" => new VersaTilesTileDataSource(path),
            ".map" => new MapsforgeTileDataSource([path], minZoom, maxZoom),
            _ => throw new InvalidOperationException($"Unknown container extension '{extension}'"),
        };

    /// <summary>
    /// Gets the path of the local container file of a source from an HTTP(S) server:
    /// either the cached file of an earlier run or a new download into the temporary
    /// folder.
    /// </summary>
    /// <param name="source">The source URL, used as cache key</param>
    /// <param name="fullDownload">Path of a file that already holds the full content of
    /// the source, because the server ignored the range request of the header read</param>
    /// <param name="extension">The file extension of the container format</param>
    /// <returns>The path of the local container file</returns>
    private static string GetLocalContainer(string source, string? fullDownload, string extension)
    {
        var cachedPath = GetTempFilePath(source, extension);

        if (File.Exists(cachedPath))
            return cachedPath;

        // The server supports range requests: only the header was read, the container
        // itself still has to be downloaded
        if (fullDownload == null)
            return DownloadToTempFile(source, cachedPath);

        // The server ignored the range request: the full content is already downloaded
        Directory.CreateDirectory(Path.GetDirectoryName(cachedPath)!);
        File.Move(fullDownload, cachedPath, true);

        return cachedPath;
    }

    /// <summary>
    /// Downloads a container file from an HTTP(S) server into the temporary folder.
    /// </summary>
    /// <param name="source">The source URL, used as cache key</param>
    /// <param name="cachedPath">The path of the cached file</param>
    /// <returns>The path of the cached file</returns>
    private static string DownloadToTempFile(string source, string cachedPath)
    {
        var downloadPath = cachedPath + ".download";
        Directory.CreateDirectory(Path.GetDirectoryName(cachedPath)!);

        using (var response = Client.GetAsync(source, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
        {
            response.EnsureSuccessStatusCode();

            using var stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
            using var file = File.Create(downloadPath);
            stream.CopyTo(file);
        }

        // Move with overwrite heals a file left behind by an interrupted download
        File.Move(downloadPath, cachedPath, true);

        return cachedPath;
    }

    /// <summary>
    /// Gets the path of the cached container file of a source in the temporary folder.
    /// </summary>
    /// <param name="source">The source URL, used as cache key</param>
    /// <param name="extension">The file extension of the container format</param>
    /// <returns>The path of the cached file</returns>
    private static string GetTempFilePath(string source, string extension)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));

        return Path.Combine(Path.GetTempPath(), TempFolderName, hash + extension);
    }

    /// <summary>
    /// Reads the first bytes of a file for the format detection.
    /// </summary>
    /// <param name="path">The path of the file</param>
    /// <returns>The first bytes of the file</returns>
    /// <exception cref="FileNotFoundException">Thrown when the file does not exist</exception>
    private static byte[] ReadFileHeader(string path)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.Asynchronous);

        var length = (int)Math.Min(RandomAccess.GetLength(handle), HeaderLength);
        var header = GC.AllocateUninitializedArray<byte>(length);

        var read = 0;
        while (read < length)
        {
            var next = RandomAccess.Read(handle, header.AsSpan(read), read);
            if (next == 0)
                break;
            read += next;
        }

        return read == length ? header : header[..read];
    }

    /// <summary>
    /// Reads the first bytes of an HTTP(S) source for the format detection, with a
    /// range request. When the server ignores the range request and returns the full
    /// content, the content is written to a temporary file, so it does not have to be
    /// downloaded again.
    /// </summary>
    /// <param name="url">The URL of the source</param>
    /// <param name="fullDownload">Path of the temporary file with the full content, or
    /// null when only the header was read or the source could not be read at all</param>
    /// <returns>The first bytes of the source, or null when the source could not be read</returns>
    private static byte[]? TryReadHttpHeader(string url, out string? fullDownload)
    {
        fullDownload = null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Range = new RangeHeaderValue(0, HeaderLength - 1);

            using var response = Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
                .GetAwaiter().GetResult();

            if (response.StatusCode == HttpStatusCode.PartialContent)
            {
                var data = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                return data.Length <= HeaderLength ? data : data[..HeaderLength];
            }

            if (response.StatusCode != HttpStatusCode.OK)
                return null;

            // The server ignored the range request and sent the full content
            var tempPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            using (var stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
            using (var file = File.Create(tempPath))
            {
                stream.CopyTo(file);
            }

            fullDownload = tempPath;

            return ReadFileHeader(tempPath);
        }
        catch (Exception)
        {
            // The source cannot be sniffed: fall back to a slippy tile source
            return null;
        }
    }
}
