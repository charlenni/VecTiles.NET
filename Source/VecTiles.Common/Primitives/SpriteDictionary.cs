using VecTiles.Common.Interfaces;

namespace VecTiles.Common.Primitives;

/// <summary>
/// A dictionary mapping sprite names to <see cref="Sprite"/> instances, viewable as sprites of type <see cref="ISprite"/>.
/// </summary>
public class SpriteDictionary : Dictionary<string, ISprite>
{
    /// <summary>
    /// Initializes the dictionary with the given sprite entries by name. The
    /// entries are available through the dictionary interface and through the
    /// <see cref="Sprites"/> property, which keeps the concrete sprite type.
    /// </summary>
    /// <param name="sprites">The initial sprite entries by name.</param>
    public SpriteDictionary(Dictionary<string, Sprite> sprites)
    {
        foreach (var (name, sprite) in sprites)
        {
            this[name] = sprite;
            Sprites[name] = sprite;
        }
    }

    /// <summary>
    /// Gets the sprites by name.
    /// </summary>
    public Dictionary<string, Sprite> Sprites { get; } = [];
}
