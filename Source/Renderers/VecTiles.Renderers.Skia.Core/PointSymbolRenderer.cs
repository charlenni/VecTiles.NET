using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Quadtree;
using SkiaSharp;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia.Primitives;

namespace VecTiles.Renderers.Skia;

/// <summary>
/// Renders point symbols (icons and text) on a Skia canvas.
/// </summary>
public class PointSymbolRenderer : ISymbolRenderer
{
    /// <summary>
    /// Checks if there is space to draw the point symbol at its world coordinates.
    /// </summary>
    /// <param name="canvas">The Skia canvas to check against.</param>
    /// <param name="context">The evaluation context for styling.</param>
    /// <param name="sym">The symbol to check.</param>
    /// <param name="tree">The quadtree of existing symbols for collision detection.</param>
    /// <param name="worldToScreenConverter">Function to convert world coordinates to screen coordinates.</param>
    /// <param name="rotation">The rotation angle in degrees.</param>
    /// <param name="showUnvalidBorders">Whether to draw debug borders for collisions.</param>
    /// <returns>A <see cref="SymbolPlacementStatus"/> indicating if the symbol can be placed.</returns>
    public static SymbolPlacementStatus CheckForSpace(SKCanvas canvas, EvaluationContext context, ISymbol sym,
        Quadtree<ISymbol> tree,
        Func<double, double, (double, double)> worldToScreenConverter, double rotation, bool showUnvalidBorders = false)
    {
        if (sym is not PointSymbol symbol)
        {
            return SymbolPlacementStatus.NotInitialized;
        }

        var (screenX, screenY) = worldToScreenConverter(symbol.Point.X, symbol.Point.Y);

        if (!double.IsFinite(screenX) || !double.IsFinite(screenY))
        {
            // A symbol without a valid position (e.g. the centroid of an empty geometry)
            // cannot be placed; placing it would produce NaN envelopes and later kill
            // the whole placement pass of the view
            return SymbolPlacementStatus.NotInitialized;
        }

        SymbolPlacementStatus spaceForIconAvailable = SymbolPlacementStatus.NotInitialized;
        SymbolPlacementStatus spaceForTextAvailable = SymbolPlacementStatus.NotInitialized;

        // The text is checked first: its placement shapes the text whose measured
        // box an icon fitted to it (icon-text-fit) is sized and positioned on
        if (symbol.TextSymbol is not null)
        {
            spaceForTextAvailable = TextPointSymbolRenderer.CheckForSpace(canvas, context, symbol.TextSymbol, tree,
                screenX, screenY, rotation, showUnvalidBorders);
        }

        ApplyTextFit(symbol);

        if (symbol.IconSymbol is not null)
        {
            spaceForIconAvailable = IconPointSymbolRenderer.CheckForSpace(canvas, context, symbol.IconSymbol, tree,
                screenX, screenY, showUnvalidBorders);
        }

        symbol.SetDrawFlags(
            symbol.HasIcon && spaceForIconAvailable == SymbolPlacementStatus.Success &&
            (spaceForTextAvailable == SymbolPlacementStatus.Success || symbol.DrawIconWithoutText),
            symbol.HasText && spaceForTextAvailable == SymbolPlacementStatus.Success &&
            (spaceForIconAvailable == SymbolPlacementStatus.Success || symbol.DrawTextWithoutIcon));

        return symbol.DrawIcon | symbol.DrawText ? SymbolPlacementStatus.Success : SymbolPlacementStatus.NotInitialized;
    }

