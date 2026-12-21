using System.Text.Json;
using System.Text.Json.Serialization;
using VecTiles.Styles.MapLibre.Json.Converter;

namespace VecTiles.Styles.MapLibre.Json;

/// <summary>
/// Source-generated JSON serializer context for MapLibre style files.
/// Enables AOT/trimming-compatible JSON deserialization in .NET WASM,
/// where reflection-based serialization is disabled.
/// </summary>
[JsonSourceGenerationOptions(
    AllowTrailingCommas = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    GenerationMode = JsonSourceGenerationMode.Serialization)]
[JsonSerializable(typeof(StyleFile))]
[JsonSerializable(typeof(Source))]
[JsonSerializable(typeof(LayerStyle))]
[JsonSerializable(typeof(LayerStyleLayout))]
[JsonSerializable(typeof(LayerStylePaint))]
[JsonSerializable(typeof(SpriteDefinitionCollection))]
[JsonSerializable(typeof(SpriteDefinition))]
internal partial class StyleJsonContext : JsonSerializerContext
{
}
