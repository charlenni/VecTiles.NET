using System.Diagnostics;
using Mapsui;
using Mapsui.Extensions;
using SkiaSharp;
using VecTiles.Controls.Mapsui;
using VecTiles.Controls.Mapsui.Extensions;
using Xunit.Abstractions;
using static VecTiles.Renderers.Skia.Test.Utilities;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Timing probe test: runs the fractional zoom animation between 17 and 19
/// through the real RenderedTileLayerRenderer.Draw pipeline in BOTH
/// directions (warm, tiles pre-fetched) and prints per-frame draw time with
/// the frame component breakdown (update / plan / underlay / geometry /
/// symbols, see FrameTimingProbe). CPU raster, so absolute values are higher
/// than in the GPU-backed SampleApp. Run explicitly to inspect the frame
/// profile after draw-pipeline changes; asserts nothing.
/// </summary>
public class ZoomAnimationFrameTimingTests
{
    private static readonly string _path = DataFiles;
    private readonly ITestOutputHelper _output;

    public ZoomAnimationFrameTimingTests(ITestOutputHelper output) => _output = output;

    private const double WorldWidth = 40075016.686;
    private const double WorldHalf = WorldWidth / 2;
    private const int ScreenWidth = 1024;
    private const int ScreenHeight = 768;

    private static (double X, double Y) Center()
    {
        var tileSpan17 = WorldWidth / Math.Pow(2, 17);
        return (-WorldHalf + (68642 + 464.0 / 512) * tileSpan17,
            WorldHalf - (45902 + 492.0 / 512) * tileSpan17);
    }

    private static Viewport ViewportAt(double zoom)
    {
        var (cx, cy) = Center();
        return new Viewport(cx, cy, zoom.ToResolution(), 0, ScreenWidth, ScreenHeight);
    }

    [Fact]
    public async Task TimeZoomAnimationFramesBothDirections()
    {
        var tileSource = new MLRenderedTileSource($"file://{_path}/osm-liberty.json");
        using var layer = new RenderedTileLayer(tileSource);

        // Pre-fetch the tiles of the passed levels (warm, like repeated
        // zooming in the app)
        foreach (var level in new[] { 17, 18, 19 })
        {
            var viewport = ViewportAt(level);
            var extent = ScreenExtent(viewport);
            foreach (var info in tileSource.Schema.GetTileInfos(extent, viewport.Resolution).ToArray())
            {
                await tileSource.GetTileAsync(info);
            }
        }

        // Settle a first frame at the start zoom
        DrawFrame(layer, 17.0);
        await Task.Delay(600);
        DrawFrame(layer, 19.0);
        await Task.Delay(600);

        _output.WriteLine("ZOOM IN 17 -> 19 (warm): zoom -> total | components");
        for (var zoom = 17.0; zoom <= 19.0001; zoom += 0.05)
        {
            var (ms, report) = MeasureFrame(layer, zoom);
            _output.WriteLine($"{zoom:F2} -> {ms,7:F1} ms | {report}");
        }

        _output.WriteLine("ZOOM OUT 19 -> 17 (warm): zoom -> total | components");
        for (var zoom = 19.0; zoom >= 16.9999; zoom -= 0.05)
        {
            var (ms, report) = MeasureFrame(layer, zoom);
            _output.WriteLine($"{zoom:F2} -> {ms,7:F1} ms | {report}");
        }
    }

    private static BruTile.Extent ScreenExtent(Viewport viewport)
    {
        var p1 = viewport.ScreenToWorld(0, 0);
        var p2 = viewport.ScreenToWorld(viewport.Width, 0);
        var p3 = viewport.ScreenToWorld(0, viewport.Height);
        var p4 = viewport.ScreenToWorld(viewport.Width, viewport.Height);
        return new BruTile.Extent(
            Math.Min(Math.Min(p1.X, p2.X), Math.Min(p3.X, p4.X)),
            Math.Min(Math.Min(p1.Y, p2.Y), Math.Min(p3.Y, p4.Y)),
            Math.Max(Math.Max(p1.X, p2.X), Math.Max(p3.X, p4.X)),
            Math.Max(Math.Max(p1.Y, p2.Y), Math.Max(p3.Y, p4.Y)));
    }

    private (double Ms, string Report) MeasureFrame(RenderedTileLayer layer, double zoom)
    {
        FrameTimingProbe.Reset();
        var sw = Stopwatch.StartNew();
        DrawFrame(layer, zoom);
        sw.Stop();
        return (sw.Elapsed.TotalMilliseconds, FrameTimingProbe.Report());
    }

    private static void DrawFrame(RenderedTileLayer layer, double zoom)
    {
        using var bitmap = new SKBitmap(ScreenWidth, ScreenHeight);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        RenderedTileLayerRenderer.Draw(canvas, ViewportAt(zoom), layer, new Mapsui.Rendering.RenderService());
        canvas.Flush();
    }
}
