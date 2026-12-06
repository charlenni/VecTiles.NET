using SkiaSharp;

namespace VecTiles.Renderers.Skia.Primitives;

/// <summary>
/// Builds the 1D dash coverage texture used by the line shaders of both
/// vertex pipelines (SKVertices and SKMesh): the pattern is rasterized in
/// pattern units with a 1 texel antialiased transition at every dash
/// boundary; the shader samples it at the arc length.
/// </summary>
public static class DashPatternTexture
{
    /// <summary>
    /// Creates the dash coverage image for the given pattern.
    /// </summary>
    /// <param name="pattern">Dash and gap lengths in tile-space px.</param>
    /// <param name="texelsPerUnit">Texels per pattern unit; controls edge quality.</param>
    /// <returns>The image and its width in texels, or (null, 1) for an empty pattern.</returns>
    public static (SKImage?, float) Create(float[] pattern, int texelsPerUnit = 4)
    {
        float dashLength = 0f;
        foreach (var v in pattern)
            dashLength += MathF.Max(v, 0f);
        if (pattern.Length < 2 || dashLength <= 0f)
            return (null, 1);

        // Scale the texel density up for tiny patterns: a scaled draw (e.g.
        // an overzoom ancestor tile) receives dash lengths far below one
        // tile px, and a 1-2 texel texture degenerates to a constant
        // coverage (the pattern would vanish). About 64 texels per repeat
        // keep the pattern; large patterns keep the default density.
        texelsPerUnit = Math.Max(texelsPerUnit, (int)MathF.Ceiling(64f / dashLength));

        int width = Math.Max(1, (int)MathF.Ceiling(dashLength * texelsPerUnit));
        var info = new SKImageInfo(width, 1, SKColorType.Rgba8888);
        using var bmp = new SKBitmap(info);

        for (int x = 0; x < width; x++)
        {
            // We set the coverage directly in texel space!
            // pos is between 0 and width (texel units)
            float pos = x + 0.5f;
            float t = pos;
            bool on = true;
            float currentCoverage = 0f;

            foreach (var len in pattern)
            {
                // Convert interval lenght into texel
                float l = MathF.Max(len, 0f) * texelsPerUnit;
                if (t < l)
                {
                    // Smooth edge of exact 1 texel width (0.5 texel radius)
                    float distToEdge = MathF.Min(t, l - t);
                    float edgeFactor = Math.Clamp(distToEdge + 0.5f, 0f, 1f);
                    currentCoverage = on ? edgeFactor : (1f - edgeFactor);
                    break;
                }
                t -= l;
                on = !on;
            }

            byte c = (byte)(currentCoverage * 255f);
            bmp.SetPixel(x, 0, new SKColor(c, c, c, 255));
        }

        // Important: We have to tell the shader the real pixel width!
        return (SKImage.FromBitmap(bmp), width);
    }
}
