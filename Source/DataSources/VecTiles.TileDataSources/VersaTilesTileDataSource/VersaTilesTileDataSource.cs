using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;

namespace VecTiles.DataSources.VersaTiles;

/// <summary>
/// An <see cref="ITileDataSource"/> implementation for VersaTiles containers
/// (see https://github.com/versatiles-org/versatiles-spec/blob/main/v02/readme.md).
/// </summary>
/// <remarks>
/// A VersaTiles container bundles all tiles of a tileset in a single file, organized in
/// blocks of up to 256x256 tiles. This data source reads the header, the JSON metadata
/// and the Brotli compressed block index when it is created and fetches single tile byte
/// ranges on demand — from a file via positioned reads or from an HTTP(S) server via range
/// requests. The tile index of each block is read on first access and kept in a small
/// cache; tiles are decompressed on the fly according to the precompression of the header
/// and passed through to an <see cref="ITileConverter"/> unchanged.
/// </remarks>
public class VersaTilesTileDataSource : ITileDataSource, IDisposable
{
    private const string SchemePrefix = "versatiles://";
    private const int TileIndexCacheSize = 4;

    private readonly IVersaTilesRangeReader _rangeReader;
    private readonly VersaTilesHeader _header;
    private readonly Dictionary<(int Level, uint Column, uint Row), VersaTilesBlockIndexEntry> _blocks;
    private readonly VersaTilesMetadata? _metadata;
    private readonly object _tileIndexCacheLock = new();
    private readonly Dictionary<(int Level, uint Column, uint Row), byte[]> _tileIndexCache = new();
    private bool _disposed;

