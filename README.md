<h1 style="display: flex; align-items: center; gap: 12px;"><img src="Logos/Logo-512.png" width="64" height="64" alt="VecTiles.NET logo"> VecTiles.NET</h1>

VecTiles.NET is a .NET library suite that makes vector map data (vector tiles) usable in C#
applications. It covers the full pipeline:

- loading tile bytes from different sources (HTTP(S), file, embedded) and in different formats (tile servers, MBTiles/SQLite files, PMTiles archives, Mapsforge
  map files),
- converting Mapbox/MapLibre vector tiles (MVT, MLT, PBF optionally zipped) and Mapsforge binary
  map tiles into feature objects,
- styling them with map styles in the [MapLibre style format](https://maplibre.org/maplibre-style-spec/) (nearly identical to [Mapbox style format](https://docs.mapbox.com/style-spec/guides/))
  or with Mapsforge render themes, and
- rendering the styled map — fills, lines, circles and symbols (with placed and HarfBuzz shaped text) — to
  bitmaps using SkiaSharp.

A ready-to-use Mapsui layer displays the rendered tiles inside a Mapsui map, and an Avalonia
sample app demonstrates the entire stack on top of it.

If a tile is not available at the requested zoom level, VecTiles.NET falls back to a tile of a
lower zoom level, fetches it and clips it to the requested tile (overzoom), so maps keep working
where data ends.

## Installation

VecTiles.NET targets `net10.0` and is available as five NuGet packages:

| Package | Content |
| --- | --- |
| [VecTiles.Common](https://www.nuget.org/packages/VecTiles.Common) | Core types and interfaces, common renderer abstractions and tile data sources (HTTP(S), MBTiles, PMTiles) |
| [VecTiles.MapLibre](https://www.nuget.org/packages/VecTiles.MapLibre) | Mapbox/OpenMapTiles (MVT) tile converter and MapLibre style support. Includes Protomaps PMTiles. |
| [VecTiles.Mapsforge](https://www.nuget.org/packages/VecTiles.Mapsforge) | Mapsforge map file tile converter and Mapsforge render theme support |
| [VecTiles.Skia](https://www.nuget.org/packages/VecTiles.Skia) | SkiaSharp based renderer for styled vector tiles |
| [VecTiles.Mapsui](https://www.nuget.org/packages/VecTiles.Mapsui) | Mapsui integration: the `RenderedTileLayer` for Mapsui map controls |

The easiest way to get started with Mapsui is to install `VecTiles.Mapsui`, which brings the other
packages along:

```sh
dotnet add package VecTiles.Mapsui
```

## Displaying a styled vector map in Mapsui

Add a Mapsui map control to your view (e.g. [`Mapsui.Avalonia`](https://www.nuget.org/packages/Mapsui.Avalonia))
and set up the rendered tile layer:

```csharp
using Mapsui;
using Mapsui.Projections;
using VecTiles.Controls.Mapsui;
using VecTiles.Controls.Mapsui.Extensions;

// Source of the style file in URL notation (see "Loading styles and tile data" below)
var styleSource = "file://Files/OpenMapTiles/osm-liberty.json";
// ... or from a tile server:
//var styleSource = "https://sgx.geodatenzentrum.de/gdz_basemapde_vektor/styles/bm_web_col.json";

// Loads the style file, its data sources and its sprites
var tileSource = new MLRenderedTileSource(styleSource);

// The layer renders the styled vector tiles and shows them in the map.
// The geometry of the tiles is drawn immediately; symbols are placed in a
// background pass and fade in when it finishes.
var tileLayer = new RenderedTileLayer(tileSource);

MapControl.Map.Layers.Add(tileLayer);

// Zoom range of the tile schema, center and zoom from the style file
MapControl.Map.Navigator.OverrideZoomBounds = tileLayer.ZoomBounds;

var (center, zoom) = (tileSource.Center, tileSource.Zoom);
if (center.Length >= 2 && zoom is { } zoomLevel)
{
    var centerPoint = SphericalMercator.FromLonLat(center[0], center[1]);
    MapControl.Map.Navigator.CenterOnAndZoomTo(centerPoint, zoomLevel.ToResolution());
}
```

Attributions of the tile data declared in the style file are exposed by the tile source
(`Attribution` / `Attributions`), e.g. to show them as a widget below the map.

Optionally, a `RenderedTileLayer` accepts a `fontSourceResolver` that maps a font name from the
style file to a font file source, which is loaded when the font is neither registered nor
installed on the system.

Some style files (e.g. from [VersaTiles](https://github.com/versatiles-org/versatiles-style))
reference fonts by the fontstack names of a glyph server (`noto_sans_regular`) instead of the
family names installed on the system (`Noto Sans`). A `fontNameResolver` renames such font names
before they are resolved. The returned name goes through the usual font resolution (registered
font files, font search paths, font source resolver, installed fonts), and its style attributes
(bold, italic, ...) are parsed from it, so they must be part of the returned name:

```csharp
// Variant 1: passed to the layer constructor
var tileLayer = new RenderedTileLayer(tileSource, fontNameResolver: name => name switch
{
    "noto_sans_regular" => "Noto Sans Regular",
    "noto_sans_bold" => "Noto Sans Bold",
    _ => name
});
```

```csharp
// Variant 2: set globally before the layer is created
using VecTiles.Renderers.Skia.Primitives;

FontCache.SetFontNameResolver(name => name switch
{
    "noto_sans_regular" => "Noto Sans Regular",
    "noto_sans_bold" => "Noto Sans Bold",
    _ => name
});

var tileLayer = new RenderedTileLayer(tileSource);
```

Both resolvers are held globally by `FontCache`; the resolvers of the last created layer win.
Returning null or an empty string leaves the font name unchanged. For labels in another language,
the script-aware font resolution of `FontCache.SetLabelLanguage` picks the covering fonts
automatically (see the MapLibre style section below).

## Displaying a map from a Mapsforge map file

`MFRenderedTileSource` loads a [Mapsforge](https://github.com/mapsforge/mapsforge) map file
(`mapsforge://…map`) and styles its tiles with a
[Mapsforge render theme](https://github.com/mapsforge/mapsforge/blob/master/docs/Rendertheme-V5.md):

```csharp
using VecTiles.Converters.Mapsforge;
using VecTiles.Controls.Mapsui;

// Loads the map file and the sprites and patterns referenced by the render theme
var tileSource = new MFRenderedTileSource(
    "file://Files/Mapsforge/zuerich.map",
    new MapsforgeTagsConverter(),                       // maps raw Mapsforge tags to the MapLibre
    "file://Files/Mapsforge/mapsforge/osmarender.xml"); // schema; an IdentityTagsConverter keeps
                                                        // the raw tags for render themes instead

var tileLayer = new RenderedTileLayer(tileSource);
MapControl.Map.Layers.Add(tileLayer);
MapControl.Map.Navigator.OverrideZoomBounds = tileLayer.ZoomBounds;
```

The Mapsforge render theme format uses its own tag vocabulary, so a `MapsforgeTagsConverter` and a
JSON style based on the MapLibre schema (e.g. `osm-liberty-for-mapsforge.json`) work with
Mapsforge map files as well. The rest of the setup (center, zoom, attribution) is identical to the
style based example above.

## Loading styles and tile data

VecTiles.NET addresses everything in URL notation. The `StyleFileLoader` (used by
`MLRenderedTileSource`) loads the style file itself via `ByteDataSource`, which supports:

| Scheme | Meaning |
| --- | --- |
| `file://` | File in the file system |
| `http://` / `https://` | Resource on a web server |
| `embedded://` | Embedded manifest resource |
| `svg-content://` | Source is the raw SVG content itself |
| `base64-content://` | Source is the base64 encoded content itself |

The tile sources referenced by the style file are created automatically:

| `url` / `tiles` entry | Data source |
| --- | --- |
| `http(s)://…/{z}/{x}/{y}.pbf` (`pbf` or `.pbf.gz`) | Tile server; also works with a TileJSON (`…​.json`), from which tile URLs, zoom range and attribution are resolved |
| `mbtiles://path/to/file.mbtiles` | MBTiles file (SQLite in Mapbox format) |
| `mapsforge://path/to/file.map` | Mapsforge map file (binary MAP format) |
| `pmtiles://file://path/to/file.pmtiles` or `pmtiles://https://host/file.pmtiles` | PMTiles archive (single file, read in byte ranges; HTTP(S) servers must support range requests) |

Examples for tile source URLs in a style file:

- `https://tiles.example.com/data/{z}/{x}/{y}.pbf` — vector tiles from a tile server
- `https://tiles.example.com/data/tilejson.json` — a TileJSON, from which the tile URLs, zoom
  range and attribution are resolved
- `file://Files/OpenMapTiles/zurich.mbtiles` — a local MBTiles file
- `pmtiles://https://latest.protomaps.com/v4.pmtiles` — a PMTiles archive on a web server
- `pmtiles://file://Files/Protomaps/zuerich.pmtiles` — a local PMTiles archive

Both are then wrapped in a `VectorTileDataSource` that converts the tile bytes with the matching
tile converter and applies the overzoom fallback described above: tile server, MBTiles and PMTiles
MVT payloads with the MVT converter, MLT payloads with the MLT converter and Mapsforge tiles with the Mapsforge converter, whose tag
conversion by default maps the raw Mapsforge tags to the MapLibre schema (so MapLibre style
based styles work unchanged on Mapsforge maps).

## How it fits together

`TileDataSource` → `TileConverter` → `VectorTileDataSource` → `Style` → `Renderer`
→ `RenderedTileLayer`

All of these are built around interfaces (`ITileDataSource`, `ITileConverter`,
`IVectorTileDataSource`, `IExpression`, `ILayerStyle`, `ISymbol`, `IPaint`, `IBitmap`), so single
parts can be replaced: e.g. a new tile source for another service or a renderer for another
graphics library.

### ITileDataSource implementations

At the moment we have the following ITileDataSource implementations

#### Slippy Map Tilenames

The classic tile source: an HTTP(S) tile server that serves single tiles under URLs following the
[slippy map tilenames](https://wiki.openstreetmap.org/wiki/Slippy_map_tilenames) scheme
(`…/{z}/{x}/{y}.pbf`). An `HttpTileDataSource` fetches them on demand; the `tiles` entry of the
style source holds the URL template directly, or points to a TileJSON, from which the tile URLs,
the zoom range and the attribution are resolved.

An online style, whose sources point to the tile server:

```csharp
var tileSource = new MLRenderedTileSource("https://sgx.geodatenzentrum.de/gdz_basemapde_vektor/styles/bm_web_col.json");
```

#### Mapbox MBtiles

VecTiles.NET supports [MBTiles](https://github.com/mapbox/mbtiles-spec) files: a SQLite database
holding a whole tileset in a single file, read locally by an `MbTilesTileDataSource`. The tile
format (`pbf`, `mlt`, raster images), the zoom range, center, attribution and the tile scheme
(XYZ or TMS) are read from the `metadata` table of the file.

A local file, referenced by a style file:

```csharp
// The sources of osm-liberty.json reference the file:
// "url": "mbtiles://zurich.mbtiles"
var tileSource = new MLRenderedTileSource("file://Files/OpenMapTiles/osm-liberty.json");
```

#### Protomaps PMTiles

Since version 0.2.0 VecTiles.NET supports [Protomaps](https://protomaps.com/)
[PMTiles](https://github.com/protomaps/PMTiles) archives: a single file containing the whole map,
read directly in byte ranges — no tile server and no database in between. The tiles inside the
archive are laid out in the order they are read.

A local archive, referenced by a style file:

```csharp
// The sources of protomaps-light-style.json reference the archive:
// "url": "pmtiles://file://Files/Protomaps/zuerich.pmtiles"
var tileSource = new MLRenderedTileSource("file://Files/Protomaps/protomaps-light-style.json");
```

Or a hosted style from the Protomaps style API, whose sources point to PMTiles on the web:

```csharp
var tileSource = new MLRenderedTileSource("https://api.protomaps.com/styles/v5/light/de.json?key=YOUR_API_KEY");
```

### ITileConverter implementations

At the moment we have the following ITileConverter implementations

#### Mapbox MVT

The default converter for MapLibre/Mapbox style data: an `MVTTileConverter` decodes tile payloads
in the [Mapbox Vector Tile](https://github.com/mapbox/vector-tile-spec) format — protobuf encoded,
optionally gzipped — into feature objects with geometries and attributes. Whether it is applied to
a source follows from the tile data itself (e.g. the `format` entry of the source or of the
TileJSON); no converter code is needed for MVT sources in a MapLibre style.

#### MapLibre MLT

Since version 0.4.0 VecTiles.NET supports the
[MapLibre Tile](https://maplibre.org/maplibre-tile-spec/) (MLT) format: an `MltTileConverter`
decodes MLT payloads (optionally gzipped) into the same feature objects, so MLT tilesets work as
PMTiles and MBTiles and from tile servers — no extra tile data source needed. The tile format is
detected via the encoding of the source (e.g. the `encoding` entry of a TileJSON, values `mvt`
and `mlt`).

```csharp
// The source of MapLibreTiles-style.json references an MLT tileset:
// "url": "https://demotiles.maplibre.org/tiles-mlt/plain/tiles.json"
var tileSource = new MLRenderedTileSource("file://Files/MapLibreTiles/MapLibreTiles-style.json");
```

#### Mapsforge MAP

Since version 0.2.0 VecTiles.NET converts tiles from
[Mapsforge](https://github.com/mapsforge/mapsforge) binary map files: a `MapsforgeTileConverter`
decodes the tile envelopes of a `MapsforgeTileDataSource` (POIs and ways with delta encoded
coordinates in microdegrees) and transforms them to the normalized 512x512 tile space of the
requested tile, overzoom included. By default a `MapsforgeTagsConverter` maps the raw Mapsforge
tags to the MapLibre schema, so MapLibre style based styles work unchanged on Mapsforge maps; an
`IdentityTagsConverter` keeps the raw tags for Mapsforge render themes instead (see
["Displaying a map from a Mapsforge map file"](#displaying-a-map-from-a-mapsforge-map-file)).

### IStyle implementations

#### MapLibre JSON

A `StyleFileLoader` loads a style file in the
[MapLibre style format](https://maplibre.org/maplibre-style-spec/) (nearly identical to the
[Mapbox style format](https://docs.mapbox.com/style-spec/guides/)) from a file path or URL and
deserializes it into a `StyleFile`: a list of layers with paint and layout properties, whose
expressions (`step`, `interpolate`, `match`, `case`, data-driven properties, …) are evaluated per
feature at render time. The loader also creates the tile data sources of the style's sources and
loads the referenced sprite files, so `MLRenderedTileSource` gets everything from a single style
URL (see ["Displaying a styled vector map in Mapsui"](#displaying-a-styled-vector-map-in-mapsui)).

When loading, the style can be adapted to another label language and to other tile data of the
same schema: a `labelLanguage` rewrites the text fields of the layers that show a name to prefer
the localized name attribute of the tile data (`name:de`, `name:ar`, …, falling back to the plain
`name`), and a `tileSourceUrl` replaces the URLs of the vector sources of the style:

```csharp
// The labels are localized to Chinese (simplified), the tiles come from the
// OpenMapTiles server of OSM US instead of the sources of the style file
var tileSource = new MLRenderedTileSource(
    "https://tiles.openfreemap.org/styles/liberty",
    labelLanguage: "zh-cn",
    tileSourceUrl: "https://tiles.openstreetmap.us/vector/openmaptiles.json");
```

The label language also activates a script-aware font resolution in the `FontCache`: every font
of the style must cover a sample text of the language (and a Latin fallback, because the text
fields fall back to the plain `name`), otherwise an installed family that covers the script is
chosen instead (preferring the regional CJK variant, e.g. `zh-cn` → `Noto Sans CJK SC`). Without
it, labels in Chinese, Arabic or other non-Latin scripts render as tofu when the font of the
style misses the glyphs, because the renderer has no per-glyph font fallback. The language is
held globally (`FontCache.SetLabelLanguage`) and can also be set without the style rewrite.

#### Mapsforge XML

Since version 0.2.0 VecTiles.NET supports Mapsforge
[render themes](https://github.com/mapsforge/mapsforge/blob/master/docs/Rendertheme-V5.md): an
`MFRenderThemeLoader` parses the render theme XML file into an `MFRenderTheme` with a flat list of
`MFLayerStyle` layers — one layer per drawing instruction (line, area, circle, symbol, caption,
lineSymbol, pathText), in document order, with the conditions of its rule chain combined into a
filter expression. The SVG sprites and patterns referenced by the theme are loaded with it (see
["Displaying a map from a Mapsforge map file"](#displaying-a-map-from-a-mapsforge-map-file)).

### Renderer implementations

#### SkiaSharp

The current renderer implementation draws the styled vector tiles to bitmaps using
[SkiaSharp](https://github.com/mono/SkiaSharp): a `RenderFactory` converts the features of a
converted tile into layer renderers (background, fill, line, circle and symbol layers), creating
tessellated vertex buffers at render time — including line shaders for dashes and patterns.
Symbols (icons and text with HarfBuzz shaped text, placed along lines or at points) are placed in
a background pass by a placement engine that avoids collisions across tiles, and fade in when the
pass finishes. Vector and SVG sprites are rendered as well. They respect the rotation of the map.

## Sample application

[`Samples/Avalonia`](Samples/Avalonia) contains a desktop sample app that loads a local
[OSM Liberty](https://github.com/maputnik/osm-liberty) style, a
[Protomaps](https://protomaps.com) style from a local PMTiles archive or online styles, lets you
toggle the visibility of individual style layers, shows the feature info of the tapped position,
the mouse coordinates and a tile grid debug layer.

## Credits

VecTiles.NET builds on great open source projects. See [CREDITS.md](CREDITS.md) for the complete
list — many thanks to all their contributors! The licenses of the parts of those projects included
in VecTiles are collected in [LICENSE](LICENSE).
