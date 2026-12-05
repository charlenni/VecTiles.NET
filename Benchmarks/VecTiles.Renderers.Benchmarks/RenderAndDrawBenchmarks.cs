using BenchmarkDotNet.Attributes;
using BruTile;
using Mapsui;
using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Converters.MVT;
using VecTiles.DataSources.MbTiles;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia;
using VecTiles.Renderers.Skia.Mesh;
using VecTiles.Controls.Mapsui;
using VecTiles.Styles.MapLibre;
using Viewport = Mapsui.Viewport;

namespace VecTiles.Renderers.Benchmarks;

/// <summary>
/// Renders the benchmark tiles through the style renderer (as in
/// <see cref="RenderBenchmarks"/>) and draws the resulting rendered tile onto
/// a canvas - on a CPU bitmap or, with the <see cref="Gpu"/> parameter set, on
/// a GPU surface of a headless EGL context. This measures the full path from
/// the raw tile to the rasterized pixels, including the drawing that
/// <see cref="RenderBenchmarks"/> leaves out.
///
/// With <see cref="Mesh"/> set, fill and line layers draw as SKMesh (the GPU
/// pipeline of VecTiles.Renderers.Skia.Mesh) instead of SKVertices; the
/// comparison Vertices vs. Mesh on a GPU surface shows the cost of the
/// per-frame vertex upload of DrawVertices against the persistent
/// vertex buffers of the mesh pipeline. Mesh requires Gpu: the mesh draw is
/// a no-op on raster surfaces.
/// </summary>
[MemoryDiagnoser]
public class RenderAndDrawBenchmarks
{
    private const string _path = "Files/OpenMapTiles/";
    private const int TileSize = 512;
    private const double WorldHalf = 40075016.686 / 2;

    private Renderer? _renderer;
    private HeadlessGpuContext? _gpu;
    private TileInfo[] _tileInfos = null!;
    private Viewport[] _viewports = null!;

    private readonly List<Tile> _tiles =
    [
        new(67, 44, 7),
        new(536, 358, 10),
        new(4290, 2868, 13),
        new(8580, 5737, 14),
        new(137291, 91799, 18),
    ];

    /// <summary>When true, the drawing targets are GPU surfaces instead of CPU bitmaps.</summary>
    [Params(true, false)]
    public bool Gpu { get; set; }

    /// <summary>
    /// When true, fill and line layers draw with the GPU mesh pipeline
    /// (SKMesh) instead of the classic vertex pipeline (SKVertices). Only
    /// valid together with Gpu = true.
    /// </summary>
    [Params(false, true)]
    public bool Mesh { get; set; }

    /// <summary>
    /// Loads the style file, creates the style renderer and precomputes the
    /// tile infos and viewports of the benchmark tiles.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        if (Mesh && !Gpu)
        {
            throw new InvalidOperationException(
                "Mesh = true requires Gpu = true: the SKMesh draw is a no-op on raster surfaces");
        }

        _gpu = Gpu ? HeadlessGpuContext.Create() : null;

        var styleSource = $"file://{_path}osm-liberty.json";
        var styleFile = StyleFileLoader.Load(styleSource,
            vectorTileConnectionFactory: dataSource => new MvtTileConverter(IdentityTagsConverter.Instance)).Result;

        _renderer = new Renderer(
            styleFile.Sources.Select(s =>
                new KeyValuePair<string, ITileDataSource>(s.Key, (ITileDataSource)s.Value.DataSource!)),
            styleFile.Layers,
            new RenderFactory(styleFile.Layers,
                new PaintFactory(styleFile.Sprites),
                new SymbolFactory(styleFile.Sprites),
                Mesh ? MeshPipeline.Instance : VerticesPipeline.Instance));

        _tileInfos = new TileInfo[_tiles.Count];
        _viewports = new Viewport[_tiles.Count];
        for (int i = 0; i < _tiles.Count; i++)
        {
            double resolution = 78271.51696402031 / Math.Pow(2, _tiles[i].Zoom);
            double tileSpan = TileSize * resolution;

            double west = -WorldHalf + _tiles[i].X * tileSpan;
            double north = WorldHalf - _tiles[i].Y * tileSpan;
            _tileInfos[i] = new TileInfo
            {
                Index = new TileIndex(_tiles[i].X, _tiles[i].Y, _tiles[i].Zoom),
                Extent = new Extent(west, north - tileSpan, west + tileSpan, north),
            };

            double centerXWorld = -WorldHalf + (_tiles[i].X + 0.5) * tileSpan;
            double centerYWorld = WorldHalf - (_tiles[i].Y + 0.5) * tileSpan;
            _viewports[i] = new Viewport(centerXWorld, centerYWorld, resolution, 0, TileSize, TileSize);
        }
    }

    /// <summary>
    /// Renders one benchmark tile and draws it onto the canvas: the raw tile
    /// is read from the MBTiles data source, converted, rendered with the
    /// style renderer and rasterized in one 512x512 tile viewport.
    /// </summary>
    /// <param name="i">Index of the benchmark tile to render and draw.</param>
    [Benchmark]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public void RenderAndDrawVectorTile(int i)
    {
        var renderedTile = _renderer?.Render(_tiles[i]).Result;
        if (renderedTile == null)
        {
            return;
        }

        using var target = BenchmarkCanvas.Create(_gpu, TileSize, TileSize);
        target.Canvas.Clear(SKColors.Beige);
        RenderedTileLayerRenderer.DrawGeometryTile(target.Canvas, _viewports[i], _tileInfos[i], renderedTile);
        target.Finish();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _gpu?.Dispose();
        _gpu = null;
    }
}
