using System.Text;
using SkiaSharp;
using VecTiles.Common.Interfaces;
using VecTiles.Common.Primitives;
using VecTiles.Converters.MLT;
using VecTiles.Controls.Mapsui;
using VecTiles.DataSources.PmTiles;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Skia;
using VecTiles.Renderers.Skia.Primitives;
using Xunit.Abstractions;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Temporary diagnostic: the SampleApp shows nothing with the source
/// 'pmtiles://file://./Files/MapLibreTiles/zuerich.pmtiles' (MLT data in a
/// PMTiles archive). This probe loads the style like the SampleApp does and
/// fetches and renders tiles at Zurich.
/// </summary>
public class PmTilesMltProbe
{
    private readonly ITestOutputHelper _output;

    public PmTilesMltProbe(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task LoadUserStyleAndRenderZurichTiles()
    {
        FontCache.Reset();

        var repoRoot = FindRepoRoot();

        // The SampleApp resolves the relative pmtiles path against its working
        // directory; the repo root has the same layout (Files/MapLibreTiles)
        Directory.SetCurrentDirectory(repoRoot);

        var log = new StringBuilder();

        var pmTiles = new PmTilesTileDataSource("./Files/MapLibreTiles/zuerich.pmtiles");
        log.AppendLine($"pmtiles: name='{pmTiles.Name}' tileType={pmTiles.Header.TileType} " +
            $"minZoom={pmTiles.MinZoom} maxZoom={pmTiles.MaxZoom} sourceType={pmTiles.SourceType} " +
            $"center=[{string.Join(',', pmTiles.Center)}] centerZoom={pmTiles.CenterZoom}");

        // Raw tile bytes and MLT conversion
        var converter = new MltTileConverter(IdentityTagsConverter.Instance);
        foreach (var zoom in new[] { 0, 8, 14 })
        {
            if (zoom < pmTiles.MinZoom || zoom > pmTiles.MaxZoom)
            {
                log.AppendLine($"zoom {zoom}: outside archive range");
                continue;
            }

            var tile = TileAt(lon: 8.5417, lat: 47.3769, zoom);
            var bytes = pmTiles.GetTileAsync(tile).Result;
            log.AppendLine($"zoom {zoom} tile {tile.X}/{tile.Y}: {bytes?.Length ?? 0} bytes");

            if (bytes is { Length: > 0 })
            {
                try
                {
                    var vectorTile = converter.Convert(tile, tile, bytes).Result;
                    var layers = vectorTile?.Layers ?? [];
                    log.AppendLine("  converted layers: " +
                        string.Join(", ", layers.Select(l => $"'{l.Name}'={l.Features.Count}")));
                }
                catch (Exception ex)
                {
                    log.AppendLine($"  conversion FAILED: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        // Style load like the SampleApp
        var stylePath = Path.Combine(repoRoot, "Files", "MapLibreTiles", "MapLibreTiles-style.json");
        var tileSource = new MLRenderedTileSource($"file://{stylePath}");
        log.AppendLine($"style: name='{tileSource.Name}' center=[{string.Join(',', tileSource.Center)}] zoom={tileSource.Zoom}");

        // Rendered tiles at Zurich
        const int width = 512, height = 512;
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);

            foreach (var zoom in new[] { 0, 8, 14 })
            {
                canvas.Clear(SKColors.White);

                var tile = TileAt(8.5417, 47.3769, zoom);
                var tileInfo = new BruTile.TileInfo
                {
                    Index = new BruTile.TileIndex(tile.X, tile.Y, zoom),
                };

                var rendered = tileSource.GetTileAsync(tileInfo).Result;

                if (rendered is RenderedTile renderedTile)
                {
                    renderedTile.Draw(canvas, new EvaluationContext(zoom, 1f, 0f));
                    canvas.Flush();
                }

                var colored = CountColoredPixels(bitmap);
                log.AppendLine($"rendered zoom {zoom} tile {tile.X}/{tile.Y}: {colored}/{width * height} pixels differ from the background #D8F2FF");

                var path = $"/home/dirk/.vibe/scratchpad/pmtiles-mlt-z{zoom}.png";
                using var image = SKImage.FromBitmap(bitmap);
                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                using var stream = File.OpenWrite(path);
                data.SaveTo(stream);
            }
        }

        _output.WriteLine(log.ToString());
    }

    /// <summary>
    /// The MapLibreTiles style file references the demotiles layers
    /// (countries, geolines, centroids), while zuerich.pmtiles contains
    /// OpenMapTiles layers. This probe renders the OpenMapTiles layers with
    /// a matching minimal style to confirm the MLT pipeline itself works.
    /// </summary>
    [Fact]
    public async Task RenderZurichMltPmTilesWithMatchingStyle()
    {
        FontCache.Reset();
        Directory.SetCurrentDirectory(FindRepoRoot());

        var style = """
            {
              "version": 8,
              "name": "Zurich MLT",
              "sources": {
                "maplibre": {
                  "url": "pmtiles://file://./Files/MapLibreTiles/zuerich.pmtiles",
                  "type": "vector",
                  "encoding": "mlt"
                }
              },
              "layers": [
                { "id": "background", "type": "background", "paint": { "background-color": "#D8F2FF" } },
                { "id": "water", "type": "fill", "source": "maplibre", "source-layer": "water",
                  "paint": { "fill-color": "#80A0C0" } },
                { "id": "building", "type": "fill", "source": "maplibre", "source-layer": "building",
                  "paint": { "fill-color": "#C0C0C0" } },
                { "id": "transportation", "type": "line", "source": "maplibre", "source-layer": "transportation",
                  "paint": { "line-color": "#FF8080", "line-width": 2 } }
              ]
            }
            """;
        var stylePath = Path.Combine(Path.GetTempPath(), "zuerich-mlt-probe-style.json");
        File.WriteAllText(stylePath, style);

        const int width = 512, height = 512;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);

        var tile = TileAt(8.5417, 47.3769, 14);
        var tileInfo = new BruTile.TileInfo { Index = new BruTile.TileIndex(tile.X, tile.Y, 14) };
        var tileSource = new MLRenderedTileSource($"file://{stylePath}");
        var rendered = tileSource.GetTileAsync(tileInfo).Result;

        if (rendered is RenderedTile renderedTile)
        {
            renderedTile.Draw(canvas, new EvaluationContext(14, 1f, 0f));
            canvas.Flush();
        }

        File.Delete(stylePath);

        var colored = CountColoredPixels(bitmap);
        _output.WriteLine($"rendered zoom 14 tile {tile.X}/{tile.Y} with matching style: " +
            $"{colored}/{width * height} pixels differ from the background #D8F2FF");

        var path = "/home/dirk/.vibe/scratchpad/zuerich-mlt-matching-style.png";
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.OpenWrite(path);
        data.SaveTo(stream);
    }

    private static VecTiles.Common.Primitives.Tile TileAt(double lon, double lat, int zoom)
    {
        var x = (int)Math.Floor((lon + 180.0) / 360.0 * (1 << zoom));
        var latRad = lat * Math.PI / 180.0;
        var y = (int)Math.Floor((1.0 - Math.Log(Math.Tan(latRad) + 1 / Math.Cos(latRad)) / Math.PI) / 2.0 * (1 << zoom));
        return new VecTiles.Common.Primitives.Tile(x, y, zoom);
    }

    private static int CountColoredPixels(SKBitmap bitmap)
    {
        var count = 0;

        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (Math.Abs(pixel.Red - 0xD8) > 6 || Math.Abs(pixel.Green - 0xF2) > 6 || Math.Abs(pixel.Blue - 0xFF) > 6)
                    count++;
            }
        }

        return count;
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "VecTiles.NET.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("Repo root not found");
    }
}
