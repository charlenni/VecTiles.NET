using System.Drawing;
using NetTopologySuite.Geometries;
using SkiaSharp;
using VecTiles.Common.Enums;

namespace VecTiles.Renderers.Skia.Primitives.Vertices;

/// <summary>
/// Accumulates vertex positions and UVs and builds vertex buffers for them.
/// Fill and line tessellation append their geometry here.
/// The vertices are held in arrays rented from the <see cref="VertexPointPool"/>;
/// <see cref="TakeGeometry"/> hands the arrays over WITHOUT copying (ownership
/// transfer) and the built buffers return them to the pool once their native
/// storage has received a copy (see VertexBuffer / MeshBuffer). The
/// tessellation therefore allocates no per-tile heap garbage once the pool is
/// warm -- provided the builder was pre-sized to the expected vertex count
/// (the render factories size the builders from the point count of the
/// features, like the line tessellation already did).
/// </summary>
public class VertexBuilder : IVertexSink
{
    private SKPoint[] _pos = [];
    private SKPoint[] _uv = [];

    /// <summary>
    /// Number of accumulated vertices; position and UV of a vertex are always
    /// appended in pairs, so both arrays share this count.
    /// </summary>
    private int _count;

    /// <summary>
    /// Create an empty vertex builder.
    /// </summary>
    public VertexBuilder()
    {
    }

    /// <summary>
    /// Create a vertex builder with capacity for the given number of vertices.
    /// </summary>
    /// <param name="size">Initial capacity in vertices.</param>
    public VertexBuilder(int size)
    {
        EnsureCapacity(size);
    }

    /// <summary>
    /// Ensures, that the internal arrays have space for the given number of
    /// vertices, without discarding the vertices accumulated so far.
    /// </summary>
    /// <param name="vertices">Number of maximal space</param>
    /// <returns>Current VertexBuilder</returns>
    public VertexBuilder EnsureCapacity(int vertices)
    {
        if (vertices > _pos.Length)
        {
            SetCapacity(Math.Max(vertices, _count));
        }

        return this;
    }

    /// <inheritdoc />
    public void Add(SKPoint pos, SKPoint uv)
    {
        if (_count == _pos.Length)
        {
            SetCapacity(Math.Max(4, _pos.Length * 2));
        }

        _pos[_count] = pos;
        _uv[_count] = uv;
        _count++;
    }

    /// <summary>
    /// Hands out the accumulated geometry and empties the builder. The arrays
    /// are handed over WITHOUT copying (ownership transfer): the receiver must
    /// return them to the <see cref="VertexPointPool"/> after copying the data
    /// to its native storage and must neither modify nor retain them. When the
    /// capacity exceeds the vertex count, exact-sized arrays are copied out
    /// and the oversized arrays go back to the pool. An empty builder keeps
    /// its capacity and yields the empty arrays.
    /// </summary>
    /// <returns>The vertex positions and UVs accumulated so far.</returns>
    public (SKPoint[] Positions, SKPoint[] UVs) TakeGeometry()
    {
        if (_count == 0)
        {
            return ([], []);
        }

        SKPoint[] positions;
        SKPoint[] uvs;
        if (_count == _pos.Length)
        {
            positions = _pos;
            uvs = _uv;
        }
        else
        {
            positions = VertexPointPool.Rent(_count);
            uvs = VertexPointPool.Rent(_count);
            Array.Copy(_pos, positions, _count);
            Array.Copy(_uv, uvs, _count);
            VertexPointPool.Return(_pos);
            VertexPointPool.Return(_uv);
        }

        _pos = [];
        _uv = [];
        _count = 0;
        return (positions, uvs);
    }

    /// <summary>
    /// Replaces the arrays with arrays of the given capacity (rented from the
    /// pool, exact length) and carries the accumulated vertices over.
    /// </summary>
    private void SetCapacity(int capacity)
    {
        var oldPos = _pos;
        var oldUv = _uv;
        _pos = VertexPointPool.Rent(capacity);
        _uv = VertexPointPool.Rent(capacity);
        if (_count > 0)
        {
            Array.Copy(oldPos, _pos, _count);
            Array.Copy(oldUv, _uv, _count);
        }

        if (oldPos.Length > 0)
        {
            VertexPointPool.Return(oldPos);
            VertexPointPool.Return(oldUv);
        }
    }

