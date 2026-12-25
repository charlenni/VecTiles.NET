using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Quadtree;
using SkiaSharp;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Skia.Extensions;
using VecTiles.Renderers.Skia.Primitives;
using VecTiles.Common.Extensions;

namespace VecTiles.Renderers.Skia;

/// <summary>
/// Renders icon line symbols on a Skia canvas.
/// </summary>
public static class IconLineSymbolRenderer
{
    private static readonly SKPaint DebugPaint = new SKPaint { Color = SKColors.Aqua, StrokeWidth = 1, IsStroke = true };

    // Linear sampling for drawing the icon to screen: at fractional scales and sub pixel
    // positions nearest-neighbor sampling stretches the sprite edge pixels, so baked
    // sprite borders (e.g. route shields) render thicker on some sides than on others.
    private static readonly SKSamplingOptions ScreenSampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);

    /// <summary>
    /// Returns the width of the icon in the placement screen space (atlas pixels
    /// divided by the pixel ratio, scaled by icon-size), without creating the
    /// sprite image. Used to distribute the anchors like MapLibre does. An icon
    /// fitted to text (icon-text-fit) has the fitted width of its text box set
    /// by a previous placement pass.
    /// </summary>
    public static float GetLabelLength(IconLineSymbol symbol)
    {
        if (symbol.Icon == null)
        {
            return 0f;
        }

        if (symbol.TextFitSize is { } fitSize)
        {
            return (float)fitSize.X;
        }

        return symbol.Icon.Width / symbol.Icon.PixelRatio * symbol.Scale;
    }

    /// <summary>
    /// Draws an icon on the specified canvas at the given screen coordinates.
    /// </summary>
    /// <param name="canvas">The Skia canvas to draw on.</param>
    /// <param name="context">The evaluation context for styling.</param>
    /// <param name="symbol">The icon line symbol to draw.</param>
    /// <param name="screenX">The X coordinate on the screen.</param>
    /// <param name="screenY">The Y coordinate on the screen.</param>
    /// <param name="iconRotation">The rotation of the icon in degrees.</param>
    /// <param name="showValidBorders">Whether to draw debug borders around the symbol.</param>
    /// <param name="fontSizeRatio">Ratio of the drawn font size at the fractional zoom to the layout font size
    /// of the tile zoom; scales an icon fitted to text (icon-text-fit) like the text it is fitted to.</param>
    public static void DrawIcon(SKCanvas canvas, EvaluationContext context, IconLineSymbol symbol, double screenX,
        double screenY, float iconRotation, bool showValidBorders = false, float fontSizeRatio = 1f)
    {
        // Local paint: the color and the color filter depend on the symbol,
        // and icon drawings run concurrently (parallel style layers, parallel
        // test collections) — a shared paint was mutated in between and the
        // icon blended with the alpha of another concurrently drawn symbol
        using var paint = new SKPaint { IsAntialias = true };
        paint.Color = SKColors.White.WithAlpha((byte)(symbol.Opacity?.Invoke(context) * 255 ?? 255));
        // The filter is kept in a local: it is replaced when the icon is an
        // SDF icon (see SdfIconPaint.Configure) and disposed after the draw,
        // so it does not end up in the finalizer queue
        var colorFilter = symbol.ColorFilter != null
            ? SKColorFilter.CreateColorMatrix(symbol.ColorFilter(context))
            : null;
        paint.ColorFilter = colorFilter;

        // An SDF icon (sprite JSON "sdf") draws with its icon-color and, when
        // the halo width is set, a halo beneath the fill
        using SKPaint? haloPaint = SdfIconPaint.Configure(context, symbol.Icon, symbol.Scale, paint,
            symbol.Opacity?.Invoke(context) ?? 1f,
            symbol.IconColor?.Invoke(context),
            symbol.IconHaloColor?.Invoke(context),
            symbol.IconHaloWidth?.Invoke(context),
            symbol.IconHaloBlur?.Invoke(context));

        // Raster icons carry their decoded image in the native slot; vector
        // icons (mapsforge SVG symbols) are drawn as pictures instead
        var picture = (symbol.Icon as IVectorSprite)?.GetPicture();

        var image = picture == null ? symbol.Icon.GetImage() : null;

        // An icon fitted to text (icon-text-fit) draws at the size of the text box
        // set by the placement, in layout px scaled to the drawn font size; the
        // canvas is scaled to style px (Scale / pixel ratio), so the target is
        // converted to canvas units (atlas pixels)
        float imgWidth;
        float imgHeight;
        float offsetUnit;

        if (picture == null && symbol.TextFitSize is { } fitSize)
        {
            var unitScale = symbol.Icon.PixelRatio * fontSizeRatio / symbol.Scale;

            imgWidth = (float)fitSize.X * unitScale;
            imgHeight = (float)fitSize.Y * unitScale;
            offsetUnit = unitScale;
        }
        else
        {
            imgWidth = picture != null ? symbol.Icon.Width / symbol.Icon.PixelRatio : image!.Width;
            imgHeight = picture != null ? symbol.Icon.Height / symbol.Icon.PixelRatio : image!.Height;
            offsetUnit = symbol.Icon.PixelRatio;
        }

        var fitted = picture == null && symbol.TextFitSize is not null;
        var anchorX = (float)symbol.Anchor.X;
        var anchorY = (float)symbol.Anchor.Y;
        var offsetX = (float)symbol.Offset.X;
        var offsetY = (float)symbol.Offset.Y;
        var translate = symbol.Translate?.Invoke(context) ?? new Point(0, 0);
        var transX = (float)translate.X;
        var transY = (float)translate.Y;
        var transAnchor = symbol.TranslateAnchor?.Invoke(context) ?? MapAlignment.Map;

        // TranslateAnchor can only be Map or Viewport
        transAnchor = transAnchor == MapAlignment.Auto ? MapAlignment.Map : transAnchor;

        if (transAnchor == MapAlignment.Map)
        {
            var radRotation = context.Rotation * Math.PI / 180.0;
            var cos = Math.Cos(radRotation);
            var sin = Math.Sin(radRotation);
            var x = transX * cos - transY * sin;
            var y = transX * sin + transY * cos;
            transX = (float)x;
            transY = (float)y;
        }

        canvas.Save();

        canvas.Translate((float)screenX, (float)screenY);
        canvas.Translate(transX, transY);
        canvas.Scale(1f / context.Scale * symbol.Scale / symbol.Icon.PixelRatio);

        var rotation = iconRotation;

        rotation = (rotation + 360) % 360;

        canvas.RotateDegrees(rotation, 0f, 0f);

        if (symbol.KeepUpright && rotation > 90 && rotation < 270)
        {
            canvas.RotateDegrees(180f,
                (0.5f - anchorX) * imgWidth,
                (0.5f - anchorY) * imgHeight);
        }

        if (picture != null)
        {
            // Vector icons are drawn from their picture, scaled from the
            // intrinsic units of the SVG to the pixel size of the sprite
            var cullRect = picture.CullRect;

            canvas.Save();
            canvas.Translate(-anchorX * imgWidth + offsetX * symbol.Icon.PixelRatio,
                -anchorY * imgHeight + offsetY * symbol.Icon.PixelRatio);
            canvas.Scale(imgWidth / cullRect.Width, imgHeight / cullRect.Height);
            canvas.DrawPicture(picture, paint);
            canvas.Restore();
        }
        else if (fitted)
        {
            // A fitted raster icon is 9-sliced into the text box: the stretchable
            // regions of the sprite (sprite JSON stretchX/stretchY) absorb the
            // size difference, corners and edges keep their aspect
            canvas.Translate(-anchorX * imgWidth + offsetX * offsetUnit,
                -anchorY * imgHeight + offsetY * offsetUnit);

            var slices = StretchableImage.Slice(symbol.Icon.Width, symbol.Icon.Height,
                symbol.Icon.StretchX, symbol.Icon.StretchY, imgWidth, imgHeight, symbol.Icon.Content);

            if (haloPaint != null)
            {
                foreach (var slice in slices)
                {
                    canvas.DrawImage(image!,
                        new SKRect(slice.SourceX, slice.SourceY,
                            slice.SourceX + slice.SourceWidth, slice.SourceY + slice.SourceHeight),
                        new SKRect(slice.TargetX, slice.TargetY,
                            slice.TargetX + slice.TargetWidth, slice.TargetY + slice.TargetHeight),
                        ScreenSampling, haloPaint);
                }
            }

            foreach (var slice in slices)
            {
                canvas.DrawImage(image!,
                    new SKRect(slice.SourceX, slice.SourceY,
                        slice.SourceX + slice.SourceWidth, slice.SourceY + slice.SourceHeight),
                    new SKRect(slice.TargetX, slice.TargetY,
                        slice.TargetX + slice.TargetWidth, slice.TargetY + slice.TargetHeight),
                    ScreenSampling, paint);
            }
        }
        else
        {
            if (haloPaint != null)
            {
                canvas.DrawImage(image!,
                    -anchorX * imgWidth + offsetX * symbol.Icon.PixelRatio,
                    -anchorY * imgHeight + offsetY * symbol.Icon.PixelRatio,
                    ScreenSampling,
                    haloPaint);
            }

            canvas.DrawImage(image!,
                -anchorX * imgWidth + offsetX * symbol.Icon.PixelRatio,
                -anchorY * imgHeight + offsetY * symbol.Icon.PixelRatio,
                ScreenSampling,
                paint);
        }

        canvas.Restore();

        // SkiaSharp does not release the color filters with the paint, so one
        // or two filters per drawn icon would pile up in the finalizer queue
        if (!ReferenceEquals(paint.ColorFilter, colorFilter))
        {
            colorFilter?.Dispose();
        }

        paint.ColorFilter?.Dispose();
        haloPaint?.ColorFilter?.Dispose();

        if (showValidBorders)
        {
            // The icon is drawn 1:1 in real screen space at the given position,
            // so its envelope frames the drawn icon exactly
            canvas.DrawRect(
                new SKRect((float)(symbol.Envelope!.MinX + screenX), (float)(symbol.Envelope!.MinY + screenY),
                (float)(symbol.Envelope!.MaxX + screenX), (float)(symbol.Envelope!.MaxY + screenY)), DebugPaint);
        }
    }

    /// <summary>
    /// Checks if there is space to draw a single icon symbol at the specified position on a path.
    /// </summary>
    /// <param name="canvas">The Skia canvas to check against.</param>
    /// <param name="context">The evaluation context for styling.</param>
    /// <param name="path">The path along which the symbol is placed.</param>
    /// <param name="startPos">The starting position on the path.</param>
    /// <param name="symbol">The icon line symbol to check.</param>
    /// <param name="tree">The quadtree of existing symbols for collision detection.</param>
    /// <param name="screenX">The X coordinate on the screen.</param>
    /// <param name="screenY">The Y coordinate on the screen.</param>
    /// <param name="showUnvalidBorders">Whether to draw debug borders for collisions.</param>
    /// <returns>A <see cref="SymbolPlacementStatus"/> indicating if the symbol can be placed.</returns>
    public static SymbolPlacementStatus CheckForSingleSpace(SKCanvas canvas,
        EvaluationContext context,
        SKPath path, double startPos,
        IconLineSymbol symbol,
        Quadtree<ISymbol> tree,
        double screenX,
        double screenY,
        bool showUnvalidBorders)
    {
        symbol.Envelope ??= CreateEnvelope(symbol, context);

        if (symbol.Envelope is null)
        {
            return SymbolPlacementStatus.NotInitialized;
        }

        // Save for later use
        var screenEnvelope = symbol.Envelope.Copy();

        // The icon is centered on the anchor: the whole icon envelope must fit
        // on the path around it (MapLibre requires the label to fit before the
        // beginning and after the end of the line)
        using (var pathMeasure = new SKPathMeasure(path))
        {
            if (startPos + (float)symbol.Envelope.MinX < 0 ||
                startPos + (float)symbol.Envelope.MaxX > pathMeasure.Length)
            {
                return SymbolPlacementStatus.Collision;
            }
        }

        // Move symbol's envelope to the screen position
        if (context.Rotation != 0.0)
        {
            screenEnvelope.RotateDegrees(context.Rotation);
        }

        screenEnvelope.Translate(screenX, screenY);

        // Save (unchanged for a rejected symbol) and the mapsforge display
        // class accessor of the placement pass (pairwise clash rules, see
        // SymbolPlacementEngine.SymbolsClash)
        symbol.ScreenEnvelope = screenEnvelope;
        var selfClass = SymbolPlacementEngine.MapsforgeDisplayClassAccessor?.Invoke(symbol);

        var symbols = tree.Query(screenEnvelope);

        foreach (var other in symbols)
        {
            if (other is not Symbol otherSymbol)
            {
                continue;
            }

            if (otherSymbol.ScreenEnvelope == null)
            {
                // Expected to be non-null; skip if null
                continue;
            }

            if (!screenEnvelope.Intersects(otherSymbol.ScreenEnvelope))
            {
                continue;
            }

            if (!SymbolPlacementEngine.SymbolsClash(symbol, otherSymbol, selfClass))
            {
                continue;
            }

            if (showUnvalidBorders && symbol.Name != otherSymbol.Name)
            {
                canvas.DrawRect(new SKRect((float)screenEnvelope.MinX, (float)screenEnvelope.MinY,
                    (float)screenEnvelope.MaxX, (float)screenEnvelope.MaxY), DebugPaint);
            }

            return SymbolPlacementStatus.Collision;
        }

        return SymbolPlacementStatus.Success;
    }

    /// <summary>
    /// Creates an envelope for the icon line symbol based on its dimensions and transformations.
    /// </summary>
    /// <param name="symbol">The icon line symbol.</param>
    /// <param name="context">The evaluation context for styling.</param>
    /// <returns>The calculated envelope, or null if the symbol has no icon.</returns>
    private static Envelope? CreateEnvelope(IconLineSymbol symbol, EvaluationContext context)
    {
        if (symbol.Icon == null)
        {
            return null;
        }

        // Use cached envelope if available
        if (symbol.Envelope is not null)
        {
            return symbol.Envelope;
        }

        // The icon is drawn at CSS pixel dimensions (atlas pixels divided by the pixel ratio),
        // scaled by the icon size. An icon fitted to text (icon-text-fit) draws at the
        // fitted size of its text box instead, computed by the placement in layout px.
        var width = (int)Math.Ceiling(symbol.Icon.Width / symbol.Icon.PixelRatio * symbol.Scale);
        var height = (int)Math.Ceiling(symbol.Icon.Height / symbol.Icon.PixelRatio * symbol.Scale);

        if (symbol.TextFitSize is { } fitSize)
        {
            width = (int)Math.Ceiling(fitSize.X);
            height = (int)Math.Ceiling(fitSize.Y);
        }

        // Vector sprites draw from their picture (parsed lazily on draw), no
        // atlas cutout is created for them
        if (symbol.Icon.Native is null && symbol.Icon is not IVectorSprite)
        {
            symbol.Icon.Atlas.Native ??= SKImage.FromEncodedData(symbol.Icon.Atlas.Binary);

            // Cut out the sprite 1:1 in atlas pixels. Never bake the scale into the cached
            // image: the sprite is shared between symbols with different icon sizes, and
            // DrawIcon applies pixel ratio and scale when drawing.
            var atlasImage = (SKImage)symbol.Icon.Atlas.Native;
            var spriteRect = new SKRect(symbol.Icon.X, symbol.Icon.Y,
                symbol.Icon.X + symbol.Icon.Width,
                symbol.Icon.Y + symbol.Icon.Height);

            using (var spriteBitmap = new SKBitmap(symbol.Icon.Width, symbol.Icon.Height,
                       atlasImage.ColorType, atlasImage.AlphaType))
            using (var spriteCanvas = new SKCanvas(spriteBitmap))
            {
                spriteCanvas.DrawImage(atlasImage, spriteRect,
                    new SKRect(0, 0, symbol.Icon.Width, symbol.Icon.Height),
                    SKSamplingOptions.Default
                );

                // SDF sprites carry the distance field in their gray color
                // channels; the drawing reads it from the alpha channel
                if (symbol.Icon.Sdf)
                {
                    SdfIconPaint.MoveDistanceFieldToAlpha(spriteBitmap);
                }

                spriteBitmap.SetImmutable();

                symbol.Icon.Native = SKImage.FromBitmap(spriteBitmap);
            }
        }

        var anchor = new Point(symbol.Anchor.X * width, symbol.Anchor.Y * height);

        // A fitted icon draws its offset in pure CSS px (icon-size does not apply
        // to it), the natural icon scales the offset with the icon size
        var offsetScale = symbol.TextFitSize is null ? symbol.Scale : 1f;
        var offset = new Point(-anchor.X + symbol.Offset.X * offsetScale, -anchor.Y + symbol.Offset.Y * offsetScale);

        // A fitted stretchable sprite draws the parts of the sprite outside its
        // content area (sprite JSON content, e.g. a drop shadow) beyond the fitted
        // box at their natural size; the envelope covers them like the collision
        // padding MapLibre adds for such images
        var extraLeft = 0f;
        var extraTop = 0f;
        var extraRight = 0f;
        var extraBottom = 0f;

        if (symbol.TextFitSize is not null && symbol.Icon.Content is { Count: >= 4 } content &&
            content[2] > content[0] && content[3] > content[1])
        {
            extraLeft = content[0] * symbol.Scale / symbol.Icon.PixelRatio;
            extraTop = content[1] * symbol.Scale / symbol.Icon.PixelRatio;
            extraRight = (symbol.Icon.Width - content[2]) * symbol.Scale / symbol.Icon.PixelRatio;
            extraBottom = (symbol.Icon.Height - content[3]) * symbol.Scale / symbol.Icon.PixelRatio;
        }

        // Calculate the rough envelope of the icon
        var envelope = new Envelope(offset.X - extraLeft - symbol.Padding, offset.X + width + extraRight + symbol.Padding,
            offset.Y - extraTop - symbol.Padding, offset.Y + height + extraBottom + symbol.Padding);

        if (symbol.Rotation != 0.0)
        {
            envelope.RotateDegrees(symbol.Rotation);
        }

        if (symbol.Translate != null)
        {
            var translate = symbol.Translate?.Invoke(context) ?? new Point(0, 0);
            var translateAnchor = symbol.TranslateAnchor?.Invoke(context) ?? MapAlignment.Map;

            if (translateAnchor == MapAlignment.Map)
            {
                var rotationRad = context.Rotation * Math.PI / 180.0;
                var cos = Math.Cos(rotationRad);
                var sin = Math.Sin(rotationRad);
                var x = translate.X * cos - translate.Y * sin;
                var y = translate.X * sin + translate.Y * cos;
                translate = new Point((float)x, (float)y);
            }

            envelope.Translate(translate.X, translate.Y);
        }

        return envelope;
    }
}
