using VecTiles.Common.Primitives;

namespace VecTiles.Renderers.Common.Interfaces;

/// <summary>
/// A tile that has been rendered for the current zoom level. It holds the
/// tile it was rendered for and the rendered layer entries in style file order.
/// </summary>
public interface IRenderedTile : IDisposable
{
    /// <summary>
    /// Gets the tile this rendered tile was created for.
    /// </summary>
    public Tile Tile { get; }

    /// <summary>
    /// All rendered layers of the tile in style file order (bottom layer
    /// first): geometry layers and symbol layers interleaved exactly as in
    /// the style file. Implementations must keep this order; the placement
    /// and drawing of symbols relies on it.
    /// </summary>
    public IList<IRenderedLayerEntry> Layers { get; }

    /// <summary>
    /// Adds a reference of a holder that keeps the tile beyond the call that
    /// handed it out (e.g. the placement view that draws the tile). A tile is
    /// disposed when the last reference is released, so a tile that leaves
    /// the tile cache while it is still placed and drawn is never disposed
    /// under a running draw.
    /// </summary>
    public void AddRef();

    /// <summary>
    /// Releases one reference. The tile disposes its native resources (the
    /// renderers of its geometry layers) when the last reference is gone.
    /// </summary>
    public void Release();
}
