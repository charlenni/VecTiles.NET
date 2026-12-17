using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Mapsui.Utilities;
using VecTiles.Common.Primitives;
using VecTiles.Controls.Mapsui;

namespace AvaloniaSampleApp.Widgets;

/// <summary>
/// Records the drawing time of every rendered frame together with the zoom
/// level of the viewport. Mapsui measures the drawing time of a frame after
/// the frame has been rendered, so at redraw time the last recorded time
/// belongs to the previous frame: its zoom level was remembered on the
/// previous redraw and is now paired with that time (<see cref="Record"/>).
/// The frame component times (update / plan / underlay / geometry / symbols)
/// and the draw path are taken from the frame timing probe, also one frame
/// behind (they accumulate while the frame is rendered). A tap on the
/// performance widget writes the recorded frames to the console and resets
/// the recording (<see cref="DumpAndClear"/>).
/// </summary>
public static class FramePerformanceRecorder
{
    private sealed record Frame(double LastMs, double ZoomLevel, string Path,
        double UpdateMs, double PlanMs, double UnderlayMs, double GeometryMs, double SymbolsMs,
        long SymbolEntries, long TimestampMs, double GcPauseMs, int Gen0, int Gen1, int Gen2,
        double AllocMb, double DrawAllocMb, double FetchDecodeMb, double FetchDeriveMb,
        double FetchExtractMb, double FetchLayerMb, double FetchSymbolsMb);

    private static readonly List<Frame> Frames = new();
    private static Performance? _performance;
    private static int _lastCount;
    private static double _pendingZoomLevel = double.NaN;
    private static (long Update, long Plan, long Underlay, long Geometry, long Symbols, long SymbolEntries,
        long UpdateAlloc, long PlanAlloc, long UnderlayAlloc, long GeometryAlloc, long SymbolsAlloc,
        long FetchDecodeAlloc, long FetchDeriveAlloc, long FetchExtractAlloc, long FetchLayerAlloc,
        long FetchSymbolsAlloc) _lastProbe;
    private static long _startTick;
    private static double _lastGcPauseMs;
    private static long _lastAllocBytes;
    private static readonly int[] LastGcCounts = new int[3];
    private static readonly List<long> Heartbeats = new();

    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    /// <summary>
    /// Called periodically from a UI-thread timer (see MainView): a missing
    /// heartbeat inside a frame gap proves that the UI thread was blocked,
    /// while a regular heartbeat proves that it was only idle (nothing to
    /// redraw).
    /// </summary>
    public static void Beat()
    {
        lock (Heartbeats)
        {
            Heartbeats.Add(Environment.TickCount64);
        }
    }

    /// <summary>
    /// Connects the recorder to the performance object of the map and
    /// thereby enables the recording.
    /// </summary>
    public static void SetPerformance(Performance performance)
    {
        _performance = performance;
        _startTick = Environment.TickCount64;
        _lastGcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds;
        _lastAllocBytes = GC.GetTotalAllocatedBytes(precise: false);
        LastGcCounts[0] = GC.CollectionCount(0);
        LastGcCounts[1] = GC.CollectionCount(1);
        LastGcCounts[2] = GC.CollectionCount(2);
        _lastCount = performance.Count;
        _pendingZoomLevel = double.NaN;
        _lastProbe = default;
    }

