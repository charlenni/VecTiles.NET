using Mapsui;
using Mapsui.Extensions;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Quadtree;
using SkiaSharp;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Skia;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Regression test: map-aligned line icons (icon line symbols) must follow
/// the rotation of the map. The drawing draws them in the rotated draw space,
/// so their anchor position and their rotation must come from the rotated
/// draw path — not from the unrotated placement path (previously the icons
/// stayed behind when the map was rotated).
/// </summary>
public class LineIconRotationTests
{
    [Fact]
    public void MapAlignedLineIcon_FollowsTheMapRotation()
    {
        // A solid red 16 x 16 icon sprite in a one sprite atlas
        using var atlasBitmap = new SKBitmap(16, 16);
        using (var atlasCanvas = new SKCanvas(atlasBitmap))
        {
            atlasCanvas.Clear(SKColors.Red);
        }

        using var atlasData = atlasBitmap.Encode(SKEncodedImageFormat.Png, 100);
        var sprite = new Sprite(new Bitmap(atlasData.ToArray()), 0, 0, 16, 16);

        // A horizontal line whose midpoint lies off the viewport center: at
        // 180 degrees rotation the anchor moves to the mirrored screen
        // position, so a stale (unrotated) draw position is detectable
        var tile = new Tile(0, 0, 0);
        var geometry = new LineString(new[] { new Coordinate(30, 42), new Coordinate(70, 42) });
        var icon = new IconLineSymbol(tile, 1, geometry, sprite) { RotationAlignment = MapAlignment.Map };
        var symbol = new LineSymbol(tile, 1, geometry, icon, null);

        var placementViewport = new Viewport(50, 50, 1, 0, 400, 400);
        var drawViewport = new Viewport(50, 50, 1, 180, 400, 400);

        Func<double, double, (double, double)> placementToScreen =
            (x, y) => { var p = placementViewport.WorldToScreen(x, y); return (p.X, p.Y); };
        Func<double, double, (double, double)> drawToScreen =
            (x, y) => { var p = drawViewport.WorldToScreen(x, y); return (p.X, p.Y); };

        var context = new EvaluationContext(0, 1f, 0f);
        var tree = new Quadtree<ISymbol>();

        using var bitmap = new SKBitmap(400, 400);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);

        var run = LineSymbolRenderer.Place(canvas, context, symbol, tree, placementToScreen);
        Assert.NotEmpty(run.Contours);
        Assert.NotEmpty(run.Contours[0]);

        LineSymbolRenderer.Draw(canvas, context, symbol, ref tree, placementToScreen, 0,
            showValidBorders: false, drawContext: context, drawWorldToScreenConverter: drawToScreen,
            placementRun: run);
        canvas.Flush();

        // The icon (anchor top-left, map-aligned) rotates with the 180 degrees
        // turned path around the rotated anchor: it covers the quadrant above
        // and left of the rotated anchor position
        var anchor = drawViewport.WorldToScreen(50, 42);
        var rotatedPixel = bitmap.GetPixel((int)anchor.X - 8, (int)anchor.Y - 8);
        Assert.Equal(SKColors.Red, rotatedPixel);

        // The unrotated placement position (200, 208): the icon must not be
        // drawn there (the defect drew it at exactly this spot)
        var stalePixel = bitmap.GetPixel(208, 216);
        Assert.Equal(SKColors.White, stalePixel);
    }
}
