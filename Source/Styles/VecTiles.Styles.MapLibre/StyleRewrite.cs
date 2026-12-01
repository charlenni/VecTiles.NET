using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace VecTiles.Styles.MapLibre;

/// <summary>
/// Rewrites a MapLibre style JSON before it is deserialized into a
/// <see cref="StyleFile"/> (see <see cref="StyleFileLoader.Load"/>), so a
/// style can be adapted to the language of the labels and to other tile data
/// of the same schema without editing the style file itself.
/// </summary>
public static class StyleRewrite
{
    // Suffix of a localized name attribute: a language code ("de", "pt-BR")
    // or a script ("latin", "nonlatin"), but no other name suffix ("gross",
    // "regionalsprache")
    const string LocalizedNameSuffix = @"(?:latn|latin|nonlatin|[a-z]{2,3}(?:[-_][A-Za-z0-9]+)*)";

    // Localized name attribute: "name" with ":" or "_" and a language or
    // script suffix ("name:de", "name_en", "name:latin"), but no other
    // name-prefixed attribute ("name_left", "housenumber"); the trailing word
    // boundary keeps longer suffixes ("name_regionalsprache") from matching
    // with a shortened language code
    static readonly Regex LocalizedNameReference = new(
        @"name(?<separator>[:_])" + LocalizedNameSuffix + @"\b",
        RegexOptions.Compiled);

    // Text field that consists of a single name token ("{name}", "{name_en}")
    static readonly Regex NameTokenField = new(
        @"^\{name(?:[:_]" + LocalizedNameSuffix + @")?\}$",
        RegexOptions.Compiled);

    /// <summary>
    /// Rewrites the name references of the text fields of all layers that
    /// show a name to prefer the localized name attribute of the given
    /// language code, keeping the plain name as fallback. The rest of the
    /// text field is kept: the structure of expressions (e.g. format options
    /// or fallbacks of an existing coalesce) and the tokens of mixed text
    /// fields. The scheme of the localized name attribute ("name:&lt;language
    /// code&gt;" or "name_&lt;language code&gt;") is taken from the localized
    /// references in the text fields, so the names are also found with tile
    /// data using the underscore schema (e.g. Mapsforge); the MapLibre
    /// default (":") applies when no text field uses a localized name.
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

        var textFields = layers.OfType<JsonObject>()
            .Select(layer => layer["layout"]?["text-field"])
            .OfType<JsonNode>()
            .Where(textField => textField.ToJsonString().Contains("name", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        // The name detection uses the JSON of the text fields, so both the
        // token form ("{name}") and expression forms are covered
        var defaultSeparator = ":";
        foreach (var textField in textFields)
        {
            var match = LocalizedNameReference.Match(textField.ToJsonString());
            if (match.Success)
            {
                defaultSeparator = match.Groups["separator"].Value;
                break;
            }
        }

        foreach (var textField in textFields)
        {
            RewriteTextField(textField, defaultSeparator, languageCode);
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

    /// <summary>
    /// Replaces the URLs of the vector sources of the style with the given
    /// tile sources URL (a TileJSON URL or a tile URL template), so a style
    /// can draw other tile data of the same schema.
    /// </summary>
    /// <param name="style">The style JSON to rewrite in place.</param>
    /// <param name="tileSourceUrl">Dictionary with all source names and corresponding TileJSON URL or tile URL templates.</param>
    public static void RewriteTileSourcesUrls(JsonNode style, IReadOnlyDictionary<string, string> tileSourcesUrl)
    {
        if (style["sources"] is not JsonObject sources)
        {
            return;
        }

        // A JsonObject enumerates key/value pairs, so the source nodes are
        // taken from the pairs
        foreach (var source in sources)
        {
            if (source.Value is JsonObject value && tileSourcesUrl.TryGetValue(source.Key, out var url))
            {
                value["url"] = url;
            }
        }
    }

    static void RewriteTextField(JsonNode textField, string defaultSeparator, string languageCode)
    {
        // A text field with its own localized name reference keeps its scheme,
        // the others use the scheme of the style's text fields
        var match = LocalizedNameReference.Match(textField.ToJsonString());
        var separator = match.Success ? match.Groups["separator"].Value : defaultSeparator;
        var nameKey = $"name{separator}{languageCode}";

        if (textField is JsonValue value && value.TryGetValue<string>(out var text))
        {
            if (NameTokenField.IsMatch(text))
            {
                // A single name token becomes the coalesce expression, so the
                // plain name is the fallback
                textField.ReplaceWith(CoalesceName(nameKey));
            }
            else
            {
                // The name tokens of a mixed text field keep their form, only
                // the language key is exchanged
                var rewritten = LocalizedNameReference.Replace(text, nameKey);
                if (rewritten != text)
                {
                    textField.ReplaceWith(rewritten);
                }
            }

            return;
        }

        if (textField is JsonObject stops && stops["stops"] is JsonArray stopValues)
        {
            // The stops form of a text field ("{"stops": [[zoom, "{name}"]]}"):
            // the stop values keep their token form (a token cannot become an
            // expression inside the stops), only the language key is exchanged
            foreach (var stop in stopValues.OfType<JsonArray>())
            {
                if (stop.Count == 2 && stop[1] is JsonValue stopValue &&
                    stopValue.TryGetValue<string>(out var stopText))
                {
                    var rewritten = LocalizedNameReference.Replace(stopText, nameKey);
                    if (rewritten != stopText)
                    {
                        stop[1] = rewritten;
                    }
                }
            }

            return;
        }

        RewriteNameGets(textField, nameKey, wrapPlainName: !match.Success);
    }

    static void RewriteNameGets(JsonNode node, string nameKey, bool wrapPlainName)
    {
        switch (node)
        {
            case JsonArray array when IsNameGet(array, out var key):
                if (LocalizedNameReference.IsMatch(key))
                {
                    // Only the language key of the name reference is exchanged,
                    // the rest of the text field (fallbacks, format options,
                    // other attributes of the expression) is kept
                    array[1] = nameKey;
                }
                else if (wrapPlainName)
                {
                    // A plain name reference without a localized one becomes
                    // the coalesce expression, so the plain name is the
                    // fallback
                    node.ReplaceWith(CoalesceName(nameKey));
                }

                return;

            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonNode child)
                    {
                        RewriteNameGets(child, nameKey, wrapPlainName);
                    }
                }

                return;

            case JsonObject obj:
                foreach (var pair in obj.ToArray())
                {
                    if (pair.Value is JsonNode child)
                    {
                        RewriteNameGets(child, nameKey, wrapPlainName);
                    }
                }

                return;
        }
    }

    static bool IsNameGet(JsonArray array, out string key)
    {
        key = "";
        if (array.Count == 2 &&
            array[0] is JsonValue operation && operation.TryGetValue<string>(out var operatorName) &&
            operatorName == "get" &&
            array[1] is JsonValue keyValue && keyValue.TryGetValue<string>(out var keyName))
        {
            // The plain name or a localized name ("name:de", "name_en"), but
            // no other name-prefixed attribute ("name_left", "housenumber")
            if (keyName == "name" || LocalizedNameReference.IsMatch(keyName))
            {
                key = keyName;
                return true;
            }
        }

        return false;
    }

    private static JsonNode CoalesceName(string nameKey) =>
        JsonNode.Parse($$"""["coalesce", ["get", "{{nameKey}}"], ["get", "name"]]""")!;
}
