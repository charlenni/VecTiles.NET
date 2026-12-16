using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Mapsui;
using Mapsui.UI.WinUI;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using VecTiles.Common.Interfaces;
using VecTiles.Controls.Mapsui;
using VecTiles.Controls.Mapsui.Extensions;
using static Microsoft.UI.Reactor.Factories;

namespace UnoSampleApp;

public class MainComponent : Component
{
    // Mapsui flings the map on pointer release (UseFling defaults to true,
    // same on Avalonia and Uno). A quick mouse pan easily reaches the default
    // velocity cap of 4000 px/s, after which the map glides for up to a
    // second; that feels far too aggressive on the desktop, so cap the fling
    // velocity lower.
    static MainComponent()
    {
        Mapsui.Manipulations.FlingTracker.MaxVelocity = 2000;
    }

    /// <summary>
    /// One map layer: a display name plus the factory that builds its tile
    /// source and layer. Layer creation reads style or map files (network or
    /// disk) and can fail, so it happens lazily in an effect and every entry
    /// either gets its layer or an error that the checkbox shows.
    /// </summary>
    private sealed class LayerEntry
    {
        public LayerEntry(string name, Func<Task<RenderedTileLayer>> createLayer)
        {
            Name = name;
            CreateLayer = createLayer;
        }

        public string Name { get; }
        public Func<Task<RenderedTileLayer>> CreateLayer { get; }
        public RenderedTileLayer? Layer { get; set; }
        public string? Error { get; set; }
    }

    // A stable Mapsui control: Reactor re-renders this component many times,
    // but the control and its layers live across renders. It is mounted into
    // the element tree once, through the .Set() escape hatch on a Grid.
    private readonly Mapsui.UI.WinUI.MapControl _mapControl = new();

    // The layer catalog. Every entry is created from a VecTiles rendered tile
    // source: a MapLibre style (online), another MapLibre style (online) and a
    // Mapsforge map with its render theme (local files from the repository).
    private readonly List<LayerEntry> _layers =
    [
        new("basemap.de", async () => new RenderedTileLayer(
            await MLRenderedTileSource.CreateAsync("https://sgx.geodatenzentrum.de/gdz_basemapde_vektor/styles/bm_web_col.json"))),

        new("OpenFreeMap", async () => new RenderedTileLayer(
            await MLRenderedTileSource.CreateAsync("https://tiles.openfreemap.org/styles/liberty"))),

        new("Mapsforge Zuerich", () => Task.FromResult(new RenderedTileLayer(
            new MFRenderedTileSource(
                FindRepoFile("Files/Mapsforge/zuerich.map"),
                new IdentityTagsConverter("mapsforge"),
                FindRepoFile("Files/Mapsforge/mapsforge/default.xml"))))),
    ];

