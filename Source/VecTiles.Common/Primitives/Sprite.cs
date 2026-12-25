using System.Text.Json.Serialization;
using VecTiles.Common.Interfaces;

namespace VecTiles.Common.Primitives;

/// <summary>
/// Class holding information about bitmap regions data (sprites) in Json format
/// </summary>
public class Sprite : ISprite
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Sprite"/> class.
    /// Parameterless constructor for JSON deserialization.
    /// </summary>
    public Sprite()
    {
        Atlas = null!;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Sprite"/> class from a region within an atlas bitmap.
    /// </summary>
    /// <param name="atlas">The atlas bitmap containing the sprite.</param>
    /// <param name="x">The X-coordinate of the sprite's top-left corner within the atlas.</param>
    /// <param name="y">The Y-coordinate of the sprite's top-left corner within the atlas.</param>
    /// <param name="width">The width of the sprite in pixels.</param>
    /// <param name="height">The height of the sprite in pixels.</param>
    /// <param name="pixelRatio">The pixel ratio of the sprite. Defaults to 1.0.</param>
    public Sprite(IBitmap atlas, int x, int y, int width, int height, float pixelRatio = 1.0f)
    {
        Atlas = atlas;
        X = x;
        Y = y;
        Width = width;
        Height = height;
        PixelRatio = pixelRatio;
    }

    /// <inheritdoc/>
    [JsonIgnore]
    public IBitmap Atlas { get; set; }

    /// <inheritdoc/>
    public int X { get; set; }

    /// <inheritdoc/>
    public int Y { get; set; }

    /// <inheritdoc/>
    public int Width { get; set; }

    /// <inheritdoc/>
    public int Height { get; set; }

    /// <summary>
    /// Store for native bitmap region object.
    /// </summary>
    [JsonIgnore]
    public object? Native { get; set; }

    /// <inheritdoc/>
    public float PixelRatio { get; set; }

    private IList<float> _content = [];

    /// <summary>
    /// Gets or sets the content area of the sprite as [x1, y1, x2, y2] (left, top, right,
    /// bottom corner) used for icon-text-fit placement.
    /// </summary>
    [JsonPropertyName("content")]
    public IList<float> Content { get => _content; set => _content = value ?? []; }

    /// <summary>
    /// Gets or sets how the content area maps horizontally to its fitted box
    /// (textFitWidth entry of the sprite JSON); null when not specified.
    /// </summary>
    [JsonPropertyName("textFitWidth")]
    [JsonConverter(typeof(JsonStringEnumConverter<Enums.SpriteTextFit>))]
    public Enums.SpriteTextFit? TextFitWidth { get; set; }

    /// <summary>
    /// Gets or sets how the content area maps vertically to its fitted box
    /// (textFitHeight entry of the sprite JSON); null when not specified.
    /// </summary>
    [JsonPropertyName("textFitHeight")]
    [JsonConverter(typeof(JsonStringEnumConverter<Enums.SpriteTextFit>))]
    public Enums.SpriteTextFit? TextFitHeight { get; set; }

    /// <summary>
    /// Gets or sets whether the sprite is a signed distance field (sdf entry
    /// of the sprite JSON): the distance to the icon edge is stored in the
    /// alpha channel, so the icon is drawn with the color of icon-color and
    /// can carry a halo (icon-halo-color, icon-halo-width).
    /// </summary>
    [JsonPropertyName("sdf")]
    public bool Sdf { get; set; }

    private IList<IList<float>> _stretchX = [];

    /// <summary>
    /// Gets or sets the horizontal stretchable pixel positions of a 9-sliced sprite,
    /// each as a [start, end] range.
    /// </summary>
    [JsonPropertyName("stretchX")]
    public IList<IList<float>> StretchX { get => _stretchX; set => _stretchX = value ?? []; }

    private IList<IList<float>> _stretchY = [];

    /// <summary>
    /// Gets or sets the vertical stretchable pixel positions of a 9-sliced sprite,
    /// each as a [start, end] range.
    /// </summary>
    [JsonPropertyName("stretchY")]
    public IList<IList<float>> StretchY { get => _stretchY; set => _stretchY = value ?? []; }
}
