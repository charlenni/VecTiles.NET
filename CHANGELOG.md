# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
Versions correspond to the Git tags of the same name.

## [Unreleased]

## [0.7.1] – 2026-12-25

### Added

- Dirty-flag system for style properties: `LayerStyleLayout` and
  `LayerStylePaint` manage their own `StyleDirtyState` (`Clean`/`RedrawOnly`/
  `Retessellate`). Property setters use a generic `SetWithMarkDirty<T>` helper
  to automatically mark the style as dirty when a property changes. The
  `RenderedTileLayerRenderer` checks dirty states before frame key computation
  and increments `ContentVersion` to invalidate the retained frame, enabling
  redraw without re-tessellation for visibility, color, and opacity changes.
  Styles are collected via the new `IStyleProvider` interface, implemented by
  both `MLRenderedTileSource` and `MFRenderedTileSource`.

### Changed

- Placement runs in two phases while persistent placement decisions are
  active (`SymbolPlacementEngine.Compute`): all pinned decisions of earlier
  passes re-affirm their space first, and only then do the new candidates
  fill the remaining gaps. While panning, an already placed label keeps its
  place even when a newly visible symbol would be drawn earlier in the
  candidate order (lower sort order, other tile order) – previously the
  fresh symbol could take the space and the pinned label was dropped for
  that pass, which let labels disappear and reappear while panning.

- The solution file moved from `VecTiles.NET.sln` to `VecTiles.NET.slnx`.
  New `.slnf` solution filters cover tests, benchmarks, desktop, Android and
  iOS, so individual application and test targets can be built directly.
- Obsolete SkiaSharp calls were replaced with `SKPathBuilder`,
  `SKSamplingOptions.Default` and `SKTextAlign.Left`, removing the `CS0618`
  warnings.
- Skia test result images are written to target-framework-specific folders
  under `Files/Results`, preventing parallel `net9.0`, `net10.0` and `net11.0`
  test hosts from overwriting each other's results. The affected xUnit tests
  now use `async`/`await` instead of blocking task operations.
- The content of the Avalonia toggle button is centered.
- The iOS sample app launch screen uses the `AvaloniaSampleApp` name.

### Removed

- The unused `VecTiles.Converters.SdfFont` project was removed.

### Fixed

- Nullability and async warnings in the Skia renderer and Mapsui controls
  were resolved. Vector-layer factory results are checked before use, line
  symbol text and placement data are guarded, intentional background
  placement is explicit, and fade-out drawing uses a non-null layout-context
  fallback.
- JSON enum conversion now uses generic `JsonStringEnumConverter<TEnum>`
  for sprite text-fit and MapLibre source enums, removing the native-AOT
  `SYSLIB1034` warnings.
- Mapsforge fill/line patterns and symbol anchors now handle missing
  optional sprites and icon sizes instead of dereferencing null.

## [0.7.0] – 2026-12-22

### Added

- `MLRenderedTileSource` and `MFRenderedTileSource` accept optional
  `minCachedTiles`/`maxCachedTiles` parameters (defaults 200/300, exposed as
  `DefaultMinCachedTiles`/`DefaultMaxCachedTiles`) to bound the rendered
  tile cache; `RenderedTileCache` validates the bounds. The Avalonia sample
  uses smaller bounds on iOS (60/100), where every cached tile holds native
  resources and the jetsam memory limit applies. ([dac35f5])

### Changed

- The local package feed is no longer listed in `NuGet.config`; normal
  builds and tests only need nuget.org (the VecTiles package references of
  the packaging projects are active only while packing). `pack-nuget.sh`
  now passes the local feed `artifacts/nugets` explicitly to `dotnet
  restore` (with `CreateNuGets=true` and `--force`) and packs with
  `--no-restore`. ([07ec61a])
- `Directory.Build.targets` removes the `net11.0` target centrally when the
  active .NET SDK is older than 11 (detected via `NETSDKVersion`), so builds
  with SDK 10.0.202 — required for Xcode/iOS compatibility — no longer fail
  with NETSDK1045. The csproj files keep multi-targeting
  `net9.0;net10.0;net11.0`; builds with SDK 11 or newer are unchanged. ([73be160])

### Fixed

- **iOS sample:** The Avalonia iOS head now embeds the OpenMapTiles
  sample files in the app bundle (`BundleResource`) and points
  `MainView.DataRoot` at the bundle directory, so the file:// style and
  tile sources resolve them; the relative `./Files/...` tile source URL
  uses the data root as well. The ineffective `GCHeapHardLimit` property
  was removed from the iOS csproj. ([bfdb226])
- **iOS:** `TessellatePolylineCore` no longer accumulates stack memory on
  long polylines. `startPts`, `endPts` and `cycle` were `stackalloc`'d
  inside the per-segment loop; stackalloc memory is only reclaimed when
  the method returns (~168 bytes per segment), which could overflow the
  smaller iOS thread stacks. The buffers are now allocated once outside
  the loop and reused — every iteration fully overwrites them before
  reading them. ([cb37ba9])
- **WASM:** `HttpTileDataSource` no longer hangs in .NET WASM. BruTile's
  `HttpTileSource.GetTileAsync` never completes in WASM; it is replaced with a
  direct `HttpClient.GetAsync` call (same pattern as `ByteDataSource`).
  Tile fetching now works in the browser. ([0145fd4])
- **WASM:** Sprite JSON deserialization fixed. `Sprite` gets a parameterless
  constructor, `Atlas`/`Native` are `[JsonIgnore]`, and `Sprite` plus
  `Dictionary<string, Sprite>` are registered in `StyleJsonContext`.
  Sprite loading no longer fails with `NoMetadataForType`. ([3c1f3b6])

## [0.6.1] – 2026-12-14

### Added