    public override Element Render()
    {
        // Bumped when the layer catalog has been loaded, so the checkboxes
        // show the load result of each entry.
        var (loaded, setLoaded) = UseState(0);

        // Which layers are currently on the map. Layer 1 starts visible.
        var (enabled, setEnabled) = UseState(new[] { true, false, false });

        // Create every layer once. A failed entry keeps its error text and
        // shows up as a disabled checkbox instead of taking the app down.
        // The loading runs asynchronously, so the style file downloads do
        // not block the UI thread (see MLRenderedTileSource.CreateAsync);
        // the effect itself stays synchronous, so the loading task is only
        // started here
        UseEffect(() =>
        {
            LoadLayersAsync();

            async void LoadLayersAsync()
            {
                for (var i = 0; i < _layers.Count; i++)
                {
                    if (_layers[i].Layer != null || _layers[i].Error != null)
                    {
                        continue;
                    }

                    try
                    {
                        if (await _layers[i].CreateLayer() is { } layer)
                        {
                            _layers[i].Layer = layer;
                            _mapControl.Map.Layers.Add(layer);
                        }
                    }
                    catch (Exception ex)
                    {
                        _layers[i].Error = ex.Message;
                    }
                }

                CenterOnFirstLayer();
                setLoaded(1);
            }
        }, []);

        // Mirror the checkbox state onto the layer visibility. Layers are
        // cheap to keep around, so toggling only switches Enabled and
        // triggers a data refresh.
        UseEffect(() =>
        {
            for (var i = 0; i < _layers.Count; i++)
            {
                if (_layers[i].Layer is { } layer)
                {
                    layer.Enabled = enabled[i];
                }
            }

            // Restrict zooming to the range of the topmost visible layer
            var top = _layers.Select((entry, i) => (entry, i))
                .Where(x => x.entry.Layer != null && enabled[x.i])
                .Select(x => x.entry.Layer)
                .LastOrDefault();
            if (top != null)
            {
                _mapControl.Map.Navigator.OverrideZoomBounds = top.ZoomBounds;
            }

            _mapControl.Map.RefreshData(Mapsui.ChangeType.Discrete);
        }, (object)enabled, loaded);

        // The map control is mounted into a Grid through the .Set() escape
        // hatch; the Memo keeps the element (and therefore the native
        // children written into it) stable across re-renders.
        var mapHost = Memo(_ => Grid(new GridSize[] { }, new GridSize[] { })
            .Set(host =>
            {
                if (!host.Children.Contains(_mapControl))
                {
                    host.Children.Add(_mapControl);
                }
            }), []);

        return Grid(
            new GridSize[] { },
            new GridSize[] { GridSize.Auto, GridSize.Star() },
            LayerPanel(enabled, setEnabled).Grid(row: 0),
            mapHost.Grid(row: 1)
        );
    }

    private Element LayerPanel(bool[] enabled, Action<bool[]> setEnabled)
    {
        return HStack(12,
            Enumerable.Range(0, _layers.Count)
                .Select(i => LayerSwitch(i, enabled, setEnabled))
                .ToArray()
        ).Padding(8);
    }

    private Element LayerSwitch(int index, bool[] enabled, Action<bool[]> setEnabled)
    {
        var entry = _layers[index];
        var busy = entry.Layer == null && entry.Error == null;

        return CheckBox(
            enabled[index],
            value => setEnabled(enabled.Select((on, i) => i == index ? value : on).ToArray()),
            entry.Name)
            .IsEnabled(entry.Layer != null)
            .ToolTip(busy ? "loading..." : entry.Error ?? entry.Name);
    }

    private void CenterOnFirstLayer()
    {
        var first = _layers.Select(entry => entry.Layer).FirstOrDefault(layer => layer != null);
        if (first == null)
        {
            return;
        }

        var center = first.TileSource.Center;
        var zoom = first.TileSource.Zoom ?? 14f;
        if (center.Length >= 2)
        {
            var point = Mapsui.Projections.SphericalMercator.FromLonLat(new MPoint(center[0], center[1]));
            _mapControl.Map.Navigator.CenterOnAndZoomTo(point, zoom.ToResolution());
        }

        _mapControl.Map.Navigator.OverrideZoomBounds = first.ZoomBounds;
    }

    /// <summary>
    /// Resolves a file of the repository (for example a Mapsforge map) by
    /// walking up from the app directory until it exists, and returns it as a
    /// file:// source. Falls back to the unresolved location relative to the
    /// app, so the failing source load names a recognizable path.
    /// </summary>
    private static string FindRepoFile(string relativePath)
    {
        for (var dir = AppContext.BaseDirectory; dir != null; dir = Path.GetDirectoryName(dir))
        {
            var candidate = Path.Combine(dir, relativePath);
            if (File.Exists(candidate))
            {
                return new Uri(candidate).AbsoluteUri;
            }
        }

        return new Uri(Path.Combine(AppContext.BaseDirectory, relativePath)).AbsoluteUri;
    }
}
