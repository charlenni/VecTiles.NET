using VecTiles.Common.Enums;
using VecTiles.Styles.MapLibre;
using MapsuiLogLevel = Mapsui.Logging.LogLevel;
using MapsuiLogger = Mapsui.Logging.Logger;

namespace VecTiles.Controls.Mapsui;

/// <summary>
/// Reports the sources of a style file that provide no tile data source and
/// whose layers are therefore not drawn, so they do not disappear silently.
/// </summary>
internal static class SourceWarnings
{
    /// <summary>
    /// Reports the sources of the style file whose
    /// <see cref="Source.DataSource"/> is null although layers reference it.
    /// Typical case is a GeoJSON source: it provides its data inline instead of
    /// tiles, which is not supported, so its layers are skipped.
    /// </summary>
    /// <param name="styleName">Name of the style file, for the messages.</param>
    /// <param name="styleFile">Style file whose sources are checked.</param>
    internal static void ReportSourcesWithoutDataSource(string styleName, StyleFile styleFile)
    {
        var skipped = new List<(Source Source, List<string> LayerIds)>();

        foreach (var source in styleFile.Sources.Values)
        {
            if (source.DataSource != null)
                continue;

            // A source no layer references is harmless, its absence is not visible
            var layerIds = styleFile.Layers
                .Where(l => l.Source == source.Name)
                .Select(l => l.Name)
                .ToList();

            if (layerIds.Count == 0)
                continue;

            skipped.Add((source, layerIds));
        }

        if (skipped.Count == 0)
        {
            return;
        }

        // The console output reaches the user independently of the logging of
        // the application, like the missing font report of FontCache
        Console.WriteLine($"Style '{styleName}': source(s) not used, their layer(s) are not drawn:");
        foreach (var (source, layerIds) in skipped)
        {
            Console.WriteLine($"  {Describe(source, layerIds)}");
        }

        foreach (var (source, layerIds) in skipped)
        {
            MapsuiLogger.Log(MapsuiLogLevel.Warning,
                $"Style '{styleName}': {Describe(source, layerIds)}.");
        }
    }

    /// <summary>
    /// Reason why a source provides no tile data source.
    /// </summary>
    private static string DescribeReason(SourceType sourceType) =>
        sourceType == SourceType.GeoJSON
            ? "GeoJSON sources are not supported, their inline data is not rendered"
            : "the source provides no tile data";

    /// <summary>
    /// Message for one skipped source, naming source, type, reason and the
    /// layers that are not drawn because of it.
    /// </summary>
    private static string Describe(Source source, List<string> layerIds) =>
        $"source '{source.Name}' of type '{source.SourceType.ToString().ToLowerInvariant()}' is not used, " +
        $"{DescribeReason(source.SourceType)}, the layer(s) '{string.Join(", ", layerIds)}' are not drawn";
}