- `MLRenderedTileSource.CreateAsync`: loads the style file asynchronously and
  creates the tile source without blocking the caller, so style file downloads
  no longer freeze the UI thread. `MFRenderedTileSource.CreateAsync` does the
  same for the Mapsforge map file and the style file. The blocking
  counterparts are the static `Create` methods and the constructors; both
  samples create their tile source asynchronously; the Uno sample loads its
  layers in an asynchronous effect and keeps its checkboxes responsive while
  the online styles download. ([1df35b5])
- New Uno 7.x sample app (`Samples/Uno/UnoSampleApp`): one map control with
  lazily created layers for two online MapLibre styles and a local Mapsforge
  map, per-layer error display instead of a crash on load failure, and a
  Reactor-style component tree around a stable Mapsui control.
  ([8ba6684], [2892ba5])

### Changed

- The libraries and tests multi-target `net9.0`, `net10.0` and `net11.0`, so
  the NuGet packages carry a lib folder per framework. Samples and benchmarks
  stay on net10.0 (Uno.WinUI 7.x requires net10.0); `global.json` moves from
  SDK 10.0.115 to 11.0.100, since the pinned SDK refused the net11.0 target.
  ([255970a])
- The mesh pipeline is decoupled from the rest: the `useMesh` flag of
  `MLRenderedTileSource` and `MFRenderedTileSource` is replaced by an optional
  `IVertexPipeline vertexPipeline` parameter (default: the classic
  `VerticesPipeline`; pass `MeshPipeline.Instance` for the GPU mesh pipeline).
  The Controls project no longer references `VecTiles.Renderers.Skia.Mesh`
  and the `VecTiles.Skia` package no longer ships it, so the package can run
  without the SkiaSharp version the mesh APIs require; a separate mesh
  package may follow. ([2fadc4b])
- SkiaSharp, HarfBuzz and the Linux native assets of `Skia.Core`,
  `Skia.Vertices` and the `VecTiles.Skia` package are pinned to 4.158.1; the
  Mesh project stays on 4.159.0 for its `SKMesh` APIs (NuGet unifies to
  4.159.0 automatically when it is referenced). ([2fadc4b])
- Removed the compiler warnings thrown while creating the NuGet packages.
  ([f69b177])

## [0.6.0] – 2026-12-07

### Added

- Overzoom tiles are no longer re-parsed per tile: above the max zoom of a
  source the converters (`MvtTileConverter`, `MltTileConverter`) decode the
  ancestor tile once in its own tile space and cache the decoded tile (LRU,
  16 tiles, configurable via the new optional `decodedTileCacheSize`
  constructor parameter; only tiles that serve overzoom requests are cached).
  The requested child tile is derived from the shared decode by the new
  `VectorTileOverzoom.DeriveChild`: features outside of the area of the child
  tile are dropped via an envelope prefilter, the remaining features are
  transformed by an affine transformation and validated like a direct parse
  would validate them (same result, a fraction of the work per zoom step).
- `HttpTileDataSource` caches fetched tiles (LRU, 256 tiles, configurable via
  the new optional `tileCacheCapacity` constructor parameter), so overzoom
  children do not refetch the bytes of their ancestor tile per tile. Tiles
  answered with 404 are cached as misses, like the overzoom fallback of the
  `VectorTileDataSource` looks them up repeatedly.
- `LruCache<TKey, TValue>` in `VecTiles.Common`: thread-safe
  least-recently-used cache used by the overzoom decode cache and the HTTP
  byte cache.
- New `OverzoomRenderBenchmarks` suite in the renderer benchmarks
  (`--suite overzoom`): loads and renders overzoom children of the Zuerich
  data tile at zoom differences 1 to 4 while the parent was already loaded.
  The suite contrasts the child load with the cached decode of the parent
  against a load without the decode cache, so the saving of the cache is
  directly visible in the table.

- `RenderAndDrawBenchmarks` gained the `Mesh` parameter: on GPU surfaces the
  benchmark switches between the classic vertex pipeline and the mesh
  pipeline, so the tile render cost and the per-frame draw cost of both can
  be compared (Mesh requires Gpu; the mesh draw is a no-op on raster
  surfaces). The headless EGL context now also works on real hardware GL
  (stencil buffer and per-thread context binding, see Fixed).

- Overzoom tiles draw their fill/line/circle geometry from the rendered
  ancestor tile instead of re-deriving and re-tessellating it per child: the
  tile source renders the ancestor on demand when a child is rendered (the
  geometry layers visible at the data zoom are then skipped for the child,
  see `RenderedTile.GeometryFromAncestors`), and the drawing builds a
  per-frame geometry plan (`OverzoomGeometryPlan`) that resolves the nearest
  cached ancestor per child — once per ancestor, so an ancestor covering
  several children is drawn once per style layer. The drawing runs layer by
  layer over all sources, lower zooms first; in mixed-zoom passes the tile
  rect of a lower-zoom source is clipped by the rects of the higher-zoom
  sources, so translucent fills are not drawn twice. On a cache miss the
  drawing keeps the child's own fallback geometry and schedules the async
  re-render of the ancestor, which repaints the map when it arrives. The
  tile sources expose the cache peek/touch to the drawing via the new
  `FindRenderedTile`/`TouchRenderedTile` members of `IRenderedTileSource`;
  a resolved ancestor is touched in the LRU, so it is not evicted while its
  children are visible (without the touch, ancestors were always the first
  tiles evicted under cache pressure and panned-back children drew no
  geometry at all).

- `OverzoomRenderBenchmarks` gained a case that draws an overzoom child after
  its parent was already rendered, so the geometry-from-ancestor path can be
  compared against the per-child derivation.

