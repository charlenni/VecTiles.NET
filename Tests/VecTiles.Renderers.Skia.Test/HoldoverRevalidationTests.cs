using BruTile;
using BruTile.Predefined;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Quadtree;
using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Controls.Mapsui;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia;
using VecTiles.Renderers.Skia.Primitives;
using static VecTiles.Renderers.Skia.Test.PlacementServiceTestSupport;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Tests for the re-check of the holdover symbols on a zoom change (see
/// <see cref="SymbolPlacementEngine.RevalidateHoldover"/>): zooming out moves
/// the anchors closer together while the labels keep their pixel size, so
/// every placed symbol that no longer finds space at its anchor must be
/// dropped instead of being drawn overlapping.
/// </summary>
public class HoldoverRevalidationTests
{
    private static readonly Tile Tile = new(0, 0, 14);

    private const int ZoomLevel = 17;

    // Identity converter: world coordinates are used as screen coordinates
    private static (double, double) Identity(double x, double y) => (x, y);

    // Zoom-out converter: every anchor halves its distance to the origin,
    // like one zoom step towards the viewer's content
    private static (double, double) Half(double x, double y) => (x / 2, y / 2);

    private static (double, double) Fifth(double x, double y) => (x / 5, y / 5);

    /// <summary>
    /// A point symbol with only text; the envelope is preset, so no font
    /// measuring is needed. The envelope is relative to the anchor (0, 0).
    /// </summary>
    private static PointSymbol TextSymbol(ulong id, double x, double y, Envelope envelope, double sortOrder = 0)
    {
        return new PointSymbol(Tile, id, new Point(x, y), null,
            new TextPointSymbol(Tile, id, new Point(x, y), $"text-{id}")
            {
                Envelope = envelope,
            })
        {
            SortOrder = sortOrder,
        };
    }

    private static RenderedTile Layer(params (string Name, PointSymbol[] Symbols)[] layers)
    {
        var renderedTile = new RenderedTile(Tile);

        foreach (var (name, symbols) in layers)
        {
            renderedTile.Layers.Add(new RenderedSymbolLayer(name, new SymbolLayer(symbols)));
        }

        return renderedTile;
    }

    /// <summary>
    /// Two labels with free space between them at the placement zoom: after
    /// the zoom-out re-check the anchors are too close, so the label of the
    /// lower style layer is dropped and the label of the higher style layer
    /// keeps its place.
    /// </summary>
    [Fact]
    public void ZoomOut_CollidingLabelOfLowerLayerIsDropped()
    {
        // 30 px apart, envelopes 20 px wide: no collision at the identity
        // converter, collision after the zoom-out (15 px apart)
        var low = TextSymbol(1, 100, 100, new Envelope(-10, 10, -10, 10));
        var high = TextSymbol(2, 130, 100, new Envelope(-10, 10, -10, 10));

        var placed = SymbolPlacementEngine.Compute([Layer(
            ("place_other_low", [low]),
            ("place_city_high", [high]))], ZoomLevel, Identity);

        Assert.Single(placed.PlacedByLayer["place_other_low"]);
        Assert.Single(placed.PlacedByLayer["place_city_high"]);

        var envelopeBefore = high.TextSymbol!.ScreenEnvelope;

        var holdover = SymbolPlacementEngine.RevalidateHoldover(placed, ZoomLevel, Half);

        // The label of the higher style layer keeps its place, the colliding
        // label of the lower layer is dropped
        var keptHigh = Assert.Single(holdover.PlacedByLayer["place_city_high"]);
        Assert.Same(high, keptHigh.Symbol);
        Assert.Empty(holdover.PlacedByLayer["place_other_low"]);

        // The checks run on clones: the cached result of the placement zoom
        // keeps its state, so returning to that zoom draws it unchanged
        Assert.Same(envelopeBefore, high.TextSymbol.ScreenEnvelope);
        Assert.True(low.DrawText);

        // The style layer order of the result is preserved
        Assert.Equal(["place_other_low", "place_city_high"], holdover.PlacedByLayer.Keys);
    }

    /// <summary>
    /// Labels that still find space after the zoom-out are all kept, with
    /// their original entries.
    /// </summary>
    [Fact]
    public void ZoomOut_LabelsWithEnoughSpaceAreKept()
    {
        var first = TextSymbol(1, 100, 100, new Envelope(-10, 10, -10, 10));
        var second = TextSymbol(2, 300, 100, new Envelope(-10, 10, -10, 10));

        var placed = SymbolPlacementEngine.Compute([Layer(
            ("place_labels", [first, second]))], ZoomLevel, Identity);

        Assert.Equal(2, placed.PlacedByLayer["place_labels"].Count);

        var holdover = SymbolPlacementEngine.RevalidateHoldover(placed, ZoomLevel, Half);

        var kept = holdover.PlacedByLayer["place_labels"];
        Assert.Equal(2, kept.Count);
        Assert.Same(first, kept[0].Symbol);
        Assert.Same(second, kept[1].Symbol);
    }

    /// <summary>
    /// A line label that fits onto its (now shorter) path after the zoom-out
    /// is kept with a re-placed run in the space of the target zoom.
    /// </summary>
    [Fact]
    public void ZoomOut_FittingLineLabelIsKeptWithReplacedRun()
    {
        var symbol = LineTextSymbol();

        using var bitmap = new SKBitmap(512, 512);
        using var canvas = new SKCanvas(bitmap);

        var run = LineSymbolRenderer.Place(canvas, new EvaluationContext(8), symbol, new Quadtree<ISymbol>(),
            Identity);
        Assert.True(run.HasPlacements);

        var placed = new PlacementResult
        {
            PlacedByLayer = new Dictionary<string, List<PlacementEntry>>
            {
                ["road_label"] = [new PlacementEntry(symbol, run)],
            },
            ZoomLevel = 8,
        };

        var holdover = SymbolPlacementEngine.RevalidateHoldover(placed, 8, Identity);

        var kept = Assert.Single(holdover.PlacedByLayer["road_label"]);
        Assert.NotSame(run, kept.Run);
        Assert.True(kept.Run!.HasPlacements);
    }

    /// <summary>
    /// A line label that is longer than its path after the zoom-out finds no
    /// space anymore and is dropped.
    /// </summary>
    [Fact]
    public void ZoomOut_LineLabelLongerThanItsPathIsDropped()
    {
        var symbol = LineTextSymbol();

        using var bitmap = new SKBitmap(512, 512);
        using var canvas = new SKCanvas(bitmap);

        var run = LineSymbolRenderer.Place(canvas, new EvaluationContext(8), symbol, new Quadtree<ISymbol>(),
            Identity);
        Assert.True(run.HasPlacements);

        var placed = new PlacementResult
        {
            PlacedByLayer = new Dictionary<string, List<PlacementEntry>>
            {
                ["road_label"] = [new PlacementEntry(symbol, run)],
            },
            ZoomLevel = 8,
        };

        // One zoom step down scales the path to a fifth: the label is longer
        // than the path and cannot be placed anymore
        var holdover = SymbolPlacementEngine.RevalidateHoldover(placed, 8, Fifth);

        Assert.Empty(holdover.PlacedByLayer["road_label"]);
    }

    /// <summary>
    /// A zoom change hands the retained set out as a holdover whose symbols
    /// were re-checked for space: labels that collide at the anchors of the
    /// new zoom are dropped from the handed-out set.
    /// </summary>
    [Fact]
    public async Task ZoomChange_HoldoverContainsOnlyLabelsWithSpace()
    {
        // 30 px apart: no collision at the placement zoom, collision after
        // the zoom-out converter of the second view
        var low = TextSymbol(1, 100, 100, new Envelope(-10, 10, -10, 10));
        var high = TextSymbol(2, 130, 100, new Envelope(-10, 10, -10, 10));

        var source = new GatedSymbolTileSource { Symbols = [low, high] };

        // The gate of the first view is open: its pass completes
        source.Gate.TrySetResult(true);

        var service = new PlacementService(source) { PlacementDebounceMs = 0 };

        var firstPlacementDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.PlacementCompleted += () => firstPlacementDone.TrySetResult(true);

        var keyZoom8 = new[] { TileInfo(3, 2, 8) };

        // Finish the placement of zoom 8: both labels are placed
        service.Update(keyZoom8, 8, Identity);
        Assert.True(firstPlacementDone.Task.Wait(TimeSpan.FromSeconds(30)), "first placement pass did not finish");
        var placed = service.Update(keyZoom8, 8, Identity).Placement;
        Assert.Equal(2, placed.PlacedByLayer["label"].Count);

        // Zoom change with a closed gate: the pass of the new zoom stays
        // pending and the retained set is handed out as a holdover, checked
        // against the anchors of the new (zoomed-out) space. The label that
        // was placed first (the list order of the layer) keeps its place,
        // the colliding label is dropped
        source.Gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var view = service.Update(new[] { TileInfo(3, 2, 9) }, 9, Half);

        Assert.True(view.Placement.IsHoldover);
        Assert.True(view.Placement.Incomplete);
        var kept = Assert.Single(view.Placement.PlacedByLayer["label"]);
        Assert.Same(low, kept.Symbol);
        Assert.DoesNotContain(view.Placement.PlacedByLayer["label"], e => e.Symbol == high);

        source.Gate.TrySetResult(true);
    }

    private static LineSymbol LineTextSymbol()
    {
        // A registered test font (not installed on the system), like the
        // TextLineSymbolRendererTests use
        FontCache.RegisterFontFile(Path.Combine(Utilities.DataFiles, "Fonts", "Bungee Regular.ttf"));

        var geometry = new LineString(new[] { new Coordinate(0, 0), new Coordinate(400, 0) });
        var text = new TextLineSymbol(Tile, 1, geometry, "Regression")
        {
            FontNames = new[] { "Bungee Regular" },
            FontSize = _ => 22f,
        };

        return new LineSymbol(Tile, 1, geometry, null, text);
    }

    /// <summary>
    /// A fake rendered tile source whose tiles carry one symbol layer and
    /// whose fetches block on a gate, so the test decides when a placement
    /// pass completes.
    /// </summary>
    private sealed class GatedSymbolTileSource : IRenderedTileSource
    {
        public TaskCompletionSource<bool> Gate { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public PointSymbol[] Symbols { get; init; } = [];

        public ITileSchema Schema { get; } = new GlobalSphericalMercator512(YAxis.OSM, 0, 24);

        public string Name => "fake";

        public Attribution Attribution => new("Fake", string.Empty);

        public float[] Center => [];

        public float? Zoom => null;

        public async Task<IRenderedTile?> GetTileAsync(TileInfo tileInfo)
        {
            await Gate.Task.ConfigureAwait(false);

            var tile = new RenderedTile(tileInfo.ToTile());
            tile.Layers.Add(new RenderedSymbolLayer("label", new SymbolLayer(Symbols)));
            return tile;
        }

        public void ClearCache()
        {
        }
    }
}
