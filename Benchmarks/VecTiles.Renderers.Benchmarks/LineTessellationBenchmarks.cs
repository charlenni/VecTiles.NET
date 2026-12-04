using System.Drawing;
using BenchmarkDotNet.Attributes;
using NetTopologySuite.Geometries;
using SkiaSharp;
using VecTiles.Common.Enums;
using VecTiles.Common.Primitives;
using VecTiles.Converters.MVT;
using VecTiles.DataSources.MbTiles;
using VecTiles.Renderers.Skia.Primitives.Vertices;

namespace VecTiles.Renderers.Benchmarks;

/// <summary>
/// Measures the tessellation of polylines into stroke triangles
/// (<see cref="Tessellation.TessellatePolyline"/>): synthetic polylines of
/// different lengths and join styles, plus all line features of a real
/// OpenMapTiles tile (Zurich, Z18).
/// </summary>
[MemoryDiagnoser]
public class LineTessellationBenchmarks
{
    private const string _path = "Files/OpenMapTiles/";
    private const float HalfWidth = 4f;

    private readonly Tile _tile = new(137291, 91799, 18);

    private PointF[] _line100 = null!;
    private PointF[] _line1000 = null!;
    private PointF[] _line10000 = null!;
    private List<PointF[]> _tileLines = null!;

    /// <summary>
    /// Generates the synthetic polylines (sine curves with continuously
    /// varying join angles) and extracts all line features of the benchmark
    /// tile from the MBTiles data source.
    /// </summary>
    [GlobalSetup]
    public async Task Setup()
    {
        _line100 = CreatePolyline(100);
        _line1000 = CreatePolyline(1000);
        _line10000 = CreatePolyline(10000);

        _tileLines = new List<PointF[]>();

        var dataSource = new MbTilesTileDataSource(Path.Combine(_path, "zurich.mbtiles"));
        var converter = new MvtTileConverter();
        var data = await dataSource.GetTileAsync(_tile);
        var vectorTile = await converter.Convert(_tile, _tile, data!);

        if (vectorTile != null)
        {
            foreach (var layer in vectorTile.Layers)
            {
                foreach (var feature in layer.Features)
                {
                    CollectLines(feature.Geometry, _tileLines);
                }
            }
        }
    }

    /// <summary>Tessellates a synthetic polyline with round caps and round joins.</summary>
    /// <param name="points">Number of points of the polyline.</param>
    /// <returns>The accumulated vertex positions.</returns>
    [Benchmark]
    [Arguments(100)]
    [Arguments(1000)]
    [Arguments(10000)]
    public List<SKPoint> SyntheticPolyline(int points)
    {
        var pts = points switch
        {
            100 => _line100,
            1000 => _line1000,
            _ => _line10000,
        };

        var pos = new List<SKPoint>();
        var uv = new List<SKPoint>();
        Tessellation.TessellatePolyline(pts, HalfWidth,
            StrokeCap.Round, StrokeCap.Round, StrokeJoin.Round, 4f, pos, uv);

        return pos;
    }

    /// <summary>Tessellates a 1000 point polyline for the three join styles.</summary>
    /// <param name="join">Join style at the interior corners.</param>
    /// <returns>The accumulated vertex positions.</returns>
    [Benchmark]
    [Arguments(StrokeJoin.Round)]
    [Arguments(StrokeJoin.Miter)]
    [Arguments(StrokeJoin.Bevel)]
    public List<SKPoint> SyntheticPolylineJoin(StrokeJoin join)
    {
        var pos = new List<SKPoint>();
        var uv = new List<SKPoint>();
        Tessellation.TessellatePolyline(_line1000, HalfWidth,
            StrokeCap.Butt, StrokeCap.Butt, join, 4f, pos, uv);

        return pos;
    }

    /// <summary>Tessellates all line features of the benchmark tile as open polylines.</summary>
    /// <returns>The accumulated vertex positions.</returns>
    [Benchmark]
    public List<SKPoint> TileLines()
    {
        var pos = new List<SKPoint>();
        var uv = new List<SKPoint>();
        foreach (var line in _tileLines)
        {
            Tessellation.TessellatePolyline(line, HalfWidth,
                StrokeCap.Butt, StrokeCap.Butt, StrokeJoin.Round, 4f, pos, uv);
        }

        return pos;
    }

    /// <summary>Creates a sine polyline whose join angles vary continuously.</summary>
    private static PointF[] CreatePolyline(int points)
    {
        var pts = new PointF[points];
        for (int i = 0; i < points; i++)
        {
            float t = i / (float)(points - 1);
            pts[i] = new PointF(
                t * 4096f,
                2048f + 1000f * MathF.Sin(t * 40f) * MathF.Cos(t * 7f));
        }

        return pts;
    }

    private static void CollectLines(Geometry geometry, List<PointF[]> lines)
    {
        switch (geometry)
        {
            case LineString line:
                lines.Add(Tessellation.CompactToPoints(line.Coordinates));
                break;
            case MultiLineString multi:
                foreach (var part in multi.Geometries)
                {
                    CollectLines(part, lines);
                }

                break;
        }
    }
}
