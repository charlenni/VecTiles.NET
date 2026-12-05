using VecTiles.Renderers.Skia.Primitives.Vertices;

namespace VecTiles.Renderers.Skia.Mesh.Primitives;

/// <summary>
/// Builds a <see cref="MeshBuffer"/> from the geometry accumulated in a
/// <see cref="VertexBuilder"/> (which lives in the shared Skia.Core assembly).
/// The mesh counterpart of the Build() extension of the Vertices pipeline.
/// </summary>
public static class VertexBuilderExtensions
{
    /// <summary>
    /// Builds a MeshBuffer from the accumulated geometry and clears the builder.
    /// </summary>
    /// <param name="builder">The builder with the accumulated geometry.</param>
    /// <returns>A new MeshBuffer; must be disposed by the owner.</returns>
    public static MeshBuffer BuildMesh(this VertexBuilder builder)
    {
        var (positions, uvs) = builder.TakeGeometry();
        return MeshBuffer.Build(positions, uvs);
    }
}
