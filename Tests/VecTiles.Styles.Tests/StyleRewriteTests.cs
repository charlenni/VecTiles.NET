using System.Text.Json.Nodes;
using VecTiles.Common.Interfaces;
using VecTiles.Converters.MVT;
using VecTiles.DataSources;
using VecTiles.DataSources.HttpTileDataSource;
using VecTiles.Styles.MapLibre;

using VecTiles.Tests;

namespace VecTiles.Styles.MapboxTests
{
    /// <summary>
    /// Tests for the style rewrites of <see cref="StyleRewrite"/> and their
    /// integration into <see cref="StyleFileLoader.Load"/>: label language
    /// (localized name attributes) and tile source URLs (other tile data of
    /// the same schema).
    /// </summary>
    public class StyleRewriteTests
    {
        readonly string _path = RepoData.DataFiles;

        /// <summary>
        /// Checks that the text fields of the layers showing a name are
        /// rewritten to prefer the localized name attribute with a fallback
        /// to the plain name, for the token form and the expression form.
        /// </summary>
        [Fact]
        public void RewriteLabelLanguageReplacesNameFieldsTest()
        {
            var style = JsonNode.Parse(
                """
                {
                  "layers": [
                    { "id": "place_token", "type": "symbol", "layout": { "text-field": "{name}" } },
                    { "id": "road_expression", "type": "symbol", "layout": { "text-field": ["get", "name"] } },
                    { "id": "shield", "type": "symbol", "layout": { "text-field": "{ref}" } },
                    { "id": "water", "type": "fill" }
                  ]
                }
                """)!;

            StyleRewrite.RewriteLabelLanguage(style, "de");

            var layers = style["layers"]!.AsArray();

            foreach (var nameLayer in new[] { layers[0], layers[1] })
            {
                var textField = nameLayer!["layout"]!["text-field"]!.ToJsonString();
                Assert.Contains("name:de", textField);
                Assert.Contains("\"get\",\"name\"", textField.Replace(" ", string.Empty));
            }
        }

        /// <summary>
        /// Checks that layers showing other fields (e.g. road shields with the
        /// route number) keep their text field, and that layers without a text
        /// field are left alone.
        /// </summary>
        [Fact]
        public void RewriteLabelLanguageKeepsOtherFieldsTest()
        {
            var style = JsonNode.Parse(
                """
                {
                  "layers": [
                    { "id": "shield", "type": "symbol", "layout": { "text-field": "{ref}" } },
                    { "id": "water", "type": "fill" }
                  ]
                }
                """)!;

            StyleRewrite.RewriteLabelLanguage(style, "de");

            var layers = style["layers"]!.AsArray();
            Assert.Equal("\"{ref}\"", layers[0]!["layout"]!["text-field"]!.ToJsonString());
            Assert.Null(layers[1]!["layout"]);
        }

        /// <summary>
        /// Checks that a style without layers doesn't throw.
        /// </summary>
        [Fact]
        public void RewriteLabelLanguageWithoutLayersTest()
        {
            var style = JsonNode.Parse("{}")!;

            StyleRewrite.RewriteLabelLanguage(style, "de");
        }

        /// <summary>
        /// Checks that the URLs of the vector sources are replaced by the
        /// given tile source URL, while raster sources keep their tiles.
        /// </summary>
        [Fact]
        public void RewriteTileSourceUrlsReplacesVectorUrlsTest()
        {
            var style = JsonNode.Parse(
                """
                {
                  "sources": {
                    "openmaptiles": { "type": "vector", "url": "https://tiles.openfreemap.org/planet" },
                    "hillshading": { "type": "raster", "tiles": ["https://example.com/{z}/{x}/{y}.png"] }
                  }
                }
                """)!;

            StyleRewrite.RewriteTileSourceUrls(style, "https://tiles.openstreetmap.us/vector/openmaptiles.json");

            var sources = style["sources"]!;
            Assert.Equal("https://tiles.openstreetmap.us/vector/openmaptiles.json",
                sources["openmaptiles"]!["url"]!.GetValue<string>());
            Assert.Null(sources["hillshading"]!["url"]);
            Assert.NotNull(sources["hillshading"]!["tiles"]);
        }