- Symbol culling while zooming: the placement runs over the padded extent
  (the screen plus one tile ring), so during a zoom the holdover handed out
  by the placement service contains the off-screen majority of its entries.
  The drawing now skips entries whose anchor (point symbols) or line
  envelope (line symbols) lies entirely beyond the screen plus a 256 px
  culling margin (`SymbolCullMargin`), and the holdover revalidation of a
  zoom change (`RevalidateHoldover`) receives the same culling rect, so it
  only re-places the entries that can be visible at all. Measured on the
  sample app (Z14 to Z19, automatic zoom): entries drawn per frame during
  the zoom dropped from ~370 to 5-17, the symbol drawing time per frame from
  40-155 ms to 2-6 ms, and the update spikes of the first frame of a zoom
  step (holdover revalidation) from 9-55 ms to below 1 ms. Zooming in and
  out is now symmetric and continuous, including on cold start.

- New `FrameTimingProbe` debug facility in `VecTiles.Controls.Mapsui` plus a
  `RenderedTileLayerRenderer.FrameRendered` event (fractional zoom level per
  frame): the probe accumulates the wall time of the frame components
  (update/plan/underlay/geometry/symbols), the draw path (reused / notiles /
  stable / live) and the number of drawn placement entries. The sample app
  pairs these with Mapsui's per-frame drawing times in a
  `FramePerformanceRecorder` (tap on the performance widget dumps the last
  frames to the console, including a UI-thread heartbeat that distinguishes
  a blocked UI thread from an idle one) and a `ThreadPool.SetMinThreads`
  workaround for the Mapsui render loop starvation during cold-start tile
  work.

### Changed

- The vertex build path no longer produces transient garbage per tile:
  `RenderFactory` pre-sizes fill, outline and line `VertexBuilder`s from the
  feature point counts, `VertexBuilder` manages its point/UV arrays directly
  (no `List` doubling and no `ToArray` copy) and hands them to the
  tessellation through the new `IVertexSink` interface, and the finished
  arrays flow by ownership from the builder through `SKVertices.CreateCopy`
  and `SKMeshVertexBuffer.Create` into the new thread-safe
  `VertexPointPool` (exact-length keyed, 64 MB budget), which re-rents them
  for the next tile. Cold-start tessellation allocations drop by ~15 % and
  the peak frame by ~73 %; in steady state (repeated tile sizes) the
  tessellation allocations amortize to zero. The list-based
  `TessellatePolygon`/`TessellatePolyline` overloads remain for existing
  callers.

- Split `VecTiles.Renderers.Skia` into three assemblies that all ship in the
  `VecTiles.Skia` package: `VecTiles.Renderers.Skia.Core` (symbol/text/icon
  rendering, tessellation, layer renderers and the `RenderFactory`),
  `VecTiles.Renderers.Skia.Vertices` (the classic pipeline: tessellated
  `SKVertices` drawn with `DrawVertices`, CPU/raster and GPU) and
  `VecTiles.Renderers.Skia.Mesh` (new GPU pipeline: `SKMesh` with
  vertex/fragment SkSL programs and persistent `SKMeshVertexBuffer`s, so
  fill/line vertex data is no longer uploaded on every frame). Fill and line
  drawing is selected at factory construction time via the new
  `IVertexPipeline` facade: `new RenderFactory(styles, paintFactory,
  symbolFactory, VerticesPipeline.Instance)` as before, or
  `MeshPipeline.Instance` for GPU-backed canvases (the mesh draw is a no-op
  on raster surfaces). Namespaces are unchanged, so existing source keeps
  compiling; the `RenderFactory` constructor gained the pipeline parameter.
  The Mapsui tile sources (`MLRenderedTileSource`, `MFRenderedTileSource`)
  choose the pipeline per call via the new `useMesh` parameter (default:
  classic vertex pipeline). Note that with the current Skia version the mesh
  draw does not merge adjacent ops (Skia's `MeshOp` only combines meshes that
  came from `SKVertices`), so scenes with many small mesh draws pay a per-draw
  cost that the classic pipeline avoids; the mesh pipeline currently wins on
  tile build time, not on frame draw time.

- Paint snapshots no longer freeze their variable functions at snapshot time:
  a snapshot keeps the functions with the feature and attributes frozen, and
  evaluates them per draw at the zoom of the draw context. Data-driven style
  values (e.g. road widths with `interpolate` on zoom) therefore follow the
  view zoom also on tiles that are drawn scaled from an overzoom ancestor,
  which keeps the draw-plan path style-correct without re-tessellating the
  geometry per zoom.

- Edge antialiasing of fill outlines, lines and mesh lines is a shader
  uniform (`uAa`, one screen pixel also on scaled ancestor draws) instead of
  a tessellated vertex attribute, so overdrawn ancestor geometry keeps crisp
  one-pixel edges at every zoom difference.

### Fixed

- Dashed lines and fill/line patterns "crawled" while zooming on tiles drawn
  from an overzoom ancestor: the pattern period in tile space followed the
  continuous scale of the draw, so the dash boundaries ran along the line.
  Patterns anchored in the tessellation space are now evaluated with
  `EvaluationContext.QuantizedScale` (constant between zoom levels, exact at
  integer zooms), so they stay glued to the geometry while zooming and snap
  discretely at the level switch (line dash arrays, fill patterns, line
  patterns; stroke width and antialiasing stay continuous). The dash pattern
  texture adapts its texel density to the scaled dash values, so a heavily
  scaled dash no longer degenerates to a one-texel texture.

- Line and fill layers sometimes stayed empty after panning: cached overzoom
  children survived the eviction of their rendered ancestor in the tile cache
  (the LRU recency only changed on Add, and ancestors are inserted before
  their children), and nothing re-rendered the ancestor — the geometry plan
  found no ancestor and the children, which carry no geometry of their own,
  drew no fills or lines. Resolved ancestors are now touched in the cache and
  a child without any cached ancestor schedules the async re-render of its
  parent tile, which repaints the map when the geometry arrives (see Added).

