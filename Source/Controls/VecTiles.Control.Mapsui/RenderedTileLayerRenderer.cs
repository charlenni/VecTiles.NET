using BruTile;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Layers;
using Mapsui.Rendering;
using Mapsui.Tiling.Extensions;
using NetTopologySuite.Index.Quadtree;
using SkiaSharp;
using System.Diagnostics;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Controls.Mapsui.Extensions;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia;
using VecTiles.Renderers.Skia.Primitives;
using VecTiles.Styles.MapLibre;

namespace VecTiles.Controls.Mapsui;

/// <summary>
/// Draws a <see cref="RenderedTileLayer"/>: style layer by style layer, in
/// the order the style file lists them — for every style layer at first its
/// geometry over all visible tiles, right afterwards its placed symbols (so
/// the background of one tile cannot overpaint the lines of the neighboring
/// tile, and a symbol of a style layer never lands on top of the geometry of
/// a later style layer). Layers with visibility none or outside
/// minzoom/maxzoom of the drawn zoom are skipped. The symbols are only drawn
/// when a placement result exists (the placement runs in the background and
/// triggers a redraw when its result is ready).
/// </summary>
public static class RenderedTileLayerRenderer
{

    private static readonly SKRect TileRect = new(0, 0, 512, 512);

    /// <summary>
    /// Culling margin around the screen rect, in canonical placement pixels.
    /// Covers labels whose text extends beyond their anchor (wide street
    /// names); it stays far below the tile size, so the ring entries of the
    /// padded placement extent are still culled.
    /// </summary>
    internal const float SymbolCullMargin = 256f;

    /// <summary>
    /// Raised once per rendered frame with the fractional zoom level of the
    /// viewport. Debug hook for frame timing measurements: Mapsui records
    /// the drawing time of a frame after the frame is done, so at redraw
    /// time the last recorded time belongs to the previous frame.
    /// </summary>
    public static event Action<double>? FrameRendered;

