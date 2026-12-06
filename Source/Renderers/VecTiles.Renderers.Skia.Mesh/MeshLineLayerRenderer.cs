using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia.Extensions;
using VecTiles.Renderers.Skia.Mesh.Primitives;

namespace VecTiles.Renderers.Skia.Mesh;

/// <summary>
/// Draws the stroked lines of a line layer as a persistent SKMesh vertex
/// buffer of expanded line geometry, supporting dash arrays and image
/// patterns. The SKMesh counterpart of LineLayerRenderer (Vertices pipeline);
/// identical semantics, but the vertex data stays in the buffer instead of
/// being uploaded per draw.
/// </summary>
/// <remarks>
/// Draws only on GPU-backed canvases: SKCanvas.DrawMesh is a no-op on a
/// raster surface. On the CPU use the Vertices pipeline.
/// </remarks>
public sealed class MeshLineLayerRenderer : ILayerRenderer, IDisposable
{
    private readonly MeshBuffer _lineBuffer;
    private readonly bool _clip;
    private readonly IPaint _paint;
    private readonly SKPaint _skPaint = new() { IsAntialias = true, Color = SKColors.White };
    private readonly MeshLineShader _shader;

    /// <summary>
    /// Create a line layer renderer for the given line geometry and paint.
    /// </summary>
    /// <param name="lineBuffer">Mesh buffer with the tessellated line geometry.</param>
    /// <param name="clip">Whether to clip the drawing to the tile bounds.</param>
    /// <param name="paint">Line paint evaluated at draw time.</param>
    /// <param name="maxStrokeWidth">Largest stroke width the vertex buffer was expanded for.</param>
    public MeshLineLayerRenderer(MeshBuffer lineBuffer, bool clip, IPaint paint, float maxStrokeWidth)
    {
        _lineBuffer = lineBuffer;
        _clip = clip;
        _paint = paint;

        _shader = MeshLineShader.Create(maxStrokeWidth);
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

        /*
        if (_clip)
        {
            skCanvas.ClipPath(path);
        }
        */

        // A pattern overrides dash array and color (Mapbox spec). The dash
        // array arrives in tile-space px (converters scale their style units
        // themselves), so no further stroke width multiplication happens.
        // The mesh is disposed with the draw: it references the persistent
        // vertex buffer and only carries the per-frame uniform data. Draw can
        // run concurrently for the same renderer, so the mesh stays local.
        using var drawMesh = _shader.Update(_lineBuffer,
            _paint.StrokeWidth,
            _paint.Color.ToSKColor(),
            // Half of the AA transition in tile px: half a screen px, so the
            // transition stays one screen px wide when the tile is drawn
            // scaled (context.Scale = tile px per screen px)
            0.5f * context.Scale,
            _paint.DashArray,
            pattern: _paint.Pattern,
            // The pattern scale (atlas px per tile px) grows with the
            // quantized screen px per tile px of the draw context, so a tile
            // drawn scaled (e.g. an overzoom ancestor tile) keeps the
            // pattern's screen size and the pattern stays glued to the
            // geometry between the zoom levels
            patternScaleFactor: 1f / context.QuantizedScale);
        if (drawMesh is { } mesh)
        {
            // DrawMesh modulates the fragment output with the paint color,
            // so the paint stays white (otherwise the color would be used
            // twice) and the shader output blends with SrcOver.
            skCanvas.DrawMesh(mesh, _skPaint);
        }

        skCanvas.Restore();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _lineBuffer.Dispose();
        _shader.Dispose();
        _skPaint.Dispose();
    }
}
