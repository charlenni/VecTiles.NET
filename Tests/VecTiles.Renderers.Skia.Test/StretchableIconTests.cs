using System.Text.Json;
using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Quadtree;
using SkiaSharp;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Styles.MapLibre;
using VecTiles.Styles.MapLibre.Json;
using VecTiles.Renderers.Skia.Primitives;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Tests for stretchable icons (icon-text-fit): the icon of a symbol layer is
/// 9-sliced from the stretchable regions of its sprite and drawn at the size of
/// the text box it is fitted to, like the MapLibre "add a stretchable image"
/// example.
/// </summary>
public class StretchableIconTests
{
    private readonly EvaluationContext _context = new(0, 1, 0);

    /// <summary>
    /// Checks that an icon fitted to text (icon-text-fit both) draws at the fitted
    /// size and occupies a collision envelope of that size.
    /// </summary>
    [Fact]
    public void FittedIconDrawsAtTextBoxSize()
    {
        var symbol = CreateFittedSymbol(40, 30);

        using var bitmap = Utilities.CreateBitmap(101, 101);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var tree = new Quadtree<ISymbol>();
        Assert.Equal(SymbolPlacementStatus.Success,
            IconPointSymbolRenderer.CheckForSpace(canvas, _context, symbol, tree, 50, 50, false));

        // The collision envelope must have the fitted size, not the 16x16 sprite size
        Assert.Equal(40, symbol.Envelope!.MaxX - symbol.Envelope.MinX);
        Assert.Equal(30, symbol.Envelope!.MaxY - symbol.Envelope.MinY);

        IconPointSymbolRenderer.DrawIcon(canvas, _context, symbol, 50, 50);

        var (minX, minY, maxX, maxY) = MeasureContent(bitmap);

        Assert.InRange(maxX - minX + 1, 39, 41);
        Assert.InRange(maxY - minY + 1, 29, 31);
    }

    /// <summary>
    /// Checks that the fitted icon is 9-sliced: the 2px corners keep their size
    /// at the target corners, while a plain stretch would scale them up (a plain
    /// stretch to 40px width would paint a 5px border).
    /// </summary>
    [Fact]
    public void FittedIconIsNineSliced()
    {
        var symbol = CreateFittedSymbol(40, 30);

        using var bitmap = Utilities.CreateBitmap(101, 101);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var tree = new Quadtree<ISymbol>();
        IconPointSymbolRenderer.CheckForSpace(canvas, _context, symbol, tree, 50, 50, false);
        IconPointSymbolRenderer.DrawIcon(canvas, _context, symbol, 50, 50);

        // The icon is drawn centered at (50, 50), so its top-left corner is (30, 35)
        AssertClose(SKColors.Red, bitmap.GetPixel(31, 36));   // top-left corner piece
        AssertClose(SKColors.Red, bitmap.GetPixel(68, 64));   // bottom-right corner piece
        AssertClose(SKColors.Green, bitmap.GetPixel(50, 50)); // stretched center
        AssertClose(SKColors.Green, bitmap.GetPixel(40, 44)); // inside, past the unscaled corner
    }

    /// <summary>
    /// Asserts the color of a drawn pixel; the sprite cutout is resampled once,
    /// so the channels may differ by a least significant bit.
    /// </summary>
    private static void AssertClose(SKColor expected, SKColor actual, byte tolerance = 3)
    {
        Assert.True(Math.Abs(expected.Red - actual.Red) <= tolerance &&
                    Math.Abs(expected.Green - actual.Green) <= tolerance &&
                    Math.Abs(expected.Blue - actual.Blue) <= tolerance &&
                    Math.Abs(expected.Alpha - actual.Alpha) <= tolerance,
            $"Expected {expected}, got {actual}");
    }

    /// <summary>
    /// Checks that icon-text-fit and icon-text-fit-padding are read from the
    /// style JSON and carried onto the icon symbol by the IconBuilder.
    /// </summary>
    [Fact]
    public void IconBuilderAppliesTextFitFromStyle()
    {
        var style = JsonSerializer.Deserialize<LayerStyle>("""
            {
                "type": "symbol",
                "layout": {
                    "icon-image": "layer-5-label-frame",
                    "icon-text-fit": "both",
                    "icon-text-fit-padding": [4, 4, 4, 4]
                }
            }
            """, StyleJson.Options)!;

        var builder = new IconBuilder(style, _ => CreateStretchableSprite(), _context);
        var feature = new Feature(new Point(0, 0), new AttributesTable());

        var symbol = builder.Build(new Tile(0, 0, 0), new Point(0, 0), feature);

        Assert.NotNull(symbol);
        Assert.Equal(IconTextFit.Both, symbol!.TextFit);
        Assert.Equal(new float[] { 4, 4, 4, 4 }, symbol.TextFitPadding);
    }

