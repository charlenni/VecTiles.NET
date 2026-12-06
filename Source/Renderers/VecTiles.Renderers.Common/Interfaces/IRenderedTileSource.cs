using BruTile;

namespace VecTiles.Renderers.Common.Interfaces;

/// <summary>
/// Source of rendered tiles: the tiles already carry the drawn layers in
/// style file order (see <see cref="IRenderedTile.Layers"/>). The rendering
/// of the tile data happens lazily and is cached in the implementation.
/// </summary>
public interface IRenderedTileSource : ITileSource
{
    /// <summary>
    /// Center of the loaded style file as longitude/latitude, empty if not set
    /// </summary>
    public float[] Center { get; }

    /// <summary>
    /// Zoom level of the loaded style file, null if not set
    /// </summary>
    public float? Zoom  { get; }

    /// <summary>
    /// Gets the rendered tile for the given tile info, or null when no tile
    /// exists for the index.
    /// </summary>
    Task<IRenderedTile?> GetTileAsync(TileInfo tileInfo);

    /// <summary>
    /// Clears the cache of rendered tiles, so they are rendered again on the
    /// next access, e.g. when the visibility of style layers has changed.
    /// </summary>
    void ClearCache();

    /// <summary>
    /// Peeks the cache for the rendered tile of the given index WITHOUT
    /// rendering it on a miss. Used by the drawing to resolve the rendered
    /// ancestor tile of an overzoom child (see
    /// <see cref="IRenderedTile"/>). The caller owns the returned reference
    /// and must release it. The base implementation returns null (sources
    /// without a peekable cache support no ancestor resolution).
    /// </summary>
    /// <param name="index">The tile index to look up.</param>
    /// <returns>The cached rendered tile, or null.</returns>
    IRenderedTile? FindRenderedTile(TileIndex index) => null;

    /// <summary>
    /// Marks the cached rendered tile of the given index as most recently
    /// used, so the drawing of visible overzoom children keeps their
    /// rendered ancestor from being evicted while it is needed. No-op when
    /// the index is not cached or the source has no peekable cache. The
    /// base implementation does nothing.
    /// </summary>
    /// <param name="index">The tile index to touch.</param>
    void TouchRenderedTile(TileIndex index)
    {
    }
}
