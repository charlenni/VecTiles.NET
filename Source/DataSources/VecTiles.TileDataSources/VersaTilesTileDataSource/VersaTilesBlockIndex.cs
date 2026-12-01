using System.Buffers.Binary;

namespace VecTiles.DataSources.VersaTiles;

/// <summary>
/// The block index of a VersaTiles container: a Brotli compressed directory of
/// the blocks of the container, 33 bytes per entry
/// (see https://github.com/versatiles-org/versatiles-spec/blob/main/v02/readme.md, chapter 3.4).
/// All multi byte fields are big endian.
/// </summary>
public class VersaTilesBlockIndex
{
    /// <summary>
    /// Length of a block index entry in bytes
    /// </summary>
    public const int EntryLength = 33;

    /// <summary>
    /// Number of tile columns and rows in a block: blocks aggregate up to 256x256 tiles
    /// </summary>
    public const int BlockSize = 256;

    /// <summary>
    /// The entries of the block index, one per stored block. Empty blocks are not stored.
    /// </summary>
    public IReadOnlyList<VersaTilesBlockIndexEntry> Entries { get; }

    private VersaTilesBlockIndex(IReadOnlyList<VersaTilesBlockIndexEntry> entries)
    {
        Entries = entries;
    }

    /// <summary>
    /// Parses the block index from its decompressed bytes.
    /// </summary>
    /// <param name="data">The decompressed block index bytes</param>
    /// <returns>The parsed block index</returns>
    /// <exception cref="InvalidDataException">Thrown when the data length does not match the entry length or an entry is invalid</exception>
    public static VersaTilesBlockIndex Deserialize(byte[] data)
    {
        if (data.Length % EntryLength != 0)
            throw new InvalidDataException(
                $"The VersaTiles block index has {data.Length} bytes, not a multiple of the {EntryLength} byte entry length");

        var entryCount = data.Length / EntryLength;
        var entries = new List<VersaTilesBlockIndexEntry>(entryCount);
        var seen = new HashSet<(int Level, uint Column, uint Row)>(entryCount);

        for (var i = 0; i < entryCount; i++)
        {
            var offset = i * EntryLength;

            var entry = new VersaTilesBlockIndexEntry(
                data[offset],
                BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset + 1)),
                BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset + 5)),
                data[offset + 9],
                data[offset + 10],
                data[offset + 11],
                data[offset + 12],
                BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(offset + 13)),
                BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(offset + 21)),
                BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset + 29)));

            if (entry.ColMin > entry.ColMax || entry.RowMin > entry.RowMax)
                throw new InvalidDataException(
                    $"The block index entry {i} of the VersaTiles container has an invalid tile range " +
                    $"(columns {entry.ColMin}-{entry.ColMax}, rows {entry.RowMin}-{entry.RowMax})");

            if (!seen.Add((entry.Level, entry.Column, entry.Row)))
                throw new InvalidDataException(
                    $"The block index of the VersaTiles container holds a duplicate entry for zoom level " +
                    $"{entry.Level}, block column {entry.Column}, block row {entry.Row}");

            entries.Add(entry);
        }

        return new VersaTilesBlockIndex(entries);
    }
}

/// <summary>
/// A single entry of the block index of a VersaTiles container: the position of a
/// block and the tile coordinates it covers
/// </summary>
public class VersaTilesBlockIndexEntry
{
    /// <summary>
    /// Zoom level of the block
    /// </summary>
    public int Level { get; }

    /// <summary>
    /// Column of the block, tile coordinate x divided by 256
    /// </summary>
    public uint Column { get; }

    /// <summary>
    /// Row of the block, tile coordinate y divided by 256
    /// </summary>
    public uint Row { get; }

    /// <summary>
    /// Minimum tile column within the block (0..255)
    /// </summary>
    public byte ColMin { get; }

    /// <summary>
    /// Minimum tile row within the block (0..255)
    /// </summary>
    public byte RowMin { get; }

    /// <summary>
    /// Maximum tile column within the block (0..255)
    /// </summary>
    public byte ColMax { get; }

    /// <summary>
    /// Maximum tile row within the block (0..255)
    /// </summary>
    public byte RowMax { get; }

    /// <summary>
    /// Offset of the block in the container, relative to the start of the file
    /// </summary>
    public ulong Offset { get; }

    /// <summary>
    /// Length of the tile blobs of the block in bytes
    /// </summary>
    public ulong BlobsLength { get; }

    /// <summary>
    /// Length of the tile index of the block in bytes (Brotli compressed)
    /// </summary>
    public uint TileIndexLength { get; }

    /// <summary>
    /// Initializes a new block index entry.
    /// </summary>
    public VersaTilesBlockIndexEntry(int level, uint column, uint row, byte colMin, byte rowMin, byte colMax,
        byte rowMax, ulong offset, ulong blobsLength, uint tileIndexLength)
    {
        Level = level;
        Column = column;
        Row = row;
        ColMin = colMin;
        RowMin = rowMin;
        ColMax = colMax;
        RowMax = rowMax;
        Offset = offset;
        BlobsLength = blobsLength;
        TileIndexLength = tileIndexLength;
    }
}
