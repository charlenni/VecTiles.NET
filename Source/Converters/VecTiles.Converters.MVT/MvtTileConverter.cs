using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;

namespace VecTiles.Converters.MVT;

/// <summary>
/// Converts a binary array in MVT format to a vector tile
/// </summary>
/// <remarks>
/// This converter doesn't read any data from any source. It converts only an already loaded binary
/// array in MVT format to a VectorTile.
/// </remarks>
public class MvtTileConverter : ITileConverter
{
    private readonly ITagsConverter? _tagsConverter;

    /// <summary>
    /// Initializes a new instance of the <see cref="MvtTileConverter"/> class.
    /// </summary>
    /// <param name="tagsConverter">Optional converter for the tags and source layers of the
    /// features to the conventions of the style rendering the converted tile (e.g. the
    /// MapLibre schema). Either leave null or pass the strict
    /// <see cref="IdentityTagsConverter.Instance"/> to keep the tags and source layers of the
    /// MapLibre data unchanged (identity conversion); pass
    /// <c>new IdentityTagsConverter(...)</c> with a fallback source layer for render themes
    /// that do not match the source layer and tag conventions of the data.</param>
    public MvtTileConverter(ITagsConverter? tagsConverter = null)
    {
        _tagsConverter = tagsConverter;
    }

    /// <summary>
    /// Convert a glyph collection in Mapbox SDF format
    /// </summary>
    /// <param name="requestedTile">The tile, that should be converted</param>
    /// <param name="providedTile">The tile, that best fit for requested tile</param>
    /// <param name="scheme">Scheme of provided tile</param>
    /// <param name="data">Binary array with the data of providedTile</param>
    /// <returns>Converted data as VectorTile</returns>
    public Task<VectorTile?> Convert(Tile requestedTile, Tile providedTile, byte[] data)
    {
        // Compression is a responsibility of the container or the transport, so the data
        // sources deliver uncompressed tiles and no decompression is done here
        return Task.FromResult<VectorTile?>(Parser.Parser.Parse(data, requestedTile, providedTile, _tagsConverter));
    }
}
