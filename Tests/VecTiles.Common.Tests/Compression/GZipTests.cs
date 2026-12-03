using System.IO.Compression;
using VecTiles.Common.Compression;

namespace VecTiles.Common.Tests.Compression;

/// <summary>
/// Unit tests for the <see cref="GZip" /> helper.
/// </summary>
public class GZipTests
{
    /// <summary>
    /// Verifies that gzip compressed data is detected by the gzip magic number.
    /// </summary>
    [Fact]
    public void IsGZipped_WithGzipData_ReturnsTrue()
    {
        Assert.True(GZip.IsGZipped(Compress([1, 2, 3, 4])));
    }

    /// <summary>
    /// Verifies that arbitrary uncompressed data is not detected as gzip.
    /// </summary>
    [Fact]
    public void IsGZipped_WithUncompressedData_ReturnsFalse()
    {
        Assert.False(GZip.IsGZipped([0x1A, 0x87, 0x03, 0x0A]));
        Assert.False(GZip.IsGZipped([]));
    }

    /// <summary>
    /// Verifies that gzip compressed data is decompressed to the original bytes.
    /// </summary>
    [Fact]
    public void Decompress_WithGzipData_ReturnsOriginalBytes()
    {
        var original = Enumerable.Range(0, 100_000).Select(i => (byte)(i % 251)).ToArray();

        var decompressed = GZip.Decompress(Compress(original));

        Assert.Equal(original, decompressed);
    }

    /// <summary>
    /// Verifies that uncompressed data passes through unchanged.
    /// </summary>
    [Fact]
    public void DecompressIfGZipped_WithUncompressedData_ReturnsInputUnchanged()
    {
        var data = new byte[] { 0x1A, 0x87, 0x03, 0x0A };

        Assert.Same(data, GZip.DecompressIfGZipped(data));
    }

    /// <summary>
    /// Verifies that multi-member gzip data, whose trailer does not describe the whole
    /// content, is decompressed completely via the streaming fallback.
    /// </summary>
    [Fact]
    public void Decompress_WithMultiMemberGzipData_ReturnsOriginalBytes()
    {
        var first = Compress([1, 2, 3]);
        var second = Compress([4, 5]);
        var multiMember = new byte[first.Length + second.Length];
        first.CopyTo(multiMember, 0);
        second.CopyTo(multiMember, first.Length);

        var decompressed = GZip.Decompress(multiMember);

        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, decompressed);
    }

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
            gzip.Write(data);
        return output.ToArray();
    }
}
