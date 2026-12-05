using VecTiles.Common.Interfaces;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia.Primitives.Vertices;

namespace VecTiles.Renderers.Skia;

/// <summary>
/// The classic CPU vertex pipeline: geometry is tessellated into SKVertices
/// once per tile and drawn with SKCanvas.DrawVertices, which uploads the
/// vertex data on every draw. Works on raster (CPU) and GPU-backed canvases.
/// </summary>
public sealed class VerticesPipeline : IVertexPipeline
{
    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static VerticesPipeline Instance { get; } = new();

    private VerticesPipeline()
    {
    }

    /// <inheritdoc />
    public ILayerRenderer CreateFillLayer(VertexBuilder fillBuilder, VertexBuilder? outlineBuilder, bool clip, IPaint paint)
    {
        return outlineBuilder is not null
            ? new FillLayerRenderer(fillBuilder.Build(), outlineBuilder.Build(), clip, paint)
            : new FillLayerRenderer(fillBuilder.Build(), clip, paint);
    }

    /// <inheritdoc />
    public ILayerRenderer CreateLineLayer(VertexBuilder lineBuilder, bool clip, IPaint paint, float maxStrokeWidth)
    {
        return new LineLayerRenderer(lineBuilder.Build(), clip, paint, maxStrokeWidth);
    }
}
