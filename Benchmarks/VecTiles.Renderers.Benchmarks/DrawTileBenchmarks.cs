using BenchmarkDotNet.Attributes;
using BruTile;
using Mapsui.Providers.Wfs.Utilities;
using SkiaSharp;
using VecTiles.Controls.Mapsui;
using MapRenderer = Mapsui.Rendering.Skia.MapRenderer;
using Viewport = Mapsui.Viewport;

namespace VecTiles.Renderers.Benchmarks;

/// <summary>
/// Measures the drawing speed of the tile rendering used by
/// <c>VecTiles.Renderers.Skia.Test.RenderedTileTests</c>: the center tile
/// (Z19, X274582, Y183615) is drawn on a canvas, its surrounding tiles (3x3)
/// and finally the full layer path with the placed symbols. The vector tiles
/// are rendered once in the setup and the placement pass is run once
/// synchronously, so the benchmarks measure only the drawing. With the
/// <see cref="Gpu"/> parameter the drawing runs on a GPU surface of a
/// headless EGL context instead of a CPU bitmap canvas.
/// </summary>
[MemoryDiagnoser]
public class DrawTileBenchmarks
{
    private const string _path = "Files/OpenMapTiles/";
    private const int Zoom = 19;
    private const int CenterX = 274582;
    private const int CenterY = 183615;
    private const int TileSize = 512;
    private const double WorldWidth = 40075016.686;
    private const double WorldHalf = WorldWidth / 2;

    private MLRenderedTileSource _tileSource = null!;
    private RenderedTileLayer _tileLayer = null!;
    private Mapsui.Rendering.RenderService _renderService = null!;
    private Viewport _viewport = new();
    private Viewport _tileViewport = new();
    private TileInfo[] _tileInfos = null!;
    private HeadlessGpuContext? _gpu;

    /// <summary>When true, the drawing targets are GPU surfaces instead of CPU bitmaps.</summary>
    [Params(true, false)]
    public bool Gpu { get; set; }

    static DrawTileBenchmarks()
    {
        MapRenderer.RegisterLayerRenderer("rendered-tile-layer", RenderedTileLayerRenderer.Draw);
    }

    /// <summary>
    /// Initializes the tile source, the rendered tile layer and a viewport on
    /// the center tile, renders all nine benchmark tiles once and runs the
    /// synchronous placement pass, so the benchmarks measure only the drawing.
    /// </summary>
    [GlobalSetup]
    public async Task Setup()
    {
        // The GPU context must exist before the first draw: the shader and
        // program compilation of the first draw is paid once in the warmup
        // below, not in the benchmark iterations
        _gpu = Gpu ? HeadlessGpuContext.Create() : null;

        var styleSource = $"file://{_path}osm-liberty.json";
        _tileSource = new MLRenderedTileSource(styleSource);
        _tileLayer = new RenderedTileLayer(_tileSource)
        {
            SynchronousPlacement = true
        };
        _renderService = new Mapsui.Rendering.RenderService();

        const int size = 3 * TileSize;
        double resolution = 78271.51696402031 / Math.Pow(2, Zoom); // initial resolution of a 512 tile in EPSG:3857
        double tileSpan = TileSize * resolution;

        double centerXWorld = -WorldHalf + (CenterX + 0.5) * tileSpan;
        double centerYWorld = WorldHalf - (CenterY + 0.5) * tileSpan;
        _viewport = new Viewport(centerXWorld, centerYWorld, resolution, 0, size, size);

        // Dedicated viewport of the center tile alone: with the 3x3 viewport
        // the center tile maps to screen (512..1024), which lies outside a
        // 512x512 bitmap - the geometry would be clipped away entirely and
        // the benchmark would only measure draw call overhead
        _tileViewport = new Viewport(centerXWorld, centerYWorld, resolution, 0, TileSize, TileSize);

        _tileInfos = new TileInfo[9];
        int index = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                _tileInfos[index++] = CreateTileInfo(CenterX + dx, CenterY + dy);
            }
        }

        // Render all tiles once and run the synchronous placement pass once,
        // so the benchmarks only measure the drawing
        foreach (var tileInfo in _tileInfos)
        {
            await _tileSource.GetTileAsync(tileInfo);
        }

        using var warmup = BenchmarkCanvas.Create(_gpu, 3 * TileSize, 3 * TileSize);
        warmup.Canvas.Clear(SKColors.Beige);
        RenderedTileLayerRenderer.Draw(warmup.Canvas, _viewport, _tileLayer, _renderService);
        warmup.Finish();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _gpu?.Dispose();
        _gpu = null;
    }

    /// <summary>Draws one single rendered tile, without neighbors and symbols.</summary>
    [Benchmark]
    public void DrawCenterTile()
    {
        using var target = BenchmarkCanvas.Create(_gpu, TileSize, TileSize);
        target.Canvas.Clear(SKColors.Beige);

        var tile = _tileSource.GetTileAsync(_tileInfos[4]).Result;

        if (tile != null)
        {
            RenderedTileLayerRenderer.DrawGeometryTile(target.Canvas, _tileViewport, _tileInfos[4], tile);
        }

        target.Finish();
    }

    /// <summary>Draws the 3x3 surrounding tiles, as in <c>RenderedTileTests</c>.</summary>
    [Benchmark]
    public void DrawSurroundingTiles3x3()
    {
        using var target = BenchmarkCanvas.Create(_gpu, 3 * TileSize, 3 * TileSize);
        target.Canvas.Clear(SKColors.Beige);

        foreach (var tileInfo in _tileInfos)
        {
            var tile = _tileSource.GetTileAsync(tileInfo).Result;

            if (tile != null)
            {
                RenderedTileLayerRenderer.DrawGeometryTile(target.Canvas, _viewport, tileInfo, tile);
            }
        }

        target.Finish();
    }

    /// <summary>Draws the full path of <c>RenderedTileTests</c>: 3x3 tiles plus the placed symbols of the placement run.</summary>
    [Benchmark]
    public void DrawTileWithSymbols3x3()
    {
        using var target = BenchmarkCanvas.Create(_gpu, 3 * TileSize, 3 * TileSize);
        target.Canvas.Clear(SKColors.Beige);

        RenderedTileLayerRenderer.Draw(target.Canvas, _viewport, _tileLayer, _renderService);

        target.Finish();
    }

    private static TileInfo CreateTileInfo(int tileX, int tileY)
    {
        double resolution = 78271.51696402031 / Math.Pow(2, Zoom);
        double tileSpan = TileSize * resolution;

        double west = -WorldHalf + tileX * tileSpan;
        double north = WorldHalf - tileY * tileSpan;

        return new TileInfo
        {
            Index = new TileIndex(tileX, tileY, Zoom),
            Extent = new Extent(west, north - tileSpan, west + tileSpan, north)
        };
    }
}
