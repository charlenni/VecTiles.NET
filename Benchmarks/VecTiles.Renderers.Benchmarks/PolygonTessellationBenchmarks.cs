using BenchmarkDotNet.Attributes;
using NetTopologySuite.Geometries;
using SkiaSharp;
using VecTiles.Common.Primitives;
using VecTiles.Converters.MVT;
using VecTiles.DataSources.MbTiles;
using VecTiles.Renderers.Skia.Primitives.Vertices;

namespace VecTiles.Renderers.Benchmarks;

/// <summary>
/// Measures the tessellation of filled polygons into triangles
/// (<see cref="Tessellation.TessellatePolygon"/>): synthetic polygons of
/// different sizes with and without holes and with both UV modes, plus all
/// polygon features of a real OpenMapTiles tile (Zurich, Z18).
/// </summary>
[MemoryDiagnoser]
public class PolygonTessellationBenchmarks
{
    private const string _path = "Files/OpenMapTiles/";

    private readonly Tile _tile = new(137291, 91799, 18);

    private Coordinate[] _ring4 = null!;
    private Coordinate[] _ring100 = null!;
    private Coordinate[] _ring1000 = null!;
    private Coordinate[] _ringWithHoles = null!;
    private Coordinate[][] _holes = null!;
    private List<(Coordinate[] Outer, Coordinate[][]? Holes)> _tilePolygons = null!;

    /// <summary>
    /// Generates the synthetic polygons (non-convex star rings, the closed
    /// ring carries the duplicated closing coordinate as in real data) and
    /// extracts all polygon features of the benchmark tile from the MBTiles
    /// data source.
    /// </summary>
    [GlobalSetup]
    public async Task Setup()
    {
        _ring4 = CreateRing(4, 1000, 2048, 2048);
        _ring100 = CreateRing(100, 1000, 2048, 2048);
        _ring1000 = CreateRing(1000, 1000, 2048, 2048);
        _ringWithHoles = CreateRing(1000, 1000, 2048, 2048);

        _holes = new Coordinate[8][];
        for (int i = 0; i < _holes.Length; i++)
        {
            double angle = 2 * Math.PI * i / _holes.Length;
            double cx = 2048 + 600 * Math.Cos(angle);
            double cy = 2048 + 600 * Math.Sin(angle);
            _holes[i] = CreateRing(50, 100, cx, cy);
        }

        _tilePolygons = new List<(Coordinate[] Outer, Coordinate[][]? Holes)>();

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
                    CollectPolygons(feature.Geometry, _tilePolygons);
                }
            }
        }
    }

    /// <summary>Tessellates a holeless synthetic polygon with solid UVs (u = 0).</summary>
    /// <param name="vertices">Number of vertices of the outer ring.</param>
    /// <returns>The accumulated vertex positions.</returns>
    [Benchmark]
    [Arguments(4)]
    [Arguments(100)]
    [Arguments(1000)]
    public List<SKPoint> SyntheticPolygon(int vertices)
    {
        var outer = vertices switch
        {
            4 => _ring4,
            100 => _ring100,
            _ => _ring1000,
        };

        var pos = new List<SKPoint>();
        var uv = new List<SKPoint>();
        Tessellation.TessellatePolygon(outer, null, false, pos, uv);

        return pos;
    }

    /// <summary>Tessellates a 1000 vertex polygon in both UV modes.</summary>
    /// <param name="worldUvs">When true, UVs carry the world position for textured fills.</param>
    /// <returns>The accumulated vertex positions.</returns>
    [Benchmark]
    [Arguments(false)]
    [Arguments(true)]
    public List<SKPoint> SyntheticPolygonWorldUvs(bool worldUvs)
    {
        var pos = new List<SKPoint>();
        var uv = new List<SKPoint>();
        Tessellation.TessellatePolygon(_ring1000, null, worldUvs, pos, uv);

        return pos;
    }

    /// <summary>Tessellates a 1000 vertex polygon with eight hole rings.</summary>
    /// <returns>The accumulated vertex positions.</returns>
    [Benchmark]
    public List<SKPoint> SyntheticPolygonWithHoles()
    {
        var pos = new List<SKPoint>();
        var uv = new List<SKPoint>();
        Tessellation.TessellatePolygon(_ringWithHoles, _holes, false, pos, uv);

        return pos;
    }

    /// <summary>Tessellates all polygon features of the benchmark tile.</summary>
    /// <returns>The accumulated vertex positions.</returns>
    [Benchmark]
    public List<SKPoint> TilePolygons()
    {
        var pos = new List<SKPoint>();
        var uv = new List<SKPoint>();
        foreach (var (outer, holes) in _tilePolygons)
        {
            Tessellation.TessellatePolygon(outer, holes, false, pos, uv);
        }

        return pos;
    }

    /// <summary>
    /// Creates a closed non-convex star ring with the given number of
    /// vertices; the last coordinate duplicates the first one.
    /// </summary>
    private static Coordinate[] CreateRing(int vertices, double radius, double centerX, double centerY)
    {
        var ring = new Coordinate[vertices + 1];
        for (int i = 0; i < vertices; i++)
        {
            double angle = 2 * Math.PI * i / vertices;
            double r = radius * (1 + 0.3 * Math.Sin(5 * angle));
            ring[i] = new Coordinate(centerX + r * Math.Cos(angle), centerY + r * Math.Sin(angle));
        }

        ring[vertices] = new Coordinate(ring[0]);
        return ring;
    }

    private static void CollectPolygons(
        Geometry geometry, List<(Coordinate[] Outer, Coordinate[][]? Holes)> polygons)
    {
        switch (geometry)
        {
            case Polygon polygon:
                {
                    Coordinate[][]? holes = null;
                    if (polygon.NumInteriorRings > 0)
                    {
                        holes = new Coordinate[polygon.NumInteriorRings][];
                        for (int i = 0; i < polygon.NumInteriorRings; i++)
                        {
                            holes[i] = polygon.GetInteriorRingN(i).Coordinates;
                        }
                    }

                    polygons.Add((polygon.ExteriorRing.Coordinates, holes));
                    break;
                }
            case MultiPolygon multi:
                foreach (var part in multi.Geometries)
                {
                    CollectPolygons(part, polygons);
                }

                break;
        }
    }
}
