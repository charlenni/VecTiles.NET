using BruTile;
using VecTiles.Common.Primitives;
using VecTiles.Controls.Mapsui;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Common.Interfaces;
using static VecTiles.Renderers.Skia.Test.Utilities;

namespace VecTiles.Renderers.Skia.Test;

/// <summary>
/// Tests of the overzoom ancestor geometry: an overzoom child tile skips the
/// vector geometry that its rendered ancestor tile provides (see
/// <see cref="RenderedTile.GeometryFromAncestors"/>), the drawing resolves
/// the ancestor per frame (see <see cref="OverzoomGeometryPlan"/>).
/// </summary>
public class OverzoomAncestorGeometryTests : IDisposable
{
    // The Zuerich data tile at the max zoom of the MBTiles source and one of
    // its children (the overzoom child of the benchmark)
    private static readonly Tile Parent = new(8580, 5737, 14);
    private static readonly Tile Child = new(17161, 11474, 15);

    private readonly string _styleFolder;
    private readonly string _styleFile;

    public OverzoomAncestorGeometryTests()
    {
        // A minimal style with a fill visible at the data zoom (suppressed in
        // the child) and a line that only becomes visible above it (rendered
        // into the child as fallback geometry)
        _styleFolder = Path.Combine(Path.GetTempPath(), "VecTilesOverzoomTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_styleFolder);

        var mbTiles = Path.Combine(DataFiles, "zurich.mbtiles").Replace("\\", "\\\\");
        var style = $$"""
            {
              "version": 8,
              "name": "overzoom-test",
              "sources": {
                "omt": { "type": "vector", "url": "mbtiles://{{mbTiles}}" }
              },
              "layers": [
                { "id": "bg", "type": "background", "paint": { "background-color": "#ffffff" } },
                { "id": "water", "type": "fill", "source": "omt", "source-layer": "water",
                  "paint": { "fill-color": "#aad3df" } },
                { "id": "roads_z15", "type": "line", "source": "omt", "source-layer": "transportation", "minzoom": 15,
                  "paint": { "line-color": "#ff0000", "line-width": 1 } }
              ]
            }
            """;
        _styleFile = Path.Combine(_styleFolder, "overzoom-test.json");
        File.WriteAllText(_styleFile, style);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_styleFolder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static TileInfo ToTileInfo(Tile tile)
    {
        return new TileInfo
        {
            Index = new TileIndex(tile.X, tile.Y, tile.Zoom),
            Extent = new Extent(tile.Left, tile.Bottom, tile.Right, tile.Top),
        };
    }

    private MLRenderedTileSource CreateSource()
    {
        return new MLRenderedTileSource("file://" + _styleFile.Replace("\\", "/"));
    }

    [Fact]
    public async Task Render_OverzoomChild_TakesGeometryFromAncestor()
    {
        var source = CreateSource();

        var child = await source.GetTileAsync(ToTileInfo(Child));
        Assert.NotNull(child);

        // The child is marked as overzoom child: no water fill (visible at
        // the data zoom, the ancestor provides it), background present
        Assert.True(((RenderedTile)child).GeometryFromAncestors);
        Assert.DoesNotContain(child.Layers, e => e is RenderedGeometryLayer && e.Name == "water");

        // The fallback geometry (only visible above the data zoom) is
        // rendered into the child
        Assert.Contains(child.Layers, e => e is RenderedGeometryLayer && e.Name == "roads_z15");

        // The ancestor was rendered and cached, with its own geometry
        var ancestor = source.FindRenderedTile(new TileIndex(Parent.X, Parent.Y, Parent.Zoom));
        Assert.NotNull(ancestor);
        Assert.False(((RenderedTile)ancestor).GeometryFromAncestors);
        Assert.Contains(ancestor.Layers, e => e is RenderedGeometryLayer && e.Name == "water");
        ancestor.Release();

        child.Release();
    }

    [Fact]
    public async Task Render_RegularTile_KeepsOwnGeometry()
    {
        var source = CreateSource();

        // The ancestor tile itself is not an overzoom tile: it renders its
        // own geometry and is not marked
        var parent = await source.GetTileAsync(ToTileInfo(Parent));
        Assert.NotNull(parent);
        Assert.False(((RenderedTile)parent).GeometryFromAncestors);
        Assert.Contains(parent.Layers, e => e is RenderedGeometryLayer && e.Name == "water");
        parent.Release();
    }

    [Fact]
    public void Build_ResolvesAncestorOncePerFrame()
    {
        // Two symbols-only children of the same parent share one geometry
        // source; the plan owns the cache reference (the fake cache mirrors
        // the contract of RenderedTileCache.Find and takes one) and releases
        // it on dispose
        using var parent = new RenderedTile(Parent);
        using var child1 = new RenderedTile(Child) { GeometryFromAncestors = true };
        using var child2 = new RenderedTile(new Tile(Child.X + 1, Child.Y, Child.Zoom)) { GeometryFromAncestors = true };

        var cache = new Dictionary<TileIndex, IRenderedTile>
        {
            [new TileIndex(Parent.X, Parent.Y, Parent.Zoom)] = parent,
        };
        var tiles = new List<TileInView>
        {
            new(ToTileInfo(Child), child1),
            new(ToTileInfo(new Tile(Child.X + 1, Child.Y, Child.Zoom)), child2),
        };

        using (var plan = OverzoomGeometryPlan.Build(tiles, index =>
        {
            if (!cache.TryGetValue(index, out var tile))
            {
                return null;
            }

            tile.AddRef();
            return tile;
        }))
        {
            var source = Assert.Single(plan.Sources);
            Assert.Equal(Parent.Zoom, source.Zoom);
            Assert.Equal(Parent.X, source.Info.Index.Col);
            Assert.Equal(Parent.Y, source.Info.Index.Row);
        }
    }

    [Fact]
    public void Build_KeepsOwnGeometryWhenAncestorIsMissing()
    {
        // An overzoom child without a cached ancestor resolves no source: the
        // drawing falls back to the fallback geometry the child carries and
        // schedules the async fetch of the parent tile (its render re-ensures
        // the rendered ancestor, the next frame draws the geometry again)
        using var child = new RenderedTile(Child) { GeometryFromAncestors = true };
        var tiles = new List<TileInView> { new(ToTileInfo(Child), child) };

        TileInfo? fetched = null;
        using var plan = OverzoomGeometryPlan.Build(tiles, _ => null, fetchMissingAncestor: info => fetched = info);

        Assert.Empty(plan.Sources);
        Assert.NotNull(fetched);
        Assert.Equal(Child.Zoom - 1, fetched!.Index.Level);
        Assert.Equal(Child.X >> 1, fetched.Index.Col);
        Assert.Equal(Child.Y >> 1, fetched.Index.Row);
    }

    [Fact]
    public void Build_TouchesResolvedAncestor()
    {
        // The resolved ancestor is marked as most recently used, so the tile
        // cache does not evict it while its children are drawn (an evicted
        // ancestor would leave its cached children without geometry)
        using var parent = new RenderedTile(Parent);
        using var child = new RenderedTile(Child) { GeometryFromAncestors = true };
        var cache = new Dictionary<TileIndex, IRenderedTile>
        {
            [new TileIndex(Parent.X, Parent.Y, Parent.Zoom)] = parent,
        };
        var tiles = new List<TileInView> { new(ToTileInfo(Child), child) };

        var touched = new List<TileIndex>();
        using (var plan = OverzoomGeometryPlan.Build(tiles, index =>
        {
            if (!cache.TryGetValue(index, out var tile))
            {
                return null;
            }

            tile.AddRef();
            return tile;
        }, touchRenderedTile: touched.Add))
        {
            Assert.Single(plan.Sources);
        }

        Assert.Equal(new TileIndex(Parent.X, Parent.Y, Parent.Zoom), Assert.Single(touched));
    }

    [Fact]
    public void Build_FoundAncestor_SchedulesNoFetch()
    {
        // A resolved ancestor covers the child: no fetch is scheduled
        using var parent = new RenderedTile(Parent);
        using var child = new RenderedTile(Child) { GeometryFromAncestors = true };
        var cache = new Dictionary<TileIndex, IRenderedTile>
        {
            [new TileIndex(Parent.X, Parent.Y, Parent.Zoom)] = parent,
        };
        var tiles = new List<TileInView> { new(ToTileInfo(Child), child) };

        var fetched = new List<TileInfo>();
        using (var plan = OverzoomGeometryPlan.Build(tiles, index =>
        {
            if (!cache.TryGetValue(index, out var tile))
            {
                return null;
            }

            tile.AddRef();
            return tile;
        }, fetchMissingAncestor: fetched.Add))
        {
            Assert.Single(plan.Sources);
        }

        Assert.Empty(fetched);
    }

    [Fact]
    public void GetAncestorTileInfo_MatchesParentTileBounds()
    {
        // Pins the OSM row convention: the ancestor tile info computed on the
        // tile grid must describe exactly the parent tile of the schema
        var childInfo = ToTileInfo(Child);

        var ancestorInfo = OverzoomGeometryPlan.GetAncestorTileInfo(childInfo, Parent.Zoom);

        Assert.Equal(Parent.Zoom, ancestorInfo.Index.Level);
        Assert.Equal(Parent.X, ancestorInfo.Index.Col);
        Assert.Equal(Parent.Y, ancestorInfo.Index.Row);
        Assert.Equal(Parent.Left, ancestorInfo.Extent.MinX, 3);
        Assert.Equal(Parent.Right, ancestorInfo.Extent.MaxX, 3);
        Assert.Equal(Parent.Bottom, ancestorInfo.Extent.MinY, 3);
        Assert.Equal(Parent.Top, ancestorInfo.Extent.MaxY, 3);
    }

    [Fact]
    public void SchemaTileInfo_MatchesTileBounds()
    {
        // Pins the convention the draw matrix relies on: the tile info extent
        // of the schema and the tile bounds of VecTiles' Tile describe the
        // same world rectangle (min = south, max = north)
        var schema = new GlobalSphericalMercator512(YAxis.OSM, 0, 24);
        var resolution = schema.Resolutions[Child.Zoom].UnitsPerPixel;

        var infos = schema.GetTileInfos(new Extent(Child.Left, Child.Bottom, Child.Right, Child.Top), resolution)
            .ToArray();

        var info = Assert.Single(infos);
        Assert.Equal(Child.X, info.Index.Col);
        Assert.Equal(Child.Y, info.Index.Row);
        Assert.Equal(Child.Left, info.Extent.MinX, 3);
        Assert.Equal(Child.Right, info.Extent.MaxX, 3);
        Assert.Equal(Child.Bottom, info.Extent.MinY, 3);
        Assert.Equal(Child.Top, info.Extent.MaxY, 3);
    }

    [Fact]
    public void Cache_Touch_KeepsTouchedTileFromEviction()
    {
        // The recency touch of the geometry plan: without it the cache only
        // changes its order on Add and the resolved ancestors (added before
        // their children) would always be evicted first under cache pressure
        using var cache = new RenderedTileCache(1, 2);
        using var first = new RenderedTile(Parent);
        using var second = new RenderedTile(Child);
        using var third = new RenderedTile(new Tile(Child.X + 1, Child.Y, Child.Zoom));

        var firstIndex = new TileIndex(Parent.X, Parent.Y, Parent.Zoom);
        var secondIndex = new TileIndex(Child.X, Child.Y, Child.Zoom);
        var thirdIndex = new TileIndex(Child.X + 1, Child.Y, Child.Zoom);

        cache.Add(firstIndex, first);
        cache.Add(secondIndex, second);
        cache.Touch(firstIndex);
        cache.Add(thirdIndex, third);

        // second was the least recently used tile and is evicted, the
        // touched first survives
        Assert.Null(cache.Find(secondIndex));
        using var found = cache.Find(firstIndex);
        Assert.NotNull(found);
    }

    [Fact]
    public void GeometrySourcesCoverScreen_DetectsCoverage()
    {
        // The transition underlay is skipped when the geometry sources cover
        // the screen: an overzoom ancestor usually spans the whole screen
        using var tile = new RenderedTile(Parent);

        GeometryDrawSource Source(double minX, double minY, double maxX, double maxY)
        {
            return new GeometryDrawSource
            {
                Tile = tile,
                Info = new TileInfo
                {
                    Index = new TileIndex(0, 0, 0),
                    Extent = new Extent(minX, minY, maxX, maxY),
                },
                Zoom = Parent.Zoom,
            };
        }

        var screen = new Extent(0, 0, 1000, 1000);

        // One ancestor spanning the screen
        Assert.True(RenderedTileLayerRenderer.GeometrySourcesCoverScreen(
            [Source(-100, -100, 1100, 1100)], screen));

        // Four tiles, one per quadrant
        Assert.True(RenderedTileLayerRenderer.GeometrySourcesCoverScreen(
        [
            Source(0, 0, 500, 500),
            Source(500, 0, 1000, 500),
            Source(0, 500, 500, 1000),
            Source(500, 500, 1000, 1000),
        ], screen));

        // Overlapping tiles leaving no gap
        Assert.True(RenderedTileLayerRenderer.GeometrySourcesCoverScreen(
        [
            Source(0, 0, 700, 1000),
            Source(300, 0, 1000, 1000),
        ], screen));

        // A quadrant is missing
        Assert.False(RenderedTileLayerRenderer.GeometrySourcesCoverScreen(
        [
            Source(0, 0, 500, 500),
            Source(500, 0, 1000, 500),
            Source(0, 500, 500, 1000),
        ], screen));

        // Overlap in one axis only: a horizontal strip stays uncovered
        Assert.False(RenderedTileLayerRenderer.GeometrySourcesCoverScreen(
        [
            Source(0, 0, 1000, 600),
            Source(0, 400, 1000, 800),
        ], screen));

        // No sources at all
        Assert.False(RenderedTileLayerRenderer.GeometrySourcesCoverScreen([], screen));
    }

    [Fact]
    public void MapIntoTileSpace_MapsChildQuadrants()
    {
        var parent = new Extent(0, 0, 512, 512);
        var northWestChild = new Extent(0, 256, 256, 512);
        var southEastChild = new Extent(256, 0, 512, 256);

        // Tile space y grows southward from the north edge: the north-west
        // child maps to the top left quadrant
        var northWest = RenderedTileLayerRenderer.MapIntoTileSpace(northWestChild, parent);
        Assert.NotNull(northWest);
        Assert.Equal(0, northWest.Value.Left);
        Assert.Equal(0, northWest.Value.Top);
        Assert.Equal(256, northWest.Value.Right);
        Assert.Equal(256, northWest.Value.Bottom);

        var southEast = RenderedTileLayerRenderer.MapIntoTileSpace(southEastChild, parent);
        Assert.NotNull(southEast);
        Assert.Equal(256, southEast.Value.Left);
        Assert.Equal(256, southEast.Value.Top);
        Assert.Equal(512, southEast.Value.Right);
        Assert.Equal(512, southEast.Value.Bottom);

        // A disjoint extent cuts no hole
        Assert.Null(RenderedTileLayerRenderer.MapIntoTileSpace(new Extent(600, 600, 700, 700), parent));
    }
}
