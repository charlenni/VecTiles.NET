using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;

namespace VecTiles.Common.Primitives;

/// <summary>
/// Derives the vector tile of a requested child tile from the already decoded vector tile
/// of its parent tile (overzoom: the requested zoom lies above the zoom of the available
/// data). The decode of the parent tile is the expensive part of an overzoom tile; the
/// derivation itself only filters and transforms the features of the parent tile.
/// </summary>
public static class VectorTileOverzoom
{
    /// <summary>
    /// Size of the normalized tile space.
    /// </summary>
    private const double TileSize = 512.0;

    /// <summary>
    /// The tile area in the normalized 512x512 tile space; a feature that does not
    /// intersect it after the transformation contributes nothing to the child tile.
    /// </summary>
    private static readonly Geometry FullTile = GeometryFactory.Default.ToGeometry(new Envelope(0, TileSize, 0, TileSize));

    /// <summary>
    /// Derives the vector tile of <paramref name="requestedTile" /> from the vector tile of
    /// its ancestor <paramref name="providedTile" />. Features of the parent tile outside of
    /// the area of the child tile are dropped, like a direct parse of the child tile would
    /// drop them; the geometry of every kept feature is transformed into the 512x512 tile
    /// space of the child tile. The attributes of a feature are shared with the parent tile.
    /// </summary>
    /// <param name="parentTile">Vector tile decoded in the 512x512 tile space of its tile.</param>
    /// <param name="requestedTile">The child tile to derive; must lie inside the parent tile.</param>
    /// <param name="providedTile">The parent tile of the requested tile.</param>
    /// <returns>The vector tile of the requested child tile.</returns>
    public static VectorTile DeriveChild(VectorTile parentTile, Tile requestedTile, Tile providedTile)
    {
        // Measured on fetch threads: the thread-local allocation counter is only
        // meaningful within a synchronous span, and DeriveChild never awaits
        var allocStart = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            return DeriveChildCore(parentTile, requestedTile, providedTile);
        }
        finally
        {
            FetchAllocProbe.Add(ref FetchAllocProbe.DeriveChild,
                GC.GetAllocatedBytesForCurrentThread() - allocStart);
        }
    }

    private static VectorTile DeriveChildCore(VectorTile parentTile, Tile requestedTile, Tile providedTile)
    {
        var scale = 1 << (requestedTile.Zoom - providedTile.Zoom);
        var offsetX = (requestedTile.X - providedTile.X * scale) * 512;
        var offsetY = (requestedTile.Y - providedTile.Y * scale) * 512;

        if (offsetX < 0 || offsetY < 0 || offsetX >= 512 * scale || offsetY >= 512 * scale)
        {
            throw new ArgumentException("Ensure that requestedTile is a child of providedTile.");
        }

        // The parent tile coordinates are scaled by the zoom difference and shifted by the
        // offset of the child tile inside the parent tile, both in 512-space
        var transformation = new AffineTransformation(scale, 0, -offsetX, 0, scale, -offsetY);

        // The area of the child tile in the 512-space of the parent tile: features whose
        // envelope does not reach it are dropped without transformation
        var window = new Envelope(offsetX / (double)scale, (offsetX + TileSize) / (double)scale,
                                  offsetY / (double)scale, (offsetY + TileSize) / (double)scale);

        var childTile = new VectorTile(parentTile.Layers.Count)
        {
            TileId = requestedTile.Id,
            ProvidedTile = providedTile,
        };

        foreach (var layer in parentTile.Layers)
        {
            var childLayer = new Layer(layer.Features.Count)
            {
                Name = layer.Name,
            };

            foreach (var feature in layer.Features)
            {
                var geometry = feature.Geometry;

                if (geometry == null || !geometry.EnvelopeInternal.Intersects(window))
                {
                    continue;
                }

                var transformed = transformation.Transform(geometry);

                if (transformed.IsEmpty || !transformed.Intersects(FullTile))
                {
                    continue;
                }

                childLayer.Features.Add(new Feature
                {
                    Geometry = transformed,
                    Attributes = feature.Attributes,
                });
            }

            childTile.Layers.Add(childLayer);
        }

        return childTile;
    }
}
