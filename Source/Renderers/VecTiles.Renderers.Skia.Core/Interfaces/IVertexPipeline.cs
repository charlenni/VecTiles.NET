using VecTiles.Common.Interfaces;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia.Primitives.Vertices;

namespace VecTiles.Renderers.Skia;

/// <summary>
/// The facade between the shared render pipeline (tessellation, layer
/// renderers, RenderFactory) and the native vertex pipeline implementations.
/// Two implementations exist, with equal semantics:
/// <list type="bullet">
/// <item><see cref="VerticesPipeline"/> (VecTiles.Renderers.Skia.Vertices):
/// tessellated SKVertices, drawn with SKCanvas.DrawVertices. Works on raster
/// (CPU) and GPU-backed canvases.</item>
/// <item>MeshPipeline (VecTiles.Renderers.Skia.Mesh): SKMesh with a persistent
/// SKMeshVertexBuffer and vertex/fragment SkSL programs. Draws only on
/// GPU-backed canvases (the draw is a no-op on a raster surface).</item>
/// </list>
/// The application knows at startup whether it renders on the CPU or on the
/// GPU and passes the matching implementation to the
/// <see cref="RenderFactory"/> constructor.
/// </summary>
public interface IVertexPipeline
{
    /// <summary>
    /// Creates a renderer for tessellated fill geometry.
    /// </summary>
    /// <param name="fillBuilder">Vertex builder with the tessellated fill geometry.</param>
    /// <param name="outlineBuilder">Vertex builder with the outline geometry, or null.</param>
    /// <param name="clip">Whether to clip the drawing to the tile bounds.</param>
    /// <param name="paint">Fill paint evaluated at draw time.</param>
    /// <returns>A layer renderer that owns the built native geometry.</returns>
    ILayerRenderer CreateFillLayer(VertexBuilder fillBuilder, VertexBuilder? outlineBuilder, bool clip, IPaint paint);

    /// <summary>
    /// Creates a renderer for tessellated line geometry.
    /// </summary>
    /// <param name="lineBuilder">Vertex builder with the tessellated line geometry.</param>
    /// <param name="clip">Whether to clip the drawing to the tile bounds.</param>
    /// <param name="paint">Line paint evaluated at draw time.</param>
    /// <param name="maxStrokeWidth">Largest stroke width the geometry was expanded for.</param>
    /// <returns>A layer renderer that owns the built native geometry.</returns>
    ILayerRenderer CreateLineLayer(VertexBuilder lineBuilder, bool clip, IPaint paint, float maxStrokeWidth);
}