- The GPU benchmarks of `VecTiles.Renderers.Benchmarks` failed on real
  hardware GL: the headless EGL context was created without a stencil buffer
  (the GPU surface creation then abandoned the GRContext) and the EGL context
  thread can no longer be acquired). The context is now created with a
  stencil buffer and is acquired/released per benchmark phase.

- Content that arrives after a stable frame was drawn (a view tile, or the
  geometry of an overzoom ancestor for the existing view tiles) never became
  visible: the arrival repaint bumped nothing the fast path of the drawing
  could see, so the stale frame was blitted again by its unchanged frame key
  (the reported disappearing streets right after an animated zoom-in). Every
  arrival now bumps a content version the renderer folds into the frame key,
  so the next draw rasterizes a fresh frame.

- Labels along lines drew their halo per character: `DrawTextOnPath` drew for
  every character the halo first and the fill second, so over the whole label
  the order was halo('I'), fill('I'), halo('m'), fill('m'), … — the halo of a
  later character was painted over the fills of the earlier ones and covered
  them (reported with the wide halo of the "Im Bau" road label in tile
  14/8589/5548 of basemap.de bm_web_col, where single letters disappeared
  under the halo of their neighbors). Each paint now draws the whole run of
  characters before the next paint starts — all halos first, then all fills,
  like MapLibre draws a label — so a wide halo can no longer cover the letters
  of its own label.

