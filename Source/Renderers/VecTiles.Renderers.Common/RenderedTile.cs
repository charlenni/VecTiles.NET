using VecTiles.Common.Primitives;
using VecTiles.Renderers.Common.Interfaces;

namespace VecTiles.Renderers.Common;

/// <summary>
/// Default implementation of <see cref="IRenderedTile" />. Collects the
/// rendered layer entries of a tile in style file order.
/// </summary>
public class RenderedTile : IRenderedTile, IDisposable
{
    // Reference count of the current holders: the creator starts with one
    // reference, the tile cache, the placement view and every other holder
    // add one each (see IRenderedTile.AddRef)
    private int _refs = 1;
    private int _disposed;
    /// <summary>
    /// Create a rendered tile for the given tile.
    /// </summary>
    /// <param name="tile">Tile this rendered tile belongs to.</param>
    public RenderedTile(Tile tile)
    {
        Tile = tile;
        Layers = new List<IRenderedLayerEntry>();
    }

    /// <summary>
    /// Gets the tile this rendered tile was created for.
    /// </summary>
    public Tile Tile { get; private set; }

    /// <summary>
    /// All rendered layers in style file order (bottom layer first): the
    /// entries are added while the style layers of the style file are
    /// processed, geometry layers and symbol layers interleaved.
    /// </summary>
    public IList<IRenderedLayerEntry> Layers { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the vector geometry of this
    /// tile was NOT rendered because the tile is an overzoom child whose
    /// geometry the drawing takes from the rendered ancestor tile instead
    /// (the renderer skipped the fill/line/circle layers that are already
    /// visible at the zoom of the provided data tile). Symbol layers and
    /// the geometry layers that only became visible above the provided zoom
    /// are contained as usual.
    /// </summary>
    public bool GeometryFromAncestors { get; set; }

    /// <summary>
    /// Draws all rendered geometry layers of this tile onto the given canvas.
    /// Symbol layers are skipped; they must be placed and drawn separately.
    /// </summary>
    /// <param name="canvas">Platform specific canvas to draw on (e.g. an SKCanvas).</param>
    /// <param name="context">Context with zoom level and feature used to evaluate paint values.</param>
    public void Draw(object canvas, EvaluationContext context)
    {
        foreach (var entry in Layers)
        {
            if (entry is RenderedGeometryLayer geometryLayer)
            {
                geometryLayer.Renderer.Draw(canvas, context);
            }
        }
    }

    /// <summary>
    /// Disposes the renderers of the geometry layers, which hold the native
    /// resources of the tile (vertex buffers, paints, shaders), when the last
    /// reference is released. The layer list itself is kept: a draw in flight
    /// may still enumerate it.
    /// </summary>
    public void Dispose() => Release();

    /// <inheritdoc />
    public void AddRef() => Interlocked.Increment(ref _refs);

    /// <inheritdoc />
    public void Release()
    {
        if (Interlocked.Decrement(ref _refs) != 0)
        {
            return;
        }

        // A second release race loses against the first: the guard keeps the
        // disposal idempotent
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        foreach (var entry in Layers)
        {
            if (entry is RenderedGeometryLayer { Renderer: IDisposable disposable })
            {
                disposable.Dispose();
            }
        }
    }
}
