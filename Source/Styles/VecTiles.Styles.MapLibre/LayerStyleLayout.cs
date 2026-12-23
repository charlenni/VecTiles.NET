using System.Text.Json.Serialization;
using VecTiles.Common.Enums;
using VecTiles.Common.Primitives;
using VecTiles.Styles.MapLibre.Enums;
using VecTiles.Styles.MapLibre.Expressions;
using VecTiles.Styles.MapLibre.Json.Converter;

namespace VecTiles.Styles.MapLibre;

/// <summary>
/// Class holding Layout data in Json format
/// </summary>
public class LayerStyleLayout
{
    private StyleDirtyState _dirtyState = StyleDirtyState.Clean;

    /// <summary>
    /// Gets the current dirty state of this layout.
    /// </summary>
    [JsonIgnore]
    public StyleDirtyState DirtyState => _dirtyState;

    /// <summary>
    /// Marks the layout as dirty with the given state.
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
    /// Visibility of the layer; "visible" or "none".
    /// </summary>
    private string _visibility = "visible";

    [JsonPropertyName("visibility")]
    public string Visibility
    {
        get => _visibility;
        set => SetWithMarkDirty(ref _visibility, value, StyleDirtyState.RedrawOnly);
    }

    /// <summary>
    /// Sorts features in ascending order based on this value for circle layers.
    /// </summary>
    private StoppedFloat _circleSortKey = new StoppedFloat() { Default = 0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("circle-sort-key")]
    public StoppedFloat CircleSortKey
    {
        get => _circleSortKey;
        set => SetWithMarkDirty(ref _circleSortKey, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Sorts features in ascending order based on this value for fill layers.
    /// </summary>
    private StoppedFloat _fillSortKey = new StoppedFloat() { Default = 0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("fill-sort-key")]
    public StoppedFloat FillSortKey
    {
        get => _fillSortKey;
        set => SetWithMarkDirty(ref _fillSortKey, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// The display of line endings; "butt", "round", or "square".
    /// </summary>
    private string _lineCap = "butt";

    [JsonPropertyName("line-cap")]
    public string LineCap
    {
        get => _lineCap;
        set => SetWithMarkDirty(ref _lineCap, value, StyleDirtyState.Retessellate);
    }

    /// <summary>
    /// The display of lines when joining; "bevel", "round", or "miter".
    /// </summary>
    private string _lineJoin = "miter";

    [JsonPropertyName("line-join")]
    public string LineJoin
    {
        get => _lineJoin;
        set => SetWithMarkDirty(ref _lineJoin, value, StyleDirtyState.Retessellate);
    }

    /// <summary>
    /// Used to automatically convert miter joins to bevel joins for sharp angles.
    /// </summary>
    private StoppedFloat _lineMiterLimit = new StoppedFloat { Default = 2.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-miter-limit")]
    public StoppedFloat LineMiterLimit
    {
        get => _lineMiterLimit;
        set => SetWithMarkDirty(ref _lineMiterLimit, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Used to automatically convert round joins to miter joins for shallow angles.
    /// </summary>
    private StoppedFloat _lineRoundLimit = new StoppedFloat { Default = 1.05f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-round-limit")]
    public StoppedFloat LineRoundLimit
    {
        get => _lineRoundLimit;
        set => SetWithMarkDirty(ref _lineRoundLimit, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Sorts features in ascending order based on this value for line layers.
    /// </summary>
    private StoppedFloat _lineSortKey = new StoppedFloat() { Default = 0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("line-sort-key")]
    public StoppedFloat LineSortKey
    {
        get => _lineSortKey;
        set => SetWithMarkDirty(ref _lineSortKey, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Whether the icon may be placed overlapping other symbols.
    /// </summary>
    private bool _iconAllowOverlap = false;

    [JsonPropertyName("icon-allow-overlap")]
    public bool IconAllowOverlap
    {
        get => _iconAllowOverlap;
        set => SetWithMarkDirty(ref _iconAllowOverlap, value, StyleDirtyState.RedrawOnly);
    }

    /// <summary>
    /// Part of the icon placed closest to the anchor position.
    /// </summary>
    private Anchor _iconAnchor = Anchor.Center;

    [JsonConverter(typeof(EnumConverter<Anchor>))]
    [JsonPropertyName("icon-anchor")]
    public Anchor IconAnchor
    {
        get => _iconAnchor;
        set => SetWithMarkDirty(ref _iconAnchor, value, StyleDirtyState.RedrawOnly);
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
    /// Whether other symbols may be placed overlapping the icon, ignoring collision.
    /// </summary>
    private bool _iconIgnorePlacement = false;

    [JsonPropertyName("icon-ignore-placement")]
    public bool IconIgnorePlacement
    {
        get => _iconIgnorePlacement;
        set => SetWithMarkDirty(ref _iconIgnorePlacement, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Name of the sprite image used for the icon; supports field placeholders.
    /// </summary>
    private StoppedString _iconImage = new StoppedString() { Default = string.Empty };

    [JsonConverter(typeof(StoppedStringConverter))]
    [JsonPropertyName("icon-image")]
    public StoppedString IconImage
    {
        get => _iconImage;
        set => SetWithMarkDirty(ref _iconImage, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Whether the icon is kept upright when placed on a line.
    /// </summary>
    private bool _iconKeepUpright = false;

    [JsonPropertyName("icon-keep-upright")]
    public bool IconKeepUpright
    {
        get => _iconKeepUpright;
        set => SetWithMarkDirty(ref _iconKeepUpright, value, StyleDirtyState.RedrawOnly);
    }

    /// <summary>
    /// Offset of the icon relative to its anchor position, in pixels.
    /// </summary>
    private StoppedFloatArray _iconOffset = new StoppedFloatArray { Default = [0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("icon-offset")]
    public StoppedFloatArray IconOffset
    {
        get => _iconOffset;
        set => SetWithMarkDirty(ref _iconOffset, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether the icon is optional (hidden when it overlaps other symbols
    /// while the text is still shown).
    /// </summary>
    private bool _iconOptional = false;

    [JsonPropertyName("icon-optional")]
    public bool IconOptional
    {
        get => _iconOptional;
        set => SetWithMarkDirty(ref _iconOptional, value, StyleDirtyState.RedrawOnly);
    }

    /// <summary>
    /// Extra space around the icon used for collision detection, in pixels.
    /// </summary>
    private StoppedFloat _iconPadding = new StoppedFloat { Default = 2.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-padding")]
    public StoppedFloat IconPadding
    {
        get => _iconPadding;
        set => SetWithMarkDirty(ref _iconPadding, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Orientation of the icon when the map is pitched; map, viewport, or auto.
    /// </summary>
    private MapAlignment _iconPitchAlignment = MapAlignment.Auto;

    [JsonConverter(typeof(EnumConverter<MapAlignment>))]
    [JsonPropertyName("icon-pitch-alignment")]
    public MapAlignment IconPitchAlignment
    {
        get => _iconPitchAlignment;
        set => SetWithMarkDirty(ref _iconPitchAlignment, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Rotation of the icon in degrees clockwise.
    /// </summary>
    private StoppedFloat _iconRotate = new StoppedFloat { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-rotate")]
    public StoppedFloat IconRotate
    {
        get => _iconRotate;
        set => SetWithMarkDirty(ref _iconRotate, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// In combination with symbol placement, the orientation of the icon;
    /// map, viewport, or auto.
    /// </summary>
    private MapAlignment _iconRotationAlignment = MapAlignment.Auto;

    [JsonConverter(typeof(EnumConverter<MapAlignment>))]
    [JsonPropertyName("icon-rotation-alignment")]
    public MapAlignment IconRotationAlignment
    {
        get => _iconRotationAlignment;
        set => SetWithMarkDirty(ref _iconRotationAlignment, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Scale factor of the icon.
    /// </summary>
    private StoppedFloat _iconSize = new StoppedFloat { Default = 1.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("icon-size")]
    public StoppedFloat IconSize
    {
        get => _iconSize;
        set => SetWithMarkDirty(ref _iconSize, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// How the icon is scaled to fit the text; none, width, height, or both.
    /// </summary>
    private IconTextFit _iconTextFit = IconTextFit.None;

    [JsonConverter(typeof(EnumConverter<IconTextFit>))]
    [JsonPropertyName("icon-text-fit")]
    public IconTextFit IconTextFit
    {
        get => _iconTextFit;
        set => SetWithMarkDirty(ref _iconTextFit, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Size of the padding around the text when the icon is fitted to it, in pixels.
    /// </summary>
    private StoppedFloatArray _iconTextFitPadding = new StoppedFloatArray { Default = [0, 0, 0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("icon-text-fit-padding")]
    public StoppedFloatArray IconTextFitPadding
    {
        get => _iconTextFitPadding;
        set => SetWithMarkDirty(ref _iconTextFitPadding, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Whether symbols may be placed partially outside the tile bounds.
    /// </summary>
    private bool _symbolAvoidEdges = false;

    [JsonPropertyName("symbol-avoid-edges")]
    public bool SymbolAvoidEdges
    {
        get => _symbolAvoidEdges;
        set => SetWithMarkDirty(ref _symbolAvoidEdges, value, StyleDirtyState.RedrawOnly);
    }

    /// <summary>
    /// How symbols are placed along the geometry; point, line, or line-center.
    /// </summary>
    private StoppedEnum<SymbolPlacement> _symbolPlacement = new StoppedEnum<SymbolPlacement>
        { Default = Common.Enums.SymbolPlacement.Point };

    [JsonConverter(typeof(StoppedEnumConverter<SymbolPlacement>))]
    [JsonPropertyName("symbol-placement")]
    public StoppedEnum<SymbolPlacement> SymbolPlacement
    {
        get => _symbolPlacement;
        set => SetWithMarkDirty(ref _symbolPlacement, value, StyleDirtyState.RedrawOnly);
    }

    /// <summary>
    /// Sorts features in ascending order based on this value for symbol layers.
    /// </summary>
    private StoppedFloat _symbolSortKey = new StoppedFloat() { Default = 0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("symbol-sort-key")]
    public StoppedFloat SymbolSortKey
    {
        get => _symbolSortKey;
        set => SetWithMarkDirty(ref _symbolSortKey, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Distance between symbols on a line, in pixels.
    /// </summary>
    private StoppedFloat _symbolSpacing = new StoppedFloat { Default = 250.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("symbol-spacing")]
    public StoppedFloat SymbolSpacing
    {
        get => _symbolSpacing;
        set => SetWithMarkDirty(ref _symbolSpacing, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether symbols are elevated above 3D features (3D rendering only).
    /// </summary>
    private bool _symbolZElevate = false;

    [JsonPropertyName("symbol-z-elevate")]
    public bool SymbolZElevate
    {
        get => _symbolZElevate;
        set => SetWithMarkDirty(ref _symbolZElevate, value, StyleDirtyState.RedrawOnly);
    }

    /// <summary>
    /// How symbols are ordered vertically; source, viewport-y, or auto.
    /// </summary>
    private SymbolZOrder _symbolZOrder = SymbolZOrder.Auto;

    [JsonConverter(typeof(EnumConverter<SymbolZOrder>))]
    [JsonPropertyName("symbol-z-order")]
    public SymbolZOrder SymbolZOrder
    {
        get => _symbolZOrder;
        set => SetWithMarkDirty(ref _symbolZOrder, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Whether the text may be placed overlapping other symbols.
    /// </summary>
    private StoppedBoolean _textAllowOverlap = new StoppedBoolean() { Default = false };

    [JsonConverter(typeof(StoppedBooleanConverter))]
    [JsonPropertyName("text-allow-overlap")]
    public StoppedBoolean TextAllowOverlap
    {
        get => _textAllowOverlap;
        set => SetWithMarkDirty(ref _textAllowOverlap, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Part of the text placed closest to the anchor position.
    /// </summary>
    private Anchor _textAnchor = Anchor.Center;

    [JsonConverter(typeof(EnumConverter<Anchor>))]
    [JsonPropertyName("text-anchor")]
    public Anchor TextAnchor
    {
        get => _textAnchor;
        set => SetWithMarkDirty(ref _textAnchor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Value used as the label text; supports field placeholders like "{name}".
    /// </summary>
    private StoppedString _textField = new StoppedString() { Default =  string.Empty };

    [JsonConverter(typeof(StoppedStringConverter))]
    [JsonPropertyName("text-field")]
    public StoppedString TextField
    {
        get => _textField;
        set => SetWithMarkDirty(ref _textField, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Font names used to display the text; empty means the style has no text-font.
    /// </summary>
    private string[] _textFont = [];

    [JsonPropertyName("text-font")]
    [JsonConverter(typeof(TextFontConverter))]
    // Empty = the style does not specify a font; TextBuilder falls back to
    // DefaultFontNames on its own, so that only really used fonts are reported
    public string[] TextFont
    {
        get => _textFont;
        set => SetWithMarkDirty(ref _textFont, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether other symbols may be placed overlapping the text, ignoring collision.
    /// </summary>
    private StoppedBoolean _textIgnorePlacement = new StoppedBoolean() { Default = false };

    [JsonConverter(typeof(StoppedBooleanConverter))]
    [JsonPropertyName("text-ignore-placement")]
    public StoppedBoolean TextIgnorePlacement
    {
        get => _textIgnorePlacement;
        set => SetWithMarkDirty(ref _textIgnorePlacement, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Text justification; left, center, or right.
    /// </summary>
    private TextJustify _textJustify = TextJustify.Auto;

    [JsonConverter(typeof(EnumConverter<TextJustify>))]
    [JsonPropertyName("text-justify")]
    public TextJustify TextJustify
    {
        get => _textJustify;
        set => SetWithMarkDirty(ref _textJustify, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Whether the text is kept upright when placed along a line.
    /// </summary>
    private bool _textKeepUpright = true;

    [JsonPropertyName("text-keep-upright")]
    public bool TextKeepUpright
    {
        get => _textKeepUpright;
        set => SetWithMarkDirty(ref _textKeepUpright, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Spacing between text characters, in ems.
    /// </summary>
    private StoppedFloat _textLetterSpacing = new StoppedFloat { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-letter-spacing")]
    public StoppedFloat TextLetterSpacing
    {
        get => _textLetterSpacing;
        set => SetWithMarkDirty(ref _textLetterSpacing, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Line height for multi-line text, as a multiple of the text size.
    /// </summary>
    private StoppedFloat _textLineHeight = new StoppedFloat { Default = 1.2f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-line-height")]
    public StoppedFloat TextLineHeight
    {
        get => _textLineHeight;
        set => SetWithMarkDirty(ref _textLineHeight, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Maximum angle change between consecutive characters for text on a line, in degrees.
    /// </summary>
    private StoppedFloat _textMaxAngle = new StoppedFloat { Default = 45.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-max-angle")]
    public StoppedFloat TextMaxAngle
    {
        get => _textMaxAngle;
        set => SetWithMarkDirty(ref _textMaxAngle, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Maximum width of a line of text, in ems, before wrapping.
    /// </summary>
    private StoppedFloat _textMaxWidth = new StoppedFloat { Default = 10.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-max-width")]
    public StoppedFloat TextMaxWidth
    {
        get => _textMaxWidth;
        set => SetWithMarkDirty(ref _textMaxWidth, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Offset of the text relative to its anchor, in ems.
    /// </summary>
    private StoppedFloatArray _textOffset = new StoppedFloatArray { Default = [0, 0] };

    [JsonConverter(typeof(StoppedFloatArrayConverter))]
    [JsonPropertyName("text-offset")]
    public StoppedFloatArray TextOffset
    {
        get => _textOffset;
        set => SetWithMarkDirty(ref _textOffset, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Whether the text is optional (hidden when it overlaps other symbols
    /// while the icon is still shown).
    /// </summary>
    private bool _textOptional = false;

    [JsonPropertyName("text-optional")]
    public bool TextOptional
    {
        get => _textOptional;
        set => SetWithMarkDirty(ref _textOptional, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Extra space around the text used for collision detection, in pixels.
    /// </summary>
    private StoppedFloat _textPadding = new StoppedFloat { Default = 2.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-padding")]
    public StoppedFloat TextPadding
    {
        get => _textPadding;
        set => SetWithMarkDirty(ref _textPadding, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Orientation of the text when the map is pitched; map, viewport, or auto.
    /// </summary>
    private string _textPitchAlignment = "auto";

    [JsonPropertyName("text-pitch-alignment")]
    public string TextPitchAlignment
    {
        get => _textPitchAlignment;
        set => SetWithMarkDirty(ref _textPitchAlignment, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Radial offset of the text, in the direction determined by the anchor, in ems.
    /// </summary>
    private StoppedFloat _textRadialOffset = new StoppedFloat { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-radial-offset")]
    public StoppedFloat TextRadialOffset
    {
        get => _textRadialOffset;
        set => SetWithMarkDirty(ref _textRadialOffset, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Rotation of the text in degrees clockwise.
    /// </summary>
    private StoppedFloat _textRotate = new StoppedFloat { Default = 0.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-rotate")]
    public StoppedFloat TextRotate
    {
        get => _textRotate;
        set => SetWithMarkDirty(ref _textRotate, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// In combination with symbol placement, the orientation of the text;
    /// map, viewport, or auto.
    /// </summary>
    private MapAlignment _textRotationAlignment = MapAlignment.Auto;

    [JsonConverter(typeof(EnumConverter<MapAlignment>))]
    [JsonPropertyName("text-rotation-alignment")]
    public MapAlignment TextRotationAlignment
    {
        get => _textRotationAlignment;
        set => SetWithMarkDirty(ref _textRotationAlignment, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Size of the text, in pixels.
    /// </summary>
    private StoppedFloat _textSize = new StoppedFloat { Default = 16.0f };

    [JsonConverter(typeof(StoppedFloatConverter))]
    [JsonPropertyName("text-size")]
    public StoppedFloat TextSize
    {
        get => _textSize;
        set => SetWithMarkDirty(ref _textSize, value, StyleDirtyState.Retessellate);
    }


    /// <summary>
    /// Capitalization of the text; none, uppercase, or lowercase.
    /// </summary>
    private StoppedEnum<TextTransform> _textTransform = new StoppedEnum<TextTransform>() { Default = Common.Enums.TextTransform.None };

    [JsonConverter(typeof(StoppedEnumConverter<TextTransform>))]
    [JsonPropertyName("text-transform")]
    public StoppedEnum<TextTransform> TextTransform
    {
        get => _textTransform;
        set => SetWithMarkDirty(ref _textTransform, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Anchor positions the text may be placed at when it would collide otherwise;
    /// used instead of a fixed text-anchor.
    /// </summary>
    private string[] _textVariableAnchor = [];

    [JsonPropertyName("text-variable-anchor")]
    [JsonConverter(typeof(StringArrayConverter))]
    public string[] TextVariableAnchor
    {
        get => _textVariableAnchor;
        set => SetWithMarkDirty(ref _textVariableAnchor, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Preferred writing modes for text on a line, e.g. "horizontal" or "vertical".
    /// </summary>
    private string[] _textWritingMode = [];

    [JsonPropertyName("text-writing-mode")]
    public string[] TextWritingMode
    {
        get => _textWritingMode;
        set => SetWithMarkDirty(ref _textWritingMode, value, StyleDirtyState.RedrawOnly);
    }


    /// <summary>
    /// Gets an empty layout instance with default property values.
    /// </summary>
    public static LayerStyleLayout Empty = new LayerStyleLayout();
    private void SetWithMarkDirty<T>(ref T field, T value, StyleDirtyState state)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            MarkDirty(state);
        }
    }

}