    /// <summary>
    /// Draws the layer onto the specified canvas.
    /// </summary>
    /// <param name="canvas">The Skia canvas to draw on.</param>
    /// <param name="viewport">The current viewport.</param>
    /// <param name="layer">The layer to render.</param>
    /// <param name="renderService">The render service (unused).</param>
    public static void Draw(SKCanvas canvas, Viewport viewport, ILayer layer, RenderService renderService)
    {
        if (layer is not RenderedTileLayer renderedLayer)
        {
            return;
        }

        FrameRendered?.Invoke(viewport.Resolution.ToZoomLevel());

        var schema = renderedLayer.TileSource.Schema;

        // The screen extent of the tiles (the bounding box of the four
        // screen corners, so rotated viewports are covered) and the extent
        // for the placement: one tile ring around the screen, so that a
        // slight panning does not change the tile set of the placement and
        // most of the symbols stay where they are
        var screenExtent = GetExtentOfTilesOnScreen(viewport);
        var tileWorldSize = 512.0 * viewport.Resolution;
        var placementExtent = screenExtent.Grow(tileWorldSize);

        // Snap the zoom level to the canonical integer level: computing the
        // zoom from the resolution is subject to rounding (a canonical
        // resolution can evaluate to 19 - 1e-14), which would push the whole
        // placement onto the next lower level. The snap epsilon is far below
        // any perceivable zoom difference (one zoom unit = resolution / 2).
        var zoomLevel = (int)Math.Floor(viewport.Resolution.ToZoomLevel() + 1e-6);
        var rotation = -viewport.Rotation;

        // Placement is a function of the integer zoom only: all measurements,
        // candidate positions and collision boxes are computed in the canonical
        // screen space of the integer zoom level, so labels keep their anchors
        // while zooming instead of running along their lines.
        var placementScale = (float)(zoomLevel.ToResolution() / viewport.Resolution);

        // Style sizes (text-size, spacing, ...) follow the fractional zoom of
        // the viewport, so icons and text keep the size the style gives them
        // at the current zoom like before; only the placement is frozen.
        var drawContext = new EvaluationContext((float)viewport.Resolution.ToZoomLevel(), 1f, (float)viewport.Rotation);

        // The placement pass runs without rotation in the unrotated viewport
        // (rotation 0): map-oriented symbols only depend on their own
        // rotation, viewport-oriented symbols get rotation-safe envelopes.
        var context = new EvaluationContext(zoomLevel);

        // Unrotated projection of the current viewport: same center, size and
        // resolution, but rotation 0
        var center = viewport.ScreenToWorld(viewport.Width / 2, viewport.Height / 2);
        var placementViewport = new Viewport(center.X, center.Y, viewport.Resolution, 0, viewport.Width, viewport.Height);

        // Converts world coordinates into the unrotated canonical placement space
        Func<double, double, (double, double)> placementWorldToScreen =
            (x, y) =>
            {
                var p = placementViewport.WorldToScreen(x, y);
                return (p.X / placementScale, p.Y / placementScale);
            };

        // Converts world coordinates into the real screen space used for drawing
        Func<double, double, (double, double)> drawWorldToScreen =
            (x, y) =>
            {
                var p = viewport.WorldToScreen(x, y);
                return (p.X, p.Y);
            };

        var screenTileInfos = schema.GetTileInfos(screenExtent, viewport.Resolution);

        if (!screenTileInfos.Any())
        {
            // No tiles are visible on screen: keep the last fully drawn frame
            // on the screen (not the cleared canvas), e.g. while zooming out
            // and the bigger tiles of the new view have not arrived yet. The
            // live tiles of the previous zoom level are preferred: the
            // mapped raster frame would over-scale the roads (zoom flash)
            if (!TryDrawZoomTransitionUnderlay(renderedLayer, canvas, viewport, screenExtent,
                    rotation, drawContext, placementWorldToScreen, drawWorldToScreen, placementScale, context))
            {
                renderedLayer.DrawRetainedGeometryFrame(canvas, viewport);
            }

            return;
        }

        var placementTileInfos = schema.GetTileInfos(placementExtent, viewport.Resolution).ToArray();

        // Updates the placement service with the current view and returns the
        // (possibly empty) placement result together with the arrived tiles:
        // the center of the viewport is the world center of the (unrotated)
        // viewport, so tiles near the center are fetched first
        var probeUpdate = Stopwatch.StartNew();
        var updateAllocStart = FrameTimingProbe.ThreadAllocatedBytes();
        // Visible rect in canonical placement pixels (screen plus culling
        // margin); limits the holdover revalidation of a zoom change to the
        // entries that can be visible at all (see SymbolCullMargin)
        var holdoverCullRect = new SKRect(-SymbolCullMargin, -SymbolCullMargin,
            (float)(viewport.Width / placementScale) + SymbolCullMargin,
            (float)(viewport.Height / placementScale) + SymbolCullMargin);
        var view = renderedLayer.Update(placementTileInfos, zoomLevel, placementWorldToScreen,
            (center.X, center.Y), screenTileInfos.ToArray(), holdoverCullRect);
        FrameTimingProbe.Update += probeUpdate.ElapsedTicks;
        FrameTimingProbe.UpdateAlloc += FrameTimingProbe.ThreadAllocatedBytes() - updateAllocStart;

        // Symbol crossfade: when the holdover of the previous zoom was
        // replaced by the finished placement of this zoom, the old symbols
        // fade out while the new ones fade in (frame key and drawing below
        // depend on the fade state, so every fade frame rasterizes fresh)
        var placementFade = renderedLayer.GetPlacementFade(view.Placement);

        // Mapsui scales the screen canvas by the pixel density (logical px *
        // density = device px). The offscreen frame must be rasterized in
        // device pixels at the same scale, so the blit is 1:1 in device
        // pixels and the content is not resampled (resampling would blur it)
        var matrix = canvas.TotalMatrix;
        var densityX = matrix.ScaleX;
        var densityY = matrix.ScaleY;
        if (densityX <= 0 || densityY <= 0 || float.IsNaN(densityX) || float.IsNaN(densityY))
        {
            densityX = 1;
            densityY = 1;
        }

        // The scale the canvas content is presented with: the canvas matrix
        // does not carry it on all platforms (Uno records the drawing in
        // logical units and applies the display scale when it replays the
        // recording), so Mapsui reports the display scale separately
        // (RenderService.PixelDensity). The offscreen frames must be
        // rasterized at that scale, so the blit is 1:1 after the
        // presentation instead of being stretched (blurry)
        var pixelDensity = (float)renderService.PixelDensity;
        if (pixelDensity > densityX)
        {
            densityX = pixelDensity;
        }

        if (pixelDensity > densityY)
        {
            densityY = pixelDensity;
        }

        // The device space rect the viewport maps to: the blit target of the
        // offscreen frame (the canvas matrix is reset for the blit, so it is
        // not applied twice)
        var topLeft = matrix.MapPoint(0, 0);
        var bottomRight = matrix.MapPoint((float)viewport.Width, (float)viewport.Height);
        var destRect = new SKRect(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);

        // Fast path for unchanged frames: when the viewport, the tile set and
        // the placement result are the same as in the last drawn frame (e.g.
        // another layer has triggered a redraw, or the widgets draw again),
        // the retained frame is blitted instead of rasterizing the whole
        // style layer drawing again (this also makes the frame stable while
        // the placement runs). Update always returns a new PlacementView, so
        // the key is built from its content: the placement result reference
        // (the placement service hands out the same instance while nothing
        // changed) and a hash over the tile ids of the view.
        ulong tilesKey = 14695981039346656037;
        foreach (var tileInView in view.Tiles)
        {
            tilesKey = (tilesKey ^ tileInView.Tile.Tile.Id) * 1099511628211;
        }

        // Check if any style has a dirty flag set. If so, increment the content
        // version so the frame key changes and the retained frame is not reused.
        // Styles are collected from the tile source via IStyleProvider,
        // because view.Tiles only contains symbol tiles, not geometry tiles.
        var allStyles = (renderedLayer.TileSource as IStyleProvider)?.Styles
            ?.Where(s => s is LayerStyle)
            .Cast<LayerStyle>()
            .ToList() ?? [];

        bool anyDirty = allStyles.Any(s =>
            s.Layout.DirtyState != StyleDirtyState.Clean ||
            s.Paint.DirtyState != StyleDirtyState.Clean);

        if (anyDirty)
        {
            renderedLayer.IncrementContentVersion();
            foreach (var s in allStyles)
            {
                s.Layout.ClearDirty();
                s.Paint.ClearDirty();
            }
        }

        object frameKey = (view.Placement, tilesKey, viewport.CenterX, viewport.CenterY,
            viewport.Resolution, viewport.Rotation, viewport.Width, viewport.Height,
            destRect, zoomLevel, placementFade.Old, (byte)Math.Round(placementFade.OldAlpha * 255),
            // The frame density changes the pixel size of the frame (a moved
            // window on a screen with a different rasterization scale must not
            // reuse the frame rasterized for the old scale)
            densityX, densityY,
            // The border flags change the content of the frame: without them
            // a toggled checkbox would still blit the rasterized old frame
            renderedLayer.ShowValidBorders,
            // Arrived tiles change the drawn content while the tile ids of
            // the view stay the same (an overzoom ancestor supplies the
            // geometry of its children only from its arrival on)
            renderedLayer.ContentVersion);
        if (renderedLayer.TryReuseFrame(frameKey, canvas))
        {
            FrameTimingProbe.Path = "reused";
            return;
        }

        // The tiles of the view that really intersect the screen: the
        // placement runs over the padded tile set, the drawing does not have
        // to draw the tiles of the padding ring (their geometry is off screen)
        // — the tiles are drawn in tile id order. Computed once per frame and
        // passed to the style layer draws (also the geometry plan, so its
        // cache lookups and reference pins run once per frame, not per pass)
        var tiles = view.Tiles
            .Where(t => t.Info.Extent.Intersects(screenExtent))
            .OrderBy(t => t.Tile.Tile.Id)
            .ToList();

        // The geometry sources of the frame: overzoom children carry no
        // vector geometry of their own, their fill/line/circle layers come
        // from the nearest cached ancestor with rendered geometry (resolved
        // once per ancestor, not per child). Resolved ancestors are touched
        // in the tile cache (kept from eviction while visible); a child with
        // no cached ancestor at all schedules the async fetch of its parent
        // tile, which re-ensures the rendered ancestor and repaints. The
        // plan owns the cache references of the ancestors and is disposed at
        // the end of the draw
        var probePlan = Stopwatch.StartNew();
        var planAllocStart = FrameTimingProbe.ThreadAllocatedBytes();
        using var geometryPlan = OverzoomGeometryPlan.Build(tiles, renderedLayer.TileSource.FindRenderedTile,
            renderedLayer.TileSource.TouchRenderedTile, renderedLayer.ScheduleAncestorFetch);
        FrameTimingProbe.Plan += probePlan.ElapsedTicks;
        FrameTimingProbe.PlanAlloc += FrameTimingProbe.ThreadAllocatedBytes() - planAllocStart;
        // Whether the geometry sources cover the screen: an overzoom ancestor
        // usually spans the whole screen, so the transition underlay would
        // only repaint the same content the main draw paints anyway (the
        // underlay is the most expensive duplication of the frame — the
        // ancestor geometry drawn twice, at the drawn zoom's style widths)
        var underlayCovered = GeometrySourcesCoverScreen(geometryPlan.Sources, screenExtent);

        // The view may have no tile at all (the placement extent contains
        // tile infos, but none of them has arrived yet): keep the last
        // fully drawn geometry on the screen and draw the placed symbols on
        // top of it, so the labels do not disappear at the start of a zoom
        // change
        if (tiles.Count == 0)
        {
            FrameTimingProbe.Path = "notiles";
            // The live tiles of the previous zoom level fill the background
            // (preferred over the mapped raster frame, see the transition
            // underlay), the placed symbols are drawn on top of it
            if (!TryDrawZoomTransitionUnderlay(renderedLayer, canvas, viewport, screenExtent,
                    rotation, drawContext, placementWorldToScreen, drawWorldToScreen, placementScale, context))
            {
                renderedLayer.DrawRetainedGeometryFrame(canvas, viewport);
            }

            DrawInStyleLayerOrder(canvas, viewport, view, screenExtent, rotation, renderedLayer,
                drawContext, placementWorldToScreen, drawWorldToScreen, placementScale, context,
                fadeOutPlacement: placementFade.Old, fadeOutAlpha: placementFade.OldAlpha,
                fadeInAlpha: placementFade.NewAlpha, tiles: tiles, geometryPlan: geometryPlan);
            return;
        }

        // A pan or zoom is running (the viewport changed since the previous
        // draw): draw directly onto the screen canvas, which is fast. One
        // Skia paint is presented atomically, so no intermediate state of
        // this single draw is visible — and the CPU-rasterized offscreen
        // frame of an interactive draw would fall far behind the frame rate
        // of the direct draw. A stable viewport with new content (the
        // placement completed, a tile arrived, only the widgets repainted)
        // is rasterized offscreen instead: the map content switch happens in
        // one atomic blit and the frame is retained afterwards.
        if (renderedLayer.ViewportEqualsLastDraw((viewport.CenterX, viewport.CenterY,
                viewport.Resolution, viewport.Rotation, viewport.Width, viewport.Height, destRect)))
        {
            FrameTimingProbe.Path = "stable";
            var width = (int)Math.Round(viewport.Width * densityX);
            var height = (int)Math.Round(viewport.Height * densityY);
            if (width > 0 && height > 0)
            {
                // When the screen canvas is GPU backed, create the offscreen
                // surface in the same GRContext: the drawing and the blit
                // then run on the GPU (the raster fallback keeps tests and
                // non-GPU canvases working)
                var grContext = canvas.Surface?.Context as GRContext;
                var surface = renderedLayer.GetFrameSurface(width, height, grContext);
                surface.Canvas.Clear(SKColors.Transparent);
                surface.Canvas.Save();
                surface.Canvas.Scale(densityX, densityY);
                if (!underlayCovered)
                {
                    DrawFrameUnderlay(renderedLayer, surface.Canvas, viewport, view.Placement.Incomplete,
                        screenExtent, rotation, drawContext, placementWorldToScreen,
                        drawWorldToScreen, placementScale, context);
                }

                DrawInStyleLayerOrder(surface.Canvas, viewport, view, screenExtent, rotation, renderedLayer,
                    drawContext, placementWorldToScreen, drawWorldToScreen, placementScale, context,
                    fadeOutPlacement: placementFade.Old, fadeOutAlpha: placementFade.OldAlpha,
                    fadeInAlpha: placementFade.NewAlpha, tiles: tiles, geometryPlan: geometryPlan);
                surface.Canvas.Restore();

                var frame = surface.Snapshot();
                canvas.Save();
                canvas.ResetMatrix();
                canvas.DrawImage(frame, new SKRect(0, 0, frame.Width, frame.Height), destRect, SKSamplingOptions.Default);
                canvas.Restore();
                renderedLayer.SetRetainedFrame(frame, destRect, frameKey);

                // Second raster pass without symbols: the geometry-only
                // frame is what later fills changed viewports while tiles
                // are missing and no transition view exists (the underlay
                // prefers the live tiles of the transition view, so the
                // geometry-only frame is only needed before the first
                // covering view or after a reset — rasterizing it in every
                // stable frame would double the most expensive part of the
                // frame for a fallback that is almost never drawn). Not
                // refreshed while the crossfade runs: the geometry does not
                // depend on the fade state and the frame of the last stable
                // state is still valid
                if (placementFade.Old == null && !renderedLayer.TryGetTransitionView(out _))
                {
                    surface.Canvas.Clear(SKColors.Transparent);
                    surface.Canvas.Save();
                    surface.Canvas.Scale(densityX, densityY);
                    if (!underlayCovered)
                    {
                        DrawFrameUnderlay(renderedLayer, surface.Canvas, viewport, view.Placement.Incomplete,
                            screenExtent, rotation, drawContext, placementWorldToScreen,
                            drawWorldToScreen, placementScale, context);
                    }

                    DrawInStyleLayerOrder(surface.Canvas, viewport, view, screenExtent, rotation, renderedLayer,
                        drawContext, placementWorldToScreen, drawWorldToScreen, placementScale, context,
                        drawSymbols: false, tiles: tiles, geometryPlan: geometryPlan);
                    surface.Canvas.Restore();

                    var geometryFrame = surface.Snapshot();
                    renderedLayer.SetRetainedGeometryFrame(geometryFrame, destRect, viewport);
                }
            }

            return;
        }

        // While the tile set of the view is incomplete (e.g. the tiles of a
        // new zoom level are still arriving), the retained frame of the
        // previous view is drawn first, mapped into the current viewport:
        // the not yet arrived tile areas show the old map content scaled to
        // the new view (pixelated, but the image never falls back to a
        // cleared background and does not flicker). Skipped when the
        // geometry sources of the frame already cover the screen (the
        // overzoom ancestors usually do): the underlay would only repaint
        // the same content
        FrameTimingProbe.Path = "live";
        if (!underlayCovered)
        {
            DrawFrameUnderlay(renderedLayer, canvas, viewport, view.Placement.Incomplete,
                screenExtent, rotation, drawContext, placementWorldToScreen,
                drawWorldToScreen, placementScale, context);
        }

        DrawInStyleLayerOrder(canvas, viewport, view, screenExtent, rotation, renderedLayer,
            drawContext, placementWorldToScreen, drawWorldToScreen, placementScale, context,
            fadeOutPlacement: placementFade.Old, fadeOutAlpha: placementFade.OldAlpha,
            fadeInAlpha: placementFade.NewAlpha, tiles: tiles, geometryPlan: geometryPlan);
    }

