using System.Collections.Specialized;
using System.Text.Json;
using System.Text.Json.Nodes;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.DataSources;
using VecTiles.Styles.MapLibre.Json;

namespace VecTiles.Styles.MapLibre;

/// <summary>
/// Loads an JSON style file from a file path or URL, including its
/// sources and sprites.
/// </summary>
public class StyleFileLoader
{
    /// <summary>
    /// Loads and deserializes the style file, creates its data sources, and
    /// loads the referenced sprite file.
    /// </summary>
    /// <param name="source">File path or URL of the style file.</param>
    /// <param name="createSources">Whether to create the tile data sources of the style's
    /// sources; false leaves <see cref="Source.DataSource"/> null, so the caller can attach
    /// own data sources (e.g. a Mapsforge map file given independently of the style file).</param>
    /// <param name="vectorTileConnectionFactory">Factory for the tile converter of vector
    /// sources (see <see cref="Source.VectorTileConverterFactory"/>); vector sources that
    /// load through this loader need it to provide renderable tiles.</param>
    /// <param name="labelLanguage">Optional language code that rewrites the text fields of
    /// the layers which show a name to prefer the localized name attribute of the tile
    /// data (see <see cref="StyleRewrite.RewriteLabelLanguage"/>).</param>
    /// <param name="tileSourcesUrls">Optional dictionary with source names and
    /// TileJSON URLs or tile URL templates that replaces
    /// the URLs of the sources of the style (see
    /// <see cref="StyleRewrite.RewriteTileSourcesUrls"/>).</param>
    /// <returns>The loaded style file with sources and sprites initialized.</returns>
    /// <exception cref="ArgumentException">Thrown if the file isn't a valid style file.</exception>
    public static async Task<StyleFile> Load(string source, bool createSources = true,
        Func<ITileDataSource, ITileConverter>? vectorTileConnectionFactory = null,
        string? labelLanguage = null, IReadOnlyDictionary<string, string>? tileSourcesUrls = null)
    {
        StyleFile? omtStyleFile;

        var jsonArray = await ByteDataSource.GetBytesAsync(source).ConfigureAwait(false);
        using var jsonStream = new MemoryStream(jsonArray, writable: false);

        if (labelLanguage != null || tileSourcesUrls != null)
        {
            // The rewrites operate on the raw JSON, so they run on the parsed
            // node before the style is deserialized
            var styleNode = JsonNode.Parse(jsonArray)
                ?? throw new ArgumentException($"Style '{source}' isn't valid JSON");

            if (tileSourcesUrls != null)
            {
                StyleRewrite.RewriteTileSourcesUrls(styleNode, tileSourcesUrls);
            }

            if (labelLanguage != null)
            {
                StyleRewrite.RewriteLabelLanguage(styleNode, labelLanguage);
            }

            using var rewrittenStream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(styleNode));
            omtStyleFile = JsonSerializer.Deserialize<StyleFile>(rewrittenStream, StyleJson.Options);
        }
        else
        {
            omtStyleFile = JsonSerializer.Deserialize<StyleFile>(jsonStream, StyleJson.Options);
        }

        if (omtStyleFile == null)
            throw new ArgumentException("Style file isn't valid");

        if (omtStyleFile.Layers.Length == 0)
        {
            // A TileJSON ("tiles", "vector_layers") describes tile data, not
            // the style of the map; it must be referenced by the source of a
            // style (source.url), not used as the style itself. A style
            // without layers stays allowed (e.g. for source-only loading)
            var styleNode = JsonNode.Parse(jsonArray);
            var looksLikeTileJson = styleNode?["tiles"] != null || styleNode?["vector_layers"] != null;

            if (looksLikeTileJson)
            {
                throw new ArgumentException(
                    $"'{source}' is a TileJSON, not a MapLibre style. A TileJSON is referenced by the source of a style (source.url), it is not a style itself.");
            }
        }

        // Resolve relative source file URLs against the folder of the style
        // file, so styles are independent of the working directory.
        var styleDirectory = Source.GetFileUrlDirectory(source);

        if (styleDirectory != null)
        {
            foreach (var omtSource in omtStyleFile.Sources.Values)
                omtSource.ResolveRelativeUrls(styleDirectory);
        }

        if (vectorTileConnectionFactory != null)
        {
            foreach (var omtSource in omtStyleFile.Sources.Values)
                omtSource.VectorTileConverterFactory = vectorTileConnectionFactory;
        }

        if (createSources)
        {
            try
            {
                await CreateSources(omtStyleFile.Sources).ConfigureAwait(false);
                ApplySourceCenterAndZoom(omtStyleFile);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CreateSources failed: {ex.GetType().Name}: {ex.Message}");
                throw;
            }
        }

        try
        {
            omtStyleFile.Sprites = await LoadSprites(omtStyleFile.SpriteDefinitions).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Sprite loading can fail on AOT platforms (WASM/iOS) where
            // SkiaSharp image decoding is limited. Continue without sprites.
            Console.WriteLine($"Sprite loading failed: {ex.Message}");
            omtStyleFile.Sprites = new SpriteDictionary(new Dictionary<string, Sprite>());
        }

