namespace VecTiles.DataSources.VersaTiles;

/// <summary>
/// Type of the tiles in a VersaTiles container
/// (see https://github.com/versatiles-org/versatiles-spec/blob/main/v02/readme.md, chapter 3.1.1)
/// </summary>
public enum VersaTilesTileFormat
{
    /// <summary>
    /// Unknown binary data
    /// </summary>
    Bin = 0x00,

    /// <summary>
    /// PNG image
    /// </summary>
    Png = 0x10,

    /// <summary>
    /// JPEG image
    /// </summary>
    Jpg = 0x11,

    /// <summary>
    /// WebP image
    /// </summary>
    Webp = 0x12,

    /// <summary>
    /// AVIF image
    /// </summary>
    Avif = 0x13,

    /// <summary>
    /// SVG image
    /// </summary>
    Svg = 0x14,

    /// <summary>
    /// Mapbox vector tile, named 'pbf' in earlier versions of the specification
    /// </summary>
    Mvt = 0x20,

    /// <summary>
    /// GeoJSON tile
    /// </summary>
    GeoJson = 0x21,

    /// <summary>
    /// TopoJSON tile
    /// </summary>
    TopoJson = 0x22,

    /// <summary>
    /// JSON tile
    /// </summary>
    Json = 0x23,

    /// <summary>
    /// MapLibre vector tile
    /// </summary>
    Mlt = 0x24
}
