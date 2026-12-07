using System.Threading;

namespace VecTiles.Common.Primitives;

/// <summary>
/// Debug facility for the allocation attribution of the fetch pipeline: accumulates
/// the bytes allocated inside the three heavy synchronous stages of rendering a
/// fetched tile — decoding the tile data (see the Decode methods of the tile
/// parsers), deriving an overzoom child (see <see cref="VectorTileOverzoom.DeriveChild"/>)
/// and the per-style stages of the style rendering (feature extraction, rendered
/// layer creation, symbol creation). The counters are cumulative and updated with <see cref="Interlocked"/> from the
/// fetch threads; a UI-side recorder diffs them per frame.
/// A caller wraps a synchronous stage with a thread-local allocation delta
/// (<c>GC.GetAllocatedBytesForCurrentThread()</c> before and after) and reports it
/// via <see cref="Add"/>: thread-local allocation counters are only meaningful
/// within a synchronous span, they break across await boundaries.
/// </summary>
public static class FetchAllocProbe
{
    /// <summary>Bytes allocated while decoding tile data (both parsers).</summary>
    public static long Decode;

    /// <summary>Bytes allocated while deriving an overzoom child tile.</summary>
    public static long DeriveChild;

    /// <summary>Bytes allocated while extracting the features of a style layer (filter evaluation).</summary>
    public static long Extract;

    /// <summary>Bytes allocated while building a rendered layer of a style (tessellation in the render factory).</summary>
    public static long CreateLayer;

    /// <summary>Bytes allocated while creating the symbols of a style layer.</summary>
    public static long Symbols;

    /// <summary>
    /// Adds the bytes allocated in a measured stage span to the given counter.
    /// </summary>
    public static void Add(ref long counter, long bytes) => Interlocked.Add(ref counter, bytes);
}
