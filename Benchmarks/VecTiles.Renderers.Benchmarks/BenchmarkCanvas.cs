using SkiaSharp;

namespace VecTiles.Renderers.Benchmarks;

/// <summary>
/// Draw target of one benchmark invocation: a CPU bitmap canvas, or - when a
/// headless GPU context is given - a GPU surface of its GRContext. The GPU
/// surface renders into a frame buffer object, so the pixels stay on the GPU;
/// <see cref="Finish"/> submits the pending GPU work so the measured time
/// includes the real rasterization.
/// </summary>
internal sealed class BenchmarkCanvas : IDisposable
{
    private readonly SKBitmap? _bitmap;
    private readonly SKSurface? _surface;
    private readonly HeadlessGpuContext? _gpu;

    public SKCanvas Canvas { get; }

    private BenchmarkCanvas(SKCanvas canvas, SKBitmap? bitmap, SKSurface? surface, HeadlessGpuContext? gpu)
    {
        Canvas = canvas;
        _bitmap = bitmap;
        _surface = surface;
        _gpu = gpu;
    }

    /// <summary>
    /// Creates the draw target for one invocation: a fresh CPU bitmap canvas,
    /// or - when <paramref name="gpu"/> is given - a fresh GPU surface.
    /// </summary>
    public static BenchmarkCanvas Create(HeadlessGpuContext? gpu, int width, int height)
    {
        if (gpu != null)
        {
            var surface = gpu.CreateSurface(width, height);
            return new BenchmarkCanvas(surface.Canvas, null, surface, gpu);
        }

        var bitmap = new SKBitmap(width, height);
        return new BenchmarkCanvas(new SKCanvas(bitmap), bitmap, null, null);
    }

    /// <summary>Submits the pending GPU work (no-op on the CPU canvas).</summary>
    public void Finish()
    {
        _gpu?.Flush();
    }

    public void Dispose()
    {
        if (_surface != null)
        {
            // The canvas belongs to the surface and is disposed with it
            _surface.Dispose();
            // Release the EGL context from this thread so another benchmark
            // thread can make it current (a context is current on one thread
            // at a time, and BenchmarkDotNet may use different threads)
            _gpu?.ReleaseCurrent();
        }
        else
        {
            Canvas.Dispose();
            _bitmap?.Dispose();
        }
    }
}
