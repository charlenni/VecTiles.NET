using System.Text.Json.Nodes;

namespace VecTiles.Styles.MapLibre;

/// <summary>
/// Rewrites a MapLibre style JSON before it is deserialized into a
/// <see cref="StyleFile"/> (see <see cref="StyleFileLoader.Load"/>), so a
/// style can be adapted to the language of the labels and to other tile data
/// of the same schema without editing the style file itself.
/// </summary>
public static class StyleRewrite
{
    /// <summary>
    /// Replaces the text fields of all layers that show a name with an
    /// expression that prefers the localized name attribute
    /// ("name:&lt;language code&gt;", e.g. "name:ar"), falling back to the
    /// plain name, which the tile data provides for the local language.
    /// Layers showing other fields (e.g. road shields with the route number)
    /// keep their text field.
    /// </summary>
    /// <param name="style">The style JSON to rewrite in place.</param>
    /// <param name="languageCode">Language code of the name attribute to prefer.</param>
    public static void RewriteLabelLanguage(JsonNode style, string languageCode)
    {
        if (style["layers"] is not JsonArray layers)
        {
            return;
        }

        foreach (var layer in layers.OfType<JsonObject>())
        {
            if (layer["layout"]?["text-field"] is not JsonNode textField)
            {
                continue;
            }

            // The name detection uses the JSON of the text field, so both the
            // token form ("{name}") and expression forms are covered
            if (!textField.ToJsonString().Contains("name", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            layer["layout"]!["text-field"] = CoalesceName(languageCode);
        }
    }

    /// <summary>
    /// Replaces the URLs of the vector sources of the style with the given
    /// tile source URL (a TileJSON URL or a tile URL template), so a style
    /// can draw other tile data of the same schema. Raster and other sources
    /// keep their URLs.
    /// </summary>
    /// <param name="style">The style JSON to rewrite in place.</param>
    /// <param name="tileSourceUrl">TileJSON URL or tile URL template for the vector sources.</param>
    public static void RewriteTileSourceUrls(JsonNode style, string tileSourceUrl)
    {
        if (style["sources"] is not JsonObject sources)
        {
            return;
        }

        // A JsonObject enumerates key/value pairs, so the source nodes are
        // taken from the pairs
        foreach (var source in sources.Select(pair => pair.Value).OfType<JsonObject>())
        {
            if (source["type"]?.GetValue<string>() == "vector")
            {
                source["url"] = tileSourceUrl;
            }
        }
    }

    private static JsonNode CoalesceName(string languageCode) =>
        JsonNode.Parse($$"""["coalesce", ["get", "name:{{languageCode}}"], ["get", "name"]]""")!;
}