    /// <summary>
    /// Whether the tile extents of the geometry sources cover the screen
    /// extent. An overzoom ancestor usually spans the whole screen, so the
    /// transition underlay (which paints the same ancestor content at the
    /// transform of the previous view) would be pure overdraw and can be
    /// skipped. Exact containment test: the source rects are subtracted from
    /// the screen rect piece by piece; uncovered pieces remain.
    /// </summary>
    internal static bool GeometrySourcesCoverScreen(IReadOnlyList<GeometryDrawSource> sources,
        BruTile.Extent screenExtent)
    {
        if (sources.Count == 0)
        {
            return false;
        }

        var remaining = new List<BruTile.Extent> { screenExtent };
        foreach (var source in sources)
        {
            var rect = source.Info.Extent;
            var next = new List<BruTile.Extent>();
            foreach (var piece in remaining)
            {
                if (!piece.Intersects(rect))
                {
                    next.Add(piece);
                    continue;
                }

                if (rect.MinX > piece.MinX)
                {
                    next.Add(new BruTile.Extent(piece.MinX, piece.MinY, rect.MinX, piece.MaxY));
                }

                if (rect.MaxX < piece.MaxX)
                {
                    next.Add(new BruTile.Extent(rect.MaxX, piece.MinY, piece.MaxX, piece.MaxY));
                }

                var innerMinX = Math.Max(piece.MinX, rect.MinX);
                var innerMaxX = Math.Min(piece.MaxX, rect.MaxX);
                if (rect.MinY > piece.MinY)
                {
                    next.Add(new BruTile.Extent(innerMinX, piece.MinY, innerMaxX, rect.MinY));
                }

                if (rect.MaxY < piece.MaxY)
                {
                    next.Add(new BruTile.Extent(innerMinX, rect.MaxY, innerMaxX, piece.MaxY));
                }
            }

            remaining = next;
            if (remaining.Count == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Draws the background of a frame whose view is incomplete (tiles of
    /// the view are still missing, e.g. right after a zoom change): first
    /// choice are the live tiles of the transition view (the last view whose
    /// tiles covered the screen), whose world-anchored geometry and style
    /// widths evaluated at the current fractional zoom keep the map
    /// continuous; the mapped raster frame of the last complete draw is the
    /// fallback (cold start without a transition view). Not drawn with a
    /// complete view: the tiles then cover the whole screen and the underlay
    /// would only be overdrawn.
    /// </summary>
    private static void DrawFrameUnderlay(RenderedTileLayer renderedLayer, SKCanvas canvas,
        Viewport viewport, bool incomplete, BruTile.Extent screenExtent, double rotation,
        EvaluationContext drawContext, Func<double, double, (double, double)> placementWorldToScreen,
        Func<double, double, (double, double)> drawWorldToScreen, float placementScale, EvaluationContext context)
    {
        if (!incomplete)
        {
            return;
        }

        var probeUnderlay = Stopwatch.StartNew();
        var underlayAllocStart = FrameTimingProbe.ThreadAllocatedBytes();
        if (!TryDrawZoomTransitionUnderlay(renderedLayer, canvas, viewport, screenExtent,
                rotation, drawContext, placementWorldToScreen, drawWorldToScreen, placementScale, context))
        {
            renderedLayer.DrawRetainedGeometryFrame(canvas, viewport);
        }
        FrameTimingProbe.Underlay += probeUnderlay.ElapsedTicks;
        FrameTimingProbe.UnderlayAlloc += FrameTimingProbe.ThreadAllocatedBytes() - underlayAllocStart;
    }

    /// <summary>
    /// Draws the tiles of the transition view (the last view whose tiles
    /// covered the screen) live onto the canvas as the background of a
    /// transition frame: geometry only, no symbols (the labels of the old
    /// zoom are invalid after the zoom change and are drawn from the
    /// holdover placement on top). Returns false when no transition view
    /// exists, so the caller can fall back to the raster frame.
    /// </summary>
    private static bool TryDrawZoomTransitionUnderlay(RenderedTileLayer renderedLayer, SKCanvas canvas,
        Viewport viewport, BruTile.Extent screenExtent, double rotation,
        EvaluationContext drawContext, Func<double, double, (double, double)> placementWorldToScreen,
        Func<double, double, (double, double)> drawWorldToScreen, float placementScale, EvaluationContext context)
    {
        if (!renderedLayer.TryGetTransitionView(out var transitionView) ||
            transitionView is not { Tiles.Count: > 0 })
        {
            return false;
        }

        DrawInStyleLayerOrder(canvas, viewport,
            new PlacementView(transitionView.Tiles, PlacementResult.Empty()),
            screenExtent, rotation, renderedLayer, drawContext, placementWorldToScreen,
            drawWorldToScreen, placementScale, context, drawSymbols: false);
        return true;
    }

    /// <summary>
    /// Draws one single rendered tile (its geometry layers) for the given
    /// tile info, without symbols. Used by the layer drawing (per tile) and
    /// by tests and benchmarks that draw a tile directly.
    /// </summary>
    public static void DrawGeometryTile(SKCanvas canvas, Viewport viewport, TileInfo tileInfo, IRenderedTile renderedTile,
        EvaluationContext? context = null)
    {
        canvas.Save();

        var scale = CreateMatrix(canvas, viewport, ToMRect(tileInfo.Extent));
        var drawContext = new EvaluationContext(ResolutionToZoomLevel(viewport.Resolution), 1f / scale, (float)viewport.Rotation);

        canvas.ClipRect(TileRect);

        foreach (var entry in renderedTile.Layers)
        {
            if (entry is RenderedGeometryLayer geometryLayer)
            {
                geometryLayer.Renderer.Draw(canvas, context ?? drawContext);
            }
        }

        canvas.Restore();
    }

    /// <summary>
    /// Draws the arrived tiles in the order the style file lists the style
    /// layers: for every style layer at first its geometry is drawn over all
    /// visible tiles (so an entry of a later style layer never overpaints the
    /// entries of the earlier style layers of the neighboring tiles), right
    /// afterwards the placed symbols of the same style layer. The symbols are
    /// only drawn when the placement result contains entries for the layer
    /// (the placement runs in the background and triggers a redraw when its
    /// result is ready).
    /// </summary>
    private static void DrawInStyleLayerOrder(SKCanvas canvas, Viewport viewport, PlacementView view,
        BruTile.Extent screenExtent, double rotation, RenderedTileLayer renderedLayer,
        EvaluationContext drawContext,
        Func<double, double, (double, double)> placementWorldToScreen,
        Func<double, double, (double, double)> drawWorldToScreen, float placementScale,
        EvaluationContext context, bool drawSymbols = true,
        PlacementResult? fadeOutPlacement = null, float fadeOutAlpha = 0f, float fadeInAlpha = 1f,
        List<TileInView>? tiles = null, OverzoomGeometryPlan? geometryPlan = null)
    {
        // The actually drawn zoom: the style file zoom entries (minzoom /
        // maxzoom) must be checked against this fractional zoom, not against
        // the tile zoom they were baked at (the tile of a fractional zoom is
        // the nearest neighbor level, which may lie one level above)
        var drawZoom = (float)viewport.Resolution.ToZoomLevel();

        // The tiles of the view that really intersect the screen. Null when
        // the caller did not pass the frame's list (the transition underlay
        // draws its own tile set)
        tiles ??= view.Tiles
            .Where(t => t.Info.Extent.Intersects(screenExtent))
            .OrderBy(t => t.Tile.Tile.Id)
            .ToList();

        // The geometry sources of the frame. Null when the caller passed the
        // frame's plan (built once per frame in Draw): the transition
        // underlay builds its own plan for its tile set
        using var ownedPlan = geometryPlan == null
            ? OverzoomGeometryPlan.Build(tiles, renderedLayer.TileSource.FindRenderedTile,
                renderedLayer.TileSource.TouchRenderedTile, renderedLayer.ScheduleAncestorFetch)
            : null;
        var plan = geometryPlan ?? ownedPlan!;

        // With no intersecting tile there is no geometry to draw, but the
        // geometry-only pass still stops here. The symbol pass continues:
        // at the start of a zoom change no tile of the new zoom has arrived
        // yet and the labels of the holdover/fade keep the map readable
        // while the mapped geometry-only frame fills the background
        if (tiles.Count == 0 && !drawSymbols)
        {
            return;
        }

        // The merged style layer order over all tiles of the view (including
        // the padded ring: a symbol-only layer present in a padding tile
        // still draws its labels at the screen edge). Not every tile carries
        // an entry for every style layer (styles without data produce no
        // entry), so the style file order is taken from the StyleIndex of the
        // entries, not from the first occurrence across the tiles. A style
        // layer is either a geometry or a symbol layer; the kind is recorded
        // alongside, so the drawing skips the pass that has nothing to draw.
        var layerIndex = new Dictionary<string, (int StyleIndex, bool IsGeometry)>();
        foreach (var tileInView in view.Tiles)
        {
            foreach (var entry in tileInView.Tile.Layers)
            {
                var isGeometry = entry is RenderedGeometryLayer;
                if (layerIndex.TryGetValue(entry.Name, out var existing))
                {
                    if (entry.StyleIndex < existing.StyleIndex)
                    {
                        layerIndex[entry.Name] = (entry.StyleIndex, isGeometry || existing.IsGeometry);
                    }
                }
                else
                {
                    layerIndex[entry.Name] = (entry.StyleIndex, isGeometry);
                }
            }
        }

        // The geometry layers of the ancestor sources: an overzoom child
        // carries no vector geometry of its own, so without this merge the
        // geometry style layers would be missing from the drawing order
        foreach (var source in plan.Sources)
        {
            foreach (var entry in source.Tile.Layers)
            {
                if (entry is not RenderedGeometryLayer)
                {
                    continue;
                }

                if (layerIndex.TryGetValue(entry.Name, out var existing))
                {
                    if (entry.StyleIndex < existing.StyleIndex)
                    {
                        layerIndex[entry.Name] = (entry.StyleIndex, true);
                    }
                }
                else
                {
                    layerIndex[entry.Name] = (entry.StyleIndex, true);
                }
            }
        }

        var names = layerIndex.OrderBy(pair => pair.Value.StyleIndex).Select(pair => pair.Key).ToList();

        // Symbol-only style layers that no arrived tile carries: at the very
        // start of a zoom change no tile of the new zoom has arrived yet, so
        // the layer index is empty and the names would only come from the
        // (holdover) placement. Its dictionary preserves the ascending style
        // order, so the missing keys are appended in that order
        if (drawSymbols)
        {
            foreach (var extra in view.Placement.PlacedByLayer.Keys)
            {
                if (!layerIndex.ContainsKey(extra))
                {
                    names.Add(extra);
                }
            }

            if (fadeOutPlacement != null)
            {
                foreach (var extra in fadeOutPlacement.PlacedByLayer.Keys)
                {
                    if (!layerIndex.ContainsKey(extra) && !names.Contains(extra))
                    {
                        names.Add(extra);
                    }
                }
            }
        }

        var tree = new Quadtree<ISymbol>();

        // The layout of the symbols of a placement result was measured in the
        // canonical space of the zoom the result was computed for; normally
        // that is the integer zoom of the view (the passed context), but the
        // holdover of a zoom change was measured in the space of its source
        // zoom, and drawing it with the view context would scale the glyphs
        // by the wrong ratio (one step too small)
        var newLayoutContext = LayoutContextOf(view.Placement, context);
        var oldLayoutContext = fadeOutPlacement is null ? null : LayoutContextOf(fadeOutPlacement, context);

        // The mapsforge draw order (a Mapsforge render theme): the line-symbol
        // icons (e.g. the oneway arrows) are drawn with the ways — below the
        // placed symbols and labels of every style layer, even when their rule
        // comes after the caption rules of the theme (the per-style-layer
        // interleaving below would draw them on top of the captions)
        var mapsforgeDrawOrder = view.Placement.MapsforgeDrawOrder;

        // Entries whose anchor lies far outside the screen cannot be visible.
        // The placement runs over the padded extent (the screen plus one tile
        // ring), so a zoom change hands out a holdover whose off-screen
        // majority would otherwise be drawn every frame. Coordinates are
        // canonical placement pixels: the unrotated screen rect divided by
        // the placement scale.
        var cullMaxX = (float)(viewport.Width / placementScale) + SymbolCullMargin;
        var cullMaxY = (float)(viewport.Height / placementScale) + SymbolCullMargin;
        var cullRect = new SKRect(-SymbolCullMargin, -SymbolCullMargin, cullMaxX, cullMaxY);

        bool IsEntryVisible(PlacementEntry entry)
        {
            return SymbolPlacementEngine.IsEntryVisible(entry, placementWorldToScreen, cullRect);
        }

        void DrawPlacedSymbols(string name, bool onlyLineIcons)
        {
            var newPlaced = view.Placement.PlacedByLayer.TryGetValue(name, out var list) &&
                list.Count > 0 ? list : null;
            var oldPlaced = fadeOutPlacement is not null && fadeOutAlpha > 0 &&
                fadeOutPlacement.PlacedByLayer.TryGetValue(name, out var oldList) &&
                oldList.Count > 0 ? oldList : null;

            if (onlyLineIcons)
            {
                newPlaced = newPlaced is { Count: > 0 } ? newPlaced.Where(IsLineIconEntry).ToList() : null;
                oldPlaced = oldPlaced is { Count: > 0 } ? oldPlaced.Where(IsLineIconEntry).ToList() : null;
            }
            else if (mapsforgeDrawOrder)
            {
                // Not the line-ICON pass: skip the entries the line-icon pass drew
                newPlaced = newPlaced is { Count: > 0 } ? newPlaced.Where(e => !IsLineIconEntry(e)).ToList() : null;
                oldPlaced = oldPlaced is { Count: > 0 } ? oldPlaced.Where(e => !IsLineIconEntry(e)).ToList() : null;
            }

            if (newPlaced == null && oldPlaced == null)
            {
                return;
            }

            if (FindSymbolLayer(view, name) is { } symbolLayer &&
                (!SymbolPlacementEngine.IsVisibleAtZoom((symbolLayer.MinZoom, symbolLayer.MaxZoom), drawZoom) ||
                 symbolLayer.Style is { Visible: false }))
            {
                return;
            }

            if (oldPlaced != null)
            {
                using var oldLayerPaint = new SKPaint
                {
                    Color = SKColors.White.WithAlpha((byte)Math.Round(255 * fadeOutAlpha)),
                };
                canvas.SaveLayer(oldLayerPaint);
                foreach (var entry in oldPlaced)
                {
                    if (!IsEntryVisible(entry))
                    {
                        continue;
                    }

                    DrawPlacementEntry(canvas, viewport, rotation, renderedLayer, drawContext, oldLayoutContext,
                        placementWorldToScreen, drawWorldToScreen, entry, ref tree, cullRect);
                }

                canvas.Restore();
            }

            if (newPlaced != null && fadeInAlpha > 0)
            {
                SKPaint? newLayerPaint = fadeInAlpha < 1
                    ? new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * fadeInAlpha)) }
                    : null;
                if (newLayerPaint != null)
                {
                    canvas.SaveLayer(newLayerPaint);
                }

                foreach (var entry in newPlaced)
                {
                    if (!IsEntryVisible(entry))
                    {
                        continue;
                    }

                    DrawPlacementEntry(canvas, viewport, rotation, renderedLayer, drawContext, newLayoutContext,
                        placementWorldToScreen, drawWorldToScreen, entry, ref tree, cullRect);
                }

                if (newLayerPaint != null)
                {
                    canvas.Restore();
                    newLayerPaint.Dispose();
                }
            }
        }

        foreach (var name in names)
        {
            if (layerIndex.TryGetValue(name, out var layerMeta) && layerMeta.IsGeometry)
            {
                // The geometry of the style layer across the frame: the own
                // entries of the view tiles (regular tiles and the fallback
                // geometry of overzoom children, e.g. layers that only
                // became visible above the zoom of the provided data) plus
                // the entries of the ancestor sources (the vector geometry
                // of overzoom children)
                var items = new List<(RenderedGeometryLayer Layer, TileInfo Info, int Zoom, ulong TileId)>();
                foreach (var tileInView in tiles)
                {
                    if (tileInView.Tile.Layers.FirstOrDefault(e => e is RenderedGeometryLayer && e.Name == name)
                        is not RenderedGeometryLayer geometryLayer)
                    {
                        continue;
                    }

                    if (!SymbolPlacementEngine.IsVisibleAtZoom((geometryLayer.MinZoom, geometryLayer.MaxZoom), drawZoom) ||
                        geometryLayer.Style is { Visible: false })
                    {
                        continue;
                    }

                    items.Add((geometryLayer, tileInView.Info, tileInView.Info.Index.Level, tileInView.Tile.Tile.Id));
                }

                foreach (var source in plan.Sources)
                {
                    if (source.Tile.Layers.FirstOrDefault(e => e is RenderedGeometryLayer && e.Name == name)
                        is not RenderedGeometryLayer ancestorLayer)
                    {
                        continue;
                    }

                    if (!SymbolPlacementEngine.IsVisibleAtZoom((ancestorLayer.MinZoom, ancestorLayer.MaxZoom), drawZoom) ||
                        ancestorLayer.Style is { Visible: false })
                    {
                        continue;
                    }

                    items.Add((ancestorLayer, source.Info, source.Zoom, source.Tile.Tile.Id));
                }

                if (items.Count == 0)
                {
                    continue;
                }

                // Lower zooms first: an ancestor tile covers the areas of its
                // children and is overdrawn by them (per style layer, so the
                // style file order stays intact across the zoom levels)
                items.Sort((a, b) => a.Zoom != b.Zoom
                    ? a.Zoom - b.Zoom
                    : a.TileId.CompareTo(b.TileId));

                foreach (var item in items)
                {
                    // Mixed zoom levels: a lower-zoom source would overdraw
                    // the areas that higher-zoom sources draw in the same
                    // style layer pass (double draw darkens translucent
                    // fills). Its clip is reduced by the tile rects of the
                    // higher-zoom sources of this layer
                    SKPath? clip = null;
                    if (items[^1].Zoom > item.Zoom)
                    {
                        clip = BuildLayerClip(item.Info.Extent, item.Zoom, items);
                    }

                    DrawGeometryLayer(canvas, viewport, item.Info, item.Layer, clip);
                    clip?.Dispose();
                }

                continue;
            }

            // The placed symbols of the same style layer; the layer metadata
            // comes from the tiles the placement read its symbols from, so a
            // layer invisible at the drawn zoom draws no symbols even when
            // the placement placed them at the canonical zoom.
            // Skipped entirely for the geometry-only frame: symbols of an
            // old zoom must never end up inside a frame that is later mapped
            // into a changed viewport (there they would show scaled).
            // While the crossfade runs, the fading-out holdover draws its
            // entries of the same style layer before the current placement,
            // both wrapped in alpha layers
            if (!drawSymbols)
            {
                continue;
            }

            if (mapsforgeDrawOrder)
            {
                // Deferred: the line icons are drawn below all symbols and
                // labels of every style layer, the rest above them (see the
                // passes after the loop)
                continue;
            }

            DrawPlacedSymbols(name, onlyLineIcons: false);
        }

        if (!drawSymbols || !mapsforgeDrawOrder)
        {
            return;
        }

        // The Mapsforge semantics: the line-symbol icons (oneway arrows) are
        // drawn with the ways, before the placed symbols and labels of every
        // style layer; the point symbols and the labels (including the captions
        // along the ways) are drawn afterwards on top. Both passes iterate the
        // style layers in ascending order; a style layer that places both
        // kinds draws its icons in the first pass and its texts in the second
        foreach (var name in names)
        {
            DrawPlacedSymbols(name, onlyLineIcons: true);
        }

        foreach (var name in names)
        {
            DrawPlacedSymbols(name, onlyLineIcons: false);
        }
    }

    /// <summary>
    /// Whether the entry carries only a line icon (an icon repeated along or
    /// placed once on a line without text, e.g. the oneway arrows of a
    /// Mapsforge theme): such entries are drawn with the ways, below the
    /// symbols and labels of every style layer (Mapsforge draw order).
    /// </summary>
    private static bool IsLineIconEntry(PlacementEntry entry)
    {
        return entry.Symbol is LineSymbol { IconSymbol: not null } line && !line.HasText;
    }

    /// <summary>
    /// The evaluation context the layout measurements of the symbols of a
    /// placement result are read with (the font size ratio towards the
    /// drawn font size): normally the integer zoom of the view — the layout
    /// was measured in the canonical space of that zoom — but the holdover
    /// of a zoom change was measured in the canonical space of its source
    /// zoom, so it scales by the ratio towards that zoom (with the view
    /// context the glyphs would render at the layout size: one zoom step
    /// too small).
    /// </summary>
    private static EvaluationContext LayoutContextOf(PlacementResult placement, EvaluationContext viewContext)
    {
        if (placement.IsHoldover && placement.SourceZoomLevel > 0 &&
            placement.SourceZoomLevel != placement.ZoomLevel)
        {
            return new EvaluationContext(placement.SourceZoomLevel);
        }

        return viewContext;
    }

    /// <summary>
    /// Draws one placed entry (point or line symbol) of a placement result
    /// with the drawing settings of the current view; runs no collision
    /// checks and inserts nothing into the tree. The layout context is the
    /// evaluation context of the zoom the layout of the placement result was
    /// measured in (<see cref="LayoutContextOf"/>).
    /// </summary>
    private static void DrawPlacementEntry(SKCanvas canvas, Viewport viewport, double rotation,
        RenderedTileLayer renderedLayer, EvaluationContext drawContext, EvaluationContext context,
        Func<double, double, (double, double)> placementWorldToScreen,
        Func<double, double, (double, double)> drawWorldToScreen, PlacementEntry entry, ref Quadtree<ISymbol> tree,
        SKRect? cullRect = null)
    {
        var probeSymbols = Stopwatch.StartNew();
        var symbolsAllocStart = FrameTimingProbe.ThreadAllocatedBytes();
        FrameTimingProbe.SymbolEntries++;
        if (entry.Symbol is PointSymbol pointSymbol)
        {
            PointSymbolRenderer.Draw(canvas, context, pointSymbol, ref tree,
                placementWorldToScreen, rotation, renderedLayer.ShowValidBorders,
                drawContext, drawWorldToScreen, checkForSpace: false);
        }
        else if (entry.Symbol is LineSymbol lineSymbol)
        {
            LineSymbolRenderer.Draw(canvas, context, lineSymbol, ref tree,
                placementWorldToScreen, rotation, renderedLayer.ShowValidBorders,
                drawContext, drawWorldToScreen, entry.Run!, cullRect);
        }
        FrameTimingProbe.Symbols += probeSymbols.ElapsedTicks;
        FrameTimingProbe.SymbolsAlloc += FrameTimingProbe.ThreadAllocatedBytes() - symbolsAllocStart;
    }

    /// <summary>
    /// The first symbol layer entry with the given name over all tiles of the
    /// view (all tiles carry the same minzoom/maxzoom for a style layer);
    /// null when no tile has such an entry (then the drawing applies no zoom
    /// filter of its own — the placement pass already filtered).
    /// </summary>
    private static RenderedSymbolLayer? FindSymbolLayer(PlacementView view, string name)
    {
        foreach (var tileInView in view.Tiles)
        {
            if (tileInView.Tile.Layers.FirstOrDefault(e => e is RenderedSymbolLayer && e.Name == name)
                is RenderedSymbolLayer symbolLayer)
            {
                return symbolLayer;
            }
        }

        return null;
    }

    /// <summary>
    /// Draws one single geometry layer of a rendered tile with the per-tile
    /// transform, without the other layers of the tile (the style layer by
    /// style layer pass across all tiles calls this per layer). The optional
    /// clip path replaces the plain tile rect clip: it is used to reduce the
    /// tile rect of a lower-zoom geometry source by the areas that
    /// higher-zoom sources draw in the same style layer pass.
    /// </summary>
    private static void DrawGeometryLayer(SKCanvas canvas, Viewport viewport, TileInfo tileInfo,
        RenderedGeometryLayer geometryLayer, SKPath? clip = null)
    {
        var probeGeometry = Stopwatch.StartNew();
        var geometryAllocStart = FrameTimingProbe.ThreadAllocatedBytes();
        canvas.Save();

        var scale = CreateMatrix(canvas, viewport, ToMRect(tileInfo.Extent));
        var drawContext = new EvaluationContext(ResolutionToZoomLevel(viewport.Resolution), 1f / scale, (float)viewport.Rotation);

        if (clip != null)
        {
            canvas.ClipPath(clip, antialias: true);
        }
        else
        {
            canvas.ClipRect(TileRect);
        }

        geometryLayer.Renderer.Draw(canvas, drawContext);

        canvas.Restore();
        FrameTimingProbe.Geometry += probeGeometry.ElapsedTicks;
        FrameTimingProbe.GeometryAlloc += FrameTimingProbe.ThreadAllocatedBytes() - geometryAllocStart;
    }

    /// <summary>
    /// Builds the clip path for one geometry source of a mixed-zoom style
    /// layer pass: the 512x512 tile rect of the source minus the tile rects
    /// of the higher-zoom sources that draw the same style layer (a CCW hole
    /// per rect; the winding fill cancels them out of the outer rect).
    /// Returns null when the source is not the lowest zoom (nothing to cut
    /// out) or no other source lies inside its tile rect.
    /// </summary>
    private static SKPath? BuildLayerClip(BruTile.Extent sourceExtent, int sourceZoom,
        List<(RenderedGeometryLayer Layer, TileInfo Info, int Zoom, ulong TileId)> items)
    {
        SKPathBuilder? builder = null;

        foreach (var other in items)
        {
            if (other.Zoom <= sourceZoom)
            {
                continue;
            }

            var hole = MapIntoTileSpace(other.Info.Extent, sourceExtent);
            if (hole == null)
            {
                continue;
            }

            builder ??= CreateTileRectBuilder();
            builder.AddRect(hole.Value, SKPathDirection.CounterClockwise);
        }

        if (builder is null)
        {
            return null;
        }

        using (builder)
        {
            return builder.Detach();
        }
    }

    /// <summary>
    /// A builder holding only the 512x512 tile rect (clockwise, the base of the
    /// mixed-zoom clip paths).
    /// </summary>
    private static SKPathBuilder CreateTileRectBuilder()
    {
        var builder = new SKPathBuilder { FillType = SKPathFillType.Winding };
        builder.AddRect(TileRect);
        return builder;
    }

    /// <summary>
    /// Maps a world extent into the 512x512 tile space of another (outer)
    /// world extent: tile space y grows southward from the north edge.
    /// Returns null when the inner extent does not lie inside the outer one
    /// (disjoint or only overlapping sources must not cut holes).
    /// </summary>
    internal static SKRect? MapIntoTileSpace(BruTile.Extent inner, BruTile.Extent outer)
    {
        const double epsilon = 1e-9;
        if (inner.MinX < outer.MinX - epsilon || inner.MaxX > outer.MaxX + epsilon ||
            inner.MinY < outer.MinY - epsilon || inner.MaxY > outer.MaxY + epsilon)
        {
            return null;
        }

        var left = (float)((inner.MinX - outer.MinX) / outer.Width * 512f);
        var top = (float)((outer.MaxY - inner.MaxY) / outer.Height * 512f);
        var width = (float)(inner.Width / outer.Width * 512f);
        var height = (float)(inner.Height / outer.Height * 512f);

        return new SKRect(left, top, left + width, top + height);
    }

    /// <summary>
    /// The world extent of the tiles on screen: the bounding box of the four
    /// screen corners, so the tiles of a rotated viewport are covered too.
    /// </summary>
    private static BruTile.Extent GetExtentOfTilesOnScreen(Viewport viewport)
    {
        var point1 = viewport.ScreenToWorld(0, 0);
        var point2 = viewport.ScreenToWorld(viewport.Width, 0);
        var point3 = viewport.ScreenToWorld(0, viewport.Height);
        var point4 = viewport.ScreenToWorld(viewport.Width, viewport.Height);

        var minX = Math.Min(Math.Min(point1.X, point2.X), Math.Min(point3.X, point4.X));
        var minY = Math.Min(Math.Min(point1.Y, point2.Y), Math.Min(point3.Y, point4.Y));
        var maxX = Math.Max(Math.Max(point1.X, point2.X), Math.Max(point3.X, point4.X));
        var maxY = Math.Max(Math.Max(point1.Y, point2.Y), Math.Max(point3.Y, point4.Y));

        return new BruTile.Extent(minX, minY, maxX, maxY);
    }

    private static MRect ToMRect(BruTile.Extent extent)
    {
        var (top, bottom) = extent.MinY > extent.MaxY
            ? (extent.MinY, extent.MaxY)
            : (extent.MaxY, extent.MinY);

        return new MRect(extent.MinX, bottom, extent.MaxX, top);
    }

    /// <summary>
    /// Applies the per-tile transform to the canvas: the canvas draws the
    /// tile in its 512 x 512 raster space afterwards.
    /// </summary>
    private static float CreateMatrix(SKCanvas canvas, Viewport viewport, MRect extent)
    {
        float scale;

        if (viewport.IsRotated() && viewport.Rotation != 0.0)
        {
            var destinationTopLeft = viewport.WorldToScreen(extent.Left, extent.Top);
            var destinationTopRight = viewport.WorldToScreen(extent.Right, extent.Top);

            var dx = destinationTopRight.X - destinationTopLeft.X;
            var dy = destinationTopRight.Y - destinationTopLeft.Y;

            scale = (float)Math.Sqrt(dx * dx + dy * dy) / 512f;

            canvas.Translate((float)destinationTopLeft.X, (float)destinationTopLeft.Y);
            if (viewport.IsRotated())
                canvas.RotateDegrees((float)viewport.Rotation);
            canvas.Scale(scale);
        }
        else
        {
            var destination = viewport.WorldToScreen(extent);

            var scaleX = (float)(destination.Width / 512f);
            var scaleY = (float)(destination.Height / 512f);

            scale = (float)((scaleX + scaleY) / 2.0);

            canvas.Translate((float)destination.Left, (float)destination.Bottom);
            if (viewport.IsRotated())
                canvas.RotateDegrees((float)viewport.Rotation);
            canvas.Scale(scaleX, scaleY);
        }

        return scale;
    }

    private static float ResolutionToZoomLevel(double resolution)
    {
        double initialResolution = 78271.51696402031; // With 512px tiles
        return (float)Math.Log(initialResolution / resolution, 2);
    }
}

/// <summary>
/// Extension methods for <see cref="Extent"/> used by the tile layer renderer.
/// </summary>
internal static class ExtentExtensions
{
    /// <summary>
    /// Grows the extent on all sides by the given amount (world units).
    /// </summary>
    /// <param name="extent">The extent to grow.</param>
    /// <param name="amount">The amount to add on every side.</param>
    /// <returns>The grown extent.</returns>
    public static Extent Grow(this Extent extent, double amount)
    {
        return new Extent(extent.MinX - amount, extent.MinY - amount, extent.MaxX + amount, extent.MaxY + amount);
    }
}