    /// <summary>
    /// Draws the point symbol (icon and/or text) on the specified canvas.
    /// With <paramref name="checkForSpace"/> = false the placement decisions are taken from the
    /// flags on the symbol (set by a previous placement pass) and no collision checks or tree
    /// inserts happen.
    /// </summary>
    /// <param name="canvas">The Skia canvas to draw on.</param>
    /// <param name="context">The evaluation context for placement checks.</param>
    /// <param name="sym">The symbol to draw.</param>
    /// <param name="tree">The quadtree to track drawn symbols.</param>
    /// <param name="worldToScreenConverter">Function to convert world coordinates to the screen space of the checks.</param>
    /// <param name="rotation">The rotation angle in degrees.</param>
    /// <param name="showValidBorders">Whether to draw debug borders around drawn symbols.</param>
    /// <param name="drawContext">Optional evaluation context for drawing (style sizes); falls back to <paramref name="context"/>.</param>
    /// <param name="drawWorldToScreenConverter">Optional converter into the screen space used for drawing; falls back to <paramref name="worldToScreenConverter"/>.</param>
    public static void Draw(SKCanvas canvas, EvaluationContext context, ISymbol sym, ref Quadtree<ISymbol> tree,
        Func<double, double, (double, double)> worldToScreenConverter, double rotation, bool showValidBorders = false,
        EvaluationContext? drawContext = null, Func<double, double, (double, double)>? drawWorldToScreenConverter = null,
        bool checkForSpace = true)
    {
        var drawCtx = drawContext ?? context;
        var toDraw = drawWorldToScreenConverter ?? worldToScreenConverter;

        var iconDrawn = false;
        var textDrawn = false;

        if (sym is not PointSymbol symbol)
        {
            return;
        }

        var (screenX, screenY) = worldToScreenConverter(symbol.Point.X, symbol.Point.Y);
        var (drawX, drawY) = toDraw(symbol.Point.X, symbol.Point.Y);

        var spaceForIconAvailable = SymbolPlacementStatus.NotInitialized;
        var iconRotation = 0f;

        var spaceForTextAvailable = SymbolPlacementStatus.NotInitialized;
        var textRotation = 0f;
        var fontSizeRatio = 1f;

        if (symbol.TextSymbol is not null)
        {
            textRotation = CalcRotation(symbol.TextSymbol!.Rotation, symbol.TextSymbol!.RotationAlignment,
                rotation, symbol.TextSymbol.KeepUpright);

            // The glyphs are drawn at the style size of the current fractional
            // zoom; the layout of the symbol is measured at the tile zoom, so
            // the drawing scales by the font size ratio
            var fontSizePlacement = symbol.TextSymbol!.FontSize.Invoke(context);
            var fontSizeDraw = symbol.TextSymbol!.FontSize.Invoke(drawCtx);
            fontSizeRatio = fontSizePlacement > 0 ? fontSizeDraw / fontSizePlacement : 1f;

            spaceForTextAvailable = checkForSpace
                ? TextPointSymbolRenderer.CheckForSpace(canvas, context, symbol.TextSymbol!, tree, screenX, screenY, textRotation, false)
                : (symbol.DrawText ? SymbolPlacementStatus.Success : SymbolPlacementStatus.NotInitialized);
        }

        ApplyTextFit(symbol);

        if (symbol.IconSymbol is not null)
        {
            iconRotation = CalcRotation(symbol.IconSymbol!.Rotation, symbol.IconSymbol!.RotationAlignment,
                rotation, symbol.IconSymbol.KeepUpright);

            spaceForIconAvailable = checkForSpace
                ? IconPointSymbolRenderer.CheckForSpace(canvas, context, symbol.IconSymbol!, tree, screenX, screenY, false)
                : (symbol.DrawIcon ? SymbolPlacementStatus.Success : SymbolPlacementStatus.NotInitialized);
        }

        if (spaceForIconAvailable == SymbolPlacementStatus.Success && symbol.HasIcon &&
            (spaceForTextAvailable == SymbolPlacementStatus.Success || symbol.DrawIconWithoutText))
        {
            // Draw icon
            IconPointSymbolRenderer.DrawIcon(canvas, drawCtx, symbol.IconSymbol!, drawX, drawY, showValidBorders, fontSizeRatio);

            iconDrawn = true;
        }

        if (spaceForTextAvailable == SymbolPlacementStatus.Success && symbol.HasText &&
            (spaceForIconAvailable == SymbolPlacementStatus.Success || symbol.DrawTextWithoutIcon))
        {
            TextPointSymbolRenderer.DrawText(canvas, drawCtx, symbol.TextSymbol!, drawX, drawY,
                textRotation, showValidBorders, fontSizeRatio);

            textDrawn = true;
        }

        if (checkForSpace && iconDrawn)
        {
            tree.Insert(symbol.IconSymbol!.ScreenEnvelope, symbol.IconSymbol.Copy());
        }

        if (checkForSpace && textDrawn)
        {
            tree.Insert(symbol.TextSymbol!.ScreenEnvelope, symbol.TextSymbol.Copy());
        }
    }

