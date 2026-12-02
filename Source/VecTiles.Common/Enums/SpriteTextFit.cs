namespace VecTiles.Common.Enums;

/// <summary>
/// How the content area of a stretchable sprite maps to its fitted box
/// (textFitWidth/textFitHeight entry of the MapLibre sprite JSON).
/// </summary>
public enum SpriteTextFit
{
    /// <summary>The content area is stretched or shrunk to precisely fit the box (default).</summary>
    StretchOrShrink,

    /// <summary>The content area is stretched on the axis, but does not fall below the aspect ratio of the original content area.</summary>
    StretchOnly,

    /// <summary>The content area is stretched on the axis and the other axis is resized to keep the aspect ratio of the content area.</summary>
    Proportional
}