        return omtStyleFile;
    }

    /// <summary>
    /// Names each source by its key in the dictionary and creates its data source.
    /// </summary>
    /// <param name="sources">The source descriptions of the style file, keyed by name.</param>
    /// <returns>A task that completes when all sources have been created.</returns>
    public static async Task CreateSources(Dictionary<string, Source> sources)
    {
        foreach (var source in sources)
        {
            source.Value.Name = source.Key;
            await source.Value.CreateAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Fills Center and Zoom of the style file from the first data source that
    /// provides them (e.g. the metadata of an MBTiles file), for entries the
    /// style file doesn't set itself.
    /// </summary>
    /// <param name="styleFile">The loaded style file.</param>
    private static void ApplySourceCenterAndZoom(StyleFile styleFile)
    {
        if (styleFile.Center.Length >= 2 && styleFile.Zoom.HasValue)
            return;

        var source = styleFile.Sources.Values.FirstOrDefault(s => s.Center.Length >= 2);
        if (source == null)
            return;

        if (styleFile.Center.Length < 2)
            styleFile.Center = source.Center;

        if (!styleFile.Zoom.HasValue)
            styleFile.Zoom = source.Zoom;
    }

    /// <summary>
    /// Loads a sprite atlas from its base path ("@2x" version when available,
    /// unsuffixed version as fallback), returning the dictionary of sprites.
    /// </summary>
    /// <param name="spriteFile">Base path or URL of the sprite file, without file extension.</param>
    /// <returns>The sprite dictionary with each sprite's atlas set to the loaded bitmap.</returns>
    /// <exception cref="ArgumentException">Thrown if the sprite JSON isn't valid.</exception>
    public static async Task<SpriteDictionary> LoadSprites(string spriteFile)
    {
        return await LoadSprites(new SpriteDefinitionCollection
        {
            new SpriteDefinition { Url = spriteFile }
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Loads the sprite atlases of the given sprite definitions (a single
    /// sprite URL, or the id/URL pairs of the MapLibre style spec) and merges
    /// them into one dictionary. Sprites of a definition with an id are also
    /// registered under "id:name", so style properties can reference them
    /// prefixed.
    /// </summary>
    /// <param name="spriteDefinitions">The sprite definitions of the style file.</param>
    /// <returns>The sprite dictionary with each sprite's atlas set to its loaded bitmap.</returns>
    /// <exception cref="ArgumentException">Thrown if a sprite JSON isn't valid.</exception>
    public static async Task<SpriteDictionary> LoadSprites(SpriteDefinitionCollection spriteDefinitions)
    {
        var sprites = new Dictionary<string, Sprite>();

        foreach (var definition in spriteDefinitions)
        {
            var (bitmap, atlasSprites) = await LoadSpriteAtlas(definition.Url).ConfigureAwait(false);

            foreach (var (name, sprite) in atlasSprites)
            {
                sprite.Atlas = bitmap;

                // Sprites are always resolvable by their plain name; when
                // several definitions contain the same name, the first wins
                if (!sprites.ContainsKey(name))
                    sprites.Add(name, sprite);

                if (!string.IsNullOrEmpty(definition.Id))
                    sprites.TryAdd($"{definition.Id}:{name}", sprite);
            }
        }

        return new SpriteDictionary(sprites);
    }

    /// <summary>
    /// Loads a sprite atlas from its base path ("@2x" version when available,
    /// unsuffixed version as fallback).
    /// </summary>
    /// <param name="spriteFile">Base path or URL of the sprite file, without file extension.</param>
    /// <returns>The atlas bitmap and the dictionary of the atlas' sprite descriptions.</returns>
    /// <exception cref="ArgumentException">Thrown if the sprite JSON isn't valid.</exception>
    private static async Task<(Bitmap Bitmap, Dictionary<string, Sprite> Sprites)> LoadSpriteAtlas(string spriteFile)
    {
        Dictionary<string, Sprite>? atlasSprites;

        byte[] bitmapBytes;
        byte[] jsonBytes;

        try
        {
            bitmapBytes = await ByteDataSource.GetBytesAsync(spriteFile + "@2x.png").ConfigureAwait(false);
            jsonBytes = await ByteDataSource.GetBytesAsync(spriteFile + "@2x.json").ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Fall back to the unsuffixed versions. Both are reloaded so that
            // json and png always match each other.
            bitmapBytes = await ByteDataSource.GetBytesAsync(spriteFile + ".png").ConfigureAwait(false);
            jsonBytes = await ByteDataSource.GetBytesAsync(spriteFile + ".json").ConfigureAwait(false);
        }

        using (var stream = new MemoryStream(jsonBytes, writable: false))
        {
            atlasSprites = JsonSerializer.Deserialize<Dictionary<string, Sprite>>(stream, StyleJson.Options);
        }

        if (atlasSprites == null)
        {
            throw new ArgumentException("Sprite file isn't valid");
        }

        return (new Bitmap(bitmapBytes), atlasSprites);
    }
}
