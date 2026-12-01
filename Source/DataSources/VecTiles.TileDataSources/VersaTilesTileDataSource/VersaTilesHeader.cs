using System.Buffers.Binary;
using System.Text;

namespace VecTiles.DataSources.VersaTiles;

/// <summary>
/// The 66 byte header at the start of a VersaTiles container
/// (see https://github.com/versatiles-org/versatiles-spec/blob/main/v02/readme.md, chapter 3.1).
/// All multi byte fields are big endian.
/// </summary>
public class VersaTilesHeader
{
    /// <summary>
    /// Length of the VersaTiles header in bytes
    /// </summary>
    public const int Length = 66;

    /// <summary>
    /// File identifier at the start of every VersaTiles container
    /// </summary>
    public const string Magic = "versatiles_v02";

    /// <summary>
    /// Type of the tiles in the container
    /// </summary>
    public VersaTilesTileFormat TileFormat { get; private set; }

    /// <summary>
    /// Compression of the metadata chunk and the tile blobs
    /// </summary>
    public VersaTilesCompression Precompression { get; private set; }

    /// <summary>
    /// Minimum zoom of the tiles
    /// </summary>
    public int MinZoom { get; private set; }

    /// <summary>
    /// Maximum zoom of the tiles
    /// </summary>
    public int MaxZoom { get; private set; }

    /// <summary>
    /// Minimum longitude of the bounding box in degrees
    /// </summary>
    public double MinLongitude { get; private set; }

    /// <summary>
    /// Minimum latitude of the bounding box in degrees
    /// </summary>
    public double MinLatitude { get; private set; }

    /// <summary>
    /// Maximum longitude of the bounding box in degrees
    /// </summary>
    public double MaxLongitude { get; private set; }

    /// <summary>
    /// Maximum latitude of the bounding box in degrees
    /// </summary>
    public double MaxLatitude { get; private set; }

    /// <summary>
    /// Offset of the metadata chunk, relative to the start of the container,
    /// 0 when the container has no metadata
    /// </summary>
    public ulong MetadataOffset { get; private set; }

    /// <summary>
    /// Length of the metadata chunk in bytes, 0 when the container has no metadata
    /// </summary>
    public ulong MetadataLength { get; private set; }

    /// <summary>
    /// Offset of the block index, relative to the start of the container
    /// </summary>
    public ulong BlockIndexOffset { get; private set; }

    /// <summary>
    /// Length of the block index in bytes
    /// </summary>
    public ulong BlockIndexLength { get; private set; }

    /// <summary>
    /// Parses the header from the first <see cref="Length"/> bytes of a VersaTiles container.
    /// </summary>
    /// <param name="data">The first bytes of the container</param>
    /// <returns>The parsed header</returns>
    /// <exception cref="InvalidDataException">Thrown when the data is not a VersaTiles v02 header or holds reserved values</exception>
    public static VersaTilesHeader Parse(byte[] data)
    {
        if (data.Length < Length)
            throw new InvalidDataException($"A VersaTiles header needs at least {Length} bytes, got {data.Length}");

        if (Encoding.ASCII.GetString(data, 0, Magic.Length) != Magic)
            throw new InvalidDataException("The file is not a VersaTiles container (wrong file identifier)");

        var tileFormat = (VersaTilesTileFormat)data[14];
        if (!Enum.IsDefined(tileFormat))
            throw new InvalidDataException($"The VersaTiles tile format value 0x{data[14]:x2} is reserved");

        var precompression = (VersaTilesCompression)data[15];
        if (!Enum.IsDefined(precompression))
            throw new InvalidDataException($"The VersaTiles precompression value {data[15]} is reserved");

        // The bounding box is stored as 32 bit signed integers in 1/10000000 degrees
        var header = new VersaTilesHeader
        {
            TileFormat = tileFormat,
            Precompression = precompression,
            MinZoom = data[16],
            MaxZoom = data[17],
            MinLongitude = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(18)) / 10_000_000.0,
            MinLatitude = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(22)) / 10_000_000.0,
            MaxLongitude = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(26)) / 10_000_000.0,
            MaxLatitude = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(30)) / 10_000_000.0,
            MetadataOffset = BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(34)),
            MetadataLength = BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(42)),
            BlockIndexOffset = BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(50)),
            BlockIndexLength = BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(58))
        };

        if (header.MinZoom > header.MaxZoom)
            throw new InvalidDataException(
                $"The VersaTiles container has an invalid zoom range {header.MinZoom}-{header.MaxZoom}");

        return header;
    }
}
