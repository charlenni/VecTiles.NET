using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;

namespace VecTiles.Common.Tests.Primitives;

/// <summary>
/// Tests for the sprite dictionary: the entries must be reachable through
/// the dictionary interface and through the Sprites property.
/// </summary>
public class SpriteDictionaryTests
{
    /// <summary>
    /// Verifies that the constructor fills both the dictionary interface and
    /// the Sprites property with the given entries.
    /// </summary>
    [Fact]
    public void ConstructorFillsDictionaryAndSpritesPropertyTest()
    {
        var airport = new Sprite(new TestBitmap(), 0, 0, 30, 30);
        var dictionary = new SpriteDictionary(new Dictionary<string, Sprite> { ["airport_11"] = airport });

        Assert.Equal(1, dictionary.Count);
        Assert.Same(airport, dictionary["airport_11"]);
        Assert.Same(airport, dictionary.Sprites["airport_11"]);
        Assert.True(dictionary.TryGetValue("airport_11", out var value));
        Assert.Same(airport, value);
    }

    /// <summary>
    /// Empty test bitmap for the sprite constructor.
    /// </summary>
    private sealed class TestBitmap : IBitmap
    {
        public byte[] Binary => [];
        public object? Native { get; set; }
    }
}
