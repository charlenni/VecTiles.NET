namespace VecTiles.DataSources.VersaTiles;

/// <summary>
/// Compression of the metadata chunk and the tile blobs of a VersaTiles container
/// (see https://github.com/versatiles-org/versatiles-spec/blob/main/v02/readme.md, chapter 3.1.2)
/// </summary>
public enum VersaTilesCompression
{
    /// <summary>
    /// No compression
    /// </summary>
    None = 0,

    /// <summary>
    /// gzip compression
    /// </summary>
    Gzip = 1,

    /// <summary>
    /// brotli compression
    /// </summary>
    Brotli = 2,

    /// <summary>
    /// zstd compression
    /// </summary>
    Zstd = 3
}
