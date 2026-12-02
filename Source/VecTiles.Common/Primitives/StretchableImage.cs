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
    /// With a content area (icon-text-fit of the Mapbox/MapLibre sprite JSON) the
    /// content box is mapped onto the target rectangle: the parts of the sprite
    /// outside the content box (e.g. a drop shadow) are drawn beyond the target at
    /// their natural size, like the MapLibre icon quads do.
    /// </summary>
    /// <param name="width">Width of the sprite in pixels.</param>
    /// <param name="height">Height of the sprite in pixels.</param>
    /// <param name="stretchX">Horizontal stretchable pixel ranges of the sprite, each as [start, end].</param>
    /// <param name="stretchY">Vertical stretchable pixel ranges of the sprite, each as [start, end].</param>
    /// <param name="targetWidth">Width of the target rectangle in pixels.</param>
    /// <param name="targetHeight">Height of the target rectangle in pixels.</param>
    /// <param name="content">Content area of the sprite as [x1, y1, x2, y2] (left, top,
    /// right, bottom corner) that is mapped onto the target rectangle; optional.</param>
    /// <returns>The sprite pieces, in sprite pixel coordinates for source and target.</returns>
    public static IList<SpriteSlice> Slice(float width, float height,
        IList<IList<float>>? stretchX, IList<IList<float>>? stretchY,
        float targetWidth, float targetHeight, IList<float>? content = null)
    {
        List<(float SourceStart, float SourceLength, float TargetStart, float TargetLength)> xSegments;
        List<(float SourceStart, float SourceLength, float TargetStart, float TargetLength)> ySegments;

        if (content is { Count: >= 4 } box && box[2] > box[0] && box[3] > box[1])
        {
            xSegments = CreateContentSegments(width, stretchX, targetWidth, box[0], box[2]);
            ySegments = CreateContentSegments(height, stretchY, targetHeight, box[1], box[3]);
        }
        else
        {
            xSegments = CreateSegments(width, stretchX, targetWidth);
            ySegments = CreateSegments(height, stretchY, targetHeight);
        }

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
    /// Adjusts the fitted size of an icon to the text-fit behavior of its sprite
    /// (textFitWidth/textFitHeight of the MapLibre sprite JSON): a proportional
    /// axis pushes the other axis back out to the aspect ratio of the content
    /// area, like the applyTextFit of MapLibre does. Without a content area the
    /// size is returned unchanged.
    /// </summary>
    /// <param name="width">Fitted width of the icon in pixels.</param>
    /// <param name="height">Fitted height of the icon in pixels.</param>
    /// <param name="content">Content area of the sprite as [x1, y1, x2, y2]; optional.</param>
    /// <param name="textFitWidth">Horizontal text-fit behavior of the sprite; null when not specified.</param>
    /// <param name="textFitHeight">Vertical text-fit behavior of the sprite; null when not specified.</param>
    /// <returns>The adjusted icon size in pixels.</returns>
    public static (float Width, float Height) ApplyTextFitSize(float width, float height,
        IList<float>? content, Enums.SpriteTextFit? textFitWidth, Enums.SpriteTextFit? textFitHeight)
    {
        if (content is not { Count: >= 4 } box || box[2] <= box[0] || box[3] <= box[1])
        {
            return (width, height);
        }

        var contentAspectRatio = (box[2] - box[0]) / (box[3] - box[1]);

        // Height takes precedence if both axes are proportional
        if (textFitHeight == Enums.SpriteTextFit.Proportional)
        {
            if ((textFitWidth == Enums.SpriteTextFit.StretchOnly && width / height < contentAspectRatio) ||
                textFitWidth == Enums.SpriteTextFit.Proportional)
            {
                // Push the width of the icon back out to match the content aspect ratio
                width = MathF.Ceiling(height * contentAspectRatio);
            }
        }
        else if (textFitWidth == Enums.SpriteTextFit.Proportional)
        {
            if (textFitHeight == Enums.SpriteTextFit.StretchOnly && width / height > contentAspectRatio)
            {
                // Push the height of the icon back out to match the content aspect ratio
                height = MathF.Ceiling(width / contentAspectRatio);
            }
        }

        return (width, height);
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

        var merged = MergeRanges(ranges, sourceLength);

        if (merged.Count == 0)
        {
            // The whole axis stretches: one segment covering the full source and target
            segments.Add((0, sourceLength, 0, targetLength));
            return segments;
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

    /// <summary>
    /// Splits one axis of a sprite with a content area into the pieces of a text-fitted
    /// draw, like the MapLibre icon quads do: the content box is mapped onto the target
    /// length — the stretchable ranges within the content box share the target length
    /// remaining after the fixed parts of the content box, and the sprite parts outside
    /// the content box keep their natural size. Stretchable ranges reaching outside the
    /// content box scale those parts proportionally with the content box (MapLibre
    /// defaults absent ranges to the whole axis being stretchable).
    /// </summary>
    private static List<(float SourceStart, float SourceLength, float TargetStart, float TargetLength)> CreateContentSegments(
        float sourceLength, IList<IList<float>>? ranges, float targetLength, float contentStart, float contentEnd)
    {
        var merged = MergeRanges(ranges, sourceLength);

        if (merged.Count == 0)
        {
            // MapLibre stretches the whole axis when the sprite JSON has no ranges
            merged.Add((0, sourceLength));
        }

        var stretchTotal = merged.Sum(r => r.End - r.Start);

        // Stretchable pixels of the axis left of and within the content box
        var stretchOffset = merged.Sum(r => Math.Max(Math.Min(r.End, contentStart) - Math.Min(r.Start, contentStart), 0));
        var stretchContent = merged.Sum(r => Math.Max(Math.Min(r.End, contentEnd) - Math.Max(r.Start, contentStart), 0));

        var fixedOffset = contentStart - stretchOffset;
        var fixedContent = contentEnd - contentStart - stretchContent;

        // Cut points of the axis, each with the number of fixed and stretchable
        // pixels preceding it in the source
        var cuts = new List<(float Source, float Fixed, float Stretch)> { (0, 0, 0) };
        var source = 0f;
        var fixedPixels = 0f;
        var stretchPixels = 0f;

        foreach (var (start, end) in merged)
        {
            if (start > source)
            {
                fixedPixels += start - source;
                source = start;
                cuts.Add((source, fixedPixels, stretchPixels));
            }

            stretchPixels += end - start;
            source = end;
            cuts.Add((source, fixedPixels, stretchPixels));
        }

        if (source < sourceLength)
        {
            fixedPixels += sourceLength - source;
            source = sourceLength;
            cuts.Add((source, fixedPixels, stretchPixels));
        }

        // A cut maps onto the target at the scaled position of its stretchable
        // pixels plus the pixel offset that keeps its fixed pixels at their
        // natural size (the em/px offsets of the MapLibre icon quads)
        float Target((float Source, float Fixed, float Stretch) cut)
        {
            var scaled = stretchContent > 0
                ? (cut.Stretch - stretchOffset) / stretchContent * targetLength
                : 0f;
            var natural = (cut.Fixed - fixedOffset) -
                (stretchTotal > 0 ? fixedContent * cut.Stretch / stretchTotal : 0f);

            return scaled + natural;
        }

        var segments = new List<(float, float, float, float)>(cuts.Count - 1);

        for (var i = 0; i < cuts.Count - 1; i++)
        {
            segments.Add((cuts[i].Source, cuts[i + 1].Source - cuts[i].Source,
                Target(cuts[i]), Target(cuts[i + 1]) - Target(cuts[i])));
        }

        return segments;
    }

    /// <summary>
    /// Normalizes the stretchable ranges of a sprite axis: clipped to the sprite,
    /// ascending, non-empty and merged where they overlap.
    /// </summary>
    private static List<(float Start, float End)> MergeRanges(IList<IList<float>>? ranges, float sourceLength)
    {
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
            return stretchRanges;
        }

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

        return merged;
    }
}
