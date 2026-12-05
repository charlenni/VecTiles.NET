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
    /// <summary>
    /// Default number of decoded tiles held for the overzoom derivation. Only tiles that
    /// serve as data tiles for overzoom requests are cached; a decoded tile keeps the
    /// geometries of all its features, so the cache stays small on purpose.
    /// </summary>
    public const int DefaultDecodedTileCacheSize = 16;

    private readonly ITagsConverter? _tagsConverter;
    private readonly LruCache<Tile, VectorTile> _decodedTiles;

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
    /// <param name="decodedTileCacheSize">Number of decoded tiles held for the overzoom
    /// derivation (see <see cref="DefaultDecodedTileCacheSize"/>).</param>
    public MvtTileConverter(ITagsConverter? tagsConverter = null, int decodedTileCacheSize = DefaultDecodedTileCacheSize)
    {
        _tagsConverter = tagsConverter;
        _decodedTiles = new LruCache<Tile, VectorTile>(decodedTileCacheSize);
    }

    /// <summary>
    /// Convert a binary array in MVT format
    /// </summary>
    /// <param name="requestedTile">The tile, that should be converted</param>
    /// <param name="providedTile">The tile, that best fit for requested tile</param>
    /// <param name="data">Binary array with the data of providedTile</param>
    /// <returns>Converted data as VectorTile</returns>
    public Task<VectorTile?> Convert(Tile requestedTile, Tile providedTile, byte[] data)
    {
        // Compression is a responsibility of the container or the transport, so the data
        // sources deliver uncompressed tiles and no decompression is done here

        // Overzoom: the data tile is decoded once in its own tile space and cached, so all
        // overzoom children rendered above the max zoom of the source are derived from one
        // shared decode instead of repeating the full parse per child tile
        if (requestedTile.Zoom != providedTile.Zoom)
        {
            if (!_decodedTiles.TryGet(providedTile, out var decoded))
            {
                decoded = Parser.Parser.Decode(data, _tagsConverter);
                _decodedTiles.Add(providedTile, decoded);
            }

            return Task.FromResult<VectorTile?>(VectorTileOverzoom.DeriveChild(decoded, requestedTile, providedTile));
        }

        return Task.FromResult<VectorTile?>(Parser.Parser.Parse(data, requestedTile, providedTile, _tagsConverter));
    }
}
