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
/// example. Pixel measurements verify the fitted geometry; visual tests draw
/// symbols with the fitted properties and compare the rendered bitmaps with the
/// saved originals.
/// </summary>
public class StretchableIconTests
{
    private readonly string OriginalsFolder = Path.Combine(Utilities.TestFiles, "Originals");
    private readonly string ResultsFolder = Utilities.ResultsFolder;
    private readonly SKFont _font = new SKFont(SKTypeface.FromFamilyName("Roboto", SKFontStyle.Bold));
    private readonly EvaluationContext _context = new(0, 1, 0);

    /// <summary>
    /// Checks that an icon fitted to text (icon-text-fit both) draws with its
    /// content area at the fitted size and occupies a collision envelope covering
    /// the content area plus the sprite parts outside it.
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

        // The collision envelope must cover the fitted 40x30 content area plus
        // the 2px sprite border outside it on every side (sprite JSON content)
        Assert.Equal(44, symbol.Envelope!.MaxX - symbol.Envelope.MinX);
        Assert.Equal(34, symbol.Envelope!.MaxY - symbol.Envelope.MinY);

        IconPointSymbolRenderer.DrawIcon(canvas, _context, symbol, 50, 50);

        var (minX, minY, maxX, maxY) = MeasureContent(bitmap);

