using System.Diagnostics;
using System.Globalization;
using NetTopologySuite.Features;
using VecTiles.Common.Enums;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Renderers.Common.Interfaces;

namespace VecTiles.Renderers.Common;

/// <summary>
/// A renderer, that converts data from different tile sources with the given styles
/// to a ReneredTile
/// </summary>
public class Renderer
{
    IEnumerable<KeyValuePair<string, ITileDataSource>> _sources;
    IEnumerable<ILayerStyle> _styles;
    IRenderFactory _renderFactory;

    // Optional hook that makes sure the rendered tile of an overzoom
    // ancestor exists in the tile cache of the tile source before the
    // renderer skips the geometry of an overzoom child (the drawing takes
    // the geometry from the rendered ancestor). Null when the caller does
    // not use ancestor geometry: the tiles are then always rendered fully.
    private readonly Func<Tile, Task<bool>>? _renderAncestor;

    /// <summary>
    /// Create renderer
    /// </summary>
    /// <param name="sources">Tile sources to use for data</param>
    /// <param name="styles">Tile styles to use to render </param>
    /// <param name="renderFactory">Factory to render tile styles</param>
    /// <param name="renderAncestor">
    /// Optional: makes sure the rendered tile of the given overzoom ancestor
    /// exists in the tile cache (returns false when it could not be
    /// rendered). When given, overzoom children skip the geometry layers
    /// that the rendered ancestor already provides (see
    /// <see cref="RenderedTile.GeometryFromAncestors"/>), so the expensive
    /// tessellation happens once per ancestor instead of per child tile.
    /// </param>
    public Renderer(IEnumerable<KeyValuePair<string, ITileDataSource>> sources, IEnumerable<ILayerStyle> styles,
        IRenderFactory renderFactory, Func<Tile, Task<bool>>? renderAncestor = null)
    {
        _sources = sources;
        _styles = styles;
        _renderFactory = renderFactory;
        _renderAncestor = renderAncestor;
    }