    /// <summary>
    /// Called on every redraw with the zoom level of the viewport: pairs the
    /// drawing time of the frame Mapsui has just finished with the zoom level
    /// remembered on the previous redraw, then remembers the current zoom
    /// level for the next redraw.
    /// </summary>
    public static void Record(double zoomLevel)
    {
        if (_performance == null)
        {
            return;
        }

        var count = _performance.Count;
        if (count != _lastCount && !double.IsNaN(_pendingZoomLevel))
        {
            var probe = (FrameTimingProbe.Update, FrameTimingProbe.Plan,
                FrameTimingProbe.Underlay, FrameTimingProbe.Geometry, FrameTimingProbe.Symbols,
                FrameTimingProbe.SymbolEntries,
                FrameTimingProbe.UpdateAlloc, FrameTimingProbe.PlanAlloc, FrameTimingProbe.UnderlayAlloc,
                FrameTimingProbe.GeometryAlloc, FrameTimingProbe.SymbolsAlloc,
                FetchDecodeAlloc: FetchAllocProbe.Decode,
                FetchDeriveAlloc: FetchAllocProbe.DeriveChild,
                FetchExtractAlloc: FetchAllocProbe.Extract,
                FetchLayerAlloc: FetchAllocProbe.CreateLayer,
                FetchSymbolsAlloc: FetchAllocProbe.Symbols);
            var gcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds;
            var gc0 = GC.CollectionCount(0);
            var gc1 = GC.CollectionCount(1);
            var gc2 = GC.CollectionCount(2);
            var allocBytes = GC.GetTotalAllocatedBytes(precise: false);
            var drawAlloc = (probe.UpdateAlloc - _lastProbe.UpdateAlloc) +
                (probe.PlanAlloc - _lastProbe.PlanAlloc) +
                (probe.UnderlayAlloc - _lastProbe.UnderlayAlloc) +
                (probe.GeometryAlloc - _lastProbe.GeometryAlloc) +
                (probe.SymbolsAlloc - _lastProbe.SymbolsAlloc);
            Frames.Add(new Frame(_performance.LastDrawingTime, _pendingZoomLevel, FrameTimingProbe.Path,
                Ms(probe.Update - _lastProbe.Update),
                Ms(probe.Plan - _lastProbe.Plan),
                Ms(probe.Underlay - _lastProbe.Underlay),
                Ms(probe.Geometry - _lastProbe.Geometry),
                Ms(probe.Symbols - _lastProbe.Symbols),
                probe.SymbolEntries - _lastProbe.SymbolEntries,
                Environment.TickCount64,
                gcPauseMs - _lastGcPauseMs,
                gc0 - LastGcCounts[0], gc1 - LastGcCounts[1], gc2 - LastGcCounts[2],
                (allocBytes - _lastAllocBytes) / 1048576.0,
                drawAlloc / 1048576.0,
                (probe.FetchDecodeAlloc - _lastProbe.FetchDecodeAlloc) / 1048576.0,
                (probe.FetchDeriveAlloc - _lastProbe.FetchDeriveAlloc) / 1048576.0,
                (probe.FetchExtractAlloc - _lastProbe.FetchExtractAlloc) / 1048576.0,
                (probe.FetchLayerAlloc - _lastProbe.FetchLayerAlloc) / 1048576.0,
                (probe.FetchSymbolsAlloc - _lastProbe.FetchSymbolsAlloc) / 1048576.0));
            _lastGcPauseMs = gcPauseMs;
            _lastAllocBytes = allocBytes;
            LastGcCounts[0] = gc0;
            LastGcCounts[1] = gc1;
            LastGcCounts[2] = gc2;
            _lastProbe = probe;
        }

        _lastCount = count;
        _pendingZoomLevel = zoomLevel;
    }

    /// <summary>
    /// Writes the recorded frames to the console, then clears the list and
    /// resets the performance values of the map.
    /// </summary>
    public static void DumpAndClear(TextWriter writer)
    {
        foreach (var frame in Frames)
        {
            writer.WriteLine(
                $"zoom {frame.ZoomLevel:F2}: {frame.LastMs,7:F2} ms | {frame.Path,-7} | " +
                $"update {frame.UpdateMs,6:F2} plan {frame.PlanMs,5:F2} " +
                $"underlay {frame.UnderlayMs,6:F2} geometry {frame.GeometryMs,7:F2} symbols {frame.SymbolsMs,5:F2} " +
                $"entries {frame.SymbolEntries,5} t+{(frame.TimestampMs - _startTick) / 1000.0,7:F3} s " +
                $"gc {frame.GcPauseMs,6:F1} ms {frame.Gen0}/{frame.Gen1}/{frame.Gen2} " +
                $"alloc {frame.AllocMb,6:F1} MB draw {frame.DrawAllocMb,6:F1} MB " +
                $"fetch {frame.FetchDecodeMb + frame.FetchDeriveMb + frame.FetchExtractMb + frame.FetchLayerMb + frame.FetchSymbolsMb,6:F1} MB " +
                $"(dec {frame.FetchDecodeMb,6:F1} der {frame.FetchDeriveMb,6:F1} " +
                $"ext {frame.FetchExtractMb,6:F1} tess {frame.FetchLayerMb,6:F1} sym {frame.FetchSymbolsMb,6:F1})");
        }

        writer.WriteLine($"{Frames.Count} frames");

        lock (Heartbeats)
        {
            // Gaps of the UI-thread heartbeat: a gap clearly above the timer
            // interval means the UI thread did not run during that time
            const long gapMs = 250;
            for (var i = 1; i < Heartbeats.Count; i++)
            {
                if (Heartbeats[i] - Heartbeats[i - 1] > gapMs)
                {
                    writer.WriteLine($"UI thread blocked {(Heartbeats[i] - Heartbeats[i - 1]) / 1000.0:F3} s " +
                                     $"at t+{(Heartbeats[i - 1] - _startTick) / 1000.0:F3} s");
                }
            }

            Heartbeats.Clear();
        }

        Frames.Clear();
        _pendingZoomLevel = double.NaN;
        _lastProbe = default;

        if (_performance == null)
        {
            return;
        }

        _lastCount = _performance.Count;
        _performance.Clear();
        _lastCount = 0;
    }
}
