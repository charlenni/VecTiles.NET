using System.Net;
using System.Net.Sockets;
using System.Text;
using VecTiles.Common.Enums;
using HttpDataSource = VecTiles.DataSources.HttpTileDataSource.HttpTileDataSource;

namespace VecTiles.DataSources.Tests;

/// <summary>
/// Tests for the <see cref="HttpTileDataSource" /> construction and the byte cache: the
/// zoom range of the source must be exposed, because the overzoom fallback of the
/// VectorTileDataSource relies on it, and a tile must be fetched from the server only
/// once (also when the server answers with 404).
/// </summary>
public class HttpTileDataSourceTests
{
    /// <summary>
    /// Verifies that the constructor exposes the zoom range and source type of the template URL source.
    /// </summary>
    [Fact]
    public void Constructor_ExposesZoomRangeOfSource()
    {
        var source = new HttpDataSource(["https://example.org/{z}/{x}/{y}.pbf"], 5, 14);

        Assert.Equal(5, source.MinZoom);
        Assert.Equal(14, source.MaxZoom);
        Assert.Equal(SourceType.Vector, source.SourceType);
    }

    /// <summary>
    /// A tile that was fetched from the server is served by the byte cache on repeated
    /// requests, so the server sees the request only once.
    /// </summary>
    [Fact]
    public async Task GetTileAsync_ServesRepeatedRequestsFromCache()
    {
        using var server = new CountingHttpServer();
        var source = new HttpDataSource([$"http://127.0.0.1:{server.Port}/{{z}}/{{x}}/{{y}}.pbf"], 5, 14);

        var tile = new VecTiles.Common.Primitives.Tile(0, 0, 5);

        var first = await source.GetTileAsync(tile);
        var second = await source.GetTileAsync(tile);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(1, server.RequestCount);
    }

    /// <summary>
    /// A tile answered with 404 is cached as a miss: the server sees the request only
    /// once, like the repeated lookups of the overzoom fallback perform them.
    /// </summary>
    [Fact]
    public async Task GetTileAsync_CachesMisses()
    {
        using var server = new CountingHttpServer(statusCode: 404);
        var source = new HttpDataSource([$"http://127.0.0.1:{server.Port}/{{z}}/{{x}}/{{y}}.pbf"], 5, 14);

        var tile = new VecTiles.Common.Primitives.Tile(0, 0, 5);

        var first = await source.GetTileAsync(tile);
        var second = await source.GetTileAsync(tile);

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(1, server.RequestCount);
    }

    /// <summary>
    /// A minimal HTTP server on the loopback interface that answers every request with
    /// the same status code and counts the requests. Every answer is closed with
    /// 'Connection: close', so every request uses its own connection and the request
    /// count cannot be blurred by connection reuse.
    /// </summary>
    private sealed class CountingHttpServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly int _statusCode;
        private int _requestCount;
        private bool _disposed;

        public int Port { get; }

        public int RequestCount => Volatile.Read(ref _requestCount);

        public CountingHttpServer(int statusCode = 200)
        {
            _statusCode = statusCode;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptLoopAsync);
        }

        private async Task AcceptLoopAsync()
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    _ = Task.Run(() => HandleClientAsync(client));
                }
            }
            catch (ObjectDisposedException)
            {
                // The listener was stopped by the test
            }
            catch (SocketException)
            {
                // The listener was stopped by the test
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            await using (var stream = client.GetStream())
            {
                var buffer = new byte[4096];
                int received;

                // Read the request head, then drain the rest until the client stops sending
                while ((received = await stream.ReadAsync(buffer)) > 0)
                {
                    if (Encoding.ASCII.GetString(buffer, 0, received).Contains("\r\n\r\n"))
                    {
                        break;
                    }
                }

                var body = "{ \"test\": true }"u8.ToArray();
                var head = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {_statusCode} Test\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");

                Interlocked.Increment(ref _requestCount);
                await stream.WriteAsync(head);
                await stream.WriteAsync(body);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _listener.Stop();
        }
    }
}
