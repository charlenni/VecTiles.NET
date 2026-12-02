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
/// Tests for SDF icons (sprite JSON "sdf"): the distance to the icon edge is
/// stored in the alpha channel of the sprite image, so the icon draws with the
/// icon-color of the style and carries a halo of icon-halo-color within the
/// icon-halo-width, like the symbol SDF shader of MapLibre GL JS. Pixel
/// measurements on a generated distance field verify fill, halo and the fill
/// over halo compositing.
/// </summary>
public class SdfIconTests
{
    private readonly EvaluationContext _context = new(0, 1, 0);

    /// <summary>
    /// Checks that the icon builder carries the icon paint properties onto the
    /// symbol, evaluated per feature for data-driven expressions.
    /// </summary>
    [Fact]
    public void IconBuilderAppliesIconColorsFromStyle()
    {
        var style = JsonSerializer.Deserialize<LayerStyle>("""
            {
                "type": "symbol",
                "layout": { "icon-image": "distance-field" },
                "paint": {
                    "icon-color": "#ff0000",
                    "icon-halo-color": "#00ff00",
                    "icon-halo-width": 2,
                    "icon-halo-blur": 0.5
                }
            }
            """, StyleJson.Options)!;

        var builder = new IconBuilder(style, _ => CreateSdfDiscSprite(31, 10), _context);
        var feature = new Feature(new Point(0, 0), new AttributesTable());

        var symbol = builder.Build(new Tile(0, 0, 0), new Point(0, 0), feature);

        Assert.NotNull(symbol);
        Assert.True(symbol!.Icon.Sdf);
        Assert.Equal(Colors.Red, symbol.IconColor!(_context));
        Assert.Equal(Colors.Green, symbol.IconHaloColor!(_context));
        Assert.Equal(2, symbol.IconHaloWidth!(_context));
        Assert.Equal(0.5f, symbol.IconHaloBlur!(_context));
    }

    /// <summary>
    /// Checks that a data-driven icon-color is evaluated with the feature of
    /// the symbol (the renderer context carries no feature).
    /// </summary>
    [Fact]
    public void IconBuilderEvaluatesDataDrivenIconColorPerFeature()
    {
        var style = JsonSerializer.Deserialize<LayerStyle>("""
            {
                "type": "symbol",
                "layout": { "icon-image": "distance-field" },
                "paint": { "icon-color": ["get", "color"] }
            }
            """, StyleJson.Options)!;

        var builder = new IconBuilder(style, _ => CreateSdfDiscSprite(31, 10), _context);
        var feature = new Feature(new Point(0, 0),
            new AttributesTable(new Dictionary<string, object> { ["color"] = "#123456" }));

        var symbol = builder.Build(new Tile(0, 0, 0), new Point(0, 0), feature);

        Assert.NotNull(symbol);
        Assert.Equal(new Color(0x12, 0x34, 0x56, 0xff), symbol!.IconColor!(_context));
    }

