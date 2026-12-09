using System;
using Mapsui.UI.WinUI;
using VecTiles.Controls.Mapsui;

namespace UnoSampleApp;

/// <summary>
/// Mapsui MapControl that reports the rasterization scale of its XamlRoot to
/// the VecTiles rendered tile layers of the map.
///
/// Workaround for the Uno desktop software renderer: it records the map
/// canvas in logical units (canvas matrix scale 1.0) and stretches the
/// recorded picture by XamlRoot.RasterizationScale on replay. Mapsui.UI.Uno
/// hardcodes its pixel density to 1f, so rasterized content (the offscreen
/// stable frames of RenderedTileLayer) is presented upscaled and blurry, while
/// live vector drawing survives the replay unscaled. The layers rasterize
/// their frames at the presentation scale instead (see
/// RenderedTileLayer.PresentationScaleOverride), which makes the blit 1:1
/// after the replay stretch. Remove this class (and the property) once
/// Mapsui.UI.Uno derives its pixel density from the actual rasterization
/// scale.
/// </summary>
public sealed class RasterizationAwareMapControl : MapControl
{
    private Microsoft.UI.Xaml.XamlRoot? _subscribedRoot;
    private float? _appliedScale;

    /// <summary>
    /// The rasterization scale the control is currently presented with,
    /// null before the control has a XamlRoot (the layers then fall back to
    /// the canvas matrix scale).
    /// </summary>
    public float? PresentationScale =>
        XamlRoot is { RasterizationScale: > 0 } root ? (float)root.RasterizationScale : null;

    public RasterizationAwareMapControl()
    {
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, object args)
    {
        SubscribeRoot();
        ApplyScale();
    }

    private void OnUnloaded(object sender, object args)
    {
        UnsubscribeRoot();
    }

    private void SubscribeRoot()
    {
        var root = XamlRoot;
        if (root == null || ReferenceEquals(root, _subscribedRoot))
        {
            return;
        }

        UnsubscribeRoot();
        _subscribedRoot = root;
        root.Changed += OnXamlRootChanged;
    }

    private void UnsubscribeRoot()
    {
        if (_subscribedRoot != null)
        {
            _subscribedRoot.Changed -= OnXamlRootChanged;
            _subscribedRoot = null;
        }
    }

    private void OnXamlRootChanged(Microsoft.UI.Xaml.XamlRoot sender, Microsoft.UI.Xaml.XamlRootChangedEventArgs args)
    {
        ApplyScale();
    }

    private void ApplyScale()
    {
        var scale = PresentationScale;
        if (Equals(scale, _appliedScale))
        {
            return;
        }

        _appliedScale = scale;

        foreach (var layer in Map.Layers)
        {
            if (layer is RenderedTileLayer renderedLayer)
            {
                renderedLayer.PresentationScaleOverride = scale;
            }
        }

        Map.RefreshData(Mapsui.ChangeType.Discrete);
    }
}