    /// <summary>
    /// Checks that the placement of a point symbol sizes an icon fitted to text
    /// on the measured text box and centers it on the text like MapLibre does.
    /// </summary>
    [Fact]
    public void PlacementFitsIconToMeasuredTextBox()
    {
        var sprite = CreateStretchableSprite();
        var icon = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), sprite)
        {
            TextFit = IconTextFit.Both,
            TextFitPadding = [4f, 4f, 4f, 4f],
        };
        var text = new TextPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), "Munich")
        {
            Anchor = new Point(0.5, 0.5),
            Padding = 0,
            FontNames = new[] { "Roboto" },
            FontSize = ctx => 12,
            MaxWidth = (ctx, fs) => 200
        };
        var symbol = new PointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), icon, text);

        using var bitmap = Utilities.CreateBitmap(201, 201);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var tree = new Quadtree<ISymbol>();

        Assert.Equal(SymbolPlacementStatus.Success,
            PointSymbolRenderer.CheckForSpace(canvas, _context, symbol, tree,
                (x, y) => (x, y), 0, false));

        // The text placement shaped the text; the icon must be fitted to the
        // measured text box plus the 4px padding on every side
        var renderedText = (RenderedText)symbol.TextSymbol!.Native!;

        Assert.NotNull(icon.TextFitSize);
        Assert.Equal(renderedText.MeasuredWidth + 8, icon.TextFitSize!.X, 1.0);
        Assert.Equal(renderedText.MeasuredHeight + 8, icon.TextFitSize!.Y, 1.0);

        // A fitted icon is centered on the text box (anchor 0.5/0.5) instead of
        // using its icon-anchor
        Assert.Equal(0.5, icon.Anchor.X);
        Assert.Equal(0.5, icon.Anchor.Y);
    }

    /// <summary>
    /// Checks that the placement of a line symbol sizes an icon fitted to the
    /// line label on the measured text box and centers it on the text run.
    /// </summary>
    [Fact]
    public void PlacementFitsLineIconToMeasuredTextBox()
    {
        var sprite = CreateStretchableSprite();
        var icon = new IconLineSymbol(new Tile(0, 0, 0), 0,
            new LineString(new[] { new Coordinate(0, 0), new Coordinate(300, 0) }), sprite)
        {
            TextFit = IconTextFit.Both,
            TextFitPadding = [4f, 4f, 4f, 4f],
        };
        var text = new TextLineSymbol(new Tile(0, 0, 0), 0,
            new LineString(new[] { new Coordinate(0, 0), new Coordinate(300, 0) }), "Munich")
        {
            Anchor = new Point(0.5, 0.5),
            Padding = 0,
            FontNames = new[] { "Roboto" },
            FontSize = ctx => 12,
        };
        var symbol = new LineSymbol(new Tile(0, 0, 0), 0,
            new LineString(new[] { new Coordinate(0, 0), new Coordinate(300, 0) }), icon, text);

        using var bitmap = Utilities.CreateBitmap(401, 201);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var tree = new Quadtree<ISymbol>();

        Assert.Equal(SymbolPlacementStatus.Success,
            LineSymbolRenderer.CheckForSpace(canvas, _context, symbol, tree,
                (x, y) => (x, y), 0, false));

        // The text placement shaped the text; the icon must be fitted to the
        // measured text box plus the 4px padding on every side
        var renderedText = (RenderedText)symbol.TextSymbol!.Native!;

        Assert.NotNull(icon.TextFitSize);
        Assert.Equal(renderedText.MeasuredWidth + 8, icon.TextFitSize!.X, 1.0);
        Assert.Equal(renderedText.MeasuredHeight + 8, icon.TextFitSize!.Y, 1.0);

        // A fitted line icon is centered on the text run (anchor 0.5/0.5)
        // instead of using its icon-anchor
        Assert.Equal(0.5, icon.Anchor.X);
        Assert.Equal(0.5, icon.Anchor.Y);
    }

    /// <summary>
    /// Checks that a line icon fitted to text draws at the fitted size like its
    /// point counterpart (9-sliced, rotation 0 along the line).
    /// </summary>
    [Fact]
    public void FittedLineIconDrawsAtTextBoxSize()
    {
        var symbol = new IconLineSymbol(new Tile(0, 0, 0), 0,
            new LineString(new[] { new Coordinate(0, 0), new Coordinate(300, 0) }), CreateStretchableSprite())
        {
            Anchor = new Point(0.5, 0.5),
            TextFit = IconTextFit.Both,
            TextFitSize = new Point(40, 30),
        };

        using var bitmap = Utilities.CreateBitmap(101, 101);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        IconLineSymbolRenderer.DrawIcon(canvas, _context, symbol, 50, 50, 0f);

        var (minX, minY, maxX, maxY) = MeasureContent(bitmap);

        Assert.InRange(maxX - minX + 1, 39, 41);
        Assert.InRange(maxY - minY + 1, 29, 31);

        // The 9-slice keeps the 2px corners unscaled: a plain stretch to 40px
        // width would paint a 5px border
        AssertClose(SKColors.Red, bitmap.GetPixel(31, 36));   // top-left corner piece
        AssertClose(SKColors.Red, bitmap.GetPixel(68, 64));   // bottom-right corner piece
        AssertClose(SKColors.Green, bitmap.GetPixel(50, 50)); // stretched center
    }

    /// <summary>
    /// Checks that icon-text-fit and icon-text-fit-padding are carried onto the
    /// icon line symbol by the IconBuilder.
    /// </summary>
    [Fact]
    public void IconBuilderAppliesTextFitToLineSymbol()
    {
        var style = JsonSerializer.Deserialize<LayerStyle>("""
            {
                "type": "symbol",
                "layout": {
                    "symbol-placement": "line",
                    "icon-image": "layer-5-label-frame",
                    "icon-text-fit": "both",
                    "icon-text-fit-padding": [4, 4, 4, 4]
                }
            }
            """, StyleJson.Options)!;

        var builder = new IconBuilder(style, _ => CreateStretchableSprite(), _context);
        var feature = new Feature(new LineString(new[] { new Coordinate(0, 0), new Coordinate(300, 0) }),
            new AttributesTable());

        var symbol = builder.Build(new Tile(0, 0, 0),
            new LineString(new[] { new Coordinate(0, 0), new Coordinate(300, 0) }), feature);

        Assert.NotNull(symbol);
        Assert.Equal(IconTextFit.Both, symbol!.TextFit);
        Assert.Equal(new float[] { 4, 4, 4, 4 }, symbol.TextFitPadding);
    }

    /// <summary>
    /// Creates an icon symbol with a stretchable 16x16 sprite (2px red corners,
    /// green stretchable interior), fitted to a 40x30 text box.
    /// </summary>
    private static IconPointSymbol CreateFittedSymbol(float width, float height)
    {
        return new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), CreateStretchableSprite())
        {
            Anchor = new Point(0.5, 0.5),
            TextFit = IconTextFit.Both,
            TextFitSize = new Point(width, height),
        };
    }

    /// <summary>
    /// Creates a 16x16 sprite with 2px unscaled borders: red border, green
    /// interior, with stretchable ranges over the interior ([2, 14] in both axes).
    /// </summary>
    private static Sprite CreateStretchableSprite()
    {
        using var atlas = new SKBitmap(16, 16);
        using var canvas = new SKCanvas(atlas);

        canvas.Clear(SKColors.Red);

        using var paint = new SKPaint { Color = SKColors.Green };
        canvas.DrawRect(2, 2, 12, 12, paint);

        using var image = SKImage.FromBitmap(atlas);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return new Sprite(new Bitmap(data.ToArray()), 0, 0, 16, 16, 1f)
        {
            StretchX = [[2f, 14f]],
            StretchY = [[2f, 14f]],
            Content = [2f, 2f, 14f, 14f],
        };
    }

    private static (int MinX, int MinY, int MaxX, int MaxY) MeasureContent(SKBitmap bitmap)
    {
        var minX = int.MaxValue;
        var minY = int.MaxValue;
        var maxX = int.MinValue;
        var maxY = int.MinValue;

        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha <= 190)
                {
                    continue;
                }

                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        return (minX, minY, maxX, maxY);
    }
}
