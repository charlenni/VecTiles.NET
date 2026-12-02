using System.Text.Json;
using VecTiles.Common.Enums;
using VecTiles.Common.Primitives;
using VecTiles.Styles.MapLibre.Json;

namespace VecTiles.Styles.MapboxTests;

/// <summary>
/// Tests for the sprite atlas JSON: the stretchable regions (stretchX/stretchY)
/// and the content area of a 9-sliced sprite must be read from the sprite JSON,
/// and null entries must not break the parsing (e.g. the sprite JSON of the
/// MapLibre stretchable image sample).
/// </summary>
public class SpriteStretchableImageTests
{
    /// <summary>
    /// Sprite JSON of the MapLibre "add a stretchable image" sample: a 15x15
    /// frame sprite with 2px corners and a 11px stretchable content area, next
    /// to two plain sprites with null stretch and content entries.
    /// </summary>
    private const string SampleSpriteJson = """
        {
          "layer-5-label-frame": {
            "pixelRatio": 1,
            "y": 0,
            "x": 32,
            "height": 15,
            "width": 15,
            "stretchX": [[2, 13]],
            "stretchY": [[2, 13]],
            "content": [2, 2, 13, 13]
          },
          "layer-5-0-base": {
            "pixelRatio": 1,
            "y": 0,
            "x": 0,
            "height": 11,
            "width": 16,
            "stretchX": null,
            "stretchY": null,
            "content": null
          }
        }
        """;

    /// <summary>
    /// Sprite JSON with the optional text-fit behavior entries of the sprite
    /// specification (textFitWidth/textFitHeight).
    /// </summary>
    private const string TextFitSpriteJson = """
        {
          "shield": {
            "pixelRatio": 1,
            "y": 0,
            "x": 0,
            "height": 20,
            "width": 30,
            "stretchX": [[5, 25]],
            "stretchY": [[5, 15]],
            "content": [5, 5, 25, 15],
            "textFitWidth": "stretchOnly",
            "textFitHeight": "proportional"
          }
        }
        """;

    /// <summary>
    /// Checks that the stretchable regions and the content area of a sprite are
    /// read from the sprite JSON.
    /// </summary>
    [Fact]
    public void StretchRegionsAndContentAreParsedTest()
    {
        var sprites = Deserialize(SampleSpriteJson);

        var frame = sprites["layer-5-label-frame"];

        Assert.Single(frame.StretchX);
        Assert.Equal(new float[] { 2f, 13f }, frame.StretchX[0]);
        Assert.Single(frame.StretchY);
        Assert.Equal(new float[] { 2f, 13f }, frame.StretchY[0]);
        Assert.Equal(new float[] { 2f, 2f, 13f, 13f }, frame.Content);
    }

    /// <summary>
    /// Checks that null stretch and content entries are read as empty lists
    /// instead of null references.
    /// </summary>
    [Fact]
    public void NullStretchAndContentEntriesAreReadAsEmptyTest()
    {
        var sprites = Deserialize(SampleSpriteJson);

        var baseSprite = sprites["layer-5-0-base"];

        Assert.Empty(baseSprite.StretchX);
        Assert.Empty(baseSprite.StretchY);
        Assert.Empty(baseSprite.Content);
    }

    /// <summary>
    /// Checks that a sprite JSON without stretch and content entries keeps the
    /// empty defaults.
    /// </summary>
    [Fact]
    public void MissingStretchAndContentEntriesKeepDefaultsTest()
    {
        var sprites = Deserialize("""{ "plain": { "pixelRatio": 1, "x": 0, "y": 0, "width": 8, "height": 8 } }""");

        var plain = sprites["plain"];

        Assert.Empty(plain.StretchX);
        Assert.Empty(plain.StretchY);
        Assert.Empty(plain.Content);
        Assert.Null(plain.TextFitWidth);
        Assert.Null(plain.TextFitHeight);
    }

    /// <summary>
    /// Checks that the text-fit behavior entries of the sprite JSON are read
    /// into the text-fit enums.
    /// </summary>
    [Fact]
    public void TextFitModesAreParsedTest()
    {
        var sprites = Deserialize(TextFitSpriteJson);

        var shield = sprites["shield"];

        Assert.Equal(SpriteTextFit.StretchOnly, shield.TextFitWidth);
        Assert.Equal(SpriteTextFit.Proportional, shield.TextFitHeight);
    }

    private static Dictionary<string, Sprite> Deserialize(string json)
    {
        return JsonSerializer.Deserialize<Dictionary<string, Sprite>>(json, StyleJson.Options)!;
    }
}