        Assert.InRange(maxX - minX + 1, 43, 45);
        Assert.InRange(maxY - minY + 1, 33, 35);
    }

    /// <summary>
    /// Checks that the fitted icon is 9-sliced with its content area mapped onto
    /// the text box: the 2px corners keep their size beyond the fitted box,
    /// while a plain stretch would scale them up (a plain stretch to 40px width
    /// would paint a 5px border).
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

        // The content box of the icon is drawn centered at (50, 50), so it spans
        // (30..70, 35..65) and the 2px sprite border hangs 2px beyond it
        AssertClose(SKColors.Red, bitmap.GetPixel(29, 34));   // top-left border piece
        AssertClose(SKColors.Red, bitmap.GetPixel(71, 66));   // bottom-right border piece
        AssertClose(SKColors.Green, bitmap.GetPixel(50, 50)); // stretched content
        AssertClose(SKColors.Green, bitmap.GetPixel(40, 44)); // inside, past the unscaled border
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

        // The content box draws at the fitted size, the 2px sprite border hangs
        // 2px beyond it on every side (sprite JSON content)
        Assert.InRange(maxX - minX + 1, 43, 45);
        Assert.InRange(maxY - minY + 1, 33, 35);

        // The 9-slice keeps the 2px border unscaled: a plain stretch to 40px
        // width would paint a 5px border
        AssertClose(SKColors.Red, bitmap.GetPixel(29, 34));   // top-left border piece
        AssertClose(SKColors.Red, bitmap.GetPixel(71, 66));   // bottom-right border piece
        AssertClose(SKColors.Green, bitmap.GetPixel(50, 50)); // stretched content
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
    /// Draws the point icon with the given text fit and fitted size and compares
    /// the result with the original image.
    /// </summary>
    /// <param name="fit">The <see cref="IconTextFit" /> mode of the icon.</param>
    /// <param name="width">The fitted width in pixels (unused for height and none fits).</param>
    /// <param name="height">The fitted height in pixels (unused for width and none fits).</param>
    [Theory]
    [InlineData(IconTextFit.None, 0, 0)]
    [InlineData(IconTextFit.Both, 60, 40)]
    [InlineData(IconTextFit.Width, 60, 16)]
    [InlineData(IconTextFit.Height, 16, 40)]
    public void TextFitTest(IconTextFit fit, float width, float height)
    {
        var symbol = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), CreateStretchableSprite())
        {
            Anchor = new Point(0.5, 0.5),
            TextFit = fit,
            TextFitSize = fit == IconTextFit.None ? null : new Point(width, height),
        };

        Assert.True(DrawAndCompare(symbol, fit switch
        {
            IconTextFit.None => "Icon-TextFit-None.png",
            IconTextFit.Both => $"Icon-TextFit-Both-{width}x{height}.png",
            IconTextFit.Width => $"Icon-TextFit-Width-{width}.png",
            _ => $"Icon-TextFit-Height-{height}.png"
        }));
    }

    /// <summary>
    /// Draws the point icon fitted to text with an icon-size of 2 and compares
    /// the result with the original image: per MapLibre, icon-size does not
    /// apply to the fitted dimensions, so the icon draws at its fitted size.
    /// </summary>
    [Fact]
    public void TextFitWithScaleTest()
    {
        var symbol = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), CreateStretchableSprite())
        {
            Anchor = new Point(0.5, 0.5),
            TextFit = IconTextFit.Both,
            TextFitSize = new Point(60, 40),
            Scale = 2f,
        };

        Assert.True(DrawAndCompare(symbol, "Icon-TextFit-Both-60x40-2scale.png"));
    }

    /// <summary>
    /// Draws the line icon fitted to text at the given rotation along the line
    /// and compares the result with the original image.
    /// </summary>
    /// <param name="rotation">The rotation of the icon along the line in degrees.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(45f)]
    [InlineData(90f)]
    public void TextFitLineTest(float rotation)
    {
        var symbol = new IconLineSymbol(new Tile(0, 0, 0), 0,
            new LineString(new[] { new Coordinate(0, 0), new Coordinate(300, 0) }), CreateStretchableSprite())
        {
            Anchor = new Point(0.5, 0.5),
            TextFit = IconTextFit.Both,
            TextFitSize = new Point(60, 40),
        };

        Assert.True(DrawAndCompareLineIcon(symbol, rotation,
            $"Icon-TextFitLine-Both-60x40-{rotation}.png"));
    }

    /// <summary>
    /// Draws a complete point symbol (icon fitted to text and its label) with
    /// the placement of the renderer and compares the result with the original
    /// image, like a style layer with icon-text-fit and icon-text-fit-padding.
    /// </summary>
    [Fact]
    public void TextFitPlacementTest()
    {
        var icon = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), CreateStretchableSprite())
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

        Assert.True(DrawAndComparePlacement(symbol, "Icon-TextFit-Placement-Munich.png"));
    }

    /// <summary>
    /// Draws a complete point symbol whose sprite pushes the fitted box back out
    /// to the aspect ratio of its content area (textFitWidth/textFitHeight of the
    /// sprite JSON, like the applyTextFit of MapLibre) and compares the result
    /// with the original image.
    /// </summary>
    [Fact]
    public void TextFitContentPlacementTest()
    {
        var icon = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), CreateProportionalSprite())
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

        Assert.True(DrawAndComparePlacement(symbol, "Icon-TextFit-Content-Proportional-Munich.png"));
    }

    /// <summary>
    /// Draws a complete line symbol (icon fitted to the line label) with the
    /// placement of the renderer and compares the result with the original
    /// image, like a road shield style layer with icon-text-fit.
    /// </summary>
    [Fact]
    public void TextFitLinePlacementTest()
    {
        // The line is centered on the canvas, so the label placed at the path
        // center (spacing 0) sits at the center of the bitmap
        var line = new LineString(new[] { new Coordinate(-100, 0), new Coordinate(100, 0) });
        var icon = new IconLineSymbol(new Tile(0, 0, 0), 0, line, CreateStretchableSprite())
        {
            TextFit = IconTextFit.Both,
            TextFitPadding = [4f, 4f, 4f, 4f],
        };
        var text = new TextLineSymbol(new Tile(0, 0, 0), 0, line, "Munich")
        {
            Anchor = new Point(0.5, 0.5),
            Padding = 0,
            FontNames = new[] { "Roboto" },
            FontSize = ctx => 12,
            Color = ctx => Colors.Black,
            HaloColor = ctx => Colors.Empty,
            HaloBlur = ctx => 0,
            HaloWidth = ctx => 0,
        };
        var symbol = new LineSymbol(new Tile(0, 0, 0), 0, line, icon, text)
        {
            // One label centered on the line instead of the distributed anchors
            Spacing = 0
        };

        Assert.True(DrawAndComparePlacement(symbol, "Icon-TextFitLine-Placement-Munich.png"));
    }

    /// <summary>
    /// Prepares a 201x201 canvas centered at (100, 100) with the compass lines
    /// of the icon visual tests, draws the point icon at the center and compares
    /// the result with the original image.
    /// </summary>
    private bool DrawAndCompare(IconPointSymbol symbol, string filename)
    {
        var bitmap = Utilities.CreateBitmap(201, 201);
        var canvas = new SKCanvas(bitmap);

        canvas.Clear(SKColors.LightGray);
        canvas.Translate(100, 100);
        DrawCompass(canvas);

        IconPointSymbolRenderer.CheckForSpace(canvas, _context, symbol, new Quadtree<ISymbol>(), 0, 0, false);
        IconPointSymbolRenderer.DrawIcon(canvas, _context, symbol, 0, 0);

        Utilities.SaveAndDestroyBitmap(bitmap, Path.Combine(ResultsFolder, filename));

        return Utilities.CompareBitmaps(Path.Combine(ResultsFolder, filename),
            Path.Combine(OriginalsFolder, filename));
    }

    /// <summary>
    /// Prepares a 201x201 canvas centered at (100, 100) with the compass lines
    /// of the icon visual tests, draws the line icon rotated along its line at
    /// the center and compares the result with the original image.
    /// </summary>
    private bool DrawAndCompareLineIcon(IconLineSymbol symbol, float rotation, string filename)
    {
        var bitmap = Utilities.CreateBitmap(201, 201);
        var canvas = new SKCanvas(bitmap);

        canvas.Clear(SKColors.LightGray);
        canvas.Translate(100, 100);
        DrawCompass(canvas);

        IconLineSymbolRenderer.CheckForSingleSpace(canvas, _context,
            CreateLinePath(), 100f, symbol, new Quadtree<ISymbol>(), 0, 0, false);
        IconLineSymbolRenderer.DrawIcon(canvas, _context, symbol, 0, 0, rotation);

        Utilities.SaveAndDestroyBitmap(bitmap, Path.Combine(ResultsFolder, filename));

        return Utilities.CompareBitmaps(Path.Combine(ResultsFolder, filename),
            Path.Combine(OriginalsFolder, filename));
    }

    /// <summary>
    /// Prepares a 201x201 canvas centered at (100, 100) with the compass lines
    /// of the icon visual tests, places and draws the complete symbol with the
    /// placement of the renderer and compares the result with the original
    /// image.
    /// </summary>
    private bool DrawAndComparePlacement(ISymbol symbol, string filename)
    {
        var bitmap = Utilities.CreateBitmap(201, 201);
        var canvas = new SKCanvas(bitmap);

        canvas.Clear(SKColors.LightGray);
        canvas.Translate(100, 100);
        DrawCompass(canvas);

        var tree = new Quadtree<ISymbol>();

        if (symbol is PointSymbol)
        {
            PointSymbolRenderer.Draw(canvas, _context, symbol, ref tree, (x, y) => (x, y), 0);
        }
        else
        {
            LineSymbolRenderer.Draw(canvas, _context, symbol, ref tree, (x, y) => (x, y), 0);
        }

        Utilities.SaveAndDestroyBitmap(bitmap, Path.Combine(ResultsFolder, filename));

        return Utilities.CompareBitmaps(Path.Combine(ResultsFolder, filename),
            Path.Combine(OriginalsFolder, filename));
    }

    /// <summary>
    /// Draws the compass cross and cardinal direction letters of the icon
    /// visual tests (same style as <see cref="IconPointSymbolTests" />).
    /// </summary>
    private void DrawCompass(SKCanvas canvas)
    {
        using var linePaint = new SKPaint { Color = SKColors.DarkMagenta };
        using var textPaint = new SKPaint { Color = SKColors.DarkMagenta };

        canvas.DrawLine(new SKPoint(0, -101), new SKPoint(0, 101), linePaint);
        canvas.DrawText("N", new SKPoint(5, -89), SKTextAlign.Left, _font, textPaint);
        canvas.DrawText("S", new SKPoint(-5, 98), SKTextAlign.Right, _font, textPaint);

        linePaint.Color = SKColors.Magenta;

        canvas.DrawLine(new SKPoint(-101, 0), new SKPoint(101, 0), linePaint);
        canvas.DrawText("W", new SKPoint(-98, -5), SKTextAlign.Left, _font, textPaint);
        canvas.DrawText("E", new SKPoint(97, 15), SKTextAlign.Right, _font, textPaint);
    }

    /// <summary>
    /// Creates the horizontal line path of the line icon visual tests through
    /// the canvas center (world coordinates of the identity converter).
    /// </summary>
    private static SKPath CreateLinePath()
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(-150, 0);
        builder.LineTo(150, 0);

        return builder.Detach();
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
    /// interior, with stretchable ranges over the interior ([2, 14] in both axes)
    /// and the interior as content area.
    /// </summary>
    private static Sprite CreateStretchableSprite()
    {
        return CreateSprite(16, 16, 2f, [[2f, 14f]], [[2f, 14f]], [2f, 2f, 14f, 14f]);
    }

    /// <summary>
    /// Creates a 24x18 sprite with a 16x10 content area (aspect ratio 1.6) and
    /// the sprite text-fit behavior that pushes the fitted box back out to that
    /// aspect ratio (textFitWidth proportional, textFitHeight stretchOnly).
    /// </summary>
    private static Sprite CreateProportionalSprite()
    {
        var sprite = CreateSprite(24, 18, 4f, [[4f, 20f]], [[4f, 14f]], [4f, 4f, 20f, 14f]);

        sprite.TextFitWidth = SpriteTextFit.Proportional;
        sprite.TextFitHeight = SpriteTextFit.StretchOnly;

        return sprite;
    }

    /// <summary>
    /// Creates a sprite of the given size with an unscaled colored border of the
    /// given width (red), a green interior, the given stretchable ranges and the
    /// given content area.
    /// </summary>
    private static Sprite CreateSprite(int width, int height, float border,
        IList<IList<float>> stretchX, IList<IList<float>> stretchY, IList<float> content)
    {
        using var atlas = new SKBitmap(width, height);
        using var canvas = new SKCanvas(atlas);

        canvas.Clear(SKColors.Red);

        using var paint = new SKPaint { Color = SKColors.Green };
        canvas.DrawRect(border, border, width - 2 * border, height - 2 * border, paint);

        using var image = SKImage.FromBitmap(atlas);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return new Sprite(new Bitmap(data.ToArray()), 0, 0, width, height, 1f)
        {
            StretchX = stretchX,
            StretchY = stretchY,
            Content = content,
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
