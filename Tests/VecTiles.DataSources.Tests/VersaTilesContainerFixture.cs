using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using VecTiles.DataSources.VersaTiles;

namespace VecTiles.DataSources.Tests;

/// <summary>
/// Builds VersaTiles containers in a temporary directory, so the tests of the
/// VersaTiles tile data source run against containers that follow the specification
/// v02 (see https://github.com/versatiles-org/versatiles-spec/blob/main/v02/readme.md)
/// without depending on external test data.
/// </summary>
public sealed class VersaTilesContainerFixture : IDisposable
{
    /// <summary>
    /// MVT like tile blobs, starting with a protobuf field tag of a layer message
    /// followed by a layer name, as an MVT converter would expect it. Declared before
    /// the blocks, because static field initializers run in declaration order.
    /// </summary>
    public static readonly byte[] Blob1 = [0x1a, 0x07, 0x0a, 0x05, 0x77, 0x61, 0x74, 0x65, 0x72];
    public static readonly byte[] Blob2 = [0x1a, 0x08, 0x0a, 0x06, 0x62, 0x75, 0x69, 0x6c, 0x64, 0x69];
    public static readonly byte[] Blob3 = [0x1a, 0x08, 0x0a, 0x06, 0x62, 0x6f, 0x75, 0x6e, 0x64, 0x73];

    /// <summary>
    /// The container holds three blocks: one block at zoom level 10 with three tile
    /// entries (two of them referencing the same blob, one without a blob), one block
    /// at zoom level 12 and one block at zoom level 4.
    /// </summary>
    public static readonly VersaTilesBlockSpec BlockA =
        new(10, 2, 1, 24, 102, 26, 102,
        [
            (24, 102, Blob1),
            (25, 102, Blob1),
            (26, 102, null)
        ]);

    public static readonly VersaTilesBlockSpec BlockB =
        new(12, 5, 3, 13, 200, 13, 200, [(13, 200, Blob2)]);

    public static readonly VersaTilesBlockSpec BlockC =
        new(4, 0, 0, 8, 5, 8, 5, [(8, 5, Blob3)]);

    public static readonly (double MinLon, double MinLat, double MaxLon, double MaxLat) BoundingBox =
        (8.0, 47.0, 9.0, 48.0);

    private const string MetadataJson =
        "{\"name\":\"VersaTiles Test\",\"attribution\":\"(c) Test\",\"center\":[8.5,47.3,10]," +
        "\"vector_layers\":[{\"id\":\"water\"}]}";

