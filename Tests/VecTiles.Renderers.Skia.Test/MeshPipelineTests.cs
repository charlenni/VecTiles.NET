using SkiaSharp;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Skia.Mesh;
using VecTiles.Renderers.Skia.Mesh.Primitives;
using VecTiles.Renderers.Skia.Primitives.Vertices;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Tests of the mesh pipeline basics: buffer building, mesh creation from the
/// shared specifications and the empty-buffer handling. Drawing itself is a
/// no-op on a raster canvas (SKMesh only draws on GPU-backed surfaces), which
/// the draw tests must not turn into an exception either.
/// </summary>
public class MeshPipelineTests
{
    [Fact]
    public void EmptyBufferCarriesNoVertices()
    {
        using var buffer = MeshBuffer.Build([], []);
        Assert.True(buffer.IsEmpty);
        Assert.Null(buffer.Buffer);
        Assert.Equal(0, buffer.VertexCount);
    }

    [Fact]
    public void BufferBuildsVerticesAndBounds()
    {
        var positions = new SKPoint[] { new(10, 20), new(30, 20), new(10, 40) };
        var uvs = new SKPoint[] { new(10, 20), new(30, 20), new(10, 40) };

        using var buffer = MeshBuffer.Build(positions, uvs);

        Assert.False(buffer.IsEmpty);
        Assert.Equal(3, buffer.VertexCount);
        Assert.NotNull(buffer.Buffer);
        // Bounds inflated by the 1 px AA margin
        Assert.Equal(9, buffer.Bounds.Left, 5);
        Assert.Equal(19, buffer.Bounds.Top, 5);
        Assert.Equal(31, buffer.Bounds.Right, 5);
        Assert.Equal(41, buffer.Bounds.Bottom, 5);
    }

    [Fact]
    public void BuildMeshMirrorsTakeGeometry()
    {
        // The builder is cleared by the mesh build, so a second build yields
        // the empty buffer -- same semantics as the Vertices Build() extension.
        var builder = new VertexBuilder();
        builder.AddFill(
        [
            new(0, 0),
            new(10, 0),
            new(0, 10),
        ]);

        using var first = builder.BuildMesh();
        Assert.False(first.IsEmpty);

        using var second = builder.BuildMesh();
        Assert.True(second.IsEmpty);
    }

    [Fact]
    public void DrawWithEmptyBuffersDoesNotThrow()
    {
        var paint = new Paint("probe");
        paint.SetFixColor(Colors.Red);

        using var fillRenderer = new MeshFillLayerRenderer(MeshBuffer.Build([], []), clip: false, paint);
        using var lineRenderer = new MeshLineLayerRenderer(MeshBuffer.Build([], []), clip: false, paint, 1f);

        using var bitmap = new SKBitmap(8, 8);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);

        // Raster canvas: DrawMesh is a no-op -- must not throw either way.
        fillRenderer.Draw(canvas, new EvaluationContext(19, 1f, 0f));
        lineRenderer.Draw(canvas, new EvaluationContext(19, 1f, 0f));
        canvas.Flush();

        Assert.Equal(SKColors.White, bitmap.GetPixel(4, 4));
    }

    [Fact]
    public void UpdateReturnsMeshForNonEmptyBuffer()
    {
        var paint = new Paint("probe");
        paint.SetFixColor(Colors.Red);

        var positions = new SKPoint[] { new(0, 0), new(10, 0), new(0, 10) };
        var uvs = new SKPoint[] { new(0, 0), new(10, 0), new(0, 10) };
        using var buffer = MeshBuffer.Build(positions, uvs);

        using var fillShader = MeshFillShader.Create();
        using var fillMesh = fillShader.Update(buffer, SKColors.Red);
        Assert.NotNull(fillMesh);

        using var lineShader = MeshLineShader.Create(4f);
        using var lineMesh = lineShader.Update(buffer, 2f, SKColors.Red);
        Assert.NotNull(lineMesh);
    }
}
