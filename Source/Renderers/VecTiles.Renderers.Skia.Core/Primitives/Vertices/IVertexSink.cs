using SkiaSharp;

namespace VecTiles.Renderers.Skia.Primitives.Vertices;

/// <summary>
/// Target of the tessellation: receives the vertex pairs (position and UV)
/// appended by the tessellation methods. Implemented by the
/// <see cref="VertexBuilder"/> (pooled arrays, ownership transfer at
/// <see cref="VertexBuilder.TakeGeometry"/>); the List-based compatibility
/// overloads of the tessellation forward to two lists via an adapter.
/// </summary>
public interface IVertexSink
{
    /// <summary>
    /// Appends one vertex: its position and its UV coordinate.
    /// </summary>
    void Add(SKPoint pos, SKPoint uv);
}
