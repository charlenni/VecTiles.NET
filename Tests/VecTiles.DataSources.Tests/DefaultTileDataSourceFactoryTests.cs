using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using VecTiles.DataSources;
using VecTiles.DataSources.Mapsforge;
using VecTiles.DataSources.MbTiles;
using VecTiles.DataSources.PmTiles;
using VecTiles.DataSources.VersaTiles;
using HttpTileDataSourceClass = VecTiles.DataSources.HttpTileDataSource.HttpTileDataSource;
using VecTiles.Tests;

namespace VecTiles.DataSources.Tests;

/// <summary>
/// Tests for the content sniffing of the <see cref="DefaultTileDataSourceFactory"/>:
/// the container format is detected from the first bytes of the source, not from its
/// scheme or file extension. Uses the real container files of the repository and a
/// local HTTP test server for the HTTP channel.
/// </summary>
public class DefaultTileDataSourceFactoryTests
{
    /// <summary>
    /// A minimal valid MBTiles container without tiles, only with metadata entries.
    /// </summary>
    static readonly byte[] MbTilesBytes = ReadEmbeddedResource("factory-test.mbtiles");

    /// <summary>
    /// Content that is not a container format.
    /// </summary>
    static readonly byte[] JsonBytes = ReadEmbeddedResource("factory-test.json");

    readonly string _mbTilesPath = Path.Combine(RepoData.DataFiles, "zurich.mbtiles");
    readonly string _pmTilesPath = Path.Combine(RepoData.ProtomapsFiles, "zuerich.pmtiles");
    readonly string _versaTilesPath = Path.Combine(RepoData.VersaTilesFiles, "zuerich.versatiles");
    readonly string _mapsforgePath = Path.Combine(RepoData.DataFiles, "zuerich.map");

    static byte[] ReadEmbeddedResource(string name)
    {
        var resourceName = $"VecTiles.DataSources.Tests.Files.{name}";

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found");

        using var memory = new MemoryStream();
        stream.CopyTo(memory);

        return memory.ToArray();
    }