- Repeated line labels (labels placed at multiple anchors via `text-spacing`)
  could overlap their own halo: the minimum gap of `spacing / 4` between the
  edges of adjacent labels (MapLibre's widening for long labels) did not
  account for the halo, which is painted with the whole later label over the
  earlier one and reaches `text-halo-width` beyond the glyphs into the gap.
  The widened spacing now also guarantees one halo width between adjacent
  parts (not one per side: the halos of adjacent labels share the gap; for a
  Mapsforge stroke-width halo, half its width counts, see the halo doubling of
  the text renderers).

## [0.5.1] – 2026-12-04

### Added

- SDF sprite atlas for testing: `Files/OpenMapTiles/SDF-Sprites` contains the
  osm-liberty sprite atlas (`osm-liberty`, `osm-liberty@2x`) converted to SDF
  icons with the same icon names, so a style can switch its sprite folder to
  try `icon-color` and the halo properties with the regular icons. The icons
  are converted to grayscale first and split into two luminance classes: the
  majority class becomes the shape of the distance field, the minority class
  becomes holes, so two-colored icons keep their inner structure. The
  generator script is `gen_sdf_sprites.py` in the repository root. The SDF
  roundtrip (atlas file through sprite loader and renderer with
  `icon-color`/halo) is covered by a test.
- SDF icons (the `sdf` entry of the sprite JSON): the icon of symbol layers
  with SDF sprites is tinted with `icon-color` and draws a halo with
  `icon-halo-color` within `icon-halo-width`, softened by `icon-halo-blur`,
  like the symbol SDF shader of MapLibre GL JS (edge at the distance field
  value 0.75, an 8 px field). SDF sprites are grayscale images; the renderer
  moves their distance field into the alpha channel of the sprite cutout, so
  the drawing also works for icons fitted to text and icons along lines.
  Non-SDF icons ignore `icon-color` and keep their sprite pixels.
- Stretchable images (9-sliced sprites): the `stretchX`/`stretchY` and
  `content` entries of the sprite JSON are read, and icons of symbol layers
  with `icon-text-fit` (width/height/both) are scaled to the box of the
  text they are fitted to, with `icon-text-fit-padding`, 9-slicing the
  sprite so its corners and edges keep their aspect like in the MapLibre
  "add a stretchable image" example. This works for icons placed at points
  and for icons placed along lines (e.g. road shields along roads). A
  fitted icon is centered on the text box; `icon-size` does not apply to
  the fitted dimensions.
- Sprite `content` area: the content box of a stretchable sprite is mapped
  onto the text box like the MapLibre icon quads do — the parts of the
  sprite outside the content area (e.g. a drop shadow) are drawn beyond the
  fitted box at their natural size and are covered by the collision
  envelope like MapLibre's collision padding.
- `textFitWidth`/`textFitHeight` sprite JSON entries: a sprite can push the
  box fitted to its content area back out to the aspect ratio of the
  content area (proportional/stretchOnly, like the applyTextFit of
  MapLibre).
- Data source container benchmarks: BenchmarkDotNet suites comparing the
  MBTiles, PMTiles and VersaTiles data sources (metadata read, random tile
  and sequential tile reads) and, in a second suite, the compression of the
  containers against each other (gzip, brotli per block and per tile). The
  Zuerich test data is generated into `Files/Benchmarks`. ([0b05c6e], [d04a34a], [cfe1332])
- Renderer benchmark project: BenchmarkDotNet suites for the renderers,
  measuring tile drawing (center tile, 3x3 surrounding tiles, tiles with
  symbols) and tessellation (polylines and filled polygons, holeless and
  with holes). ([ae04ce2])
- `maxConcurrentFetches` parameter of `RenderedTileLayer`: the number of
  tiles fetched (and rendered) in parallel per placement pass is
  configurable from the app. ([6e48e63])
- Coalesced tile-arrival repaints: while many tiles stream in, every single
  arrival forced a full offscreen re-rasterization on the UI thread and
  starved the pan input, so the map could not be moved during loading. The
  arrivals of a coalescing window (`ArrivalRepaintCoalesceMs`, default
  300 ms) now trigger one repaint at the end of the window; a pan redraw
  picks up the arrived tiles anyway. ([6e48e63])

### Fixed

- Zoom flash at the tile level switch: when zooming, the map grew shortly
  before the next zoom level and collapsed back when the level switched
  (the roads flashed up thick and blurred). The tile level of the requested
  tiles changes at half the level distance (BruTile rounding), while the
  tiles of the new level are still missing; the layer then drew the
  geometry-only raster frame of the previous state, mapped and upscaled up
  to 2x into the current viewport. The layer now keeps the last placement
  view whose tiles covered the screen (pinned via reference counting) and
  draws these tiles live as the background of transition frames:
  world-anchored geometry at the correct position, style widths evaluated
  at the current fractional zoom, so the map grows continuously. The mapped
  raster frame remains the fallback for the cold start. ([bc7ed35])
- Holdover symbols are revalidated at the target zoom: after a zoom change,
  the retained labels of the previous zoom were rescaled into the new
  placement space without re-checking their space, so zooming out drew them
  overlapping until the new placement replaced them. ([ed2566b])
- Rendered tiles dispose their native resources (vertex buffers, paints,
  shaders) via reference counting: the tile cache releases evicted tiles
  instead of dropping them, so the resources no longer pile up in the
  finalizer queue. ([a005989])
- Icon color filters are disposed after drawing. ([ee06457])

### Changed

- Tile decompression moved from the converters into the containers and the
  transport: compression is a responsibility of the tile container or the
  transport, so tile converters always receive uncompressed data. The
  MBTiles data source decompresses gzipped tiles when reading them, the
  HTTP data source lets the transport decompress content-encoded responses,
  and the gzip handling was removed from the MVT and MLT converters. ([7d41fa9])
- Reduced memory allocations of the render pipeline: the MLT parser
  reuses its buffers instead of allocating per element ([fc69464]), tag
  names and shader uniform strings are deduplicated in memory ([80fcd32]),
  the polyline tessellation allocates nothing on the heap ([e79211a]), the
  filled polygon tessellation no longer allocates per polygon ([1568795]),
  and the holeless polygon triangulation takes a convex fan fast path. ([5d3a5b3])
- The sample app uses the MapLibreTiles-osm-liberty style with the
  SDF sprite files shipped with the app, and the VersaTiles style
  references its tile source via the plain file:// URL. ([7850ebc])

## [0.5.0] – 2026-12-01

### Added

- VersaTiles container support: new `TileDataSource` for the VersaTiles
  container format v02 (big endian header, precompressed metadata and
  tile blobs, Brotli compressed block and tile indexes) with file and
  HTTP range readers, wired into the data source factory and the MapLibre
  style source handling like PMTiles, including the MVT/MLT distinction
  of the vector tile converter factory. ([cacfdce])
- Tests for the VersaTiles data source against the Zuerich container. ([27b90fe], [5551956])
- Support for replacing more than one source URL of a MapLibre style: a
  dictionary can now be provided to replace the URL of any source, not
  only of a single one. ([c557704], [69cabcc])
- Localized rewriting of stops-form text fields
  (e.g. `{"stops": [[zoom, "{name_en}"]]}`): the language key in the
  stop values is rewritten as well. ([387f207])

### Fixed

- Localized name matching is restricted to real language/script codes
  with a trailing word boundary, so other name-prefixed attributes keep
  their text field (e.g. `name_gross`, `name_kurz` of basemap.de) and
  longer suffixes (e.g. `name_regionalsprache`) are not matched with a
  shortened language code. ([387f207])
- The text field of a layer is no longer replaced when the used tag is
  not present in the vector data. ([00f6144])
- Text fields are displayed correctly when the label language is
  changed. ([9c1bb07])
- Relative file source URLs that already exist relative to the working
  directory (e.g. `file://Files/VersaTiles/data`) are no longer resolved
  a second time against the directory of the style file. ([8d0f92c])
- VersaTiles containers of version v01 are detected as well: the magic
  header check matches only the `versatiles` file identifier instead of
  the full `versatiles_v02` string. ([0dbc393])

### Changed

- The tile container format is detected from the content of the source
  instead of its scheme: the `DefaultTileDataSourceFactory` reads the
  first bytes over the channel of the source (file, HTTP(S), embedded)
  and matches them against the magic bytes of MBTiles, PMTiles,
  VersaTiles and Mapsforge. Container files from HTTP(S) servers and
  embedded resources are materialized in a temporary folder (header via
  range request, full download as fallback, cached files reused);
  HTTP(S) sources that are no container fall back to slippy tile
  sources, and legacy schemes are stripped for compatibility. ([9750482])

## [0.4.1] – 2026-11-30

### Added

- Label language and tile source options for MapLibre styles: a style
  rewrite prefers the localized name attributes (`name:<language code>`)
  in the text fields of the layers and can replace the URLs of the
  vector sources with other tile data of the same schema (e.g. a
  TileJSON of tiles.openstreetmap.us). Both rewrites are offered by
  `StyleFileLoader.Load` and by the new constructor
  `MLRenderedTileSource(source, labelLanguage, tileSourceUrl)`, so a
  style can be localized and combined with other tiles without
  rewriting it in the application. A TileJSON passed as the style itself
  is rejected with an error that explains it is tile data, not a style.
  ([c256fa6], [b0b31d0])
- Script-aware font resolution for the label language:
  `FontCache.SetLabelLanguage` activates a coverage check of the label
  language (e.g. `ar`, `zh-cn`) on every font name, so labels in a font
  that misses the glyphs no longer render as tofu; the regional CJK
  variant is preferred (`zh-cn` -> SC, `zh-tw` -> TC) and fonts falling
  back to the system default are reported with the missing font names
  and the style. ([ceba7d5])
- A button in the sample app to rotate the map, plus the rotation as
  slider. ([10c7966])
- A NuGet publish workflow for tag pushes (`v*`), with OIDC trusted
  publishing to nuget.org. ([5115a0f])
- `CHANGELOG.md`. ([17337a0])

### Fixed

- A crash when an interpolate expression uses `"linear"` with an
  optional base value of `"1"`; interpolate expressions with a linear
  base are now covered by tests. ([6d62acc], [066780f])
- Source URLs without `{z}/{x}/{y}` placeholders are now resolved as
  TileJSON whenever they are http(s) URLs (e.g. the vector source of the
  OpenFreeMap styles), not only when they end in `.json`; when that
  fails, they are kept as tile template. ([10c0d04])
- Icon line symbols respect the rotation of the map. ([0e7d6c3])
- The zoom widget no longer shows the zoom as `-0.00`. ([a91c6c8])
- The dictionary interface of `SpriteDictionary` (Count, indexer,
  `TryGetValue`) found no sprites, because only the `Sprites` property
  was filled; both views are now filled. ([a9efbef])

### Changed

- Internal renames for clarity: `MVTTileConverter` to
  `MvtTileConverter` and leftover OpenMapTiles-era class names to their
  MapLibre counterparts. ([5b028e4], [866f085])
- Refactoring of README.md: new and more precise parts, documenting the
  label language and tile source options of the MapLibre style loading,
  the script-aware font resolution that comes with the label language
  and a cross-reference at the font resolvers. ([e9f51b9], [e120371])

## [0.4.0] – 2026-11-28

### Added

- Support for the MapLibre Tile format (MLT): new converter
  `VecTiles.Converters.MLT`; MLT tiles work as PMTiles and MBTiles, no extra
  tile data source needed; tile format detection via TileJSON
  content encoding/format, including a format entry in HTTP headers. ([da6b787])
- New encoding values `mvt` and `mlt` for vector sources. ([fb831df])
- Warnings for sources in style files that are not drawn because of unknown
  formats. ([ae3f952])
- MapLibreTiles demo files and styles in the sample app, with a font source
  resolver for the style fonts. ([1f0677e], [b9e32fa])

### Fixed

- Scheme-less relative URLs are resolved against the folder of the style file
  and get the `file` scheme; TileJSON tile URLs are resolved the same way,
  network TileJSON entries stay unchanged. ([889475f])
- Merging of line features lying exactly on tile borders. ([90c85ed])
- SIGSEGV caused by disposing shared typefaces in `RenderedTextCache`. ([3e68117])
- Line label fonts are now resolved like the layout does. ([d3d6b57])
- Placement decisions are keyed by style layer and feature id. ([d50ed1d])
- Pinned symbols are drawn only when their space is re-affirmed; symbols whose
  re-check fails are dropped for the pass and re-appear when the space frees
  up. ([3914199])
- Line label reading direction (with `text-keep-upright`) is re-evaluated at
  draw time from the rotated path, so map rotation no longer leaves labels
  upside down. ([ceec8a6])

### Changed

- Rendered test result images are ignored; the golden images in
  `Files/Originals` stay tracked. ([d6d87a3])
- Regenerated rendered test result images. ([c9e797c])

## [0.3.0] – 2026-11-27

### Added

- Font name resolver, for cases where the font name differs from the name on
  the system. ([1fc2535])
- Support for more than one sprite file. ([beb8aef])
- VersaTiles style file, used in the sample app. ([65f0d32])
- `line-round-limit` and `line-miter-limit` from OMT styles are now wired into
  the line tessellation. ([798f0f6], [0e37424])

### Fixed

- Corner trims that fall outside their own segment are dropped. ([ec15ea8])
- The rendered tile cache is cleared when toggling style layer visibility. ([0bd89f3])

### Changed

- Renames for clarity: the OpenMapTiles converter is now the MVT converter,
  the OpenMapTiles style is the MapLibre style, and
  `PMTilesTileDataSource` is now `PmTilesTileDataSource`. ([d438596], [45e3635], [fb453a8])
- Updated NuGet package names. ([ffb55f9])

## [0.2.0] – 2026-11-20 – 2026-11-27

This release comprises 134 commits; the list below shows the highlights.

### Added

- Mapsforge support: new `TileDataSource` for Mapsforge map files, new
  `VecTiles.Styles.Mapsforge` package with SVG sprite support in the Skia
  renderer, `MFRenderedTileSource` for rendering map files, a
  `VecTiles.Mapsforge` NuGet package and documentation in README, CREDITS
  and LICENSE. ([c6fc2dd], [5104de8], [6e649c6], [4962884], [ef07f15])
- PMTiles tile data source with `pmtiles://` URL support, reading local
  files and http(s) archives, plus a protomaps-light style and sample
  PMTiles data in the sample app. ([579b89a], [44264e9])
- Circle layers and sort keys according to the Mapbox Style Spec. ([6264c2e], [c68259e])
- Data-driven style properties according to the Mapbox Style Spec. ([1243d27])
- `format` and `is-supported-script` expressions and hardened filter
  conversion. ([2c9be6c])
- Font file resolution: a function in the `RenderedStyleLayer` constructor
  provides the path for a given font name, and all font name candidates are
  tried before the system default fallback. ([a61e739], [3e76076])
- An attributions dictionary, because OpenMapTiles sources can have more
  than one; the attribution with the most entries is used in the style file. ([3a1dcf3])
- The placement engine moved to `VecTiles.Renderers.Skia` and runs as a
  background pass with a latch; style layers are drawn interleaved with
  their symbols and honor minzoom/maxzoom. ([b2f5e66], [6db1d0f], [966e4c4])
- `CREDITS.md`, `LICENSE.md` and `AGENTS.md`. ([0f97141], [0cd1b3c])

### Fixed

- Antialiasing of the background paint disabled to remove light seams
  between neighboring tiles. ([25de7f9])
- A shared style instance per `RenderedTextCache` entry was mutated during
  layout, so cached labels could be painted with a wrong glyph size
  (e. g. "Z u r i c h"). Each entry now owns a private copy. ([8b38584])
- PMTiles file URLs are only resolved when the resolved file exists. ([765ab55])
- Long `TextLineSymbol`s no longer overlap other parts of the map. ([a737815])
- The OpenMapTiles converter could only read 4096x4096 tiles. ([0796c7d])
- Numerous Mapsforge fixes: stroke scale mapped to the 512 px tile space,
  icon scale and intrinsic sprite size, text halo width, negated rule
  matching (`*` is no wildcard in `~`/`-` value lists), dash array units in
  tile-space px, tile decoding desyncs and clipped line loss, filled-area
  outline stroke width, and a `NullReferenceException` for path texts
  without opacity. ([ea8bb87], [7bca64c], [02b2045], [2a53e97], [3ca50af], [606ceec], [4c17986], [dd38130])
- Guards for empty vertex buffers, missing symbol ids and empty geometries. ([1e23046], [a12514f], [a8590fb])

### Changed

- Updated from .NET 9 to .NET 10. ([87346af])
- Updated dependencies: SkiaSharp 3.119.4 to 4.157.0, RichTextKit 0.4 to
  0.6.175, Mapsui 5.1 to 5.2. ([41405f3], [22a26b7])
- Replaced Newtonsoft.Json with System.Text.Json to reduce the number of
  dependencies. ([d9ab9b9])
- Renamed the license file to `LICENSE` and updated README, NuGet metadata
  and credits (Mapbox, OpenMapTiles, Protomaps, Mapsforge,
  mapbox-vector-tile-cs). ([5385b5f], [b0dfc6b], [a1677f5], [eda31f3])

[Unreleased]: https://github.com/charlenni/VecTiles.NET/compare/0.7.1...HEAD
[0.7.1]: https://github.com/charlenni/VecTiles.NET/compare/v0.7.0...0.7.1
[0.7.0]: https://github.com/charlenni/VecTiles.NET/compare/v0.6.1...v0.7.0
[0.6.1]: https://github.com/charlenni/VecTiles.NET/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/charlenni/VecTiles.NET/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/charlenni/VecTiles.NET/compare/v0.4.1...v0.5.0
[0.4.1]: https://github.com/charlenni/VecTiles.NET/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/charlenni/VecTiles.NET/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/charlenni/VecTiles.NET/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/charlenni/VecTiles.NET/compare/0f1f8f3...v0.2.0

[07ec61a]: https://github.com/charlenni/VecTiles.NET/commit/07ec61a
[ae3f952]: https://github.com/charlenni/VecTiles.NET/commit/ae3f952
[b9e32fa]: https://github.com/charlenni/VecTiles.NET/commit/b9e32fa
[bfdb226]: https://github.com/charlenni/VecTiles.NET/commit/bfdb226
[cb37ba9]: https://github.com/charlenni/VecTiles.NET/commit/cb37ba9
[ceec8a6]: https://github.com/charlenni/VecTiles.NET/commit/ceec8a6
[c9e797c]: https://github.com/charlenni/VecTiles.NET/commit/c9e797c
[d3d6b57]: https://github.com/charlenni/VecTiles.NET/commit/d3d6b57
[d50ed1d]: https://github.com/charlenni/VecTiles.NET/commit/d50ed1d
[d6d87a3]: https://github.com/charlenni/VecTiles.NET/commit/d6d87a3
[da6b787]: https://github.com/charlenni/VecTiles.NET/commit/da6b787
[dac35f5]: https://github.com/charlenni/VecTiles.NET/commit/dac35f5
[ec15ea8]: https://github.com/charlenni/VecTiles.NET/commit/ec15ea8
[fb453a8]: https://github.com/charlenni/VecTiles.NET/commit/fb453a8
[fb831df]: https://github.com/charlenni/VecTiles.NET/commit/fb831df
[ffb55f9]: https://github.com/charlenni/VecTiles.NET/commit/ffb55f9
[73be160]: https://github.com/charlenni/VecTiles.NET/commit/73be160
[0e37424]: https://github.com/charlenni/VecTiles.NET/commit/0e37424
[0bd89f3]: https://github.com/charlenni/VecTiles.NET/commit/0bd89f3
[1f0677e]: https://github.com/charlenni/VecTiles.NET/commit/1f0677e
[1fc2535]: https://github.com/charlenni/VecTiles.NET/commit/1fc2535
[3e68117]: https://github.com/charlenni/VecTiles.NET/commit/3e68117
[3914199]: https://github.com/charlenni/VecTiles.NET/commit/3914199
[45e3635]: https://github.com/charlenni/VecTiles.NET/commit/45e3635
[65f0d32]: https://github.com/charlenni/VecTiles.NET/commit/65f0d32
[798f0f6]: https://github.com/charlenni/VecTiles.NET/commit/798f0f6
[889475f]: https://github.com/charlenni/VecTiles.NET/commit/889475f
[90c85ed]: https://github.com/charlenni/VecTiles.NET/commit/90c85ed
[beb8aef]: https://github.com/charlenni/VecTiles.NET/commit/beb8aef
[d438596]: https://github.com/charlenni/VecTiles.NET/commit/d438596
[02b2045]: https://github.com/charlenni/VecTiles.NET/commit/02b2045
[0796c7d]: https://github.com/charlenni/VecTiles.NET/commit/0796c7d
[1243d27]: https://github.com/charlenni/VecTiles.NET/commit/1243d27
[22a26b7]: https://github.com/charlenni/VecTiles.NET/commit/22a26b7
[25de7f9]: https://github.com/charlenni/VecTiles.NET/commit/25de7f9
[2a53e97]: https://github.com/charlenni/VecTiles.NET/commit/2a53e97
[2c9be6c]: https://github.com/charlenni/VecTiles.NET/commit/2c9be6c
[3a1dcf3]: https://github.com/charlenni/VecTiles.NET/commit/3a1dcf3
[3ca50af]: https://github.com/charlenni/VecTiles.NET/commit/3ca50af
[3e76076]: https://github.com/charlenni/VecTiles.NET/commit/3e76076
[41405f3]: https://github.com/charlenni/VecTiles.NET/commit/41405f3
[4c17986]: https://github.com/charlenni/VecTiles.NET/commit/4c17986
[4962884]: https://github.com/charlenni/VecTiles.NET/commit/4962884
[579b89a]: https://github.com/charlenni/VecTiles.NET/commit/579b89a
[5104de8]: https://github.com/charlenni/VecTiles.NET/commit/5104de8
[5385b5f]: https://github.com/charlenni/VecTiles.NET/commit/5385b5f
[606ceec]: https://github.com/charlenni/VecTiles.NET/commit/606ceec
[6264c2e]: https://github.com/charlenni/VecTiles.NET/commit/6264c2e
[6db1d0f]: https://github.com/charlenni/VecTiles.NET/commit/6db1d0f
[6e649c6]: https://github.com/charlenni/VecTiles.NET/commit/6e649c6
[765ab55]: https://github.com/charlenni/VecTiles.NET/commit/765ab55
[7bca64c]: https://github.com/charlenni/VecTiles.NET/commit/7bca64c
[87346af]: https://github.com/charlenni/VecTiles.NET/commit/87346af
[8b38584]: https://github.com/charlenni/VecTiles.NET/commit/8b38584
[966e4c4]: https://github.com/charlenni/VecTiles.NET/commit/966e4c4
[a12514f]: https://github.com/charlenni/VecTiles.NET/commit/a12514f
[a1677f5]: https://github.com/charlenni/VecTiles.NET/commit/a1677f5
[a61e739]: https://github.com/charlenni/VecTiles.NET/commit/a61e739
[a737815]: https://github.com/charlenni/VecTiles.NET/commit/a737815
[a8590fb]: https://github.com/charlenni/VecTiles.NET/commit/a8590fb
[b0dfc6b]: https://github.com/charlenni/VecTiles.NET/commit/b0dfc6b
[b2f5e66]: https://github.com/charlenni/VecTiles.NET/commit/b2f5e66
[c6fc2dd]: https://github.com/charlenni/VecTiles.NET/commit/c6fc2dd
[c68259e]: https://github.com/charlenni/VecTiles.NET/commit/c68259e
[dd38130]: https://github.com/charlenni/VecTiles.NET/commit/dd38130
[d9ab9b9]: https://github.com/charlenni/VecTiles.NET/commit/d9ab9b9
[ea8bb87]: https://github.com/charlenni/VecTiles.NET/commit/ea8bb87
[eda31f3]: https://github.com/charlenni/VecTiles.NET/commit/eda31f3
[ef07f15]: https://github.com/charlenni/VecTiles.NET/commit/ef07f15
[e120371]: https://github.com/charlenni/VecTiles.NET/commit/e120371
[ceba7d5]: https://github.com/charlenni/VecTiles.NET/commit/ceba7d5
[b0b31d0]: https://github.com/charlenni/VecTiles.NET/commit/b0b31d0
[c256fa6]: https://github.com/charlenni/VecTiles.NET/commit/c256fa6
[866f085]: https://github.com/charlenni/VecTiles.NET/commit/866f085
[a9efbef]: https://github.com/charlenni/VecTiles.NET/commit/a9efbef
[10c0d04]: https://github.com/charlenni/VecTiles.NET/commit/10c0d04
[066780f]: https://github.com/charlenni/VecTiles.NET/commit/066780f
[6d62acc]: https://github.com/charlenni/VecTiles.NET/commit/6d62acc
[a91c6c8]: https://github.com/charlenni/VecTiles.NET/commit/a91c6c8
[10c7966]: https://github.com/charlenni/VecTiles.NET/commit/10c7966
[0e7d6c3]: https://github.com/charlenni/VecTiles.NET/commit/0e7d6c3
[e9f51b9]: https://github.com/charlenni/VecTiles.NET/commit/e9f51b9
[5b028e4]: https://github.com/charlenni/VecTiles.NET/commit/5b028e4
[5115a0f]: https://github.com/charlenni/VecTiles.NET/commit/5115a0f
[17337a0]: https://github.com/charlenni/VecTiles.NET/commit/17337a0
[0dbc393]: https://github.com/charlenni/VecTiles.NET/commit/0dbc393
[00f6144]: https://github.com/charlenni/VecTiles.NET/commit/00f6144
[27b90fe]: https://github.com/charlenni/VecTiles.NET/commit/27b90fe
[387f207]: https://github.com/charlenni/VecTiles.NET/commit/387f207
[5551956]: https://github.com/charlenni/VecTiles.NET/commit/5551956
[69cabcc]: https://github.com/charlenni/VecTiles.NET/commit/69cabcc
[8d0f92c]: https://github.com/charlenni/VecTiles.NET/commit/8d0f92c
[9750482]: https://github.com/charlenni/VecTiles.NET/commit/9750482
[9c1bb07]: https://github.com/charlenni/VecTiles.NET/commit/9c1bb07
[c557704]: https://github.com/charlenni/VecTiles.NET/commit/c557704
[cacfdce]: https://github.com/charlenni/VecTiles.NET/commit/cacfdce
[1e23046]: https://github.com/charlenni/VecTiles.NET/commit/1e23046
[44264e9]: https://github.com/charlenni/VecTiles.NET/commit/44264e9
[0cd1b3c]: https://github.com/charlenni/VecTiles.NET/commit/0cd1b3c
[0f97141]: https://github.com/charlenni/VecTiles.NET/commit/0f97141
[f69b177]: https://github.com/charlenni/VecTiles.NET/commit/f69b177
[8ba6684]: https://github.com/charlenni/VecTiles.NET/commit/8ba6684
[2892ba5]: https://github.com/charlenni/VecTiles.NET/commit/2892ba5
[1df35b5]: https://github.com/charlenni/VecTiles.NET/commit/1df35b5
[255970a]: https://github.com/charlenni/VecTiles.NET/commit/255970a
[2fadc4b]: https://github.com/charlenni/VecTiles.NET/commit/2fadc4b
