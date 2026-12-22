using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Reactive;
using Avalonia.Threading;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Rendering.Skia;
using Mapsui.Styles;
using Mapsui.UI.Avalonia;
using Mapsui.Widgets.InfoWidgets;
using VecTiles.Controls.Mapsui;
using VecTiles.Controls.Mapsui.Extensions;
using VecTiles.Styles.MapLibre;
using AvaloniaSampleApp.Widgets;
using VecTiles.Converters.Mapsforge;
using VecTiles.Common.Interfaces;
using VecTiles.Renderers.Common.Interfaces;

namespace AvaloniaSampleApp.Views;

/// <summary>
/// The main sample view: hosts the map control with a rendered tile layer
/// loaded from a style source, plus the debug layer, widgets and UI controls
/// for style visibility, rotation and feature info.
/// </summary>
public partial class MainView : UserControl
{
    /// <summary>
    /// Absolute directory of the 'Files' folder, set by platform heads that
    /// copy the sample files out of their assets (e.g. Android). When null,
    /// the files are resolved relative to the working directory (desktop).
    /// Must be set before the first MainView is created.
    /// </summary>
    public static string? DataRoot { get; set; }

    /// <summary>
    /// Base URL of the running app (e.g. "http://localhost:5235"), set by the
    /// Browser head. Used to build absolute HTTP URLs for the sample files
    /// in Browser/WASM, where file:// URLs and relative HttpClient URIs are
    /// not supported.
    /// </summary>
    public static string? BaseUrl { get; set; }

    private readonly string _pathOMT = PathWithRoot("Files/OpenMapTiles");
    private readonly string _pathMF = PathWithRoot("Files/Mapsforge");
    private readonly string _pathPMT = PathWithRoot("Files/Protomaps");
    private readonly string _pathVT = PathWithRoot("Files/VersaTiles");
    private readonly string _pathMLT = PathWithRoot("Files/MapLibreTiles");

    private static string PathWithRoot(string relative) =>
        DataRoot is null ? relative : Path.Combine(DataRoot, relative);

    /// <summary>
    /// Converts a file path to a URL that can be loaded. On Browser/WASM,
    /// an absolute HTTP URL is built from <see cref="BaseUrl"/>; on other
    /// platforms, file:// URLs are used.
    /// </summary>
    private static string ToUrl(string path)
    {
        if (OperatingSystem.IsBrowser())
        {
            var normalized = path.Replace('\\', '/').TrimStart('/');
            return BaseUrl is null ? normalized : $"{BaseUrl.TrimEnd('/')}/{normalized}";
        }

        return $"file://{path}";
    }
    private TileGridDebugLayer? _debugLayer;
    private IRenderedTileSource? _tileSource;
    private RenderedTileLayer? _tileLayer;
    private bool _updatingRotationSlider;

    /// <summary>
    /// Initializes the main view: adds the rendered tile layer and the tile
    /// grid debug layer to the map, creates the style checkboxes and the zoom
    /// widget and centers the map on the style's center/zoom.
    /// </summary>
    public MainView()
    {
        InitializeComponent();

        // The tile source is created after the view is loaded, so the style
        // file load does not block the UI thread (see MLRenderedTileSource.CreateAsync)
        Loaded += async (_, _) => await LoadMapAsync();

        var rotationSliderObservable = RotationSlider.GetObservable(Slider.ValueProperty);
        rotationSliderObservable.Subscribe(new AnonymousObserver<double>(value =>
        {
            // Skip updates that only mirror the map rotation back into the slider
            if (_updatingRotationSlider)
            {
                return;
            }

            MapControl.Map.Navigator.RotateTo(value);
        }));

        // Keep the slider in sync with the map rotation, e.g. while rotating
        // by gesture or by the "Rotate map" button animation
        MapControl.Map.Navigator.ViewportChanged += Navigator_ViewportChanged;

        MapControl.PointerReleased += MapControl_PointerReleased;
    }

