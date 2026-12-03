using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;

namespace VecTiles.Converters.MLT;

/// <summary>
/// Converts a binary array in MapLibre Tile (MLT) format to a vector tile
/// </summary>
/// <remarks>
/// This converter doesn't read any data from any source. It converts only an already loaded binary
/// array in MLT format to a VectorTile.
/// </remarks>
public class MltTileConverter : ITileConverter
{
    private readonly ITagsConverter? _tagsConverter;

    /// <summary>
    /// Initializes a new instance of the <see cref="MltTileConverter"/> class.
    /// </summary>
    /// <param name="tagsConverter">Optional converter for the tags and source layers of the
    /// features to the conventions of the style rendering the converted tile. Either leave null
    /// or pass the strict <see cref="IdentityTagsConverter.Instance"/> to keep the tags and
    /// source layers of the data unchanged (identity conversion); pass
    /// <c>new IdentityTagsConverter(...)</c> with a fallback source layer for render themes
    /// that do not match the source layer and tag conventions of the data.</param>
    public MltTileConverter(ITagsConverter? tagsConverter = null)
    {
        _tagsConverter = tagsConverter;
    }

    /// <summary>
    /// Convert a binary array in MLT format
    /// </summary>
    /// <param name="requestedTile">The tile, that should be converted</param>
    /// <param name="providedTile">The tile, that best fit for requested tile</param>
    /// <param name="data">Binary array with the data of providedTile</param>
    /// <returns>Converted data as VectorTile</returns>
    public Task<VectorTile?> Convert(Tile requestedTile, Tile providedTile, byte[] data)
    {
        // Compression is a responsibility of the container or the transport, so the data
        // sources deliver uncompressed tiles and no decompression is done here
        return Task.FromResult<VectorTile?>(Parser.MltParser.Parse(data, requestedTile, providedTile, _tagsConverter));
    }
}
