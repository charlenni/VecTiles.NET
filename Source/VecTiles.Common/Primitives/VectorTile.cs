// Copyright NetTopologySuite Contributors

using System.Runtime.InteropServices;

namespace VecTiles.Common.Primitives;

/// <summary>
/// A vector tile.
/// </summary>
public class VectorTile
{
    /// <summary>
    /// Initializes a new instance of the <see cref="VectorTile"/> class with capacity for the given number of layers.
    /// </summary>
    /// <param name="numOfLayers">The expected number of layers. Defaults to 0.</param>
    public VectorTile(int numOfLayers = 0)
    {
        Layers = new List<Layer>(numOfLayers);
    }
    
    /// <summary>
    /// Gets or sets the tile id.
    /// </summary>
    public ulong TileId { get; set; }

    /// <summary>
    /// Gets or sets the tile the data was actually provided for. Null when
    /// the tile was parsed directly; for an overzoom tile it is the ancestor
    /// tile the data was derived from (its zoom lies below the zoom of the
    /// requested tile).
    /// </summary>
    public Tile? ProvidedTile { get; set; }

    /// <summary>
    /// Gets or sets the layers.
    /// </summary>
    public IList<Layer> Layers { get; }

    /// <summary>
    /// Gets the is empty flag.
    /// </summary>
    public bool IsEmpty => Layers.Count == 0 || Layers.All(x => x.IsEmpty);
}
