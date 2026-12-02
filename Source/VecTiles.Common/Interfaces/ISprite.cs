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
    /// Gets the content area of the sprite as [x1, y1, x2, y2] (left, top, right, bottom corner)
    /// (content entry of the sprite JSON).
    /// </summary>
    IList<float> Content { get; }

    /// <summary>
    /// Gets how the content area maps horizontally to its fitted box
    /// (textFitWidth entry of the sprite JSON); null when not specified.
    /// </summary>
    Enums.SpriteTextFit? TextFitWidth { get; }

    /// <summary>
    /// Gets how the content area maps vertically to its fitted box
    /// (textFitHeight entry of the sprite JSON); null when not specified.
    /// </summary>
    Enums.SpriteTextFit? TextFitHeight { get; }

    /// <summary>
    /// Gets whether the sprite is a signed distance field (sdf entry of the
    /// sprite JSON): the distance to the icon edge is stored in the alpha
    /// channel, so the icon is drawn with the color of icon-color and can
    /// carry a halo (icon-halo-color, icon-halo-width).
    /// </summary>
    bool Sdf { get; }
}