        /// <summary>
        /// Checks that a style without sources doesn't throw.
        /// </summary>
        [Fact]
        public void RewriteTileSourceUrlsWithoutSourcesTest()
        {
            var style = JsonNode.Parse("{}")!;

            StyleRewrite.RewriteTileSourceUrls(style, "https://tiles.openstreetmap.us/vector/openmaptiles.json");
        }

        /// <summary>
        /// Checks that loading the osm-liberty style with a label language and
        /// a tile source URL applies both rewrites: the name layers evaluate
        /// to the localized name, the route number shields keep their field
        /// and every vector source points at the given tile data.
        /// </summary>
        [Fact]
        public async Task LoadWithLabelLanguageAndTileSourceUrlTest()
        {
            var styleSource = $"file://{_path}/osm-liberty.json";

            var styleFile = await StyleFileLoader.Load(styleSource, createSources: false,
                vectorTileConnectionFactory: dataSource => new MvtTileConverter(IdentityTagsConverter.Instance),
                labelLanguage: "de",
                tileSourceUrl: "https://tiles.openstreetmap.us/vector/openmaptiles.json");

            Assert.All(styleFile.Sources.Values.Where(s => s.SourceType == Common.Enums.SourceType.Vector),
                s => Assert.Equal("https://tiles.openstreetmap.us/vector/openmaptiles.json", s.Url));

            // osm-liberty has 16 name text fields (6x "{name...}", 10x
            // "{name_en...}"), which all become the same coalesce expression
            var context = ExpressionTestsHelper.CreateContext(("name:de", "NameDe"), ("name", "Name"));
            var localized = styleFile.Layers.Count(l => l.Layout.TextField.Evaluate(context) == "NameDe");
            Assert.Equal(16, localized);

            // The single "{ref}" text field keeps showing the route number
            // (tokens are replaced later by the text builder, so the field
            // still evaluates to its raw token)
            var shieldContext = ExpressionTestsHelper.CreateContext(("ref", "A1"));
            Assert.Single(styleFile.Layers.Where(l => l.Layout.TextField.Evaluate(shieldContext) == "{ref}"));
            Assert.DoesNotContain(styleFile.Layers, l => l.Layout.TextField.Evaluate(shieldContext) == "NameDe");
        }

        /// <summary>
        /// Checks that loading a TileJSON as a style fails with an error that
        /// explains that a TileJSON is tile data, not a style.
        /// </summary>
        [Fact]
        public async Task LoadTileJsonAsStyleThrowsTest()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "VecTilesStyleRewriteTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var tileJsonPath = Path.Combine(tempDir, "tiles.json");
                File.WriteAllText(tileJsonPath,
                    """
                    {
                      "tilejson": "3.0.0",
                      "format": "pbf",
                      "vector_layers": [],
                      "tiles": ["https://example.com/{z}/{x}/{y}.mvt"]
                    }
                    """);

                var exception = await Assert.ThrowsAsync<ArgumentException>(
                    () => StyleFileLoader.Load($"file://{tileJsonPath}"));

                Assert.Contains("TileJSON", exception.Message);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        /// <summary>
        /// Checks that a JSON without layers that also isn't a TileJSON loads:
        /// only an actual TileJSON used as a style is rejected (see the TileJSON
        /// test above), while layerless styles stay allowed for source-only use.
        /// </summary>
        [Fact]
        public async Task LoadWithoutLayersIsEmptyTest()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "VecTilesStyleRewriteTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var stylePath = Path.Combine(tempDir, "empty.json");
                File.WriteAllText(stylePath, "{ \"version\": 8, \"layers\": [] }");

                var styleFile = await StyleFileLoader.Load($"file://{stylePath}");

                Assert.Empty(styleFile.Layers);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }
    }
}