    /// <summary>
    /// Renders the given tile with all visible styles and their sources and
    /// returns the resulting rendered tile. Returns null when no source
    /// provides data for the tile or no style produces content.
    /// </summary>
    /// <param name="tile">Tile to render.</param>
    /// <returns>The rendered tile, or null when there is nothing to render.</returns>
    public async Task<IRenderedTile?> Render(Tile tile)
    {
        var rawTiles = new Dictionary<string, object?>();
        // The sources whose data for this tile was derived from an ancestor
        // (overzoom) and whose ancestor rendered tile exists: their geometry
        // layers visible at the ancestor zoom are not rendered into this
        // tile, the drawing takes them from the ancestor rendered tile
        var overzoomSources = new Dictionary<string, int>(StringComparer.Ordinal);
        var visibleStyles = _styles.Where(s => IsVisible(tile.Zoom, s)).ToList();
        var visibleSources = visibleStyles.Select(s => s.Source)
            .Where(s => s != "")
            .Distinct()
            .ToList();

        // Get tiles from all sources
        foreach (var source in _sources)
        {
            if (!visibleSources.Contains(source.Key))
            {
                continue;
            }

            switch (source.Value.SourceType)
            {
                case SourceType.Raster:
                    var binaryTileData = await source.Value.GetTileAsync(tile);
                    if (binaryTileData != null)
                    {
                        rawTiles.Add(source.Key.ToLower(CultureInfo.InvariantCulture), binaryTileData);
                    }
                    break;
                case SourceType.Vector:
                    var tileData = await ((IVectorTileDataSource)source.Value).GetVectorTileAsync(tile);
                    if (tileData != null)
                    {
                        var sourceKey = source.Key.ToLower(CultureInfo.InvariantCulture);
                        rawTiles.Add(sourceKey, tileData);

                        // Overzoom: the data comes from the ancestor tile in
                        // tileData.ProvidedTile. When the caller can render
                        // the ancestor (its rendered tile carries the
                        // geometry of every style layer visible at the
                        // ancestor zoom), the geometry layers visible there
                        // are skipped for this child tile
                        var provided = tileData.ProvidedTile;
                        if (provided != null && provided.Zoom < tile.Zoom && _renderAncestor != null)
                        {
                            if (await _renderAncestor(provided))
                            {
                                overzoomSources[sourceKey] = provided.Zoom;
                            }
                        }
                    }
                    break;
            }
        }

        if (rawTiles.Count == 0)
        {
            // We have no tile information, so don't render the tile
            return null;
        }

        var renderedTile = new RenderedTile(tile);
        var context = new EvaluationContext(tile.Zoom);
        var hasContent = false;

        // Create rendered tile style after style. The index into the full
        // (unfiltered) style list travels with every entry, so the drawing
        // can restore the style file order across tiles that miss entries
        // (styles without data in the tile produce no entry)
        var orderedStyles = _styles.ToList();

        foreach (var styleIndexPair in orderedStyles
            .Select((style, index) => (style, index))
            .Where(pair => IsVisible(tile.Zoom, pair.style)))
        {
            var style = styleIndexPair.style;
            var order = styleIndexPair.index;

            switch (style.StyleType)
            {
                case LayerStyleType.Background:
                    RenderAsBackground(renderedTile, context, style, _renderFactory, order);
                    break;
                case LayerStyleType.Raster:
                    if (rawTiles.TryGetValue(style.Source.ToLower(CultureInfo.InvariantCulture), out var rasterData))
                    {
                        if (rasterData is null)
                        {
                            continue;
                        }
                        RenderTileAsRaster(renderedTile, context, (byte[])rasterData, style, _renderFactory, order);
                        hasContent = true;
                    }
                    break;
                case LayerStyleType.Fill:
                    if (rawTiles.TryGetValue(style.Source.ToLower(CultureInfo.InvariantCulture), out var fillData))
                    {
                        if (fillData is null)
                        {
                            continue;
                        }
                        if (GeometryComesFromAncestor(overzoomSources, style, (VectorTile)fillData))
                        {
                            continue;
                        }
                        RenderTilePartAsVectorFill(renderedTile, context, (VectorTile)fillData, style, _renderFactory, order);
                        hasContent = true;
                    }
                    break;
                case LayerStyleType.Line:
                    if (rawTiles.TryGetValue(style.Source.ToLower(CultureInfo.InvariantCulture), out var lineData))
                    {
                        if (lineData is null)
                        {
                            continue;
                        }
                        if (GeometryComesFromAncestor(overzoomSources, style, (VectorTile)lineData))
                        {
                            continue;
                        }
                        RenderTilePartAsVectorLine(renderedTile, context, (VectorTile)lineData, style, _renderFactory, order);
                        hasContent = true;
                    }
                    break;
                case LayerStyleType.Circle:
                    if (rawTiles.TryGetValue(style.Source.ToLower(CultureInfo.InvariantCulture), out var circleData))
                    {
                        if (circleData is null)
                        {
                            continue;
                        }
                        if (GeometryComesFromAncestor(overzoomSources, style, (VectorTile)circleData))
                        {
                            continue;
                        }
                        RenderTilePartAsVectorCircle(renderedTile, context, (VectorTile)circleData, style, _renderFactory, order);
                        hasContent = true;
                    }
                    break;
                case LayerStyleType.Symbol:
                    if (rawTiles.TryGetValue(style.Source.ToLower(CultureInfo.InvariantCulture), out var symbolData))
                    {
                        if (symbolData is null)
                        {
                            continue;
                        }
                        RenderTilePartAsSymbol(renderedTile, tile, context, (VectorTile)symbolData, style, _renderFactory, order);
                        hasContent = true;
                    }
                    break;
                case LayerStyleType.FillExtrusion:
                case LayerStyleType.Unknown:
                    break;
                default:
                    throw new NotImplementedException($"Style with type '{style.StyleType}' is unknown");
            }
        }

        // Only return rendered tile when it contains more than background.
        // An overzoom child whose ancestor geometry was skipped is returned
        // in any case: the drawing resolves its geometry from the ancestor
        // rendered tile, so the tile must exist in the view even when it
        // carries only symbols (and background)
        renderedTile.GeometryFromAncestors = overzoomSources.Count > 0;
        return hasContent || overzoomSources.Count > 0 ? renderedTile : null;
    }

