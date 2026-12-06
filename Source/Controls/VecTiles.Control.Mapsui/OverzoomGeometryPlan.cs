using BruTile;
using VecTiles.Renderers.Common;
using VecTiles.Renderers.Common.Interfaces;
using VecTiles.Renderers.Skia;

namespace VecTiles.Controls.Mapsui;

/// <summary>
/// One geometry source of a frame: a rendered tile whose fill/line/circle
/// layers are drawn, together with the tile info that defines the draw
/// matrix and the zoom the geometry was rendered for. For an overzoom child
/// this is its rendered ancestor tile; for a regular tile it is the tile
/// itself.
/// </summary>
internal sealed class GeometryDrawSource
{
    /// <summary>Gets the rendered tile the geometry layers are taken from.</summary>
    public required IRenderedTile Tile { get; init; }

    /// <summary>Gets the tile info whose extent defines the draw matrix.</summary>
    public required TileInfo Info { get; init; }

    /// <summary>Gets the zoom the geometry was rendered for (the zoom of <see cref="Info"/>).</summary>
    public required int Zoom { get; init; }
}

/// <summary>
/// The geometry drawing plan of one frame: for every view tile whose
/// rendered tile carries no vector geometry of its own (an overzoom child,
/// see <see cref="RenderedTile.GeometryFromAncestors"/>), the nearest
/// ancestor with rendered geometry is resolved from the tile cache. Each
/// ancestor is resolved ONCE per frame, so an ancestor that covers several
/// children is drawn once per style layer instead of once per child.
///
/// The plan owns the cache references of the resolved ancestors: dispose
/// after the frame, so an ancestor evicted from the cache while it is drawn
/// is never disposed under the draw.
/// </summary>
internal sealed class OverzoomGeometryPlan : IDisposable
{
    private readonly List<IRenderedTile> _referencedTiles = [];

    /// <summary>Gets the distinct geometry sources of the frame, ordered by zoom and tile id.</summary>
    public IReadOnlyList<GeometryDrawSource> Sources { get; private set; } = [];

    /// <summary>
    /// Builds the plan for the given screen tiles. <paramref name="findRenderedTile"/>
    /// peeks the tile cache of the tile source without rendering on a miss.
    /// <paramref name="touchRenderedTile"/> marks a resolved ancestor as most
    /// recently used, so the drawing keeps it from being evicted while its
    /// children are visible. <paramref name="fetchMissingAncestor"/> is called
    /// for a child whose whole ancestor chain is uncached: the layer fetches
    /// the tile asynchronously (its render re-ensures the rendered ancestor)
    /// and repaints when it arrives, so the geometry comes back instead of
    /// staying empty until the child tile itself is refetched.
    /// </summary>
    public static OverzoomGeometryPlan Build(IReadOnlyList<TileInView> tiles,
        Func<TileIndex, IRenderedTile?> findRenderedTile,
        Action<TileIndex>? touchRenderedTile = null,
        Action<TileInfo>? fetchMissingAncestor = null)
    {
        var plan = new OverzoomGeometryPlan();
        var sources = new Dictionary<TileIndex, GeometryDrawSource>();

        foreach (var tileInView in tiles)
        {
            if (tileInView.Tile is not RenderedTile { GeometryFromAncestors: true })
            {
                // The tile carries its own geometry (a regular tile or an
                // overzoom child rendered before the ancestor existed)
                continue;
            }

            var source = plan.ResolveAncestor(tileInView, findRenderedTile, touchRenderedTile);
            if (source == null)
            {
                // No cached ancestor with geometry: schedule the async fetch
                // of the parent tile (the areas of this child that no other
                // source covers stay empty until the fetch arrived)
                if (tileInView.Info.Index.Level > 0)
                {
                    fetchMissingAncestor?.Invoke(GetAncestorTileInfo(tileInView.Info, tileInView.Info.Index.Level - 1));
                }

                continue;
            }

            sources.TryAdd(source.Info.Index, source);
        }

        plan.Sources = sources.Values
            .OrderBy(s => s.Zoom)
            .ThenBy(s => s.Tile.Tile.Id)
            .ToList();

        return plan;
    }

    /// <summary>
    /// Walks from the parent of the view tile up to the root and returns the
    /// nearest cached rendered tile that carries its own geometry, together
    /// with the tile info of the ancestor (computed on the tile grid, so the
    /// draw matrix maps the ancestor's 512x512 tile space correctly over the
    /// child area).
    /// </summary>
    private GeometryDrawSource? ResolveAncestor(TileInView tileInView,
        Func<TileIndex, IRenderedTile?> findRenderedTile, Action<TileIndex>? touchRenderedTile)
    {
        var level = tileInView.Info.Index.Level;
        var col = tileInView.Info.Index.Col;
        var row = tileInView.Info.Index.Row;

        for (var zoom = level - 1; zoom >= 0; zoom--)
        {
            var shift = level - zoom;
            var index = new TileIndex(col >> shift, row >> shift, zoom);

            var candidate = findRenderedTile(index);
            if (candidate == null)
            {
                continue;
            }

            if (candidate is RenderedTile { GeometryFromAncestors: true })
            {
                // A symbols-only overzoom child: no geometry, keep walking
                candidate.Release();
                continue;
            }

            // The ancestor is drawn for its visible children: touch its
            // recency, so the cache does not evict it while it is needed
            // (the recency would otherwise only change on Add and ancestors
            // would always be the first tiles evicted under cache pressure)
            touchRenderedTile?.Invoke(index);

            // The plan owns the cache reference for the lifetime of the draw
            _referencedTiles.Add(candidate);

            return new GeometryDrawSource
            {
                Tile = candidate,
                Info = GetAncestorTileInfo(tileInView.Info, zoom),
                Zoom = zoom,
            };
        }

        return null;
    }

    /// <summary>
    /// Computes the tile info of the ancestor of the given child tile info
    /// on the tile grid: the ancestor extent is the child extent grown to
    /// the ancestor's tile size. OSM rows grow southward, so the ancestor
    /// extends (scale - 1 - rowOffset) tile heights below the south edge of
    /// the child.
    /// </summary>
    internal static TileInfo GetAncestorTileInfo(TileInfo child, int ancestorZoom)
    {
        var shift = child.Index.Level - ancestorZoom;
        var scale = 1 << shift;
        var ancestorCol = Math.DivRem(child.Index.Col, scale, out var colOffset);
        var ancestorRow = Math.DivRem(child.Index.Row, scale, out var rowOffset);

        var width = child.Extent.Width * scale;
        var height = child.Extent.Height * scale;
        var minX = child.Extent.MinX - colOffset * child.Extent.Width;
        var minY = child.Extent.MinY - (scale - 1 - rowOffset) * child.Extent.Height;

        return new TileInfo
        {
            Extent = new Extent(minX, minY, minX + width, minY + height),
            Index = new TileIndex(ancestorCol, ancestorRow, ancestorZoom),
        };
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var tile in _referencedTiles)
        {
            tile.Release();
        }

        _referencedTiles.Clear();
        Sources = [];
    }
}