    ///  <summary>
    ///  Initializes a new instance of the <see cref="VersaTilesTileDataSource"/> class for the given source.
    ///  </summary>
    ///  <param name="source">The VersaTiles container as URL: 'versatiles://file://path/to/container.versatiles'
    ///  for a file, 'versatiles://https://host/path/container.versatiles' or
    ///  'versatiles://http://host/path/container.versatiles' for an HTTP(S) server that supports range
    ///  requests. The 'versatiles://' prefix and the 'file://' prefix are optional, a plain file path is
    ///  also accepted.</param>
    ///  <param name="minZoom">Minimum zoom of the source, used to restrict the zoom range of the container</param>
    ///  <param name="maxZoom">Maximum zoom of the source, used to restrict the zoom range of the container</param>
    ///  <exception cref="ArgumentException">Thrown when no source is given or the zoom range does not intersect the zoom range of the container</exception>
    ///  <exception cref="FileNotFoundException">Thrown when the container file does not exist</exception>
    ///  <exception cref="InvalidDataException">Thrown when the file is not a VersaTiles container or it is corrupt</exception>
    ///  <exception cref="NotSupportedException">Thrown when the precompression of the container is not supported</exception>
    public VersaTilesTileDataSource(string source, int minZoom = 0, int maxZoom = 22)
    {
        if (string.IsNullOrWhiteSpace(source))
            throw new ArgumentException("A versatiles source must be provided", nameof(source));

        Source = StripScheme(source);
        _rangeReader = CreateRangeReader(Source);

        try
        {
            var headerBytes = _rangeReader.ReadAsync(0, VersaTilesHeader.Length).GetAwaiter().GetResult();
            _header = VersaTilesHeader.Parse(headerBytes);

            _metadata = ReadMetadata();

            Name = _metadata?.Name ?? string.Empty;
            Attribution = _metadata?.Attribution ?? string.Empty;

            SourceType = ReadSourceType();
            MinZoom = _header.MinZoom;
            MaxZoom = _header.MaxZoom;

            // Restrict the zoom range of the container by the zoom range given in the parameters.
            // Above the container's maximum zoom level the tile data of the highest zoom level is
            // overzoomed by the calling side, below the container's minimum zoom level no data exists.
            MinZoom = Math.Max(minZoom, MinZoom);
            MaxZoom = Math.Min(maxZoom, MaxZoom);

            if (MinZoom > MaxZoom)
                throw new ArgumentException(
                    $"The zoom range {minZoom}-{maxZoom} passed to the data source does not intersect " +
                    $"the zoom range {_header.MinZoom}-{_header.MaxZoom} of the versatiles container");

            (Center, CenterZoom) = ReadCenter();

            var blockIndexData = _rangeReader.ReadAsync(
                    (long)_header.BlockIndexOffset, checked((int)_header.BlockIndexLength))
                .GetAwaiter().GetResult();
            var blockIndex = VersaTilesBlockIndex.Deserialize(Decompress(blockIndexData, VersaTilesCompression.Brotli));

            _blocks = blockIndex.Entries.ToDictionary(
                entry => (entry.Level, entry.Column, entry.Row));
        }
        catch
        {
            _rangeReader.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Checks whether the given first bytes of a source are the file identifier of a
    /// VersaTiles container, so the factory can detect the container format from the
    /// content of a source instead of its scheme
    /// </summary>
    /// <param name="header">The first bytes of the source</param>
    /// <returns>True when the bytes start with the VersaTiles file identifier</returns>
    public static bool MatchesHeader(ReadOnlySpan<byte> header) =>
        header.Length >= VersaTilesHeader.Magic.Length &&
        header[..VersaTilesHeader.Magic.Length].SequenceEqual(Encoding.UTF8.GetBytes(VersaTilesHeader.Magic));

    /// <summary>
    /// The source URL this data source was created for, without the 'versatiles://' prefix.
    /// </summary>
    public string Source { get; }

    /// <summary>
    /// The parsed header of the container.
    /// </summary>
    public VersaTilesHeader Header => _header;

    /// <summary>
    /// Tile format of the tiles, as declared by the 'encoding' entry of the
    /// style source ('mvt' or 'mlt'); overrides the tile format of the header.
    /// Null when the style file declares none and the header tile format decides.
    /// </summary>
    public string? TileEncoding { get; set; }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string Attribution { get; }

    ///  <summary>
    ///  Minimum zoom level of the source; restricted by the zoom range given to the constructor.
    ///  </summary>
    public int MinZoom { get; }

    ///  <summary>
    ///  Maximum zoom level of the source; restricted by the zoom range given to the constructor.
    ///  </summary>
    public int MaxZoom { get; }

    ///  <summary>
    ///  Vector data for MVT, MapLibre and GeoJSON based tiles, raster data for image tiles and
    ///  vector data for containers of unknown tile format that declare vector layers in their
    ///  metadata.
    ///  </summary>
    public SourceType SourceType { get; }

    ///  <summary>
    ///  VersaTiles tile coordinates follow the XYZ scheme (tile origin at top-left).
    ///  </summary>
    public Scheme Scheme { get; } = Scheme.Xyz;

    ///  <summary>
    ///  Center of the container as longitude/latitude, read from the JSON metadata ('center'
    ///  entry) or, if that is missing, from the midpoint of the bounding box of the header.
    ///  Empty if neither provides a usable center.
    ///  </summary>
    public float[] Center { get; } = [];

    ///  <summary>
    ///  Zoom level of the center of the container, read from the JSON metadata of the container,
    ///  null if it does not provide a usable value.
    ///  </summary>
    public float? CenterZoom { get; }

    /// <summary>
    /// Get binary data for a tile from the container.
    /// </summary>
    /// <param name="tile">Tile to get binary data for</param>
    /// <returns>Task which returns the binary data of the tile, or null when the container does not contain the tile</returns>
    public async Task<byte[]?> GetTileAsync(Tile tile)
    {
        if (tile.Zoom is < 0 or > 30 || tile.X >= 1L << tile.Zoom || tile.Y >= 1L << tile.Zoom)
            return null;

        var blockKey = (tile.Zoom, (uint)(tile.X / VersaTilesBlockIndex.BlockSize),
            (uint)(tile.Y / VersaTilesBlockIndex.BlockSize));

        if (!_blocks.TryGetValue(blockKey, out var block))
            return null;

        var col = tile.X % VersaTilesBlockIndex.BlockSize;
        var row = tile.Y % VersaTilesBlockIndex.BlockSize;

        if (col < block.ColMin || col > block.ColMax || row < block.RowMin || row > block.RowMax)
            return null;

        var tileIndex = await GetTileIndexAsync(block, blockKey).ConfigureAwait(false);

        var columns = block.ColMax - block.ColMin + 1;
        var index = (int)((row - block.RowMin) * columns + (col - block.ColMin));
        var entryOffset = index * 12;

        if (entryOffset + 12 > tileIndex.Length)
            throw new InvalidDataException(
                $"The tile index of the block at zoom level {block.Level}, block column {block.Column}, " +
                $"block row {block.Row} of the versatiles container is too short");

        var blobOffset = System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(tileIndex.AsSpan(entryOffset));
        var blobLength = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(tileIndex.AsSpan(entryOffset + 8));

        // A length of 0 marks a tile that does not exist, its offset must be ignored
        if (blobLength == 0)
            return null;

        var data = await _rangeReader.ReadAsync(
                (long)(block.Offset + blobOffset), checked((int)blobLength))
            .ConfigureAwait(false);

        return Decompress(data, _header.Precompression);
    }

    ///  <summary>
    ///  Get binary data for a non-tiled source in URL notation. Not supported for this data source.
    ///  </summary>
    ///  <param name="source">Source as URL string</param>
    ///  <returns>Task which returns binary data</returns>
    ///  <exception cref="NotImplementedException">Always thrown, because this data source does not provide this method</exception>
    public Task<byte[]?> GetBytesAsync(string source)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// Releases the file or HTTP resources of the data source.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _rangeReader.Dispose();
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Strips the 'versatiles://' prefix and an optional 'file://' prefix from a source URL.
    /// </summary>
    /// <param name="source">The source URL</param>
    /// <returns>The path or URL of the container</returns>
    private static string StripScheme(string source)
    {
        var stripped = source.StartsWith(SchemePrefix, StringComparison.OrdinalIgnoreCase)
            ? source[SchemePrefix.Length..]
            : source;

        return stripped.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
            ? stripped["file://".Length..]
            : stripped;
    }

    /// <summary>
    /// Creates the range reader for the source: a positioned file reader for file paths and
    /// an HTTP range request reader for http(s) URLs.
    /// </summary>
    /// <param name="source">The path or URL of the container</param>
    /// <returns>The range reader</returns>
    private static IVersaTilesRangeReader CreateRangeReader(string source)
    {
        if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return new HttpRangeReader(source);

        if (!File.Exists(source))
            throw new FileNotFoundException($"The versatiles container does not exist: '{source}'", source);

        return new FileRangeReader(source);
    }

    /// <summary>
    /// Reads and decompresses the JSON metadata of the container, if it has any.
    /// </summary>
    /// <returns>The metadata, or null when the container has no metadata chunk</returns>
    private VersaTilesMetadata? ReadMetadata()
    {
        if (_header.MetadataLength == 0)
            return null;

        var data = _rangeReader.ReadAsync((long)_header.MetadataOffset, checked((int)_header.MetadataLength))
            .GetAwaiter().GetResult();

        return VersaTilesMetadata.Parse(Decompress(data, _header.Precompression));
    }

    /// <summary>
    /// Determines the source type from the tile format of the header and the vector layers of the metadata.
    /// </summary>
    /// <returns>The source type</returns>
    private SourceType ReadSourceType()
    {
        return _header.TileFormat switch
        {
            VersaTilesTileFormat.Mvt or VersaTilesTileFormat.Mlt => SourceType.Vector,
            VersaTilesTileFormat.Png or VersaTilesTileFormat.Jpg or VersaTilesTileFormat.Webp or
                VersaTilesTileFormat.Avif or VersaTilesTileFormat.Svg => SourceType.Raster,
            _ => _metadata is { VectorLayerCount: > 0 } ? SourceType.Vector : SourceType.Raster
        };
    }

    /// <summary>
    /// Reads the center of the container: first from the 'center' entry of the JSON metadata,
    /// then from the midpoint of the bounding box of the header. An empty center and no zoom
    /// are returned when nothing is usable.
    /// </summary>
    /// <returns>The center as longitude/latitude and its zoom level</returns>
    private (float[] Center, float? CenterZoom) ReadCenter()
    {
        var center = _metadata?.ReadCenter();
        if (center.HasValue)
            return center.Value;

        // Fall back to the midpoint of the bounding box of the header
        var bbox = _header;
        if (bbox.MinLongitude < -180 || bbox.MinLongitude > 180 || bbox.MinLatitude < -90 || bbox.MinLatitude > 90)
            return ([], null);

        return ([(float)((bbox.MinLongitude + bbox.MaxLongitude) / 2),
                (float)((bbox.MinLatitude + bbox.MaxLatitude) / 2)], null);
    }

    ///  <summary>
    ///  Reads, decompresses and caches the tile index of a block.
    ///  </summary>
    ///  <param name="block">The block index entry of the block</param>
    ///  <param name="blockKey">The block key of the block, used as cache key</param>
    ///  <returns>The decompressed bytes of the tile index</returns>
    private async Task<byte[]> GetTileIndexAsync(VersaTilesBlockIndexEntry block,
        (int Level, uint Column, uint Row) blockKey)
    {
        lock (_tileIndexCacheLock)
        {
            if (_tileIndexCache.TryGetValue(blockKey, out var cached))
                return cached;
        }

        var data = await _rangeReader.ReadAsync(
                (long)(block.Offset + block.BlobsLength), checked((int)block.TileIndexLength))
            .ConfigureAwait(false);

        var tileIndex = Decompress(data, VersaTilesCompression.Brotli);

        lock (_tileIndexCacheLock)
        {
            if (_tileIndexCache.Count >= TileIndexCacheSize)
                _tileIndexCache.Clear();
            _tileIndexCache[blockKey] = tileIndex;
        }

        return tileIndex;
    }

    /// <summary>
    /// Decompresses a section of the container according to its compression.
    /// </summary>
    /// <param name="data">The compressed bytes</param>
    /// <param name="compression">The compression of the section</param>
    /// <returns>The decompressed bytes, or the input bytes when the section is not compressed</returns>
    /// <exception cref="NotSupportedException">Thrown when the compression is not supported</exception>
    private static byte[] Decompress(byte[] data, VersaTilesCompression compression)
    {
        return compression switch
        {
            VersaTilesCompression.None => data,
            VersaTilesCompression.Gzip => Decompress(data, static stream => new GZipStream(stream, CompressionMode.Decompress)),
            VersaTilesCompression.Brotli => Decompress(data, static stream => new BrotliStream(stream, CompressionMode.Decompress)),
            _ => throw new NotSupportedException($"The versatiles precompression '{compression}' is not supported")
        };
    }

    /// <summary>
    /// Decompresses a byte array with a decompressor created by the given factory.
    /// </summary>
    /// <param name="data">The compressed bytes</param>
    /// <param name="createDecompressor">Factory for the decompression stream around the input</param>
    /// <returns>The decompressed bytes</returns>
    private static byte[] Decompress(byte[] data, Func<Stream, Stream> createDecompressor)
    {
        using var input = new MemoryStream(data);
        using var decompressor = createDecompressor(input);
        using var output = new MemoryStream(data.Length * 2);
        decompressor.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>
    /// Reads a byte range from a VersaTiles container.
    /// </summary>
    private interface IVersaTilesRangeReader : IDisposable
    {
        /// <summary>
        /// Reads the given range of bytes from the container.
        /// </summary>
        /// <param name="offset">Offset of the range, relative to the start of the container</param>
        /// <param name="length">Length of the range in bytes</param>
        /// <returns>The bytes of the range</returns>
        Task<byte[]> ReadAsync(long offset, int length);
    }

    /// <summary>
    /// Reads byte ranges from a VersaTiles file in the file system with positioned reads, so only
    /// the requested bytes are read and held in memory.
    /// </summary>
    private sealed class FileRangeReader : IVersaTilesRangeReader
    {
        private readonly SafeFileHandle _fileHandle;

        public FileRangeReader(string path)
        {
            _fileHandle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.Asynchronous);
        }

        public async Task<byte[]> ReadAsync(long offset, int length)
        {
            var data = GC.AllocateUninitializedArray<byte>(length);
            await RandomAccess.ReadAsync(_fileHandle, data, offset).ConfigureAwait(false);
            return data;
        }

        public void Dispose()
        {
            _fileHandle.Dispose();
        }
    }

    /// <summary>
    /// Reads byte ranges from a VersaTiles container on an HTTP(S) server with range requests. The
    /// server must support range requests, which all VersaTiles hosting is required to provide.
    /// </summary>
    private sealed class HttpRangeReader : IVersaTilesRangeReader
    {
        // Shared client: a new HttpClient per reader exhausts sockets under load
        private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = true })
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        private readonly Uri _uri;

        public HttpRangeReader(string url)
        {
            _uri = new Uri(url);
        }

        public async Task<byte[]> ReadAsync(long offset, int length)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _uri);
            request.Headers.Range = new RangeHeaderValue(offset, offset + length - 1);

            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            if (response.StatusCode != HttpStatusCode.PartialContent)
                throw new InvalidDataException($"The server of '{_uri}' does not support range requests");

            var data = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (data.Length != length)
                throw new InvalidDataException(
                    $"The server of '{_uri}' returned {data.Length} bytes instead of the requested {length}");

            return data;
        }

        public void Dispose()
        {
            // The shared HttpClient is not disposed
        }
    }
}
