using Mapsui.Extensions;
using SkiaSharp;
using VecTiles.Controls.Mapsui;
using VecTiles.Controls.Mapsui.Extensions;
using Xunit.Abstractions;
using static VecTiles.Renderers.Skia.Test.Utilities;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Diagnostic probe for the user report: during the animated zoom flight
/// (zoom button, 6 -> 19) the roads appear around Z7, disappear again before
/// Z8 and return at Z9. Pumps the continuous flight from 6 to 9 through the
/// real RenderedTileLayerRenderer.Draw pipeline over the osm-liberty style
/// (local tiles, so faster arrival than the network source of the app) and
/// logs per frame: draw path, view tile count and road pixel count.
/// Asserts nothing.
/// </summary>
public class ZoomFlightRoadGapProbeTests
{
    private static readonly string _path = DataFiles;
    private readonly ITestOutputHelper _output;

    public ZoomFlightRoadGapProbeTests(ITestOutputHelper output) => _output = output;

    private const double WorldWidth = 40075016.686;
    private const double WorldHalf = WorldWidth / 2;
    private const int ScreenWidth = 1024;
    private const int ScreenHeight = 768;

    // Center on the Zuerich tile of the canoe scene (roads all around)
    private static (double X, double Y) Center()
    {
        var tileSpan17 = WorldWidth / Math.Pow(2, 17);
        return (-WorldHalf + (68642 + 464.0 / 512) * tileSpan17,
            WorldHalf - (45902 + 492.0 / 512) * tileSpan17);
    }

    private static Mapsui.Viewport ViewportAt(double zoom)
    {
        var (cx, cy) = Center();
        return new Mapsui.Viewport(cx, cy, zoom.ToResolution(), 0, ScreenWidth, ScreenHeight);
    }

    private static SKBitmap DrawFrame(RenderedTileLayer layer, Mapsui.Viewport viewport)
    {
        var bitmap = new SKBitmap(ScreenWidth, ScreenHeight);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        RenderedTileLayerRenderer.Draw(canvas, viewport, layer, new Mapsui.Rendering.RenderService());
        canvas.Flush();
        return bitmap;
    }

    // Road fill colors of the osm-liberty style (motorway, trunk, primary,
    // secondary): counted with a tolerance around each palette entry
    private static readonly (byte R, byte G, byte B)[] RoadColors =
    {
        (232, 146, 162), // motorway #e892a2
        (249, 178, 156), // trunk #f9b29c
        (252, 214, 164), // primary #fcd6a4
        (247, 250, 191), // secondary #f7fabf
    };

    private static int CountRoadPixels(SKBitmap bitmap)
    {
        var count = 0;
        for (var y = 0; y < bitmap.Height; y += 2)
        {
            for (var x = 0; x < bitmap.Width; x += 2)
            {
                var c = bitmap.GetPixel(x, y);
                foreach (var (r, g, b) in RoadColors)
                {
                    if (Math.Abs(c.Red - r) <= 24 && Math.Abs(c.Green - g) <= 24 && Math.Abs(c.Blue - b) <= 24)
                    {
                        count++;
                        break;
                    }
                }
            }
        }

        return count;
    }

    [Fact]
    public async Task Probe_RoadPixelsDuringFlight()
    {
        var tileSource = new MLRenderedTileSource($"file://{_path}/osm-liberty.json");
        using var layer = new RenderedTileLayer(tileSource);

        // Settle at the start zoom: the flight starts from a covered Z6 view
        for (var i = 0; i < 40; i++)
        {
            using (DrawFrame(layer, ViewportAt(6.0))) { }
            if (FrameTimingProbe.Path == "stable") break;
            await Task.Delay(25);
        }

        _output.WriteLine("zoom  | path     | viewTiles | roadPx");
        for (var zoom = 6.0; zoom <= 9.0001; zoom += 0.05)
        {
            using var frame = DrawFrame(layer, ViewportAt(zoom));
            var roadPx = CountRoadPixels(frame);
            var viewTiles = layer.CurrentPlacement?.Tiles.Count ?? -1;
            _output.WriteLine($"{zoom:F2} | {FrameTimingProbe.Path,-8} | {viewTiles,9} | {roadPx}");
            // ~19 ms per 0.05 zoom mirrors the 5 s flight over 13 levels
            await Task.Delay(15);
        }
    }
}
