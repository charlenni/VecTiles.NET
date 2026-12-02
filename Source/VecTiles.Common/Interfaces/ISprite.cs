namespace VecTiles.Common.Interfaces;

/// <summary>
/// Represents a sprite: a rectangular region within a sprite atlas bitmap.
/// </summary>
public interface ISprite : IBitmapRegion
{
    /// <summary>
    /// Gets the atlas bitmap containing the sprite.
    /// </summary>
    IBitmap Atlas { get; }

    /// <summary>
    /// Gets the pixel ratio of the sprite, i.e. the (device) resolution relative to the style px size.
    /// </summary>
    float PixelRatio { get; }

    /// <summary>
    /// Gets the horizontal stretchable pixel positions of a 9-sliced sprite
    /// (stretchX entry of the sprite JSON), each as a [start, end] range.
    /// </summary>
    IList<IList<float>> StretchX { get; }

    /// <summary>
    /// Gets the vertical stretchable pixel positions of a 9-sliced sprite
    /// (stretchY entry of the sprite JSON), each as a [start, end] range.
    /// </summary>
    IList<IList<float>> StretchY { get; }

    /// <summary>
    /// Gets the content area of the sprite as [x, y, width, height]
    /// (content entry of the sprite JSON).
    /// </summary>
    IList<float> Content { get; }
}
