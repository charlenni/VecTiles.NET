using VecTiles.Common.Interfaces;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia.Primitives.Vertices;
using VecTiles.Renderers.Skia.Mesh.Primitives;

namespace VecTiles.Renderers.Skia.Mesh;

/// <summary>
/// The GPU vertex pipeline: geometry is tessellated once per tile into a
/// persistent SKMeshVertexBuffer and drawn with SKCanvas.DrawMesh; the
/// per-frame data are only the uniforms, the vertex data is never
/// re-uploaded.
/// </summary>
/// <remarks>
/// SKCanvas.DrawMesh only draws on GPU-backed canvases and is a silent no-op
/// on a raster surface. Use <see cref="VerticesPipeline"/>
/// (VecTiles.Renderers.Skia.Vertices) when rendering on the CPU.
/// </remarks>
public sealed class MeshPipeline : IVertexPipeline
{
    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static MeshPipeline Instance { get; } = new();

    private MeshPipeline()
    {
    }

    /// <inheritdoc />
    public ILayerRenderer CreateFillLayer(VertexBuilder fillBuilder, VertexBuilder? outlineBuilder, bool clip, IPaint paint)
    {
        var (fillPositions, fillUvs) = fillBuilder.TakeGeometry();

        if (outlineBuilder is null)
        {
            return new MeshFillLayerRenderer(MeshBuffer.Build(fillPositions, fillUvs), clip, paint);
        }

        var (outlinePositions, outlineUvs) = outlineBuilder.TakeGeometry();
        return new MeshFillLayerRenderer(MeshBuffer.Build(fillPositions, fillUvs),
            MeshBuffer.Build(outlinePositions, outlineUvs), clip, paint);
    }

    /// <inheritdoc />
    public ILayerRenderer CreateLineLayer(VertexBuilder lineBuilder, bool clip, IPaint paint, float maxStrokeWidth)
    {
        var (positions, uvs) = lineBuilder.TakeGeometry();
        return new MeshLineLayerRenderer(MeshBuffer.Build(positions, uvs), clip, paint, maxStrokeWidth);
    }
}
