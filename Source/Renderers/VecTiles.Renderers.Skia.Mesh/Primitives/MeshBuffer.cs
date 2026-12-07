using System.Runtime.InteropServices;
using SkiaSharp;
using VecTiles.Renderers.Skia.Primitives.Vertices;

namespace VecTiles.Renderers.Skia.Mesh.Primitives;

/// <summary>
/// A persistent vertex buffer for the mesh pipeline: holds the interleaved
/// position/UV vertex data in an SKMeshVertexBuffer that is created once per
/// tile and stays alive for the lifetime of the tile. Per-frame draws reuse
/// the buffer (see MeshFillShader/MeshLineShader); only the small uniform data
/// is re-supplied, the vertex data itself is never re-uploaded per frame.
///
/// Vertex layout: position (float2) at offset 0, uv (float2) at offset 8,
/// stride 16 bytes. Lines: u = signed distance to the centerline normalized
/// by the tessellation max width, v = cumulative arc length along the
/// polyline. Fills: u = x, v = y (world position).
/// </summary>
public sealed class MeshBuffer : IDisposable
{
    /// <summary>
    /// Size of one vertex in the interleaved buffer, in bytes (2x float2).
    /// </summary>
    internal const int Stride = 16;

    private SKMeshVertexBuffer? _buffer;

    private MeshBuffer(SKMeshVertexBuffer? buffer, int vertexCount, SKRect bounds)
    {
        _buffer = buffer;
        VertexCount = vertexCount;
        Bounds = bounds;
    }

    /// <summary>
    /// Gets the number of vertices in the buffer.
    /// </summary>
    public int VertexCount { get; }

    /// <summary>
    /// Gets the bounds of the vertex positions (inflated by 1 px for the
    /// antialiased edges); used as the culling bounds of the mesh.
    /// </summary>
    public SKRect Bounds { get; }

    /// <summary>
    /// True when the buffer holds no vertices.
    /// </summary>
    public bool IsEmpty => VertexCount == 0 || _buffer is null;

    /// <summary>
    /// Gets the native vertex buffer; null for the empty buffer.
    /// </summary>
    public SKMeshVertexBuffer? Buffer => _buffer;

    /// <summary>
    /// The empty buffer. Draw calls skip it: an SKMesh needs at least one
    /// vertex and there is nothing to draw anyway.
    /// </summary>
    public static MeshBuffer Empty { get; } = new(null, 0, SKRect.Empty);

    /// <summary>
    /// Builds the vertex buffer from positions and UVs, interleaving both
    /// into the 16 byte vertex layout.
    /// </summary>
    /// <param name="positions">Vertex positions, one per vertex.</param>
    /// <param name="uvs">UV coordinates, one per vertex.</param>
    /// <returns>A new MeshBuffer; must be disposed by the owner.</returns>
    /// <remarks>
    /// The method takes ownership of the arrays: after the interleaving they
    /// are returned to the vertex pool (see
    /// <see cref="VertexBuilder.TakeGeometry"/>) and must not be used anymore.
    /// </remarks>
    /// <exception cref="ArgumentException">Throws an exception if length of arrays is different</exception>
    public static MeshBuffer Build(SKPoint[] positions, SKPoint[] uvs)
    {
        if (positions.Length != uvs.Length)
            throw new ArgumentException(
                $"Position/UV count mismatch: {positions.Length} vs {uvs.Length}");

        if (positions.Length == 0)
            return Empty;

        var floats = new float[positions.Length * 4];
        var minX = float.MaxValue;
        var minY = float.MaxValue;
        var maxX = float.MinValue;
        var maxY = float.MinValue;

        for (var i = 0; i < positions.Length; i++)
        {
            var x = positions[i].X;
            var y = positions[i].Y;

            floats[i * 4] = x;
            floats[i * 4 + 1] = y;
            floats[i * 4 + 2] = uvs[i].X;
            floats[i * 4 + 3] = uvs[i].Y;

            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
        }

        var buffer = SKMeshVertexBuffer.Create(MemoryMarshal.AsBytes(floats.AsSpan()));

        // The native buffer owns a copy of the data; the pooled arrays go
        // back for the next tile (see VertexBuilder.TakeGeometry)
        VertexPointPool.Return(positions);
        VertexPointPool.Return(uvs);

        // The vertex program is a passthrough, so the geometry bounds are the
        // position bounds; inflate them to safely contain the antialiased
        // edges (the culling would otherwise clip half a pixel of AA).
        var bounds = SKRect.Create(minX - 1f, minY - 1f, maxX - minX + 2f, maxY - minY + 2f);
        return new MeshBuffer(buffer, positions.Length, bounds);
    }

    /// <summary>
    /// Disposes the native vertex buffer.
    /// </summary>
    public void Dispose()
    {
        _buffer?.Dispose();
        _buffer = null;
    }
}