    /// <summary>
    /// Whether the geometry of the given style layer is not rendered into
    /// this tile because the tile is an overzoom child whose rendered
    /// ancestor tile provides it: the ancestor carries the layer when the
    /// layer is visible at the zoom of the provided data (layers that only
    /// became visible above that zoom are rendered into the child as usual).
    /// </summary>
    private static bool GeometryComesFromAncestor(Dictionary<string, int> overzoomSources, ILayerStyle style, VectorTile data)
    {
        if (data.ProvidedTile is not { } provided)
        {
            return false;
        }

        if (!overzoomSources.TryGetValue(style.Source.ToLower(CultureInfo.InvariantCulture), out var providedZoom) ||
            providedZoom != provided.Zoom)
        {
            return false;
        }

        return IsVisible(provided.Zoom, style);
    }

    private static void RenderAsBackground(IRenderedTile renderedTile, EvaluationContext context, ILayerStyle style, IRenderFactory renderFactory, int order)
    {
        var allocStart = GC.GetAllocatedBytesForCurrentThread();
        renderedTile.Layers.Add(new RenderedGeometryLayer(style.Name,
            renderFactory.CreateBackgroundLayer(style), style.MinZoom, style.MaxZoom, order, style));
        FetchAllocProbe.Add(ref FetchAllocProbe.CreateLayer,
            GC.GetAllocatedBytesForCurrentThread() - allocStart);
    }

    private static void RenderTileAsRaster(IRenderedTile renderedTile, EvaluationContext context, byte[] data, ILayerStyle style, IRenderFactory renderFactory, int order)
    {
        if (data == null || data.Length == 0)
        {
            throw new ArgumentException("Image data is empty", nameof(data));
        }

        var allocStart = GC.GetAllocatedBytesForCurrentThread();
        renderedTile.Layers.Add(new RenderedGeometryLayer(style.Name, renderFactory.CreateRasterLayer(style, data),
            style.MinZoom, style.MaxZoom, order, style));
        FetchAllocProbe.Add(ref FetchAllocProbe.CreateLayer,
            GC.GetAllocatedBytesForCurrentThread() - allocStart);
    }

    private static void RenderTilePartAsVectorFill(IRenderedTile renderedTile, EvaluationContext context, VectorTile data, ILayerStyle style, IRenderFactory renderFactory, int order)
    {
        if (!ExtractFeatures(data, style, context, out var features))
        {
            return;
        }

        var allocStart = GC.GetAllocatedBytesForCurrentThread();
        var renderer = renderFactory.CreateVectorFillLayer(style, context, features!);
        if (renderer is not null)
        {
            renderedTile.Layers.Add(new RenderedGeometryLayer(style.Name,
                renderer, style.MinZoom, style.MaxZoom, order, style));
        }
        FetchAllocProbe.Add(ref FetchAllocProbe.CreateLayer,
            GC.GetAllocatedBytesForCurrentThread() - allocStart);
    }

    private static void RenderTilePartAsVectorLine(IRenderedTile renderedTile, EvaluationContext context, VectorTile data, ILayerStyle style, IRenderFactory renderFactory, int order)
    {
        if (!ExtractFeatures(data, style, context, out var features))
        {
            return;
        }

        var allocStart = GC.GetAllocatedBytesForCurrentThread();
        var renderer = renderFactory.CreateVectorLineLayer(style, context, features!);
        if (renderer is not null)
        {
            renderedTile.Layers.Add(new RenderedGeometryLayer(style.Name,
                renderer, style.MinZoom, style.MaxZoom, order, style));
        }
        FetchAllocProbe.Add(ref FetchAllocProbe.CreateLayer,
            GC.GetAllocatedBytesForCurrentThread() - allocStart);
    }

