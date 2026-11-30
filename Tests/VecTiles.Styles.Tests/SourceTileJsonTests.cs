using System.Net;
using System.Net.Sockets;
using System.Text;
using VecTiles.Common.Interfaces;
using VecTiles.Converters.MVT;
using VecTiles.DataSources;
using VecTiles.TileDataSources;
using VecTiles.Styles.MapLibre;

namespace VecTiles.Styles.MapboxTests;

/// <summary>
/// Tests for the TileJSON resolution of a source that points to an http(s)
/// URL without tile placeholders and without a file extension (e.g. the
/// vector source of the OpenFreeMap styles).
/// </summary>
public class SourceTileJsonTests
{
    /// <summary>
    /// Verifies that an http(s) source URL without tile placeholders is
    /// resolved as TileJSON, even without a .json extension: the tile urls,
    /// zoom range and attribution are taken from it.
    /// </summary>
    [Fact]
    public async Task HttpSourceWithoutExtensionIsResolvedAsTileJsonTest()
    {
        const string tileJson = """
            {
              "tilejson": "3.0.0",
              "minzoom": 0,
              "maxzoom": 6,
              "attribution": "Test attribution",
              "tiles": ["https://example.com/tiles/{z}/{x}/{y}.pbf"]
            }
            """;

        using var server = await TestHttpServer.ServeAsync("application/json", tileJson);

        var styleFile = await StyleFileLoader.Load(CreateStyle(server.Url), createSources: true,
            vectorTileConnectionFactory: _ => new MvtTileConverter(IdentityTagsConverter.Instance));

        var source = styleFile.Sources["demotiles"];

        Assert.Equal("https://example.com/tiles/{z}/{x}/{y}.pbf", source.Tiles![0]);
        Assert.Equal(6, source.DataSource!.MaxZoom);
        Assert.Equal("Test attribution", source.Attribution);
    }

    /// <summary>
    /// Verifies that an http(s) source URL without tile placeholders that is
    /// not a TileJSON is kept as tile template instead of failing the load.
    /// </summary>
    [Fact]
    public async Task HttpSourceWithoutPlaceholdersThatIsNoTileJsonKeepsUrlTest()
    {
        using var server = await TestHttpServer.ServeAsync("text/plain", "not a tilejson");

        var styleFile = await StyleFileLoader.Load(CreateStyle(server.Url), createSources: true,
            vectorTileConnectionFactory: _ => new MvtTileConverter(IdentityTagsConverter.Instance));

        var source = styleFile.Sources["demotiles"];

        // The URL is not resolvable as TileJSON, so it stays the tile template
        // of the created data source
        Assert.Null(source.Tiles);

        var dataSource = Assert.IsType<VectorTileDataSource>(source.DataSource);
        var innerSource = (VecTiles.DataSources.HttpTileDataSource.HttpTileDataSource?)typeof(VectorTileDataSource)
            .GetField("_dataSource", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(dataSource);

        Assert.NotNull(innerSource);
        Assert.Equal(server.Url, innerSource.Sources[0]);
    }

    /// <summary>
    /// Writes a style file with a single vector source referencing the given
    /// URL, and returns its file URL.
    /// </summary>
    private static string CreateStyle(string sourceUrl)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "VecTilesSourceTileJsonTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        var stylePath = Path.Combine(tempDir, "style.json");
        File.WriteAllText(stylePath,
            $$"""
            {
              "version": 8,
              "sources": {
                "demotiles": {
                  "type": "vector",
                  "url": "{{sourceUrl}}"
                }
              },
              "layers": []
            }
            """);

        return $"file://{stylePath}";
    }
}

/// <summary>
/// Minimal HTTP server over a TCP listener that serves a single response to
/// the first request; the served URL has no file extension and no tile
/// placeholders, so it only passes the TileJSON heuristics of the source.
/// </summary>
internal sealed class TestHttpServer : IDisposable
{
    private readonly TcpListener _listener;

    private TestHttpServer(TcpListener listener, string url)
    {
        _listener = listener;
        Url = url;
    }

    /// <summary>Gets the base URL of the server, without a file extension.</summary>
    public string Url { get; }

    /// <summary>
    /// Starts a server on a free localhost port that answers the first
    /// request with the given body.
    /// </summary>
    public static async Task<TestHttpServer> ServeAsync(string contentType, string body)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = new TestHttpServer(listener, $"http://127.0.0.1:{port}/tiles");
        _ = server.ServeOneAsync(contentType, body);

        return server;
    }

    private async Task ServeOneAsync(string contentType, string body)
    {
        try
        {
            using var client = await _listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();

            // Read the request headers
            var buffer = new byte[65536];
            var request = new StringBuilder();
            while (!request.ToString().Contains("\r\n\r\n"))
            {
                var read = await stream.ReadAsync(buffer);
                if (read == 0)
                    break;
                request.Append(Encoding.ASCII.GetString(buffer, 0, read));
            }

            var bodyBytes = Encoding.UTF8.GetBytes(body);
            var header = $"HTTP/1.1 200 OK\r\nContent-Type: {contentType}\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";

            await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
            await stream.WriteAsync(bodyBytes);
        }
        catch
        {
            // The client may hang up early; the test asserts on the outcome
        }
    }

    public void Dispose() => _listener.Stop();
}