    /// <summary>
    /// Loads the style file asynchronously, adds the rendered tile layer and
    /// the tile grid debug layer to the map, creates the style checkboxes and
    /// the zoom widget and centers the map on the style's center/zoom.
    /// </summary>
    private async Task LoadMapAsync()
    {
        //var styleSource = ToUrl($"{_pathOMT}/osm-liberty.json");
        //var styleSource = ToUrl($"{_pathOMT}/osm-liberty-for-mapsforge.json");
        //var styleSource = ToUrl($"{_pathPMT}/protomaps-light-style.json");
        //var styleSource = ToUrl($"{_pathVT}/versatiles-en-style.json");
        //var styleSource = ToUrl($"{_pathMLT}/MapLibreTiles-osm-liberty.json");
        //var styleSource = ToUrl($"{_pathMLT}/MapLibreTiles-style.json");
        //var styleSource = $"https://api.protomaps.com/styles/v5/light/en.json?key=YOUR_API_KEY";
        var styleSource = "https://sgx.geodatenzentrum.de/gdz_basemapde_vektor/styles/bm_web_col.json";
        //var styleSource = "https://tiles.openfreemap.org/styles/liberty";

        // A TileJSON or a tile template describes the tile data (tile urls,
        // zoom range, attributes), not the style of the map — it is passed
        // as the tile source of the style (the tileSourcesUrls of
        // MLRenderedTileSource), not as the style itself
        var tileSourcesUrls = new Dictionary<string, string>
        {
            { "openmaptiles", ToUrl("./Files/OpenMapTiles/zurich.mbtiles") }
        };

        // To change the language of text on the map: the label language also
        // activates the script-aware font resolution of the FontCache, so the
        // labels are drawn with an installed font that covers their script
        // (e.g. a simplified Chinese font for "zh-cn") instead of tofu
        var languageCode = "zh";
        
        // Map normal. On memory-constrained devices (e.g. iOS) every cached
        // tile holds native resources, so smaller cache bounds keep the
        // memory footprint within the jetsam limit; the values are starting
        // points to tune with Xcode Instruments
        var (minCachedTiles, maxCachedTiles) = OperatingSystem.IsIOS() ? (60, 100) : (200, 300);
        _tileSource = await MLRenderedTileSource.CreateAsync(styleSource,
            minCachedTiles: minCachedTiles, maxCachedTiles: maxCachedTiles);
        // Map with SKMesh instead of SKVertices (requires a reference to
        // VecTiles.Renderers.Skia.Mesh)
        //_tileSource = await MLRenderedTileSource.CreateAsync(styleSource, vertexPipeline: MeshPipeline.Instance);
        // Map with different language
        //_tileSource = await MLRenderedTileSource.CreateAsync(styleSource, languageCode);
        // Map with source replacement 
        //_tileSource = await MLRenderedTileSource.CreateAsync(styleSource, tileSourcesUrls: tileSourcesUrls);
        // Map from Mapsforge source
        //_tileSource = new MFRenderedTileSource(ToUrl($"{_pathMF}/zuerich.map"), new IdentityTagsConverter("mapsforge"), ToUrl($"{_pathMF}/mapsforge/default.xml"));
        
        // The label language of the tile source already activates the
        // script-aware font resolution of the FontCache, so no font name
        // resolver is needed here
        _tileLayer = new RenderedTileLayer(_tileSource,
            fontSourceResolver: (f) => f switch
            {
                "Open Sans Semibold" => "https://github.com/googlefonts/opensans/raw/refs/heads/main/fonts/noto-set/ttf/OpenSans-SemiBold.ttf",
                _ => null
            },
            fontNameResolver: (f) => f switch
            {
                "noto_sans_regular" => "Noto Sans Regular",
                "noto_sans_bold" => "Noto Sans Bold",
                _ => f
            });
        MapControl.Map.Layers.Add(_tileLayer);

        _debugLayer = new TileGridDebugLayer(_tileLayer.TileSource.Schema)
        {
            Enabled = CheckBoxDebugLayer.IsChecked ?? false
        };
        MapControl.Map.Layers.Add(_debugLayer);

        // The PerformanceWidget is created as part of the map.
        var performanceWidget = MapControl.Map.Widgets.OfType<PerformanceWidget>().First();
        performanceWidget.Performance.IsActive = Mapsui.Widgets.ActiveMode.Yes; // The default in ActiveMode.OnlyInDebugMode which is usually the best option. This is just to show how to change it.
        performanceWidget.BackColor = Color.FromRgba(255, 255, 32, 32);
        performanceWidget.Opacity = 1;

        // Frame timing: pair the drawing time of every frame (measured by
        // Mapsui in Map.Performance) with the zoom level of that frame. A tap
        // on the performance widget writes the recorded frames to the console
        // and resets the recording.
        RenderedTileLayerRenderer.FrameRendered += FramePerformanceRecorder.Record;
        FramePerformanceRecorder.SetPerformance(MapControl.Map.Performance);
        performanceWidget.Tapped += PerformanceWidget_Tapped;

        // UI-thread heartbeat for the frame recorder: a heartbeat gap inside
        // a frame gap proves a blocked UI thread (an idle thread that only
        // has nothing to redraw keeps beating)
        var heartbeat = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background,
            (_, _) => FramePerformanceRecorder.Beat());
        heartbeat.Start();

