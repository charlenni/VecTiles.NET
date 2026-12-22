using BruTile;
using VecTiles.Renderers.Common.Interfaces;

namespace VecTiles.Controls.Mapsui;

/// <summary>
/// LRU cache for rendered tiles that releases the evicted tiles. A rendered
/// tile carries the native resources of its layer renderers (vertex buffers,
/// paints, shaders), which would otherwise pile up in the finalizer queue
/// when tiles leave the cache (e.g. while zooming in and out). BruTile's
/// <see cref="BruTile.Cache.MemoryCache{T}"/> offers no eviction hook, so the
/// eviction is implemented here: when more than <c>maxTiles</c> are held, the
/// least recently used tiles are removed down to <c>minTiles</c>.
///
/// The cache holds one reference per cached tile. An evicted tile is only
/// released, not disposed: the placement service of the map view still holds
/// its own references of the tiles it draws (see
/// <see cref="VecTiles.Renderers.Skia.PlacementService"/>), so a tile that is
/// still placed and drawn survives its eviction and is disposed when the
/// placement releases it.
/// </summary>
internal sealed class RenderedTileCache : IDisposable
{
    private readonly object _syncRoot = new();
    private readonly int _minTiles;
    private readonly int _maxTiles;
    private readonly Dictionary<TileIndex, LinkedListNode<(TileIndex Index, IRenderedTile Tile)>> _tiles = new();
    private readonly LinkedList<(TileIndex Index, IRenderedTile Tile)> _lru = new();   // most recent first

    /// <summary>
    /// Create a cache that holds between <paramref name="minTiles" /> and
    /// <paramref name="maxTiles" /> rendered tiles.
    /// </summary>
    public RenderedTileCache(int minTiles, int maxTiles)
    {
        if (maxTiles < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxTiles));
        }

        if (minTiles < 0 || minTiles > maxTiles)
        {
            throw new ArgumentOutOfRangeException(nameof(minTiles));
        }

        _minTiles = minTiles;
        _maxTiles = maxTiles;
    }

    /// <summary>
    /// Gets the tile for the index without touching its recency, or null.
    /// The caller owns the returned reference and must hold or release it.
    /// </summary>
    public IRenderedTile? Find(TileIndex index)
    {
        lock (_syncRoot)
        {
            if (_tiles.TryGetValue(index, out var node))
            {
                node.Value.Tile.AddRef();
                return node.Value.Tile;
            }

            return null;
        }
    }

    /// <summary>
    /// Moves the tile for the index to the most recent position, so it is
    /// evicted last. Without a touch the recency would only change on Add
    /// and tiles that are drawn continuously (e.g. the rendered ancestor of
    /// visible overzoom children) would still be the first evicted. No-op
    /// when the index is not cached.
    /// </summary>
    public void Touch(TileIndex index)
    {
        lock (_syncRoot)
        {
            if (_tiles.TryGetValue(index, out var node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
            }
        }
    }

    /// <summary>
    /// Adds (or replaces) the tile for the index and evicts the least
    /// recently used tiles down to the minimum count.
    /// </summary>
    public void Add(TileIndex index, IRenderedTile tile)
    {
        IRenderedTile? replaced = null;
        List<IRenderedTile>? evicted = null;

        lock (_syncRoot)
        {
            if (_tiles.TryGetValue(index, out var existing))
            {
                replaced = existing.Value.Tile;
                _lru.Remove(existing);
                _tiles.Remove(index);
            }

            tile.AddRef();
            _tiles[index] = _lru.AddFirst((index, tile));

            while (_tiles.Count > _maxTiles)
            {
                var oldest = _lru.Last!;
                _lru.RemoveLast();
                _tiles.Remove(oldest.Value.Index);
                (evicted ??= []).Add(oldest.Value.Tile);

                if (_tiles.Count <= _minTiles)
                {
                    break;
                }
            }
        }

        replaced?.Release();
        evicted?.ForEach(t => t.Release());
    }

    /// <summary>
    /// Removes all tiles of the cache, releasing their references. Called
    /// when the source is reset (e.g. on a style change); tiles still held by
    /// the placement stay alive until the placement releases them.
    /// </summary>
    public void Clear()
    {
        IRenderedTile[] all;

        lock (_syncRoot)
        {
            all = [.. _lru.Select(node => node.Tile)];
            _tiles.Clear();
            _lru.Clear();
        }

        foreach (var releasedTile in all)
        {
            releasedTile.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Clear();
    }
}
