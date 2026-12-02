namespace VecTiles.Common.Enums;

/// <summary>
/// How an icon is scaled to fit around the text of the symbol
/// (icon-text-fit of the Mapbox/MapLibre Style Spec).
/// </summary>
public enum IconTextFit
{
    /// <summary>The icon is drawn at its natural size.</summary>
    None,

    /// <summary>The icon is scaled in x direction to fit the text width; the height keeps its natural size.</summary>
    Width,

    /// <summary>The icon is scaled in y direction to fit the text height; the width keeps its natural size.</summary>
    Height,

    /// <summary>The icon is scaled in both directions to fit the text box.</summary>
    Both
}