    private static void RenderTilePartAsVectorCircle(IRenderedTile renderedTile, EvaluationContext context, VectorTile data, ILayerStyle style, IRenderFactory renderFactory, int order)
    {
        if (!ExtractFeatures(data, style, context, out var features))
        {
            return;
        }

        var allocStart = GC.GetAllocatedBytesForCurrentThread();
        var renderer = renderFactory.CreateVectorCircleLayer(style, context, features!);
        if (renderer is not null)
        {
            renderedTile.Layers.Add(new RenderedGeometryLayer(style.Name,
                renderer, style.MinZoom, style.MaxZoom, order, style));
        }
        FetchAllocProbe.Add(ref FetchAllocProbe.CreateLayer,
            GC.GetAllocatedBytesForCurrentThread() - allocStart);
    }

    private static void RenderTilePartAsSymbol(IRenderedTile renderedTile, Tile tile, EvaluationContext context, VectorTile data, ILayerStyle style, IRenderFactory renderFactory, int order)
    {
        var symbols = new List<ISymbol>();

        if (!ExtractFeatures(data, style, context, out var features))
        {
            // Add SymbolLayer, even if it contains no symbols
            renderedTile.Layers.Add(new RenderedSymbolLayer(style.Name, new SymbolLayer(symbols), style.MinZoom, style.MaxZoom, order, style));
            return;
        }

        var symbolAllocStart = GC.GetAllocatedBytesForCurrentThread();
        foreach (var feature in features!)
        {
            try
            {
                var symbol = renderFactory.CreateSymbol(tile, style, context, feature);

                if (symbol != null)
                {
                    symbols.Add(symbol);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // A symbol feature with attributes the style cannot consume (e.g. a missing
                // attribute the style references) must not prevent the rendering of the whole
                // tile: the feature is skipped
                Debug.WriteLine($"Skipping symbol feature of style '{style.Name}' at tile {tile}: {exception.Message}");
            }
        }
        FetchAllocProbe.Add(ref FetchAllocProbe.Symbols,
            GC.GetAllocatedBytesForCurrentThread() - symbolAllocStart);

        renderedTile.Layers.Add(new RenderedSymbolLayer(style.Name, new SymbolLayer(symbols), style.MinZoom, style.MaxZoom, order, style));
    }

    private static bool IsVisible(int zoom, ILayerStyle style)
    {
        // Only filter by zoom range here, not by visibility.
        // Visibility is checked at draw time in RenderedTileLayerRenderer,
        // so toggling a layer on/off does not require re-tessellation.
        // Unset zoom values are per default -1. So, if zoom value is bigger than -1 it is set by style file.
        if (style.MinZoom > -1 && style.MinZoom > zoom)
        {
            return false;
        }
        if (style.MaxZoom > -1 && style.MaxZoom <= zoom)
        {
            return false;
        }

        return true;
    }

    private static bool ExtractFeatures(VectorTile data, ILayerStyle style, EvaluationContext context, out IReadOnlyList<IFeature> features)
    {
        // Measured on the fetch thread: ExtractFeatures is a synchronous span
        var allocStart = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            return ExtractFeaturesCore(data, style, context, out features);
        }
        finally
        {
            FetchAllocProbe.Add(ref FetchAllocProbe.Extract,
                GC.GetAllocatedBytesForCurrentThread() - allocStart);
        }
    }

    private static bool ExtractFeaturesCore(VectorTile data, ILayerStyle style, EvaluationContext context, out IReadOnlyList<IFeature> features)
    {
        var layer = data.Layers.FirstOrDefault(l => string.Equals(l.Name, style.SourceLayer, StringComparison.Ordinal));

        if (layer == null)
        {
            features = Array.Empty<IFeature>();
            return false;
        }

        var filter = style.Filter;
        var source = layer.Features;
        List<IFeature>? result = null;

        for (var i = 0; i < source.Count; i++)
        {
            var f = source[i];
            if (filter.Evaluate(context.WithFeature(f)) is true)
            {
                (result ??= new List<IFeature>()).Add(f);
            }
        }

        if (result == null)
        {
            features = Array.Empty<IFeature>();
            return false;
        }

        features = result;

        return true;
    }
}
