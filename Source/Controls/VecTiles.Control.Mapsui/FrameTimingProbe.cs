using System.Diagnostics;

namespace VecTiles.Controls.Mapsui;

/// <summary>
/// Debug facility: accumulates the wall time of the frame components of the
/// rendered tile layer draw (stopwatch ticks) and the draw path plus the
/// number of drawn placement entries of the last frame. Meant to be read by
/// a UI-side recorder (see the FramePerformanceRecorder of the sample app);
/// not used by the drawing itself. The per-frame overhead is a few stopwatch
/// starts and field additions.
/// </summary>
public static class FrameTimingProbe
{
    public static long Update;
    public static long Plan;
    public static long Underlay;
    public static long Geometry;
    public static long Symbols;
    public static long Total;

    /// <summary>
    /// Bytes allocated on the render thread inside each frame component
    /// (thread allocation counter deltas, accumulated like the times). The
    /// fetch threads allocate outside of these counters: a process-wide
    /// allocation delta far above the sum of the components means the fetch
    /// pipeline dominates the allocation.
    /// </summary>
    public static long UpdateAlloc;
    public static long PlanAlloc;
    public static long UnderlayAlloc;
    public static long GeometryAlloc;
    public static long SymbolsAlloc;

    /// <summary>The draw path of the last frame (reused / notiles / stable / live).</summary>
    public static string Path = "";

    /// <summary>Number of placement entries drawn (accumulated).</summary>
    public static long SymbolEntries;

    public static void Reset()
    {
        Update = Plan = Underlay = Geometry = Symbols = Total = 0;
        UpdateAlloc = PlanAlloc = UnderlayAlloc = GeometryAlloc = SymbolsAlloc = 0;
        SymbolEntries = 0;
    }

    /// <summary>Thread-allocated bytes at the call, for the alloc deltas.</summary>
    public static long ThreadAllocatedBytes() => GC.GetAllocatedBytesForCurrentThread();

    public static string Report()
    {
        double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
        string Mb(long bytes) => $"{bytes / 1024.0 / 1024.0:F1} MB";
        return $"total {Ms(Total):F1} | update {Ms(Update):F1} | plan {Ms(Plan):F1} | underlay {Ms(Underlay):F1} | geometry {Ms(Geometry):F1} | symbols {Ms(Symbols):F1} | " +
               $"update {Mb(UpdateAlloc)} | plan {Mb(PlanAlloc)} | underlay {Mb(UnderlayAlloc)} | geometry {Mb(GeometryAlloc)} | symbols {Mb(SymbolsAlloc)}";
    }
}
