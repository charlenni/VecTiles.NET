using BruTile;
using VecTiles.Renderers.Common.Interfaces;

namespace VecTiles.Renderers.Common;

/// <summary>
/// Result of a fetch pass: the rendered tiles that could be fetched and a
/// flag telling whether at least one tile of the request is missing.
/// </summary>
/// <param name="Tiles">The fetched rendered tiles.</param>
/// <param name="Incomplete">True when at least one tile could not be fetched.</param>
/// <param name="MissingTiles">
/// The tile infos of the request that could not be fetched (null when every
/// tile arrived). Lets the caller distinguish which tiles are missing, e.g.
/// tile sources that do not cover the padded tile ring of a viewport: a
/// missing tile outside the screen must not keep the placement from being
/// published.
/// </param>
public sealed record TileFetchResult(IReadOnlyList<IRenderedTile>? Tiles, bool Incomplete,
    IReadOnlyList<TileInfo>? MissingTiles = null);

/// <summary>
/// Fetches the rendered tiles needed by the placement pass. The tiles are
/// fetched in parallel with a bounded degree of concurrency, the tiles
/// nearest to the center of the viewport first, so the center of the map
/// gets its symbols before the edges. The scheduler does not retry failed
/// fetches: the retry policy (no new attempt per frame, cooldown after an
/// incomplete pass) is handled by the <see cref="PlacementService"/>.
/// </summary>
public sealed class TileFetchScheduler
{
    private readonly IRenderedTileSource _tileSource;

    private readonly int _maxConcurrentFetches;

    /// <summary>
    /// Initializes a new instance of the <see cref="TileFetchScheduler"/> class.
    /// </summary>
    /// <param name="tileSource">The rendered tile source to fetch from.</param>
    /// <param name="maxConcurrentFetches">The maximum number of tiles fetched in parallel.</param>
    public TileFetchScheduler(IRenderedTileSource tileSource, int maxConcurrentFetches = 4)
    {
        _tileSource = tileSource;
        _maxConcurrentFetches = maxConcurrentFetches;
    }

    /// <summary>
    /// Fetches all given tiles. Tiles that cannot be fetched are skipped and
    /// reported via <see cref="TileFetchResult.Incomplete"/>; a single
    /// missing or failing tile does not fail the pass over all the other
    /// tiles. Cancellation stops the fetches that are still queued (waiting
    /// for a slot); a fetch that has started always runs to completion —
    /// the tile is rendered into the cache of the source and stays useful
    /// for the following views, so cancelling it would throw the work away.
    /// </summary>
    /// <param name="tileInfos">The tiles to fetch.</param>
    /// <param name="centerWorld">
    /// The center of the viewport in world coordinates; tiles are ordered by
    /// their distance to this point. Null keeps the order of the input.
    /// </param>
    /// <param name="token">Cancels the remaining fetches.</param>
    /// <param name="onTileFetched">
    /// Called for every successfully fetched tile immediately (from the
    /// fetch task), so the caller can already use the tile while the rest
    /// of the pass is still running.
    /// </param>
    /// <returns>The fetched tiles.</returns>
    public async Task<TileFetchResult> FetchAsync(IReadOnlyList<TileInfo> tileInfos,
        (double X, double Y)? centerWorld = null, CancellationToken token = default,
        Action<TileInfo, IRenderedTile>? onTileFetched = null)
    {
        var ordered = OrderByPriority(tileInfos, centerWorld);

        using var semaphore = new SemaphoreSlim(_maxConcurrentFetches);

        var fetched = await Task.WhenAll(ordered.Select(async tileInfo =>
        {
            await semaphore.WaitAsync(token).ConfigureAwait(false);
            try
            {
                // No cancellation check here on purpose: from the moment the
                // slot is acquired the fetch counts as started and runs to
                // completion (see the doc comment above).

                var tile = await _tileSource.GetTileAsync(tileInfo).ConfigureAwait(false);

                if (tile is null)
                {
                    return (tileInfo, (IRenderedTile?)null);
                }

                onTileFetched?.Invoke(tileInfo, tile);
                return (tileInfo, (IRenderedTile?)tile);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // A tile that fails to load stays missing in the placement;
                // it must not fail the pass over all the other tiles
                return (tileInfo, (IRenderedTile?)null);
            }
            finally
            {
                semaphore.Release();
            }
        })).ConfigureAwait(false);

        var tiles = fetched.Where(f => f.Item2 is not null).Select(f => f.Item2!).ToList();
        var missing = fetched.Where(f => f.Item2 is null).Select(f => f.Item1).ToList();

        return new TileFetchResult(tiles, tiles.Count < tileInfos.Count, missing);
    }

    private static IEnumerable<TileInfo> OrderByPriority(IReadOnlyList<TileInfo> tileInfos, (double X, double Y)? centerWorld)
    {
        if (centerWorld is null || tileInfos.Count < 2)
        {
            return tileInfos;
        }

        return tileInfos
            .OrderBy(tileInfo => SquaredDistance(tileInfo.Extent.CenterX, tileInfo.Extent.CenterY,
                centerWorld.Value.X, centerWorld.Value.Y));
    }

    private static double SquaredDistance(double x1, double y1, double x2, double y2)
    {
        var dx = x1 - x2;
        var dy = y1 - y2;
        return dx * dx + dy * dy;
    }
}
