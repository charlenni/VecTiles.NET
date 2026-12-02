using VecTiles.Common.Enums;

namespace VecTiles.Common.Primitives;

/// <summary>
/// A rectangular piece of a 9-sliced sprite: the source region within the sprite
/// and the target region within the fitted icon, both in sprite pixels.
/// </summary>
public readonly struct SpriteSlice(
    float sourceX, float sourceY, float sourceWidth, float sourceHeight,
    float targetX, float targetY, float targetWidth, float targetHeight)
{
    /// <summary>Gets the X-coordinate of the source region's top-left corner.</summary>
    public float SourceX { get; } = sourceX;

    /// <summary>Gets the Y-coordinate of the source region's top-left corner.</summary>
    public float SourceY { get; } = sourceY;

    /// <summary>Gets the width of the source region.</summary>
    public float SourceWidth { get; } = sourceWidth;

    /// <summary>Gets the height of the source region.</summary>
    public float SourceHeight { get; } = sourceHeight;

    /// <summary>Gets the X-coordinate of the target region's top-left corner.</summary>
    public float TargetX { get; } = targetX;

    /// <summary>Gets the Y-coordinate of the target region's top-left corner.</summary>
    public float TargetY { get; } = targetY;

    /// <summary>Gets the width of the target region.</summary>
    public float TargetWidth { get; } = targetWidth;

    /// <summary>Gets the height of the target region.</summary>
    public float TargetHeight { get; } = targetHeight;
}

/// <summary>
/// Calculations for stretchable (9-sliced) images: fitting an icon around a text box
/// (icon-text-fit of the Mapbox/MapLibre Style Spec) and cutting a sprite with
/// stretchable regions into the pieces of the fitted target rectangle.
/// </summary>
public static class StretchableImage
{
    /// <summary>
    /// Calculates the display size of an icon fitted around a text box.
    /// </summary>
    /// <param name="fit">Which dimensions of the icon follow the text box.</param>
    /// <param name="padding">Padding around the text box in pixels, in the order [top, right, bottom, left]
    /// (CSS shorthand lists of one or two entries are expanded).</param>
    /// <param name="textWidth">Width of the text box in pixels.</param>
    /// <param name="textHeight">Height of the text box in pixels.</param>
    /// <param name="naturalWidth">Natural display width of the icon in pixels.</param>
    /// <param name="naturalHeight">Natural display height of the icon in pixels.</param>
    /// <returns>The fitted icon size as (width, height) in pixels.</returns>
    public static (float Width, float Height) GetFittedSize(IconTextFit fit, IList<float>? padding,
        float textWidth, float textHeight, float naturalWidth, float naturalHeight)
    {
        var (top, right, bottom, left) = ExpandPadding(padding);

        return fit switch
        {
            IconTextFit.Both => (textWidth + left + right, textHeight + top + bottom),
            IconTextFit.Width => (textWidth + left + right, naturalHeight),
            IconTextFit.Height => (naturalWidth, textHeight + top + bottom),
            _ => (naturalWidth, naturalHeight)
        };
    }

    /// <summary>
    /// Cuts a sprite into the pieces of a 9-sliced draw: the regions between the
    /// stretchable ranges keep their size, the stretchable ranges share the size
    /// difference between the sprite and the target rectangle proportionally.
    /// Without stretchable ranges the whole sprite is stretched to the target.
    /// </summary>
    /// <param name="width">Width of the sprite in pixels.</param>
    /// <param name="height">Height of the sprite in pixels.</param>
    /// <param name="stretchX">Horizontal stretchable pixel ranges of the sprite, each as [start, end].</param>
    /// <param name="stretchY">Vertical stretchable pixel ranges of the sprite, each as [start, end].</param>
    /// <param name="targetWidth">Width of the target rectangle in pixels.</param>
    /// <param name="targetHeight">Height of the target rectangle in pixels.</param>
    /// <returns>The sprite pieces, in sprite pixel coordinates for source and target.</returns>
    public static IList<SpriteSlice> Slice(float width, float height,
        IList<IList<float>>? stretchX, IList<IList<float>>? stretchY,
        float targetWidth, float targetHeight)
    {
        var xSegments = CreateSegments(width, stretchX, targetWidth);
        var ySegments = CreateSegments(height, stretchY, targetHeight);

        var slices = new List<SpriteSlice>(xSegments.Count * ySegments.Count);

        foreach (var x in xSegments)
        {
            if (x.TargetLength <= 0 || x.SourceLength <= 0)
            {
                continue;
            }

            foreach (var y in ySegments)
            {
                if (y.TargetLength <= 0 || y.SourceLength <= 0)
                {
                    continue;
                }

                slices.Add(new SpriteSlice(
                    x.SourceStart, y.SourceStart, x.SourceLength, y.SourceLength,
                    x.TargetStart, y.TargetStart, x.TargetLength, y.TargetLength));
            }
        }

        return slices;
    }

