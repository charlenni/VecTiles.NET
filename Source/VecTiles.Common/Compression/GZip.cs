using System.IO.Compression;

namespace VecTiles.Common.Compression;

/// <summary>
/// Decompression of gzip compressed data (RFC 1952). Compression and decompression are
/// responsibilities of the tile container or the transport, so tile converters always
/// receive uncompressed data; this helper is used by the data sources to decompress the
/// sections and tiles their container stores compressed.
/// </summary>
public static class GZip
{
    /// <summary>
    /// Checks whether the given data is gzip compressed (gzip magic number and deflate method).
    /// </summary>
    /// <param name="data">The data to check</param>
    /// <returns>True when the data starts with the gzip header</returns>
    public static bool IsGZipped(ReadOnlySpan<byte> data) =>
        data.Length >= 3 && data[0] == 0x1F && data[1] == 0x8B && data[2] == 0x08;

    /// <summary>
    /// Decompresses the given data when it is gzip compressed, returns it unchanged otherwise.
    /// </summary>
    /// <param name="data">The gzip compressed or uncompressed data</param>
    /// <returns>The decompressed data, or the input data when it is not gzip compressed</returns>
    public static byte[] DecompressIfGZipped(byte[] data) => IsGZipped(data) ? Decompress(data) : data;

    /// <summary>
    /// Decompresses a gzip byte array. When the gzip trailer holds a plausible uncompressed
    /// size (RFC 1952, ISIZE), the output buffer is allocated exactly and the streaming
    /// fallback below is only used for multi-member or inconsistent data.
    /// </summary>
    /// <param name="data">The gzip compressed bytes</param>
    /// <returns>The decompressed bytes</returns>
    public static byte[] Decompress(byte[] data)
    {
        if (data.Length >= 18)
        {
            var uncompressedSize = (uint)(data[^4] | (data[^3] << 8) | (data[^2] << 16) | (data[^1] << 24));

            // A size of 0 is ambiguous (empty content or modulo 2^32), so fall back; the limit
            // guards against corrupt trailers
            if (uncompressedSize > 0 && uncompressedSize <= 512 * 1024 * 1024)
            {
                var output = new byte[uncompressedSize];
                using var input = new MemoryStream(data);
                using var decompressor = new GZipStream(input, CompressionMode.Decompress);

                var total = 0;
                int read;
                while (total < output.Length && (read = decompressor.Read(output, total, output.Length - total)) > 0)
                    total += read;

                // Accept the result only when the size matches exactly and the stream ends here,
                // otherwise the trailer lied or the data has multiple gzip members
                if (total == output.Length && decompressor.Read(output, 0, 1) == 0)
                    return output;
            }
        }

        return DecompressStreaming(data);
    }

    /// <summary>
    /// Decompresses a gzip byte array into a buffer that grows while decompressing, for data
    /// whose uncompressed size is unknown or implausible.
    /// </summary>
    /// <param name="data">The gzip compressed bytes</param>
    /// <returns>The decompressed bytes</returns>
    private static byte[] DecompressStreaming(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var decompressor = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream(data.Length * 2);
        decompressor.CopyTo(output);
        return output.ToArray();
    }
}
