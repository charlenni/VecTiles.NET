namespace VecTiles.Renderers.Skia.Primitives.Vertices;

/// <summary>
/// Builds a <see cref="VertexBuffer"/> from the geometry accumulated in a
/// <see cref="VertexBuilder"/> (which lives in the shared Skia.Core assembly).
/// Extension method so existing call sites keep their builder.Build() syntax.
/// </summary>
public static class VertexBuilderExtensions
{
    /// <summary>
    /// Builds a VertexBuffer from the accumulated geometry and clears the builder.
    /// </summary>
    /// <param name="builder">The builder with the accumulated geometry.</param>
    /// <returns>A new VertexBuffer; must be disposed by the owner.</returns>
    public static VertexBuffer Build(this VertexBuilder builder)
    {
        var (positions, uvs) = builder.TakeGeometry();
        return new VertexBuffer(positions, uvs);
    }
}