    /// <summary>
    /// Expands a CSS shorthand padding list into (top, right, bottom, left).
    /// </summary>
    private static (float Top, float Right, float Bottom, float Left) ExpandPadding(IList<float>? padding)
    {
        switch (padding?.Count)
        {
            case 1:
                return (padding[0], padding[0], padding[0], padding[0]);
            case 2:
                return (padding[0], padding[1], padding[0], padding[1]);
            case >= 4:
                return (padding[0], padding[1], padding[2], padding[3]);
            default:
                return (0, 0, 0, 0);
        }
    }

    /// <summary>
    /// Splits one axis of a sprite into alternating fixed and stretchable segments and
    /// lays them out into the target length: fixed segments keep their source length,
    /// stretchable segments share the remaining target length proportionally to their
    /// source length. Without stretchable ranges the whole axis is treated as
    /// stretchable (the full sprite stretches to the target).
    /// </summary>
    private static List<(float SourceStart, float SourceLength, float TargetStart, float TargetLength)> CreateSegments(
        float sourceLength, IList<IList<float>>? ranges, float targetLength)
    {
        var segments = new List<(float, float, float, float)>();

        // Normalize the stretchable ranges: clipped to the sprite, ascending, non-empty
        var stretchRanges = new List<(float Start, float End)>();

        if (ranges != null)
        {
            foreach (var range in ranges)
            {
                if (range == null || range.Count < 2)
                {
                    continue;
                }

                var start = Math.Clamp(Math.Min(range[0], range[1]), 0, sourceLength);
                var end = Math.Clamp(Math.Max(range[0], range[1]), 0, sourceLength);

                if (end > start)
                {
                    stretchRanges.Add((start, end));
                }
            }

            stretchRanges.Sort((a, b) => a.Start.CompareTo(b.Start));
        }

        if (stretchRanges.Count == 0)
        {
            // The whole axis stretches: one segment covering the full source and target
            segments.Add((0, sourceLength, 0, targetLength));
            return segments;
        }

        // Merge overlapping ranges
        var merged = new List<(float Start, float End)> { stretchRanges[0] };

        foreach (var range in stretchRanges.Skip(1))
        {
            var last = merged[^1];

            if (range.Start <= last.End)
            {
                merged[^1] = (last.Start, Math.Max(last.End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        var stretchTotal = merged.Sum(r => r.End - r.Start);
        var fixedTotal = sourceLength - stretchTotal;

        // Fixed segments keep their size, so the stretchable segments share what
        // remains of the target; a target smaller than the fixed content collapses
        // the stretchable segments instead of pulling the fixed ones apart
        var stretchTarget = Math.Max(targetLength - fixedTotal, 0);

        var source = 0f;
        var target = 0f;

        foreach (var range in merged)
        {
            // Fixed segment before the stretchable range
            if (range.Start > source)
            {
                var length = range.Start - source;
                segments.Add((source, length, target, length));
                source += length;
                target += length;
            }

            var stretchLength = range.End - range.Start;
            var stretchTargetLength = stretchLength * stretchTarget / stretchTotal;
            segments.Add((source, stretchLength, target, stretchTargetLength));
            source += stretchLength;
            target += stretchTargetLength;
        }

        // Trailing fixed segment
        if (source < sourceLength)
        {
            segments.Add((source, sourceLength - source, target, sourceLength - source));
        }

        return segments;
    }
}
