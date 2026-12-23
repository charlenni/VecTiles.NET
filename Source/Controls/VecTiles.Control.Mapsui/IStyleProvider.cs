using VecTiles.Common.Interfaces;

namespace VecTiles.Controls.Mapsui;

/// <summary>
/// Provides access to the layer styles of a rendered tile source.
/// Implemented by tile sources that load styles from a style file
/// (e.g. MLRenderedTileSource for MapLibre, MFRenderedTileSource for Mapsforge).
/// </summary>
public interface IStyleProvider
{
    /// <summary>
    /// Gets all layer styles of the loaded style file.
    /// </summary>
    IReadOnlyList<ILayerStyle> Styles { get; }
}