    public VersaTilesContainerFixture()
    {
        DirectoryPath = Path.Combine(Path.GetTempPath(), "versatiles-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);

        GzipContainerPath = WriteContainer("gzip.versatiles", VersaTilesTileFormat.Mvt, VersaTilesCompression.Gzip,
            BoundingBox, MetadataJson, BlockA, BlockB, BlockC);
        BrotliContainerPath = WriteContainer("brotli.versatiles", VersaTilesTileFormat.Mlt, VersaTilesCompression.Brotli,
            BoundingBox, MetadataJson, BlockA, BlockB, BlockC);
        InvalidFilePath = WriteFile("not-versatiles.json", "{ \"name\": \"not a container\" }");
    }

    public string DirectoryPath { get; }

    /// <summary>
    /// MVT container with gzip precompression, zoom levels 4 to 12
    /// </summary>
    public string GzipContainerPath { get; }

    /// <summary>
    /// MLT container with brotli precompression, zoom levels 4 to 12
    /// </summary>
    public string BrotliContainerPath { get; }

    /// <summary>
    /// A JSON file that is not a VersaTiles container
    /// </summary>
    public string InvalidFilePath { get; }

    /// <summary>
    /// Writes a VersaTiles container: header, metadata chunk, blocks (tile blobs plus
    /// Brotli compressed tile index) and Brotli compressed block index. Tile blobs that
    /// appear more than once (the same byte array instance) are stored once and
    /// referenced multiple times.
    /// </summary>
    public string WriteContainer(string fileName, VersaTilesTileFormat tileFormat,
        VersaTilesCompression precompression,
        (double MinLon, double MinLat, double MaxLon, double MaxLat) boundingBox,
        string? metadataJson, params VersaTilesBlockSpec[] blocks)
    {
        var metadataBytes = metadataJson is null
            ? []
            : Compress(Encoding.UTF8.GetBytes(metadataJson), precompression);

        // Layout of the file: header, metadata, blocks, block index
        var metadataOffset = (ulong)VersaTilesHeader.Length;
        var blocksOffset = metadataOffset + (ulong)metadataBytes.Length;

        var blockIndexEntries = new List<byte[]>();
        var blockEntries = new List<(int Level, uint Column, uint Row, byte ColMin, byte RowMin, byte ColMax,
            byte RowMax, ulong Offset, ulong BlobsLength, uint TileIndexLength)>();

        using var blocksStream = new MemoryStream();

        foreach (var block in blocks)
        {
            // Concatenate the tile blobs, reusing blobs that are referenced multiple times
            var blobOffsets = new Dictionary<byte[], (ulong Offset, uint Length)>(ReferenceEqualityComparer.Instance);
            var tileEntries = new Dictionary<(int Col, int Row), (ulong Offset, uint Length)>();
            var blobStart = blocksStream.Position;
            var blockStart = blobStart + (long)blocksOffset;

            foreach (var (col, row, blob) in block.Tiles)
            {
                if (blob is null)
                    continue;

                if (!blobOffsets.TryGetValue(blob, out var blobEntry))
                {
                    // Tile blob offsets are relative to the beginning of the block, the
                    // blobs themselves are compressed with the precompression of the container
                    var compressedBlob = Compress(blob, precompression);
                    blobEntry = ((ulong)(blocksStream.Position - blobStart), (uint)compressedBlob.Length);
                    blocksStream.Write(compressedBlob);
                    blobOffsets[blob] = blobEntry;
                }

                tileEntries[(col, row)] = blobEntry;
            }

            var blobsLength = blocksStream.Position - blobStart;

            // The tile index: 12 bytes per tile of the tile range, Brotli compressed
            var columns = block.ColMax - block.ColMin + 1;
            var rows = block.RowMax - block.RowMin + 1;
            var tileIndex = new byte[columns * rows * 12];

            foreach (var ((col, row), blobEntry) in tileEntries)
            {
                var index = (row - block.RowMin) * columns + (col - block.ColMin);
                BinaryPrimitives.WriteUInt64BigEndian(tileIndex.AsSpan(index * 12), blobEntry.Offset);
                BinaryPrimitives.WriteUInt32BigEndian(tileIndex.AsSpan(index * 12 + 8), blobEntry.Length);
            }

            var compressedTileIndex = Compress(tileIndex, VersaTilesCompression.Brotli);
            blocksStream.Write(compressedTileIndex);

            blockEntries.Add((block.Level, block.Column, block.Row, block.ColMin, block.RowMin,
                block.ColMax, block.RowMax, (ulong)blockStart, (ulong)blobsLength,
                (uint)compressedTileIndex.Length));
        }

        foreach (var entry in blockEntries)
        {
            var bytes = new byte[33];
            bytes[0] = (byte)entry.Level;
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(1), entry.Column);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(5), entry.Row);
            bytes[9] = entry.ColMin;
            bytes[10] = entry.RowMin;
            bytes[11] = entry.ColMax;
            bytes[12] = entry.RowMax;
            BinaryPrimitives.WriteUInt64BigEndian(bytes.AsSpan(13), entry.Offset);
            BinaryPrimitives.WriteUInt64BigEndian(bytes.AsSpan(21), entry.BlobsLength);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(29), entry.TileIndexLength);
            blockIndexEntries.Add(bytes);
        }

        var blockIndex = Compress(blockIndexEntries.SelectMany(entry => entry).ToArray(), VersaTilesCompression.Brotli);

        // Layout of the file: header, metadata, blocks, block index
        var blockIndexOffset = blocksOffset + (ulong)blocksStream.Length;

        var header = new byte[VersaTilesHeader.Length];
        Encoding.ASCII.GetBytes(VersaTilesHeader.Magic).CopyTo(header, 0);
        header[14] = (byte)tileFormat;
        header[15] = (byte)precompression;
        header[16] = (byte)blocks.Min(block => block.Level);
        header[17] = (byte)blocks.Max(block => block.Level);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(18), (int)(boundingBox.MinLon * 10_000_000));
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(22), (int)(boundingBox.MinLat * 10_000_000));
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(26), (int)(boundingBox.MaxLon * 10_000_000));
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(30), (int)(boundingBox.MaxLat * 10_000_000));
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(34), metadataBytes.Length == 0 ? 0 : metadataOffset);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(42), (ulong)metadataBytes.Length);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(50), blockIndexOffset);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(58), (ulong)blockIndex.Length);

        var path = Path.Combine(DirectoryPath, fileName);
        using var file = File.Create(path);
        file.Write(header);
        file.Write(metadataBytes);
        blocksStream.Position = 0;
        blocksStream.CopyTo(file);
        file.Write(blockIndex);

        return path;
    }

    public string WriteFile(string fileName, string content)
    {
        var path = Path.Combine(DirectoryPath, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    private static byte[] Compress(byte[] data, VersaTilesCompression compression)
    {
        if (compression == VersaTilesCompression.None)
            return data;

        using var output = new MemoryStream();
        Stream compressor = compression switch
        {
            VersaTilesCompression.Gzip => new GZipStream(output, CompressionMode.Compress),
            VersaTilesCompression.Brotli => new BrotliStream(output, CompressionMode.Compress),
            _ => throw new NotSupportedException($"The compression '{compression}' is not supported by the fixture")
        };

        using (compressor)
            compressor.Write(data);

        return output.ToArray();
    }

    public void Dispose()
    {
        Directory.Delete(DirectoryPath, true);
    }
}

/// <summary>
/// A block of a test container: its position and tile range plus its tiles
/// (tile coordinates within the block and their blob, null for a tile without data)
/// </summary>
public sealed record VersaTilesBlockSpec(int Level, uint Column, uint Row, byte ColMin, byte RowMin,
    byte ColMax, byte RowMax, (int Col, int Row, byte[]? Blob)[] Tiles);
