using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Skia.Extensions;

namespace VecTiles.Renderers.Skia.Primitives;

/// <summary>
/// Paints that draw SDF sprites (sprite JSON "sdf" entry) like the symbol
/// SDF shader of MapLibre GL JS: the distance to the icon edge is stored in
/// the alpha channel of the sprite image — 0.75 at the edge, the field spans
/// 8 sprite px, positive inside — so a color table filter remaps the alpha to
/// the coverage of the edge and colors it with the icon color (fill) or the
/// halo color. Drawing the halo beneath the fill reproduces the "fill over
/// halo" composition of the shader.
/// </summary>
public static class SdfIconPaint
{
    // Range of the distance field in sprite px (SDF_PX of the MapLibre shader)
    private const float SdfPx = 8.0f;

    // Distance field value of the icon edge ((256 - 64) / 256 of the shader,
    // i.e. the field reaches its maximum 2 px inside the edge)
    private const float Edge = 0.75f;

    // Half width of the smoothed fill edge at 1:1 device scale (EDGE_GAMMA)
    private const float EdgeGamma = 0.105f;

    /// <summary>
    /// Moves the distance field of an SDF sprite cutout into its alpha
    /// channel: SDF sprites are grayscale images (the distance in the color
    /// channels, opaque alpha), which the MapLibre GL renderer uploads as a
    /// luminance texture so that its alpha sample reads the gray value.
    /// SkiaSharp samples the real alpha channel, so the gray value is copied
    /// there before the cutout is drawn.
    /// </summary>
    /// <param name="cutout">The sprite cutout bitmap to convert in place.</param>
    public static void MoveDistanceFieldToAlpha(SKBitmap cutout)
    {
        var pixels = cutout.Pixels;

        for (var i = 0; i < pixels.Length; i++)
        {
            // Unpremultiplied gray value of the distance field
            var distance = pixels[i].Red;
            pixels[i] = new SKColor(255, 255, 255, distance);
        }

        cutout.Pixels = pixels;
    }

    /// <summary>
    /// Configures the paint of an SDF icon to draw its fill with the icon
    /// color, and returns the halo paint to draw beneath the fill, or null
    /// when the icon has no halo. Non-SDF icons are left unchanged and null
    /// is returned, so the caller can keep its regular paint.
    /// </summary>
    /// <param name="context">The draw context; its scale is the device scale
    /// factor the canvas is rendered at.</param>
    /// <param name="icon">The sprite of the icon.</param>
    /// <param name="scale">The icon-size scale of the symbol.</param>
    /// <param name="paint">The paint the fill is drawn with.</param>
    /// <param name="opacity">The overall opacity of the icon.</param>
    /// <param name="color">The icon-color the fill is drawn with.</param>
    /// <param name="haloColor">The icon-halo-color of the halo.</param>
    /// <param name="haloWidth">The icon-halo-width of the halo in style px.</param>
    /// <param name="haloBlur">The icon-halo-blur of the halo in style px.</param>
    /// <returns>The halo paint to draw before the fill, or null.</returns>
    public static SKPaint? Configure(EvaluationContext context, ISprite icon, float scale, SKPaint paint,
        float opacity, Color? color, Color? haloColor, float? haloWidth, float? haloBlur)
    {
        if (!icon.Sdf)
        {
            return null;
        }

        // A sprite px draws at (scale / pixel ratio) style px, i.e. at
        // (context scale * scale / pixel ratio) device px; the edge
        // smoothing of the shader is constant in device px
        var spritePxToDevicePx = context.Scale * scale / icon.PixelRatio;
        var gamma = EdgeGamma / spritePxToDevicePx;

        paint.Color = SKColors.White;
        paint.ColorFilter = CreateFilter((color ?? Colors.Black).ToSKColor(), opacity, Edge, gamma);

        var width = haloWidth ?? 0f;

        if (width <= 0 || haloColor is not { } halo || halo.A == 0)
        {
            return null;
        }

        // The halo edge moves haloWidth style px out of the fill edge, its
        // smoothing widens with the halo blur (MapLibre gamma_halo)
        var stylePxToSpritePx = scale / icon.PixelRatio;
        var haloGamma = (haloBlur ?? 0f) * 1.19f / SdfPx / spritePxToDevicePx + gamma;

        return CreatePaint(halo.ToSKColor(), opacity,
            (SdfPx - 2f - width / stylePxToSpritePx) / SdfPx, haloGamma);
    }

    /// <summary>
    /// Creates the paint of an SDF icon part (fill or halo).
    /// </summary>
    private static SKPaint CreatePaint(SKColor color, float opacity, float edge, float gamma)
    {
        return new SKPaint
        {
            IsAntialias = true,
            ColorFilter = CreateFilter(color, opacity, edge, gamma),
        };
    }

    /// <summary>
    /// Creates the color table filter of an SDF icon part (fill or halo) that
    /// maps the alpha of the sprite image (the distance field) to the color
    /// and the coverage of the part, like the smoothstep of the shader.
    /// </summary>
    private static SKColorFilter CreateFilter(SKColor color, float opacity, float edge, float gamma)
    {
        var weight = color.Alpha / 255f * opacity;

        var alphaTable = new byte[256];

        for (var i = 0; i < 256; i++)
        {
            var t = Math.Clamp(((i / 255f) - (edge - gamma)) / (2f * gamma), 0f, 1f);

            // The smoothstep of the shader shapes the antialiasing of the edge
            alphaTable[i] = (byte)MathF.Round(weight * t * t * (3f - 2f * t) * 255f);
        }

        // The RGB tables set the part to its constant color; the SDF sprite
        // itself only carries the distance in its alpha channel
        var redTable = FilledTable(color.Red);
        var greenTable = FilledTable(color.Green);
        var blueTable = FilledTable(color.Blue);

        return SKColorFilter.CreateTable(alphaTable, redTable, greenTable, blueTable);
    }

    /// <summary>
    /// Creates a color table that maps every input value to the given value.
    /// </summary>
    private static byte[] FilledTable(byte value)
    {
        var table = new byte[256];
        Array.Fill(table, value);

        return table;
    }
}
