using System.Text.Json.Serialization;
using VecTiles.Common.Enums;
using VecTiles.Common.Primitives;
using VecTiles.Styles.MapLibre.Expressions;
using VecTiles.Styles.MapLibre.Json.Converter;

namespace VecTiles.Styles.MapLibre;

/// <summary>
/// Class holding the paint properties of a JSON style layer, as present
/// in the JSON style file.
/// </summary>
public class LayerStylePaint
{
    private StyleDirtyState _dirtyState = StyleDirtyState.Clean;

    /// <summary>
    /// Gets the current dirty state of this paint.
    /// </summary>
    [JsonIgnore]
    public StyleDirtyState DirtyState => _dirtyState;

    /// <summary>
    /// Marks the paint as dirty with the given state.
    /// </summary>
    public void MarkDirty(StyleDirtyState state)
    {
        if (state > _dirtyState)
        {
            _dirtyState = state;
        }
    }

    /// <summary>
    /// Resets the dirty state to clean.
    /// </summary>
    public void ClearDirty()
    {
        _dirtyState = StyleDirtyState.Clean;
    }

    /// <summary>
    /// The color with which the background is drawn.
    /// </summary>
    private StoppedColor _backgroundColor = new StoppedColor { Default = Colors.Black };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("background-color")]
    public StoppedColor BackgroundColor
    {
        get => _backgroundColor;
        set => SetWithMarkDirty(ref _backgroundColor, value, StyleDirtyState.RedrawOnly);
    }

    
    /// <summary>
    /// Intensity with which the background emits light (3D rendering only).
    /// </summary>
    private StoppedFloat _backgroundEmissiveStrength = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("background-emissive-strength")]
    public StoppedFloat BackgroundEmissiveStrength
    {
        get => _backgroundEmissiveStrength;
        set => SetWithMarkDirty(ref _backgroundEmissiveStrength, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The opacity at which the background is drawn.
    /// </summary>
    private StoppedFloat _backgroundOpacity = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("background-opacity")]
    public StoppedFloat BackgroundOpacity
    {
        get => _backgroundOpacity;
        set => SetWithMarkDirty(ref _backgroundOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Name of the sprite image used for drawing the background.
    /// </summary>
    private StoppedString _backgroundPattern = new StoppedString() { Default = string.Empty };

    [JsonConverter(typeof(StoppedStringConverter))]
    [JsonPropertyName("background-pattern")]
    public StoppedString BackgroundPattern
    {
        get => _backgroundPattern;
        set => SetWithMarkDirty(ref _backgroundPattern, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Amount to blur the circle; 1 blurs the circle so that only the centerpoint
    /// has full opacity.
    /// </summary>
    private StoppedFloat _circleBlur = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("circle-blur")]
    public StoppedFloat CircleBlur
    {
        get => _circleBlur;
        set => SetWithMarkDirty(ref _circleBlur, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The fill color of the circle.
    /// </summary>
    private StoppedColor _circleColor = new StoppedColor { Default = Colors.Black };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("circle-color")]
    public StoppedColor CircleColor
    {
        get => _circleColor;
        set => SetWithMarkDirty(ref _circleColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Intensity with which the circle emits light (3D rendering only).
    /// </summary>
    private StoppedFloat _circleEmissiveStrength = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("circle-emissive-strength")]
    public StoppedFloat CircleEmissiveStrength
    {
        get => _circleEmissiveStrength;
        set => SetWithMarkDirty(ref _circleEmissiveStrength, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The opacity at which the circle is drawn.
    /// </summary>
    private StoppedFloat _circleOpacity = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("circle-opacity")]
    public StoppedFloat CircleOpacity
    {
        get => _circleOpacity;
        set => SetWithMarkDirty(ref _circleOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Orientation of the circle when the map is pitched; map or viewport.
    /// </summary>
    private string _circlePitchAlignment = "viewport";

    [JsonPropertyName("circle-pitch-alignment")]
    public string CirclePitchAlignment
    {
        get => _circlePitchAlignment;
        set => SetWithMarkDirty(ref _circlePitchAlignment, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// How the circle is scaled when the map is pitched; map or viewport.
    /// </summary>
    private string _circlePitchScale = "map";

    [JsonPropertyName("circle-pitch-scale")]
    public string CirclePitchScale
    {
        get => _circlePitchScale;
        set => SetWithMarkDirty(ref _circlePitchScale, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Circle radius, in pixels.
    /// </summary>
    private StoppedFloat _circleRadius = new StoppedFloat() { Default = 5.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("circle-radius")]
    public StoppedFloat CircleRadius
    {
        get => _circleRadius;
        set => SetWithMarkDirty(ref _circleRadius, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// The stroke color of the circle.
    /// </summary>
    private StoppedColor _circleStrokeColor = new StoppedColor { Default = Colors.Black };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("circle-stroke-color")]
    public StoppedColor CircleStrokeColor
    {
        get => _circleStrokeColor;
        set => SetWithMarkDirty(ref _circleStrokeColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The opacity of the circle's stroke.
    /// </summary>
    private StoppedFloat _circleStrokeOpacity = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("circle-stroke-opacity")]
    public StoppedFloat CircleStrokeOpacity
    {
        get => _circleStrokeOpacity;
        set => SetWithMarkDirty(ref _circleStrokeOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The width of the circle's stroke, in pixels; placed outside the circle radius.
    /// </summary>
    private StoppedFloat _circleStrokeWidth = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("circle-stroke-width")]
    public StoppedFloat CircleStrokeWidth
    {
        get => _circleStrokeWidth;
        set => SetWithMarkDirty(ref _circleStrokeWidth, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Offset of the circle geometry, in pixels.
    /// </summary>
    private StoppedFloatArray _circleTranslate = new StoppedFloatArray() { Default = [0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("circle-translate")]
    public StoppedFloatArray CircleTranslate
    {
        get => _circleTranslate;
        set => SetWithMarkDirty(ref _circleTranslate, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether the circle translation is relative to the map or the viewport.
    /// </summary>
    private string _circleTranslateAnchor = "map";

    [JsonPropertyName("circle-translate-anchor")]
    public string CircleTranslateAnchor
    {
        get => _circleTranslateAnchor;
        set => SetWithMarkDirty(ref _circleTranslateAnchor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Whether the fill is antialiased.
    /// </summary>
    private StoppedBoolean _fillAntialias = new StoppedBoolean() { Default = true };

    [JsonConverter(typeof(StoppedBooleanConverter))]
    [JsonPropertyName("fill-antialias")]
    public StoppedBoolean FillAntialias
    {
        get => _fillAntialias;
        set => SetWithMarkDirty(ref _fillAntialias, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The color of the filled part of the layer.
    /// </summary>
    private StoppedColor _fillColor = new StoppedColor { Default = Colors.Black };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("fill-color")]
    public StoppedColor FillColor
    {
        get => _fillColor;
        set => SetWithMarkDirty(ref _fillColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Intensity with which the fill emits light (3D rendering only).
    /// </summary>
    private StoppedFloat _fillEmissiveStrength = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("fill-emissive-strength")]
    public StoppedFloat FillEmissiveStrength
    {
        get => _fillEmissiveStrength;
        set => SetWithMarkDirty(ref _fillEmissiveStrength, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The opacity of the entire fill layer.
    /// </summary>
    private StoppedFloat _fillOpacity = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("fill-opacity")]
    public StoppedFloat FillOpacity
    {
        get => _fillOpacity;
        set => SetWithMarkDirty(ref _fillOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The outline color of the fill; defaults to fill-color when unspecified.
    /// </summary>
    private StoppedColor _fillOutlineColor = new StoppedColor() { Default = new Color(0, 0, 0, 0) };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("fill-outline-color")]
    public StoppedColor FillOutlineColor
    {
        get => _fillOutlineColor;
        set => SetWithMarkDirty(ref _fillOutlineColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Name of the sprite image used for drawing image fills.
    /// </summary>
    private StoppedString _fillPattern = new StoppedString() { Default = string.Empty };

    [JsonConverter(typeof(StoppedStringConverter))]
    [JsonPropertyName("fill-pattern")]
    public StoppedString FillPattern
    {
        get => _fillPattern;
        set => SetWithMarkDirty(ref _fillPattern, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Offset of the fill geometry, in pixels.
    /// </summary>
    private StoppedFloatArray _fillTranslate = new StoppedFloatArray() { Default = [0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("fill-translate")]
    public StoppedFloatArray FillTranslate
    {
        get => _fillTranslate;
        set => SetWithMarkDirty(ref _fillTranslate, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether the fill translation is relative to the map or the viewport.
    /// </summary>
    private string _fillTranslateAnchor = "map";

    [JsonPropertyName("fill-translate-anchor")]
    public string FillTranslateAnchor
    {
        get => _fillTranslateAnchor;
        set => SetWithMarkDirty(ref _fillTranslateAnchor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Blur applied to the line, in pixels.
    /// </summary>
    private StoppedFloat _lineBlur = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-blur")]
    public StoppedFloat LineBlur
    {
        get => _lineBlur;
        set => SetWithMarkDirty(ref _lineBlur, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The color with which the line is drawn.
    /// </summary>
    private StoppedColor _lineColor = new StoppedColor { Default = Colors.Black };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("line-color")]
    public StoppedColor LineColor
    {
        get => _lineColor;
        set => SetWithMarkDirty(ref _lineColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Lengths of the alternating dashes and gaps forming the dash pattern,
    /// scaled by the line width.
    /// </summary>
    private StoppedFloatArray _lineDashArray = new StoppedFloatArray() { Default = [0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("line-dasharray")]
    public StoppedFloatArray LineDashArray
    {
        get => _lineDashArray;
        set => SetWithMarkDirty(ref _lineDashArray, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Intensity with which the line emits light (3D rendering only).
    /// </summary>
    private StoppedFloat _lineEmissiveStrength = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-emissive-strength")]
    public StoppedFloat LineEmissiveStrength
    {
        get => _lineEmissiveStrength;
        set => SetWithMarkDirty(ref _lineEmissiveStrength, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Width of a line casing drawn outside the line's actual path, in pixels.
    /// </summary>
    private StoppedFloat _lineGapWidth = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-gap-width")]
    public StoppedFloat LineGapWidth
    {
        get => _lineGapWidth;
        set => SetWithMarkDirty(ref _lineGapWidth, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// A gradient color used to color a line along its length.
    /// </summary>
    private StoppedColor _lineGradient = new StoppedColor() { Default = Colors.Empty };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("line-gradient")]
    public StoppedColor LineGradient
    {
        get => _lineGradient;
        set => SetWithMarkDirty(ref _lineGradient, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Opacity applied to parts of the line occluded by 3D features.
    /// </summary>
    private StoppedFloat _lineOcclusionOpacity = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-occlusion-opacity")]
    public StoppedFloat LineOcclusionOpacity
    {
        get => _lineOcclusionOpacity;
        set => SetWithMarkDirty(ref _lineOcclusionOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The line's offset perpendicular to its direction, in pixels.
    /// </summary>
    private StoppedFloat _lineOffset = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-offset")]
    public StoppedFloat LineOffset
    {
        get => _lineOffset;
        set => SetWithMarkDirty(ref _lineOffset, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// The opacity at which the line is drawn.
    /// </summary>
    private StoppedFloat _lineOpacity = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-opacity")]
    public StoppedFloat LineOpacity
    {
        get => _lineOpacity;
        set => SetWithMarkDirty(ref _lineOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Name of the sprite image used for drawing image lines.
    /// </summary>
    private StoppedString _linePattern = new StoppedString { Default = string.Empty };

    [JsonConverter(typeof(StoppedStringConverter))]
    [JsonPropertyName("line-pattern")]
    public StoppedString LinePattern
    {
        get => _linePattern;
        set => SetWithMarkDirty(ref _linePattern, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Offset of the line geometry, in pixels.
    /// </summary>
    private StoppedFloatArray _lineTranslate = new StoppedFloatArray() { Default = [0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("line-translate")]
    public StoppedFloatArray LineTranslate
    {
        get => _lineTranslate;
        set => SetWithMarkDirty(ref _lineTranslate, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether the line translation is relative to the map or the viewport.
    /// </summary>
    private string _lineTranslateAnchor = "map";

    [JsonPropertyName("line-translate-anchor")]
    public string LineTranslateAnchor
    {
        get => _lineTranslateAnchor;
        set => SetWithMarkDirty(ref _lineTranslateAnchor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Start and end stop positions of the trimmed (hidden) part of the line.
    /// </summary>
    private float[] _lineTrimOffset = [0, 0];

    [JsonPropertyName("line-trim-offset")]
    public float[] LineTrimOffset
    {
        get => _lineTrimOffset;
        set => SetWithMarkDirty(ref _lineTrimOffset, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Stroke thickness, in pixels.
    /// </summary>
    private StoppedFloat _lineWidth = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-width")]
    public StoppedFloat LineWidth
    {
        get => _lineWidth;
        set => SetWithMarkDirty(ref _lineWidth, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// The color with which SDF icons are tinted.
    /// </summary>
    private StoppedColor _iconColor = new StoppedColor { Default = Colors.Black };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("icon-color")]
    public StoppedColor IconColor
    {
        get => _iconColor;
        set => SetWithMarkDirty(ref _iconColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Maximum brightness of the icon color, in the range 0 to 1.
    /// </summary>
    private StoppedFloat _iconColorBrightnessMax = new StoppedFloat { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-color-brightness-max")]
    public StoppedFloat IconColorBrightnessMax
    {
        get => _iconColorBrightnessMax;
        set => SetWithMarkDirty(ref _iconColorBrightnessMax, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Minimum brightness of the icon color, in the range 0 to 1.
    /// </summary>
    private StoppedFloat _iconColorBrightnessMin = new StoppedFloat { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-color-brightness-min")]
    public StoppedFloat IconColorBrightnessMin
    {
        get => _iconColorBrightnessMin;
        set => SetWithMarkDirty(ref _iconColorBrightnessMin, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Contrast adjustment of the icon color, in the range -1 to 1.
    /// </summary>
    private StoppedFloat _iconColorContrast = new StoppedFloat { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-color-contrast")]
    public StoppedFloat IconColorContrast
    {
        get => _iconColorContrast;
        set => SetWithMarkDirty(ref _iconColorContrast, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Saturation adjustment of the icon color, in the range -1 to 1.
    /// </summary>
    private StoppedFloat _iconColorSaturation = new StoppedFloat { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-color-saturation")]
    public StoppedFloat IconColorSaturation
    {
        get => _iconColorSaturation;
        set => SetWithMarkDirty(ref _iconColorSaturation, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Intensity with which the icon emits light (3D rendering only).
    /// </summary>
    private StoppedFloat _iconEmissiveStrength = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-emissive-strength")]
    public StoppedFloat IconEmissiveStrength
    {
        get => _iconEmissiveStrength;
        set => SetWithMarkDirty(ref _iconEmissiveStrength, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Blur applied to the icon halo, in pixels.
    /// </summary>
    private StoppedFloat _iconHaloBlur = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-halo-blur")]
    public StoppedFloat IconHaloBlur
    {
        get => _iconHaloBlur;
        set => SetWithMarkDirty(ref _iconHaloBlur, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The color of the icon halo.
    /// </summary>
    private StoppedColor _iconHaloColor = new StoppedColor { Default = Colors.Empty };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("icon-halo-color")]
    public StoppedColor IconHaloColor
    {
        get => _iconHaloColor;
        set => SetWithMarkDirty(ref _iconHaloColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Width of the icon halo, in pixels.
    /// </summary>
    private StoppedFloat _iconHaloWidth = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-halo-width")]
    public StoppedFloat IconHaloWidth
    {
        get => _iconHaloWidth;
        set => SetWithMarkDirty(ref _iconHaloWidth, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Fade progress between two icon images when transitioning, in the range 0 to 1.
    /// </summary>
    private StoppedFloat _iconImageCrossFade = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-image-cross-fade")]
    public StoppedFloat IconImageCrossFade
    {
        get => _iconImageCrossFade;
        set => SetWithMarkDirty(ref _iconImageCrossFade, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Opacity applied to parts of the icon occluded by 3D features.
    /// </summary>
    private StoppedFloat _iconOcclusionOpacity = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-occlusion-opacity")]
    public StoppedFloat IconOcclusionOpacity
    {
        get => _iconOcclusionOpacity;
        set => SetWithMarkDirty(ref _iconOcclusionOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The opacity at which the icon is drawn.
    /// </summary>
    private StoppedFloat _iconOpacity = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-opacity")]
    public StoppedFloat IconOpacity
    {
        get => _iconOpacity;
        set => SetWithMarkDirty(ref _iconOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Offset of the icon, in pixels.
    /// </summary>
    private StoppedFloatArray _iconTranslate = new StoppedFloatArray() { Default = [0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("icon-translate")]
    public StoppedFloatArray IconTranslate
    {
        get => _iconTranslate;
        set => SetWithMarkDirty(ref _iconTranslate, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether the icon translation is relative to the map or the viewport.
    /// </summary>
    private StoppedEnum<MapAlignment> _iconTranslateAnchor = new StoppedEnum<MapAlignment> { Default = MapAlignment.Map };

    [JsonConverter(typeof(StoppedEnumConverter<MapAlignment>))]
    [JsonPropertyName("icon-translate-anchor")]
    public StoppedEnum<MapAlignment> IconTranslateAnchor
    {
        get => _iconTranslateAnchor;
        set => SetWithMarkDirty(ref _iconTranslateAnchor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The color with which the text is drawn.
    /// </summary>
    private StoppedColor _textColor = new StoppedColor { Default = Colors.Black };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("text-color")]
    public StoppedColor TextColor
    {
        get => _textColor;
        set => SetWithMarkDirty(ref _textColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Intensity with which the text emits light (3D rendering only).
    /// </summary>
    private StoppedFloat _textEmissiveStrength = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-emissive-strength")]
    public StoppedFloat TextEmissiveStrength
    {
        get => _textEmissiveStrength;
        set => SetWithMarkDirty(ref _textEmissiveStrength, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Blur applied to the text halo, in pixels.
    /// </summary>
    private StoppedFloat _textHaloBlur = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-halo-blur")]
    public StoppedFloat TextHaloBlur
    {
        get => _textHaloBlur;
        set => SetWithMarkDirty(ref _textHaloBlur, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The color of the text halo.
    /// </summary>
    private StoppedColor _textHaloColor = new StoppedColor { Default = Colors.Empty };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("text-halo-color")]
    public StoppedColor TextHaloColor
    {
        get => _textHaloColor;
        set => SetWithMarkDirty(ref _textHaloColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Width of the text halo, in pixels.
    /// </summary>
    private StoppedFloat _textHaloWidth = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-halo-width")]
    public StoppedFloat TextHaloWidth
    {
        get => _textHaloWidth;
        set => SetWithMarkDirty(ref _textHaloWidth, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Opacity applied to parts of the text occluded by 3D features.
    /// </summary>
    private StoppedFloat _textOcclusionOpacity = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-occlusion-opacity")]
    public StoppedFloat TextOcclusionOpacity
    {
        get => _textOcclusionOpacity;
        set => SetWithMarkDirty(ref _textOcclusionOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The opacity at which the text is drawn.
    /// </summary>
    private StoppedFloat _textOpacity = new StoppedFloat { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-opacity")]
    public StoppedFloat TextOpacity
    {
        get => _textOpacity;
        set => SetWithMarkDirty(ref _textOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Offset of the text, in pixels.
    /// </summary>
    private StoppedFloatArray _textTranslate = new StoppedFloatArray() { Default = [0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("text-translate")]
    public StoppedFloatArray TextTranslate
    {
        get => _textTranslate;
        set => SetWithMarkDirty(ref _textTranslate, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether the text translation is relative to the map or the viewport.
    /// </summary>
    private StoppedEnum<MapAlignment> _textTranslateAnchor = new StoppedEnum<MapAlignment> { Default = MapAlignment.Map };

    [JsonConverter(typeof(StoppedEnumConverter<MapAlignment>))]
    [JsonPropertyName("text-translate-anchor")]
    public StoppedEnum<MapAlignment> TextTranslateAnchor
    {
        get => _textTranslateAnchor;
        set => SetWithMarkDirty(ref _textTranslateAnchor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Maximum brightness of the raster layer, in the range 0 to 1.
    /// </summary>
    private StoppedFloat _rasterBrightnessMax = new StoppedFloat { Default = 1.0f };

    [JsonPropertyName("raster-brightness-max")]
    public StoppedFloat RasterBrightnessMax
    {
        get => _rasterBrightnessMax;
        set => SetWithMarkDirty(ref _rasterBrightnessMax, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Minimum brightness of the raster layer, in the range 0 to 1.
    /// </summary>
    private StoppedFloat _rasterBrightnessMin = new StoppedFloat { Default = 0.0f };

    [JsonPropertyName("raster-brightness-min")]
    public StoppedFloat RasterBrightnessMin
    {
        get => _rasterBrightnessMin;
        set => SetWithMarkDirty(ref _rasterBrightnessMin, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Color to use for coloring the raster image.
    /// </summary>
    private StoppedColor _rasterColor = new StoppedColor() { Default = Colors.Empty };

    [JsonConverter(typeof(StoppedColorConverter))]
    [JsonPropertyName("raster-color")]
    public StoppedColor RasterColor
    {
        get => _rasterColor;
        set => SetWithMarkDirty(ref _rasterColor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Mixing weights used to color the raster image.
    /// </summary>
    private StoppedFloatArray _rasterColorMix = new StoppedFloatArray { Default = [0.2126f, 0.7152f, 0.0722f, 0.0f] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("raster-color-mix")]
    public StoppedFloatArray RasterColorMix
    {
        get => _rasterColorMix;
        set => SetWithMarkDirty(ref _rasterColorMix, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Range of the input values mapped to the raster color.
    /// </summary>
    private StoppedFloatArray _rasterColorRange = new StoppedFloatArray() { Default = [] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("raster-color-range")]
    public StoppedFloatArray RasterColorRange
    {
        get => _rasterColorRange;
        set => SetWithMarkDirty(ref _rasterColorRange, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Contrast adjustment of the raster layer, in the range -1 to 1.
    /// </summary>
    private StoppedFloat _rasterContrast = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("raster-contrast")]
    public StoppedFloat RasterContrast
    {
        get => _rasterContrast;
        set => SetWithMarkDirty(ref _rasterContrast, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Intensity with which the raster layer emits light (3D rendering only).
    /// </summary>
    private StoppedFloat _rasterEmissiveStrength = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("raster-emissive-strength")]
    public StoppedFloat RasterEmissiveStrength
    {
        get => _rasterEmissiveStrength;
        set => SetWithMarkDirty(ref _rasterEmissiveStrength, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Fade duration when a new tile is added, in milliseconds.
    /// </summary>
    private StoppedFloat _rasterFadeDuration = new StoppedFloat() { Default = 300.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("raster-fade-duration")]
    public StoppedFloat RasterFadeDuration
    {
        get => _rasterFadeDuration;
        set => SetWithMarkDirty(ref _rasterFadeDuration, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Hue rotation of the raster layer, in degrees.
    /// </summary>
    private StoppedFloat _rasterHueRotate = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("raster-hue-rotate")]
    public StoppedFloat RasterHueRotate
    {
        get => _rasterHueRotate;
        set => SetWithMarkDirty(ref _rasterHueRotate, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The opacity at which the raster image is drawn.
    /// </summary>
    private StoppedFloat _rasterOpacity = new StoppedFloat() { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("raster-opacity")]
    public StoppedFloat RasterOpacity
    {
        get => _rasterOpacity;
        set => SetWithMarkDirty(ref _rasterOpacity, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Resampling applied when scaling the raster image; "linear" or "nearest".
    /// </summary>
    private string _rasterResampling = "linear";

    [JsonPropertyName("raster-resampling")]
    public string RasterResampling
    {
        get => _rasterResampling;
        set => SetWithMarkDirty(ref _rasterResampling, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Saturation adjustment of the raster layer, in the range -1 to 1.
    /// </summary>
    private StoppedFloat _rasterSaturation = new StoppedFloat() { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("raster-saturation")]
    public StoppedFloat RasterSaturation
    {
        get => _rasterSaturation;
        set => SetWithMarkDirty(ref _rasterSaturation, value, StyleDirtyState.RedrawOnly);
    }

    private void SetWithMarkDirty<T>(ref T field, T value, StyleDirtyState state)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            MarkDirty(state);
        }
    }

}