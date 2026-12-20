using System;
using System.Threading;
using Avalonia;

namespace SampleApp.Desktop;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // Experiment for the cold-start zoom stall: Mapsui's RenderController
        // invalidate loop runs on the thread pool (Thread.Sleep + awaits with
        // ConfigureAwait(false)). While the cold-start tile work (decode,
        // rasterize, placement) saturates the pool, the loop's continuations
        // starve, paints stop, and the wall-clock zoom animation sleeps until
        // the next paint catches up with a jump. A higher minimum thread count
        // keeps the loop responsive while the pool is busy.
        //ThreadPool.SetMinThreads(workerThreads: 64, completionPortThreads: 16);

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .With(new SkiaOptions
            {
                MaxGpuResourceSizeBytes = 256 * 1024 * 1024, 
            })
            .UsePlatformDetect()
            .UseSkia()
            .LogToTrace()
            .WithInterFont();
}
