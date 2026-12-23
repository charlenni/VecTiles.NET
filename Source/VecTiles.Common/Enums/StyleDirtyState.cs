namespace VecTiles.Common.Enums;

/// <summary>
/// Specifies the dirty state of a style layer, indicating what kind of
/// update is needed when the style properties change.
/// </summary>
public enum StyleDirtyState
{
    /// <summary>
    /// The style is clean, no update needed. The retained frame can be reused.
    /// </summary>
    Clean,

    /// <summary>
    /// The style properties changed in a way that only requires a redraw
    /// (e.g. visibility, color, opacity). No re-tessellation needed.
    /// The retained frame must be discarded and the layer redrawn.
    /// </summary>
    RedrawOnly,

    /// <summary>
    /// The style properties changed in a way that requires re-tessellation
    /// (e.g. line-width, stroke properties). The tile cache must be cleared
    /// and the geometry re-tessellated.
    /// </summary>
    Retessellate
}