    /// <summary>
    /// Checks that an SDF point icon draws its fill in the icon-color and a
    /// halo ring of the halo color around the edge; a pixel on the icon edge
    /// shows the fill blended over the halo beneath it.
    /// </summary>
    [Fact]
    public void SdfPointIconDrawsWithIconColorAndHalo()
    {
        // Disc sprite with radius 10 (SDF edge) in a 31x31 image; the anchor
        // (0, 0) draws the sprite 1:1 at the screen position, so sprite pixel
        // (x, y) center lands on screen pixel (25 + x, 25 + y)
        var symbol = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), CreateSdfDiscSprite(31, 10))
        {
            Anchor = new Point(0, 0),
            Padding = 0,
            IconColor = _ => Colors.Red,
            IconHaloColor = _ => Colors.White,
            IconHaloWidth = _ => 2,
        };

        using var bitmap = Utilities.CreateBitmap(61, 61);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var tree = new Quadtree<ISymbol>();
        Assert.Equal(SymbolPlacementStatus.Success,
            IconPointSymbolRenderer.CheckForSpace(canvas, _context, symbol, tree, 25, 25, false));

        IconPointSymbolRenderer.DrawIcon(canvas, _context, symbol, 25, 25);

        // Center of the disc: pure fill color
        AssertClose(new SKColor(255, 0, 0, 255), bitmap.GetPixel(40, 40));

        // 1 px outside the disc edge (radius 10) and 1 px inside the halo
        // edge (halo width 2): pure halo color
        AssertClose(SKColors.White, bitmap.GetPixel(51, 40));

        // On the disc edge: the fill edge coverage is 0.5, so the fill blends
        // over the halo drawn beneath it
        AssertClose(new SKColor(255, 127, 127, 255), bitmap.GetPixel(50, 40));

        // 3 px outside the disc edge: beyond the halo
        Assert.Equal(0, bitmap.GetPixel(53, 40).Alpha);
    }

    /// <summary>
    /// Checks that an SDF icon placed along a line draws fill and halo like a
    /// point icon.
    /// </summary>
    [Fact]
    public void SdfLineIconDrawsWithIconColorAndHalo()
    {
        var symbol = new IconLineSymbol(new Tile(0, 0, 0), 0,
            new LineString(new[] { new Coordinate(0, 0), new Coordinate(300, 0) }), CreateSdfDiscSprite(31, 10))
        {
            Anchor = new Point(0, 0),
            IconColor = _ => Colors.Blue,
            IconHaloColor = _ => Colors.White,
            IconHaloWidth = _ => 2,
        };

        using var bitmap = Utilities.CreateBitmap(101, 61);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        // Drawn 1:1 at the given position with 0 rotation, so sprite pixel
        // (x, y) center lands on screen pixel (50 + x, 30 + y)
        IconLineSymbolRenderer.DrawIcon(canvas, _context, symbol, 50, 30, 0);

        AssertClose(new SKColor(0, 0, 255, 255), bitmap.GetPixel(65, 45));
        AssertClose(SKColors.White, bitmap.GetPixel(76, 45));
        AssertClose(new SKColor(127, 127, 255, 255), bitmap.GetPixel(75, 45));
        Assert.Equal(0, bitmap.GetPixel(78, 45).Alpha);
    }

    /// <summary>
    /// Checks that a non-SDF icon is not tinted by the icon-color: it keeps
    /// the sprite pixels (only the regular brightness/opacity filter runs).
    /// </summary>
    [Fact]
    public void NonSdfIconIgnoresIconColor()
    {
        var symbol = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), CreateSolidSprite())
        {
            Anchor = new Point(0, 0),
            Padding = 0,
            IconColor = _ => Colors.Red,
            IconHaloColor = _ => Colors.White,
            IconHaloWidth = _ => 2,
        };

        using var bitmap = Utilities.CreateBitmap(41, 41);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var tree = new Quadtree<ISymbol>();
        IconPointSymbolRenderer.CheckForSpace(canvas, _context, symbol, tree, 20, 20, false);
        IconPointSymbolRenderer.DrawIcon(canvas, _context, symbol, 20, 20);

        // The sprite is a green square; the icon-color must not recolor it
        // (sprite pixel (8, 8) lands on screen pixel (28, 28))
        AssertClose(SKColors.Green, bitmap.GetPixel(28, 28));
    }

    /// <summary>
    /// Checks that an SDF sprite of the MapLibre ecosystem (grayscale image,
    /// the distance in the color channels, opaque alpha — like the generated
    /// sdf-example.png) draws its fill in the icon-color, carries a halo of
    /// the halo color and stays transparent outside the distance field.
    /// </summary>
    [Fact]
    public void SdfExampleIconDrawsWithIconColorAndHalo()
    {
        var binary = File.ReadAllBytes(Path.Combine(Utilities.RepoFiles, "Tests", "sdf-example.png"));
        using var source = SKBitmap.Decode(binary);
        var sprite = new Sprite(new Bitmap(binary), 0, 0, source.Width, source.Height, 1f) { Sdf = true };

        // An interior point of the icon (a 7x7 area of saturated distance
        // field) and the row it lies on for scanning the edge outward
        var (cx, cy) = FindSaturatedArea(source);

        var symbol = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), sprite)
        {
            Anchor = new Point(0, 0),
            Padding = 0,
            IconColor = _ => Colors.Red,
            IconHaloColor = _ => Colors.White,
            IconHaloWidth = _ => 2,
        };

        using var bitmap = Utilities.CreateBitmap(source.Width + 200, source.Height + 200);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var tree = new Quadtree<ISymbol>();
        Assert.Equal(SymbolPlacementStatus.Success,
            IconPointSymbolRenderer.CheckForSpace(canvas, _context, symbol, tree, 100, 100, false));

        // Drawn 1:1 with anchor (0, 0), so sprite pixel (x, y) center lands
        // on screen pixel (100 + x, 100 + y)
        IconPointSymbolRenderer.DrawIcon(canvas, _context, symbol, 100, 100);

        AssertClose(new SKColor(255, 0, 0, 255), bitmap.GetPixel(100 + cx, 100 + cy));

        // Scanning outward on the row: the first pixels past the fill edge
        // (distance field 191) lie in the halo, the first fully transparent
        // distance value ends the halo
        var sawHalo = false;

        for (var x = cx + 1; x < source.Width; x++)
        {
            var distance = source.GetPixel(x, cy).Red;

            if (!sawHalo && distance is >= 140 and <= 168)
            {
                AssertClose(SKColors.White, bitmap.GetPixel(100 + x, 100 + cy));
                sawHalo = true;
            }

            if (distance == 0)
            {
                Assert.Equal(0, bitmap.GetPixel(100 + x, 100 + cy).Alpha);
                break;
            }
        }

        Assert.True(sawHalo, "No halo pixel found on the scan row");
    }

    /// <summary>
    /// Finds a point of the given SDF image whose 7x7 neighborhood is
    /// saturated (distance field value 255).
    /// </summary>
    private static (int X, int Y) FindSaturatedArea(SKBitmap source)
    {
        for (var y = 3; y < source.Height - 3; y++)
        {
            for (var x = 3; x < source.Width - 3; x++)
            {
                var saturated = true;

                for (var dy = -3; dy <= 3 && saturated; dy++)
                {
                    for (var dx = -3; dx <= 3; dx++)
                    {
                        if (source.GetPixel(x + dx, y + dy).Red < 255)
                        {
                            saturated = false;
                            break;
                        }
                    }
                }

                if (saturated)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("No saturated distance field area found");
    }

    /// <summary>
    /// Renders the example SDF icon and the generated disc icon with red fill
    /// and a white halo into the Results folder for visual inspection.
    /// </summary>
    [Fact]
    public void RenderSdfIconsForVisualInspection()
    {
        var binary = File.ReadAllBytes(Path.Combine(Utilities.RepoFiles, "Tests", "sdf-example.png"));
        using var source = SKBitmap.Decode(binary);
        var results = Path.Combine(Utilities.TestFiles, "Results");

        var example = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0),
            new Sprite(new Bitmap(binary), 0, 0, source.Width, source.Height, 1f) { Sdf = true })
        {
            Anchor = new Point(0.5, 0.5),
            Padding = 0,
            IconColor = _ => Colors.Red,
            IconHaloColor = _ => Colors.White,
            IconHaloWidth = _ => 2,
        };

        using var exampleBitmap = Utilities.CreateBitmap(source.Width + 100, source.Height + 100);
        using (var canvas = new SKCanvas(exampleBitmap))
        {
            canvas.Clear(SKColors.Transparent);
            var tree = new Quadtree<ISymbol>();
            IconPointSymbolRenderer.CheckForSpace(canvas, _context, example, tree,
                exampleBitmap.Width / 2f, exampleBitmap.Height / 2f, false);
            IconPointSymbolRenderer.DrawIcon(canvas, _context, example,
                exampleBitmap.Width / 2f, exampleBitmap.Height / 2f);
        }

        Utilities.SaveBitmap(exampleBitmap, Path.Combine(results, "Sdf-Example-Icon.png"));

        var disc = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), CreateSdfDiscSprite(31, 10))
        {
            Anchor = new Point(0.5, 0.5),
            Padding = 0,
            Scale = 4,
            IconColor = _ => Colors.Blue,
            IconHaloColor = _ => new Color(255, 255, 0, 255),
            IconHaloWidth = _ => 2,
        };

        using var discBitmap = Utilities.CreateBitmap(201, 201);
        using (var canvas = new SKCanvas(discBitmap))
        {
            canvas.Clear(SKColors.Transparent);
            var tree = new Quadtree<ISymbol>();
            IconPointSymbolRenderer.CheckForSpace(canvas, _context, disc, tree, 100, 100, false);
            IconPointSymbolRenderer.DrawIcon(canvas, _context, disc, 100, 100);
        }

        Utilities.SaveBitmap(discBitmap, Path.Combine(results, "Sdf-Disc-Icon.png"));
    }

    /// <summary>
    /// Loads the generated SDF sprite atlas of the repository
    /// (Files/OpenMapTiles/SDF-Sprites) through the regular sprite loader and
    /// draws the solid circle icon with the icon-color and a halo; regions of
    /// the distance field (saturated interior, halo band, far outside)
    /// verify the roundtrip from atlas file to rendered icon.
    /// </summary>
    [Fact]
    public async Task SdfSpriteAtlasRoundtripRendersWithIconColor()
    {
        var baseUrl = new Uri(Path.Combine(Utilities.RepoFiles, "OpenMapTiles",
            "SDF-Sprites", "osm-liberty")).AbsoluteUri;
        var sprites = await StyleFileLoader.LoadSprites(baseUrl);

        var sprite = sprites["circle"];
        Assert.True(sprite.Sdf);

        // The renderer draws the @2x sprite at half size, so it samples the
        // distance field at half-pixel positions: every screen pixel reads
        // the average of a 2x2 sprite pixel block. Search the sprite
        // rectangle (by the block average of the gray values) for the three
        // regions: the saturated interior, the halo band and the far outside.
        // The atlas stores the distance in RGB and alpha, so the gray value
        // is recovered from red and alpha for premultiplied decodings.
        using var atlas = SKBitmap.Decode(sprite.Atlas.Binary);
        (int, int)? fill = null, halo = null, outside = null;
        var fillCenterDist = double.MaxValue;
        var haloCenterDist = 0.0;
        for (var ry = 2; ry < sprite.Height - 3; ry += 2)
        {
            for (var rx = 2; rx < sprite.Width - 3; rx += 2)
            {
                var x = sprite.X + rx;
                var y = sprite.Y + ry;
                var average = (GrayValue(atlas, x, y) + GrayValue(atlas, x + 1, y) +
                               GrayValue(atlas, x, y + 1) + GrayValue(atlas, x + 1, y + 1)) / 4f;

                // Take the band block farthest from the sprite center; the
                // value range is the flat full-coverage plateau of the halo,
                // away from the fades at both edges of the band
                if (average is >= 120 and <= 160)
                {
                    var dist = Radius(rx, ry, sprite);
                    if (dist > haloCenterDist)
                    {
                        haloCenterDist = dist;
                        halo = (x, y);
                    }
                }

                // Take the saturated interior block closest to the sprite
                // center, so the drawn pixel sits deep inside the fill
                if (average >= 250)
                {
                    var dist = Radius(rx, ry, sprite);
                    if (dist < fillCenterDist)
                    {
                        fillCenterDist = dist;
                        fill = (x, y);
                    }
                }
                else if (average <= 2 && outside == null)
                {
                    outside = (x, y);
                }
            }
        }

        Assert.True(fill.HasValue && halo.HasValue && outside.HasValue,
            $"No distance regions found in the sprite: fill {fill.HasValue}, halo {halo.HasValue}, outside {outside.HasValue}");

        // Anchor (0, 0) draws the sprite at the screen position scaled down by
        // the pixel ratio; a pixel of the @2x sprite lands half a step per
        // sprite pixel, so even sprite pixels land on whole screen pixels
        var symbol = new IconPointSymbol(new Tile(0, 0, 0), 0, new Point(0, 0), sprite)
        {
            Anchor = new Point(0, 0),
            Padding = 0,
            IconColor = _ => Colors.Red,
            IconHaloColor = _ => Colors.White,
            IconHaloWidth = _ => 2,
        };

        using var bitmap = Utilities.CreateBitmap(sprite.Width / 2 + 16, sprite.Height / 2 + 16);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            var tree = new Quadtree<ISymbol>();
            Assert.Equal(SymbolPlacementStatus.Success,
                IconPointSymbolRenderer.CheckForSpace(canvas, _context, symbol, tree, 8, 8, false));
            IconPointSymbolRenderer.DrawIcon(canvas, _context, symbol, 8, 8);
        }

        Utilities.SaveBitmap(bitmap, Path.Combine(Utilities.TestFiles, "Results", "Sdf-Atlas-Roundtrip.png"));

        var ratio = (int)sprite.PixelRatio;
        AssertClose(SKColors.Red,
            bitmap.GetPixel(8 + (fill!.Value.Item1 - sprite.X) / ratio, 8 + (fill.Value.Item2 - sprite.Y) / ratio));
        AssertClose(SKColors.White,
            bitmap.GetPixel(8 + (halo!.Value.Item1 - sprite.X) / ratio, 8 + (halo.Value.Item2 - sprite.Y) / ratio));
        Assert.Equal(0,
            bitmap.GetPixel(8 + (outside!.Value.Item1 - sprite.X) / ratio, 8 + (outside.Value.Item2 - sprite.Y) / ratio).Alpha);
    }

    /// <summary>
    /// Distance of a sprite-relative position from the sprite center.
    /// </summary>
    private static double Radius(int rx, int ry, ISprite sprite)
    {
        var dx = rx - sprite.Width / 2.0;
        var dy = ry - sprite.Height / 2.0;
        return dx * dx + dy * dy;
    }

    /// <summary>
    /// Reads the distance field gray value of the atlas pixel; the atlas
    /// stores the distance in RGB and alpha, and GetPixel returns the
    /// unpremultiplied color, so the red channel is the value itself.
    /// </summary>
    private static byte GrayValue(SKBitmap atlas, int x, int y)
    {
        return atlas.GetPixel(x, y).Red;
    }

    /// <summary>
    /// Asserts the color of a drawn pixel; the sprite resampling and the
    /// alpha decode may shift the channels by a least significant bit.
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
    /// Creates a sprite whose color channels are a signed distance field of a
    /// disc (MapLibre SDF convention: grayscale image with opaque alpha, the
    /// value 0.75 lies on the edge, the field spans 8 px and reaches its
    /// maximum 2 px inside the edge).
    /// </summary>
    private static Sprite CreateSdfDiscSprite(int size, float radius)
    {
        using var atlas = new SKBitmap(size, size);
        var center = (size - 1) / 2f;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x - center;
                var dy = y - center;
                var distance = radius - MathF.Sqrt(dx * dx + dy * dy);
                var value = (byte)MathF.Round(Math.Clamp((distance + 6f) / 8f, 0f, 1f) * 255f);

                atlas.SetPixel(x, y, new SKColor(value, value, value, 255));
            }
        }

        using var image = SKImage.FromBitmap(atlas);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return new Sprite(new Bitmap(data.ToArray()), 0, 0, size, size, 1f) { Sdf = true };
    }

    /// <summary>
    /// Creates a plain (non-SDF) 16x16 sprite, green with a red border.
    /// </summary>
    private static Sprite CreateSolidSprite()
    {
        using var atlas = new SKBitmap(16, 16);
        using var canvas = new SKCanvas(atlas);

        canvas.Clear(SKColors.Red);
        using var paint = new SKPaint { Color = SKColors.Green };
        canvas.DrawRect(2, 2, 12, 12, paint);

        using var image = SKImage.FromBitmap(atlas);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return new Sprite(new Bitmap(data.ToArray()), 0, 0, 16, 16, 1f);
    }
}
