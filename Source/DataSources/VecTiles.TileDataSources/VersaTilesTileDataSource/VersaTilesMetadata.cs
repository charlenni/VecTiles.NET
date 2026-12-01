using System.Text.Json;

namespace VecTiles.DataSources.VersaTiles;

/// <summary>
/// The JSON metadata of a VersaTiles container: 'tiles.json' as defined by TileJSON 3.0
/// (see https://github.com/versatiles-org/versatiles-spec/blob/main/v02/readme.md, chapter 3.2)
/// </summary>
public class VersaTilesMetadata
{
    public string? Name { get; private init; }
    public string? Attribution { get; private init; }
    public int VectorLayerCount { get; private init; }

    private byte[] Json { get; init; } = [];

    /// <summary>
    /// Parses the metadata from its JSON bytes.
    /// </summary>
    /// <param name="json">The decompressed JSON bytes</param>
    /// <returns>The parsed metadata</returns>
    public static VersaTilesMetadata Parse(byte[] json)
    {
        string? name = null;
        string? attribution = null;
        var vectorLayerCount = 0;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in root.EnumerateObject())
                {
                    switch (property.Name)
                    {
                        case "name" when property.Value.ValueKind == JsonValueKind.String:
                            name = property.Value.GetString();
                            break;
                        case "attribution" when property.Value.ValueKind == JsonValueKind.String:
                            attribution = property.Value.GetString();
                            break;
                        case "vector_layers" when property.Value.ValueKind == JsonValueKind.Array:
                            vectorLayerCount = property.Value.GetArrayLength();
                            break;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Corrupt metadata: keep what was read so far
        }

        return new VersaTilesMetadata
        {
            Name = name,
            Attribution = attribution,
            VectorLayerCount = vectorLayerCount,
            Json = json
        };
    }

    /// <summary>
    /// Reads the 'center' entry of the metadata: an array or a 'lon,lat[,zoom]' string
    /// (TileJSON 3.0).
    /// </summary>
    /// <returns>The center as longitude/latitude and its zoom level, or null when the entry is missing or unusable</returns>
    public (float[] Center, float? CenterZoom)? ReadCenter()
    {
        try
        {
            using var document = JsonDocument.Parse(Json);
            if (!document.RootElement.TryGetProperty("center", out var center))
                return null;

            float[]? coordinates = null;
            float? zoom = null;

            if (center.ValueKind == JsonValueKind.Array && center.GetArrayLength() >= 2)
            {
                coordinates = center.EnumerateArray()
                    .Select(element => element.GetSingle())
                    .Take(3)
                    .ToArray();
                if (coordinates.Length >= 3)
                    zoom = coordinates[2];
            }
            else if (center.ValueKind == JsonValueKind.String)
            {
                var components = center.GetString()?.Split(',');
                if (components is { Length: >= 2 })
                {
                    coordinates = components
                        .Select(component => float.TryParse(component.Trim(), System.Globalization.NumberStyles.Float,
                            System.Globalization.NumberFormatInfo.InvariantInfo, out var value) ? value : (float?)null)
                        .Take(3)
                        .OfType<float>()
                        .ToArray();
                    if (components.Length >= 3)
                        zoom = coordinates.Length >= 3 ? coordinates[2] : null;
                }
            }

            if (coordinates is { Length: >= 2 })
                return ([coordinates[0], coordinates[1]], zoom);
        }
        catch (JsonException)
        {
            // Corrupt metadata: no center
        }

        return null;
    }
}
