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
        /// Without a localized name reference the MapLibre scheme (colon) is
        /// used.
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
        /// Checks that text fields using the underscore scheme of localized
        /// names ("name_en", e.g. Mapsforge tile data) are rewritten to the
        /// same scheme with the given language code ("name_de"), not to
        /// "name:de": the token form becomes a coalesce expression with the
        /// plain name as fallback, an existing coalesce keeps its structure
        /// and a plain name token uses the scheme of the style's other text
        /// fields.
        /// </summary>
        [Fact]
        public void RewriteLabelLanguageUsesUnderscoreSchemeTest()
        {
            var style = JsonNode.Parse(
                """
                {
                  "layers": [
                    { "id": "token", "type": "symbol", "layout": { "text-field": "{name_en}" } },
                    { "id": "coalesce", "type": "symbol", "layout": { "text-field": ["coalesce", ["get", "name_en"], ["get", "name"]] } },
                    { "id": "plain", "type": "symbol", "layout": { "text-field": "{name}" } }
                  ]
                }
                """)!;

            StyleRewrite.RewriteLabelLanguage(style, "de");

            var layers = style["layers"]!.AsArray();

            var tokenField = layers[0]!["layout"]!["text-field"]!.ToJsonString();
            Assert.Contains("name_de", tokenField);
            Assert.DoesNotContain("name:de", tokenField);

            // The coalesce of the original text field is kept, only the
            // language key is exchanged
            Assert.Equal("""["coalesce",["get","name_de"],["get","name"]]""",
                layers[1]!["layout"]!["text-field"]!.ToJsonString());

            // The plain name token uses the scheme of the other text fields
            var plainField = layers[2]!["layout"]!["text-field"]!.ToJsonString();
            Assert.Contains("name_de", plainField);
            Assert.Contains("\"get\",\"name\"", plainField.Replace(" ", string.Empty));
        }

        /// <summary>
        /// Checks that the structure of the original text field is kept: a
        /// format expression keeps its options with only the language key
        /// exchanged, a mixed token text field keeps its tokens and literal
        /// text, and a stops-form text field exchanges the language key in
        /// its stop values.
        /// </summary>
        [Fact]
        public void RewriteLabelLanguageKeepsTextFieldStructureTest()
        {
            var style = JsonNode.Parse(
                """
                {
                  "layers": [
                    { "id": "format", "type": "symbol", "layout": { "text-field": ["format", ["get", "name:en"], { "text-font": ["Noto Sans Regular"] }] } },
                    { "id": "mixed", "type": "symbol", "layout": { "text-field": "{name_en} ({ref})" } },
                    { "id": "stops", "type": "symbol", "layout": { "text-field": { "stops": [[9, "Park {name_en}"], [11, "{name_en} ({name})"]] } } }
                  ]
                }
                """)!;

            StyleRewrite.RewriteLabelLanguage(style, "de");

            var layers = style["layers"]!.AsArray();

            var formatField = layers[0]!["layout"]!["text-field"]!.AsArray();
            Assert.Equal("format", formatField[0]!.GetValue<string>());
            Assert.Equal("name:de", formatField[1]![1]!.GetValue<string>());
            Assert.Equal("Noto Sans Regular", formatField[2]!["text-font"]![0]!.GetValue<string>());

            Assert.Equal("{name_de} ({ref})", layers[1]!["layout"]!["text-field"]!.GetValue<string>());

            var stopsField = layers[2]!["layout"]!["text-field"]!["stops"]!.AsArray();
            Assert.Equal("[9,\"Park {name_de}\"]", stopsField[0]!.ToJsonString());
            Assert.Equal("[11,\"{name_de} ({name})\"]", stopsField[1]!.ToJsonString());
        }

        /// <summary>
        /// Checks that name-prefixed attributes that are not localized names
        /// (e.g. "name_gross" for the uppercase name of basemap.de) keep their
        /// text field.
        /// </summary>
        [Fact]
        public void RewriteLabelLanguageKeepsOtherNameAttributesTest()
        {
            var style = JsonNode.Parse(
                """
                {
                  "layers": [
                    { "id": "gross", "type": "symbol", "layout": { "text-field": "{name_gross}" } },
                    { "id": "kurz", "type": "symbol", "layout": { "text-field": "{name_kurz}" } },
                    { "id": "regional", "type": "symbol", "layout": { "text-field": "{name}\u000a{name_regionalsprache}" } }
                  ]
                }
                """)!;

            StyleRewrite.RewriteLabelLanguage(style, "de");

            var layers = style["layers"]!.AsArray();
            Assert.Equal("\"{name_gross}\"", layers[0]!["layout"]!["text-field"]!.ToJsonString());
            Assert.Equal("\"{name_kurz}\"", layers[1]!["layout"]!["text-field"]!.ToJsonString());
            Assert.Equal("\"{name}\\n{name_regionalsprache}\"", layers[2]!["layout"]!["text-field"]!.ToJsonString());
        }

        /// <summary>
        /// Checks that layers showing other fields (e.g. road shields with the
        /// route number or other name-prefixed attributes) keep their text
        /// field, and that layers without a text field are left alone.
        /// </summary>
        [Fact]
        public void RewriteLabelLanguageKeepsOtherFieldsTest()
        {
            var style = JsonNode.Parse(
                """
                {
                  "layers": [
                    { "id": "shield", "type": "symbol", "layout": { "text-field": "{ref}" } },
                    { "id": "address", "type": "symbol", "layout": { "text-field": ["get", "housenumber"] } },
                    { "id": "water", "type": "fill" }
                  ]
                }
                """)!;

            StyleRewrite.RewriteLabelLanguage(style, "de");

            var layers = style["layers"]!.AsArray();
            Assert.Equal("\"{ref}\"", layers[0]!["layout"]!["text-field"]!.ToJsonString());
            Assert.Equal("""["get","housenumber"]""", layers[1]!["layout"]!["text-field"]!.ToJsonString());
            Assert.Null(layers[2]!["layout"]);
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
                tileSourcesUrls: new Dictionary<string, string> {
                        { "openmaptiles", "https://tiles.openstreetmap.us/vector/openmaptiles.json" }
                });

            Assert.All(styleFile.Sources.Values.Where(s => s.SourceType == Common.Enums.SourceType.Vector),
                s => Assert.Equal("https://tiles.openstreetmap.us/vector/openmaptiles.json", s.Url));

            // osm-liberty has 16 name text fields (6x "{name...}", 10x
            // "{name_en...}"), which all become the same coalesce expression
            // with the underscore scheme of the style's name tokens
            var context = ExpressionTestsHelper.CreateContext(("name_de", "NameDe"), ("name", "Name"));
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