    // --------------------------------------------------------------------
    //  Lines
    // --------------------------------------------------------------------
    /// <param name="lines">List of open lines (each with >= 2 points).</param>
    /// <param name="maxWidth">
    ///   Maximum width ever needed. The tessellation reserves this
    ///   amount; the shader cuts out the CURRENT width. The current
    ///   width must be <= maxWidth, otherwise the line is clipped
    ///   (not a render error, it just appears thinner).
    /// </param>
    /// <param name="startCap">Cap style at the start of each polyline.</param>
    /// <param name="endCap">Cap style at the end of each polyline.</param>
    /// <param name="join">Join style at interior corners: Miter, Bevel or Round.</param>
    /// <param name="miterLimit">
    ///   Only for SKStrokeJoin.Miter: maximum ratio miter length / halfWidth
    ///   (Skia default: 4). If exceeded (very sharp angles up to ~180
    ///   degrees) the join automatically falls back to Bevel -- no spikes.
    /// </param>
    /// <param name="roundLimit">
    ///   Only for SKStrokeJoin.Round: maximum miter ratio up to which round
    ///   joins are converted to miter joins at shallow angles (Mapbox
    ///   line-round-limit, default 1.05). Positive infinity disables the
    ///   conversion.
    /// </param>
    public void AddLines(
        IReadOnlyList<Coordinate[]> lines,
        float maxWidth,
        StrokeCap startCap = StrokeCap.Round,
        StrokeCap endCap = StrokeCap.Round,
        StrokeJoin join = StrokeJoin.Round,
        float miterLimit = 4f,
        float roundLimit = float.PositiveInfinity)
    {
        var maxHalfWidth = maxWidth / 2f;

        if (maxHalfWidth <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(maxWidth),
                "Must be > 0 -- the tessellation reserves this width.");
        }

        foreach (var line in lines)
        {
            var pts = Tessellation.CompactToPoints(line);
            if (pts.Length < 2) continue;
            Tessellation.TessellatePolyline(pts, maxHalfWidth, startCap, endCap,
                join, miterLimit, this, roundLimit: roundLimit);
        }
    }

    // --------------------------------------------------------------------
    //  Filled polygons, world UVs (solid OR textured -- decided at DRAW time)
    // --------------------------------------------------------------------
    /// <summary>
    /// Triangulates a filled polygon with optional holes. Every vertex
    /// carries its WORLD position as UV (u = x, v = y).
    ///
    /// ONE mesh serves BOTH PolygonRenderer.Draw overloads: the SOLID
    /// shader ignores the UVs entirely, and the TEXTURE shader maps the
    /// world position to the atlas sprite with uniforms (pattern size,
    /// repeat and alpha are all runtime-changeable without re-triangulating).
    /// Switching solid <-> textured per frame costs nothing.
    ///
    /// Repeat semantics (evaluated in the shader):
    ///   repeat = true :  world position tiles every patternWidth x patternHeight
    ///   repeat = false:  the sprite is STRETCHED once over the polygon
    ///                    (world origin = sprite top-left).
    /// </summary>
    public void AddFill(
        Coordinate[] outer,
        IReadOnlyList<Coordinate[]>? holes = null)
    {
        Tessellation.TessellatePolygon(outer, holes, worldUvs: true, this);
    }

    // --------------------------------------------------------------------
    //  Closed polygons (stroked rings)
    // --------------------------------------------------------------------
    /// <summary>
    /// Tessellates CLOSED polygons (rings) as strokes. Every vertex gets a
    /// join -- including the closing seam between the last and the first
    /// segment. Caps are not applicable and therefore ignored.
    ///
    /// Implementation note: this simply appends the first point once at the
    /// end and runs the regular pipeline with caps disabled. The join at the
    /// duplicated seam point then sees the normal of the LAST segment (back
    /// to the start) and the normal of the FIRST segment -- producing a
    /// correct join at the seam automatically, for all three join styles.
    /// </summary>
    /// <param name="rings">Closed rings (each with >= 2 distinct points;
    /// the closing edge from the last point back to the first is implied).</param>
    /// <param name="maxHalfWidth">Maximum width for creating vertices</param>
    /// <param name="join">Type of join between lines</param>
    /// <param name="miterLimit">Limit for miter joins</param>
    /// <param name="roundLimit">
    ///   Maximum miter ratio up to which ROUND joins are converted to miter
    ///   joins at shallow angles (positive infinity disables the conversion).
    /// </param>
    public void AddOutline(
        IReadOnlyList<Coordinate[]> rings,
        float maxWidth,
        StrokeJoin join = StrokeJoin.Round,
        float miterLimit = 4f,
        float roundLimit = float.PositiveInfinity)
    {
        var maxHalfWidth = maxWidth / 2f;

        if (maxHalfWidth <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(maxWidth),
                "Must be > 0 -- the tessellation reserves this width.");
        }

        foreach (var ring in rings)
        {
            var open = Tessellation.CompactToPoints(ring);
            if (open.Length < 2) continue;

            // Strip a redundant closing point (first == last, common in
            // GeoJSON/WKT data): the pipeline appends the first point
            // itself below -- otherwise a zero-length segment would
            // degenerate the seam join.
            int distinct = open.Length;
            if (distinct > 1 &&
                Math.Abs(open[0].X - open[distinct - 1].X) < float.Epsilon &&
                Math.Abs(open[0].Y - open[distinct - 1].Y) < float.Epsilon)
            {
                distinct--;
            }

            if (distinct < 2) continue;

            // Append the first point to close the ring; the regular
            // pipeline then produces n segments. The SEAM join (between
            // the last and the first segment, at the start/end point) is
            // emitted by TessellatePolyline itself via closedRing: true
            // -- the interior join loop alone would leave a gap there.
            var closed = new PointF[distinct + 1];
            Array.Copy(open, closed, distinct);
            closed[^1] = open[0];

            Tessellation.TessellatePolyline(closed, maxHalfWidth,
                StrokeCap.Butt, StrokeCap.Butt, // no caps on rings
                join, miterLimit, this, true, roundLimit);
        }
    }
}