        MapControl.Map.Widgets.Add(new MouseCoordinatesWidget());

        MapControl.Map.Widgets.Add(new ZoomWidget(MapControl.Map)
        {
            // Change ZoomPosition to place the widget: TopLeft, TopCenter, TopRight,
            // MiddleLeft, Center, MiddleRight, BottomLeft, BottomCenter, BottomRight
            ZoomPosition = ZoomWidgetPosition.TopRight
        });

        MapControl.Map.Navigator.RotationLock = false;

        // Restrict the zooming to the zoom range of the tile schema (Mapsui's
        // default zoom bounds allow one level beyond the biggest resolution)
        MapControl.Map.Navigator.OverrideZoomBounds = _tileLayer.ZoomBounds;

        if (_tileSource is MLRenderedTileSource renderedTileSource)
        {
            // Create a checkbox for each style of the style file. Initial state is the visibility from the style file.
            foreach (var style in renderedTileSource.Styles)
            {
                var checkBox = new CheckBox
                {
                    Content = style.Name,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                    IsChecked = style.Visible
                };
                checkBox.Click += (_, _) => StyleCheckBox_Click(style, checkBox);
                StylesPanel.Children.Add(checkBox);
            }
        }

        var (centerPoint, zoom) = GetCenterPoint();

        MapControl.Map.Navigator.CenterOnAndZoomTo(centerPoint, zoom.ToResolution());
    }

    private void CheckBoxDebugLayer_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_debugLayer == null)
        {
            return;
        }

        _debugLayer.Enabled = CheckBoxDebugLayer.IsChecked ?? false;

        MapControl.Map.RefreshGraphics();
    }


    private void CheckBoxValid_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_tileLayer == null)
        {
            return;
        }

        _tileLayer.ShowValidBorders = CheckBoxValidBorder.IsChecked ?? false;

        MapControl.Map.RefreshGraphics();
    }

    private void StyleCheckBox_Click(ILayerStyle style, CheckBox checkBox)
    {
        if (style is not LayerStyle layerStyle || _tileSource == null || _tileLayer == null)
        {
            return;
        }
        
        layerStyle.Layout.Visibility = checkBox.IsChecked == true ? "visible" : "none";

        // Styles are baked into the rendered tiles, so all caches have to be cleared, before redrawing the map
        _tileSource.ClearCache();
        _tileLayer.ClearCache();

        MapControl.Map.RefreshData(Mapsui.ChangeType.Discrete);
    }

    private async void MapControl_PointerReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != Avalonia.Input.MouseButton.Left)
        {
            return;
        }

        var position = e.GetPosition(MapControl);

        // Over the standard Mapsui feature info interface: every layer that
        // implements ILayerFeatureInfo answers feature info requests with the
        // same contract, no cast to the concrete layer type is needed
        if (_tileLayer is not Mapsui.Layers.ILayerFeatureInfo featureInfoProvider)
        {
            HitTestText.Text = string.Empty;
            return;
        }

        var result = await featureInfoProvider.GetFeatureInfoAsync(
            MapControl.Map.Navigator.Viewport, new Mapsui.Manipulations.ScreenPosition(position.X, position.Y));

        var hits = result.SelectMany(entry => entry.Value).OfType<PlacedPointFeature>().ToList();

        HitTestText.Text = hits.Count == 0
            ? string.Empty
            : string.Join("\n", hits.Select(h =>
            {
                // The consumer decides what to show for features without a
                // name: here the source category as fallback display
                var label = !string.IsNullOrEmpty(h.Title) ? h.Title
                    : !string.IsNullOrEmpty(h.SourceClass) ? h.SourceClass
                    : h.SourceSubclass;
                return $"{label} (id {h.Id}) in layer '{h.StyleLayer}' at {Math.Round(h.Point.X, 1)}/{Math.Round(h.Point.Y, 1)}";
            }));
    }
    
    private (MPoint centerPoint, float zoom) GetCenterPoint()
    {
        // Center and zoom the map on the center/zoom of the style file, if they are set
        var center = _tileSource?.Center ?? [];
        var mPoint = center.Length >= 2
            ? Mapsui.Projections.SphericalMercator.FromLonLat(new Mapsui.MPoint(center[0], center[1]))
            : Mapsui.Projections.SphericalMercator.FromLonLat(new Mapsui.MPoint(8.5417, 47.3769));
        var f = _tileSource?.Zoom ?? 17.9f;
        return (mPoint, f);
    }

    private void Navigator_ViewportChanged(object? sender, ViewportChangedEventArgs e)
    {
        var rotation = NormalizeRotation(e.Viewport.Rotation);

        // The navigator can be animated on a render thread, but the slider
        // may only be touched from the UI thread; the posted update also
        // must not feed the value back to the navigator, which would
        // interrupt running rotation animations
        Dispatcher.UIThread.Post(() =>
        {
            // Only react to rotation changes, not to the frequent pan/zoom updates
            if (Math.Abs(RotationSlider.Value - rotation) < 0.1)
            {
                return;
            }

            _updatingRotationSlider = true;
            try
            {
                RotationSlider.Value = rotation;
            }
            finally
            {
                _updatingRotationSlider = false;
            }
        });
    }

    private static double NormalizeRotation(double rotation)
    {
        // Maps the navigator rotation to the slider range 0..360
        return ((rotation % 360) + 360) % 360;
    }

    private void ButtonCenter_Click(object? sender, RoutedEventArgs e)
    {
        (var centerPoint, var zoom) = GetCenterPoint();
        
        MapControl.Map.Navigator.CenterOnAndZoomTo(centerPoint, zoom.ToResolution());
    }

    /// <summary>
    /// Collapses the left panel (column, border and splitter) so the map gets
    /// the full width, and restores it with the width it had before. The
    /// toggle button stays visible in the map corner either way.
    /// </summary>
    private void TogglePanel_Click(object? sender, RoutedEventArgs e)
    {
        // x:Name on a ColumnDefinition does not generate a field, so the
        // panel column is accessed through the grid
        var panelColumn = LayoutGrid.ColumnDefinitions[0];

        if (panelColumn.Width.IsAbsolute && panelColumn.Width.Value == 0)
        {
            panelColumn.Width = _panelWidth;
            panelColumn.MinWidth = 140;
            PanelBorder.IsVisible = true;
            PanelSplitter.IsVisible = true;
            TogglePanelButton.Content = "<";
        }
        else
        {
            _panelWidth = panelColumn.Width;
            panelColumn.Width = new GridLength(0);
            panelColumn.MinWidth = 0;
            PanelBorder.IsVisible = false;
            PanelSplitter.IsVisible = false;
            TogglePanelButton.Content = ">";
        }
    }

    private GridLength _panelWidth = new(220);

    private void ButtonRotate_Click(object? sender, RoutedEventArgs e)
    {
        if (MapControl.Map.Navigator.Viewport.Rotation != 0)
        {
            MapControl.Map.Navigator.RotateTo(0, 5000);
        }
        else
        {
            MapControl.Map.Navigator.RotateTo(359.9, 10000);
        }
    }

    private void PerformanceWidget_Tapped(object? sender, Mapsui.Widgets.WidgetEventArgs e)
    {
        FramePerformanceRecorder.DumpAndClear(Console.Out);
    }

    private void ButtonZoom_Click(object? sender, RoutedEventArgs e)
    {
        MapControl.Map.Performance.Clear();
        if (MapControl.Map.Navigator.Viewport.Resolution > 19.ToResolution())
        {
            MapControl.Map.Navigator.ZoomTo(19.ToResolution(), 5000);
        }
        else
        {
            MapControl.Map.Navigator.ZoomTo(14.ToResolution(), 5000);
        }
    }
}
