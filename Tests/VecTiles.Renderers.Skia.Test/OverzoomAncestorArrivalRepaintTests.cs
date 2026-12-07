using BruTile;
using BruTile.Predefined;
using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Controls.Mapsui;
using VecTiles.Controls.Mapsui.Extensions;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia.Extensions;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Regression: content that arrives after a stable frame was drawn (a view
/// tile, or the geometry of an overzoom ancestor for the existing view
/// tiles) must be visible on the next draw. The retained frame is only
/// reused while nothing changed; the arrival bumps the content version the
/// renderer folds into the frame key (without it the stale frame was
/// blitted forever and the streets of the user report never came back).
/// </summary>
public class OverzoomAncestorArrivalRepaintTests
{
    // The overzoom child of the benchmark data (its parent at one zoom lower
    // plays the arriving ancestor)
    private static readonly Tile Child = new(17161, 11474, 15);

    private const double WorldWidth = 40075016.686;
    private const double WorldHalf = WorldWidth / 2;

    private static TileInfo ToTileInfo(Tile tile)
    {
        return new TileInfo
        {
            Index = new TileIndex(tile.X, tile.Y, tile.Zoom),
            Extent = new Extent(tile.Left, tile.Bottom, tile.Right, tile.Top),
        };
    }

    private static Mapsui.Viewport ChildViewport()
    {
        var tileSpan = WorldWidth / Math.Pow(2, Child.Zoom);
        var centerX = -WorldHalf + (Child.X + 0.5) * tileSpan;
        var centerY = WorldHalf - (Child.Y + 0.5) * tileSpan;
        return new Mapsui.Viewport(centerX, centerY, ((double)Child.Zoom).ToResolution(), 0, 1024, 768);
    }

    private static SKBitmap DrawFrame(RenderedTileLayer layer, Mapsui.Viewport viewport)
    {
        var bitmap = new SKBitmap((int)viewport.Width, (int)viewport.Height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        RenderedTileLayerRenderer.Draw(canvas, viewport, layer, new Mapsui.Rendering.RenderService());
        canvas.Flush();
        return bitmap;
    }

    private static int CountRedPixels(SKBitmap bitmap)
    {
        var count = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.Red > 200 && c.Green < 80 && c.Blue < 80)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Waits until the content version has stopped changing (all arrivals of
    /// the previous draws have been handled), so the test observes exactly
    /// the bump of the arrival it triggers itself.
    /// </summary>
    private static async Task<int> WaitForStableContentVersion(RenderedTileLayer layer)
    {
        var stable = -1;
        for (var i = 0; i < 200; i++)
        {
            var current = layer.ContentVersion;
            if (current == stable)
            {
                return current;
            }

            stable = current;
            await Task.Delay(25);
        }

        return stable;
    }

    [Fact]
    public async Task Draw_AfterArrival_DoesNotReuseStaleFrame()
    {
        var source = new GatedGeometryTileSource();
        source.Gate.TrySetResult(true);
        using var layer = new RenderedTileLayer(source);

        var viewport = ChildViewport();

        // Frame 1: the gate is open, the view tile arrives and is drawn;
        // pump the draws (like the app's frames) until a stable frame with
        // the tile content is retained for the reuse of the following draws
        var settled = false;
        for (var i = 0; i < 200 && !settled; i++)
        {
            DrawFrame(layer, viewport);
            settled = FrameTimingProbe.Path == "stable";
            await Task.Delay(25);
        }

        Assert.True(settled, "no stable frame was drawn within the timeout");
        using (var settledFrame = DrawFrame(layer, viewport))
        {
            Assert.True(CountRedPixels(settledFrame) > 0, "the settled frame does not show the tile content");
        }

        Assert.True(layer.HasRetainedFrame);
        var versionBefore = await WaitForStableContentVersion(layer);

        // An ancestor fetch that completes after the stable frame: close the
        // gate, schedule the fetch of the parent tile, then open the gate.
        // The arrival coalesces into one repaint and bumps the content
        // version; no draw happens in between, so the retained frame is
        // stale from here on
        source.Gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        layer.ScheduleAncestorFetch(ToTileInfo(new Tile(Child.X >> 1, Child.Y >> 1, Child.Zoom - 1)));
        source.Gate.TrySetResult(true);

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (layer.ContentVersion == versionBefore && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.True(layer.ContentVersion > versionBefore, "the arrival did not bump the content version");

        // The next draw over the unchanged viewport must rasterize a fresh
        // frame that contains the arrived content: reusing the stale frame
        // kept the user's streets invisible forever
        using var frame = DrawFrame(layer, viewport);
        Assert.NotEqual("reused", FrameTimingProbe.Path);
        Assert.True(CountRedPixels(frame) > 0, "the arrived content is missing on the next draw");
    }

    /// <summary>
    /// A fake rendered tile source whose fetches block on a gate and whose
    /// tiles carry one geometry layer with a red line across the tile.
    /// </summary>
    private sealed class GatedGeometryTileSource : IRenderedTileSource
    {
        private readonly Dictionary<TileIndex, IRenderedTile> _cache = new();
        public TaskCompletionSource<bool> Gate { get; set; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ITileSchema Schema { get; } = new GlobalSphericalMercator512(YAxis.OSM, 0, 24);

        public string Name => "fake";

        public Attribution Attribution => new("Fake", string.Empty);

        public float[] Center => [];

        public float? Zoom => null;

        public async Task<IRenderedTile?> GetTileAsync(TileInfo tileInfo)
        {
            await Gate.Task.ConfigureAwait(false);

            var tile = new RenderedTile(tileInfo.ToTile());
            tile.Layers.Add(new RenderedGeometryLayer("road", new RedLineRenderer()));
            lock (_cache)
            {
                _cache[tileInfo.Index] = tile;
            }

            return tile;
        }

        public IRenderedTile? FindRenderedTile(TileIndex index)
        {
            lock (_cache)
            {
                return _cache.TryGetValue(index, out var tile) ? tile : null;
            }
        }

        public void TouchRenderedTile(TileIndex index)
        {
        }

        public void ClearCache()
        {
            lock (_cache)
            {
                _cache.Clear();
            }
        }
    }

    /// <summary>
    /// Draws a red line across the tile rect (tile pixel coordinates).
    /// </summary>
    private sealed class RedLineRenderer : ILayerRenderer
    {
        private static readonly SKPaint Paint = new() { Color = SKColors.Red, StrokeWidth = 6, IsAntialias = false };

        public void Draw(object canvas, EvaluationContext context)
        {
            if (canvas is SKCanvas skCanvas)
            {
                skCanvas.DrawLine(0, 0, 512, 512, Paint);
            }
        }
    }
}
