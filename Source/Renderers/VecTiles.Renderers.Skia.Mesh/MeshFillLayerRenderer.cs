using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia.Extensions;
using VecTiles.Renderers.Skia.Mesh.Primitives;

namespace VecTiles.Renderers.Skia.Mesh;

/// <summary>
/// Draws the filled polygons of a fill layer as a persistent SKMesh vertex
/// buffer and, when present, the polygon outline as a line mesh. The SKMesh
/// counterpart of FillLayerRenderer (Vertices pipeline); identical semantics,
/// but the vertex data stays in the buffer instead of being uploaded per draw.
/// </summary>
/// <remarks>
/// Draws only on GPU-backed canvases: SKCanvas.DrawMesh is a no-op on a
/// raster surface. On the CPU use the Vertices pipeline.
/// </remarks>
public sealed class MeshFillLayerRenderer : ILayerRenderer, IDisposable
{
    private readonly MeshBuffer _fillBuffer;
    private readonly MeshBuffer? _lineBuffer;
    private readonly bool _clip;
    private readonly IPaint _paint;
    private readonly SKPaint _skPaint = new() { IsAntialias = true, Color = SKColors.White };
    private readonly MeshFillShader _fillShader = MeshFillShader.Create();
    private readonly MeshLineShader? _lineShader = MeshLineShader.Create(1f);

    /// <summary>
    /// Create a fill layer renderer without polygon outline.
    /// </summary>
    /// <param name="fillBuffer">Mesh buffer with the tessellated fill geometry.</param>
    /// <param name="clip">Whether to clip the drawing to the tile bounds.</param>
    /// <param name="paint">Fill paint evaluated at draw time.</param>
    public MeshFillLayerRenderer(MeshBuffer fillBuffer, bool clip, IPaint paint) : this(fillBuffer, null, clip, paint)
    {
    }

    /// <summary>
    /// Create a fill layer renderer with polygon outline.
    /// </summary>
    /// <param name="fillBuffer">Mesh buffer with the tessellated fill geometry.</param>
    /// <param name="lineBuffer">Mesh buffer with the outline geometry, or null.</param>
    /// <param name="clip">Whether to clip the drawing to the tile bounds.</param>
    /// <param name="paint">Fill paint evaluated at draw time.</param>
    public MeshFillLayerRenderer(MeshBuffer fillBuffer, MeshBuffer? lineBuffer, bool clip, IPaint paint)
    {
        _fillBuffer = fillBuffer;
        _lineBuffer = lineBuffer;
        _clip = clip;
        _paint = paint;
    }

    /// <inheritdoc />
    public void Draw(object canvas, EvaluationContext context)
    {
        if (canvas is not SKCanvas skCanvas)
        {
            return;
        }

        // Update values for paint regarding context
        _paint.Update(context);

        skCanvas.Save();

        /*if (_clip)
        {
            skCanvas.ClipPath(path);
        }*/

        // Draw features that belong to a fill style

        // A pattern overrides the fill color (Mapbox spec). The mesh is
        // disposed with the draw: it references the persistent vertex buffer
        // and only carries the per-frame uniform data. Draw can run
        // concurrently for the same renderer, so the mesh stays local.
        using var fillMesh = _paint.Pattern is not null
            // The pattern period scales with the quantized tile px per screen
            // px of the draw context, so a tile drawn scaled (e.g. an
            // overzoom ancestor tile) keeps the pattern's screen size and the
            // pattern stays glued to the geometry between the zoom levels
            ? _fillShader.Update(_fillBuffer, _paint.Pattern, true, patternScale: context.QuantizedScale)
            : _fillShader.Update(_fillBuffer, _paint.Color.ToSKColor());
        if (fillMesh is { } mesh)
        {
            // DrawMesh modulates the fragment output with the paint color,
            // so the paint stays white (otherwise the color would be used
            // twice) and the shader output blends with SrcOver.
            skCanvas.DrawMesh(mesh, _skPaint);
        }

        if (_paint.OutlineColor != _paint.Color && _lineBuffer is not null)
        {
            using var lineMesh = _lineShader?.Update(_lineBuffer, _paint.StrokeWidth,
                _paint.OutlineColor.ToSKColor(), 0.5f * context.Scale);
            if (lineMesh is { } line)
            {
                skCanvas.DrawMesh(line, _skPaint);
            }
        }

        skCanvas.Restore();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _fillBuffer.Dispose();
        _lineBuffer?.Dispose();
        _fillShader.Dispose();
        _lineShader?.Dispose();
        _skPaint.Dispose();
    }
}
