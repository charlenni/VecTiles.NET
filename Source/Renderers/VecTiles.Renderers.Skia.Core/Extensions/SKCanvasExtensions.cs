using SkiaSharp;

namespace VecTiles.Renderers.Skia.Extensions;

/// <summary>
/// Extension methods for <see cref="SKCanvas" /> used by the symbol renderers.
/// </summary>
public static class SkiaTextPathExtensions
{
    /// <summary>
    /// Draws text along a path by drawing each character on its own, rotated to
    /// the tangent of the path at the character position (like MapLibre renders
    /// labels along lines). The vertical center of the characters is placed at
    /// the path, shifted by <paramref name="offsetFromPath"/>.
    /// </summary>
    /// <param name="canvas">Canvas to draw on.</param>
    /// <param name="text">Text to draw.</param>
    /// <param name="path">Path to draw the text on.</param>
    /// <param name="startOffset">Distance along the path where the text starts.</param>
    /// <param name="offsetFromPath">Distance between the path and the top of the characters.</param>
    /// <param name="font">Font used to measure and shape the characters.</param>
    /// <param name="paints">Paints used to draw the text, in drawing order
    /// (e.g. halo paint first, fill paint last). Each paint draws the whole
    /// run of characters before the next paint starts, so the halo of a later
    /// character never covers the fill of an earlier one (a per character
    /// order would let a wide halo of one character overpaint the fills of
    /// its neighbors).</param>
    public static void DrawTextOnPath(
            this SKCanvas canvas,
            string text,
            SKPath path,
            float startOffset,
            float offsetFromPath,
            SKFont font,
            params SKPaint[] paints)
    {
        if (string.IsNullOrEmpty(text) || paints.Length == 0)
        {
            return;
        }

        using var measure = new SKPathMeasure(path);

        float pathLength = measure.Length;
        float distance = startOffset;

        // The drawable characters with their transforms, collected once and
        // reused by every paint pass
        var characters = new List<(string Text, float Width, SKPoint Position, float Angle)>(text.Length);

        foreach (char c in text)
        {
            string s = c.ToString();
            float charWidth = font.MeasureText(s);

            float charCenter = distance + charWidth / 2f;

            if (charCenter > pathLength)
            {
                break;
            }

            if (charCenter >= 0 &&
                measure.GetPositionAndTangent(charCenter, out SKPoint position, out SKPoint tangent))
            {
                float angle = (float)Math.Atan2(tangent.Y, tangent.X);

                characters.Add((s, charWidth, position, angle));
            }

            distance += charWidth;
        }

        foreach (var paint in paints)
        {
            foreach (var (s, charWidth, position, angle) in characters)
            {
                canvas.Save();

                // Position on the path, rotated to the local tangent
                canvas.Translate(position);
                canvas.RotateRadians(angle);

                // Gap to the path; the baseline is raised by the ascent, so that
                // the vertical center of the character sits at this offset
                canvas.Translate(0, -offsetFromPath);

                canvas.DrawText(s, -charWidth / 2f, -font.Metrics.Ascent, SKTextAlign.Left, font, paint);

                canvas.Restore();
            }
        }
    }
}
