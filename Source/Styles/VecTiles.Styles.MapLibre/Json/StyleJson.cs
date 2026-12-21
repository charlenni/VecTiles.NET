using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace VecTiles.Styles.MapLibre.Json;

/// <summary>
/// JSON options for reading MapLibre/Mapbox style files. Real style files
/// may contain comments, trailing commas and numbers written as strings, so
/// reading is tolerant there. Property matching is case-insensitive.
/// </summary>
public static class StyleJson
{
    /// <summary>
    /// Shared options for all style file deserialization. Uses the
    /// source-generated <see cref="StyleJsonContext"/> for AOT/trimming
    /// compatibility in .NET WASM.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            AllowTrailingCommas = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            TypeInfoResolver = StyleJsonContext.Default,
        };

        return options;
    }
}