    /// <summary>
    /// Sizes and positions an icon fitted to the text of the same point symbol
    /// (icon-text-fit): the icon draws at the size of the measured text box plus
    /// icon-text-fit-padding and is centered on the text box — per MapLibre a
    /// fitted icon ignores its icon-anchor. The measured text box exists after
    /// the placement of the text, which shapes it.
    /// </summary>
    private static void ApplyTextFit(PointSymbol symbol)
    {
        var icon = symbol.IconSymbol;
        var text = symbol.TextSymbol;

        if (icon is not { TextFit: not IconTextFit.None } || text is null)
        {
            return;
        }

        if (text.Native is not RenderedText renderedText)
        {
            // The text was not shaped (no text field or not placed yet);
            // the icon keeps its natural size
            return;
        }

        var textWidth = renderedText.MeasuredWidth;
        var textHeight = renderedText.MeasuredHeight;

        var (width, height) = StretchableImage.GetFittedSize(icon.TextFit, icon.TextFitPadding,
            textWidth, textHeight,
            icon.Icon.Width / icon.Icon.PixelRatio * icon.Scale,
            icon.Icon.Height / icon.Icon.PixelRatio * icon.Scale);

        // The text-fit behavior of the sprite (textFitWidth/textFitHeight of the
        // sprite JSON) pushes the fitted box back out to the aspect ratio of the
        // sprite content area
        (width, height) = StretchableImage.ApplyTextFitSize(width, height,
            icon.Icon.Content, icon.Icon.TextFitWidth, icon.Icon.TextFitHeight);

        icon.TextFitSize = new Point(width, height);

        // Center of the text box relative to the symbol point, matching the
        // translate of the text drawing (including the text block padding)
        var centerX = text.Offset.X + (0.5f - (float)text.Anchor.X) * textWidth;
        var centerY = text.Offset.Y - renderedText.Text.MeasuredPadding.Top + (0.5f - (float)text.Anchor.Y) * textHeight;

        icon.Anchor = new Point(0.5, 0.5);
        icon.Offset = new Point(centerX, centerY);
    }

    /// <summary>
    /// Calculates the final rotation for a symbol based on its own rotation, alignment, and map rotation.
    /// </summary>
    /// <param name="rotation">The symbol's base rotation.</param>
    /// <param name="alignment">The rotation alignment (Map or Viewport).</param>
    /// <param name="tangent">The tangent angle of the path or map rotation.</param>
    /// <param name="keepUpright">Whether to keep the symbol upright.</param>
    /// <returns>The final rotation in degrees.</returns>
    private static float CalcRotation(float rotation, MapAlignment alignment, double tangent, bool keepUpright)
    {
        var result = -rotation;
        result -= (float)(alignment is MapAlignment.Map or MapAlignment.Auto ? tangent : 0.0);
        result %= 360;

        if (keepUpright && result is > 90 and < 270)
        {
            result -= 180;
        }

        if (keepUpright && result is < -90 and > -270)
        {
            result += 180;
        }

        return result;
    }
}