    /// <summary>
    /// The path of the cached container file of a source URL in the temporary folder,
    /// mirroring the cache key of the factory
    /// </summary>
    static string GetCachedPath(string url, string extension)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)));

        return Path.Combine(Path.GetTempPath(), "VecTiles", hash + extension);
    }

    [Fact]
    public void MatchesHeaderDetectsMbTilesTest()
    {
        Assert.True(MbTilesTileDataSource.MatchesHeader("SQLite format 3\0"u8.ToArray()));
        Assert.False(MbTilesTileDataSource.MatchesHeader("SQLite format "u8.ToArray()));
        Assert.False(MbTilesTileDataSource.MatchesHeader(JsonBytes));
    }

    [Fact]
    public void MatchesHeaderDetectsPmTilesTest()
    {
        Assert.True(PmTilesTileDataSource.MatchesHeader("PMTiles"u8.ToArray()));
        Assert.False(PmTilesTileDataSource.MatchesHeader("PMTile"u8.ToArray()));
        Assert.False(PmTilesTileDataSource.MatchesHeader("pmtiles"u8.ToArray()));
    }

    [Fact]
    public void MatchesHeaderDetectsVersaTilesTest()
    {
        Assert.True(VersaTilesTileDataSource.MatchesHeader("versatiles_v02"u8.ToArray()));
        Assert.False(VersaTilesTileDataSource.MatchesHeader("versatiles_v01"u8.ToArray()));
        Assert.False(VersaTilesTileDataSource.MatchesHeader("versatiles_v0"u8.ToArray()));
    }

    [Fact]
    public void MatchesHeaderDetectsMapsforgeTest()
    {
        Assert.True(MapsforgeTileDataSource.MatchesHeader("mapsforge binary OSM"u8.ToArray()));
        Assert.False(MapsforgeTileDataSource.MatchesHeader("mapsforge binary OS"u8.ToArray()));
        Assert.False(MapsforgeTileDataSource.MatchesHeader("mapsforge binary"u8.ToArray()));
    }

    [Theory]
    [InlineData("mbtiles")]
    [InlineData("pmtiles")]
    [InlineData("versatiles")]
    [InlineData("mapsforge")]
    public void PlainPathDetectsContainerFromContentTest(string scheme)
    {
        var path = scheme switch
        {
            "mbtiles" => _mbTilesPath,
            "pmtiles" => _pmTilesPath,
            "versatiles" => _versaTilesPath,
            "mapsforge" => _mapsforgePath,
            _ => throw new ArgumentOutOfRangeException(nameof(scheme)),
        };

        var expectedType = scheme switch
        {
            "mbtiles" => typeof(MbTilesTileDataSource),
            "pmtiles" => typeof(PmTilesTileDataSource),
            "versatiles" => typeof(VersaTilesTileDataSource),
            "mapsforge" => typeof(MapsforgeTileDataSource),
            _ => throw new ArgumentOutOfRangeException(nameof(scheme)),
        };

        // A plain path and the legacy scheme must both detect the format from the content
        var withoutScheme = DefaultTileDataSourceFactory.CreateTileDataSource([path]);
        var withScheme = DefaultTileDataSourceFactory.CreateTileDataSource([$"{scheme}://{path}"]);

        Assert.IsType(expectedType, withoutScheme);
        Assert.IsType(expectedType, withScheme);
    }

    [Fact]
    public void FileUrlDetectsContainerFromContentTest()
    {
        var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource(["file://" + _mbTilesPath]);

        Assert.IsType<MbTilesTileDataSource>(dataSource);
    }

    [Fact]
    public void WrongFileExtensionIsIgnoredTest()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vec-tiles-factory-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(path, MbTilesBytes);

            var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource([path]);

            Assert.IsType<MbTilesTileDataSource>(dataSource);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void NonContainerFileThrowsTest()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vec-tiles-factory-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(path, JsonBytes);

            Assert.Throws<InvalidDataException>(() =>
                DefaultTileDataSourceFactory.CreateTileDataSource([path]));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void EmptyFileThrowsTest()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vec-tiles-factory-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(path, []);

            Assert.Throws<InvalidDataException>(() =>
                DefaultTileDataSourceFactory.CreateTileDataSource([path]));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MissingFileThrowsTest()
    {
        Assert.ThrowsAny<Exception>(() =>
            DefaultTileDataSourceFactory.CreateTileDataSource([$"file://{Path.GetTempPath()}/missing-{Guid.NewGuid():N}.mbtiles"]));
    }

    [Fact]
    public void EmbeddedContainerIsMaterializedInTempFolderTest()
    {
        var url = "embedded://Files/factory-test.mbtiles";
        var cachedPath = GetCachedPath(url, ".mbtiles");

        try
        {
            if (File.Exists(cachedPath)) File.Delete(cachedPath);

            var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource([url]);

            Assert.IsType<MbTilesTileDataSource>(dataSource);
            Assert.True(File.Exists(cachedPath));
        }
        finally
        {
            if (File.Exists(cachedPath)) File.Delete(cachedPath);
        }
    }

    [Fact]
    public void EmbeddedNonContainerThrowsTest()
    {
        Assert.Throws<InvalidDataException>(() =>
            DefaultTileDataSourceFactory.CreateTileDataSource(["embedded://Files/factory-test.json"]));
    }

    [Fact]
    public void SlippyTileTemplateIsNotSniffedTest()
    {
        // The URL template would be meaningless to sniff: it is used as slippy tile
        // source directly, even though the server behind it might serve a container
        var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource(
            ["http://tiles.example.org/data/{z}/{x}/{y}.pbf"]);

        Assert.IsType<HttpTileDataSourceClass>(dataSource);
    }

    [Fact]
    public void UnreachableHttpContainerFallsBackToSlippyTest()
    {
        var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource(
            ["http://127.0.0.1:1/zuerich.mbtiles"]);

        Assert.IsType<HttpTileDataSourceClass>(dataSource);
    }

    [Fact]
    public async Task HttpContainerWithRangeSupportIsCachedTest()
    {
        using var server = new TestTileServer(supportsRange: true);
        var cachedPath = GetCachedPath(server.Url, ".mbtiles");

        try
        {
            if (File.Exists(cachedPath)) File.Delete(cachedPath);

            var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource([server.Url]);

            Assert.IsType<MbTilesTileDataSource>(dataSource);
            Assert.True(File.Exists(cachedPath));

            // The cached file must be reused: the server is stopped before the second call
            server.Dispose();

            var cachedDataSource = DefaultTileDataSourceFactory.CreateTileDataSource([server.Url]);

            Assert.IsType<MbTilesTileDataSource>(cachedDataSource);
        }
        finally
        {
            if (File.Exists(cachedPath)) File.Delete(cachedPath);
        }
    }

    [Fact]
    public async Task HttpContainerWithIgnoredRangeRequestIsCachedTest()
    {
        using var server = new TestTileServer(supportsRange: false);
        var cachedPath = GetCachedPath(server.Url, ".mbtiles");

        try
        {
            if (File.Exists(cachedPath)) File.Delete(cachedPath);

            var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource([server.Url]);

            Assert.IsType<MbTilesTileDataSource>(dataSource);
            Assert.True(File.Exists(cachedPath));
        }
        finally
        {
            if (File.Exists(cachedPath)) File.Delete(cachedPath);
        }
    }

    [Fact]
    public async Task HttpNonContainerFallsBackToSlippyTest()
    {
        using var server = new TestTileServer(supportsRange: false, content: JsonBytes, extension: ".json");

        var dataSource = DefaultTileDataSourceFactory.CreateTileDataSource([server.Url]);

        Assert.IsType<HttpTileDataSourceClass>(dataSource);
    }

    /// <summary>
    /// A local HTTP server that serves a fixed content: either with range support
    /// (answers a range request with 206 PartialContent) or without (always answers
    /// with 200 and the full content)
    /// </summary>
    sealed class TestTileServer : IDisposable
    {
        readonly HttpListener _listener = new();

        readonly byte[] _content;
        readonly bool _supportsRange;

        public TestTileServer(byte[]? content = null, string extension = ".mbtiles", bool supportsRange = true)
        {
            _content = content ?? MbTilesBytes;
            _supportsRange = supportsRange;

            var port = GetFreePort();
            Url = $"http://127.0.0.1:{port}/data{extension}";
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _listenTask = Task.Run(ListenLoop);
        }

        /// <summary>
        /// The URL of the served container file
        /// </summary>
        public string Url { get; }

        readonly Task _listenTask;

        static int GetFreePort()
        {
            using var socket = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            socket.Start();
            var port = ((IPEndPoint)socket.LocalEndpoint).Port;
            socket.Stop();

            return port;
        }

        async Task ListenLoop()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;

                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception)
                {
                    // The listener was stopped
                    return;
                }

                try
                {
                    var rangeHeader = context.Request.Headers["Range"];

                    if (_supportsRange && rangeHeader != null)
                    {
                        // 'bytes=0-19' is the only range the factory requests
                        var start = int.Parse(rangeHeader.Split('=')[1].Split('-')[0]);
                        var end = Math.Min(start + 19, _content.Length - 1);
                        var length = end - start + 1;

                        context.Response.StatusCode = (int)HttpStatusCode.PartialContent;
                        context.Response.ContentType = "application/octet-stream";
                        context.Response.ContentLength64 = length;
                        context.Response.Headers["Content-Range"] = $"bytes {start}-{end}/{_content.Length}";
                        await context.Response.OutputStream.WriteAsync(_content.AsMemory(start, length));
                    }
                    else
                    {
                        context.Response.StatusCode = (int)HttpStatusCode.OK;
                        context.Response.ContentType = "application/octet-stream";
                        context.Response.ContentLength64 = _content.Length;
                        await context.Response.OutputStream.WriteAsync(_content);
                    }

                    context.Response.Close();
                }
                catch (Exception)
                {
                    // The client went away
                    context.Response.Close();
                }
            }
        }

        public void Dispose()
        {
            try
            {
                _listener.Stop();
                _listener.Close();
            }
            catch (Exception)
            {
                // Already stopped
            }
        }
    }
}
