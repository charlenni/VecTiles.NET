using System;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using AvaloniaSampleApp;
using AvaloniaSampleApp.Views;

internal sealed partial class Program
{
    private const string OriginModule = "data:text/javascript,export function getOrigin() { return window.location.origin; }";

    [JSImport("getOrigin", "app-utils")]
    private static partial string GetOrigin();

    private static async Task Main(string[] args)
    {
        try
        {
            // Import a JS module that exposes window.location.origin
            await JSHost.ImportAsync("app-utils", OriginModule);

            // Get the origin of the running app (e.g. "http://localhost:5235")
            // so that sample files can be loaded via absolute HTTP URLs.
            // file:// and relative HttpClient URIs are not supported in WASM.
            var origin = GetOrigin();
            Console.WriteLine($"JS Interop: origin = '{origin}'");
            if (!string.IsNullOrEmpty(origin))
                MainView.BaseUrl = origin;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"JS Interop failed: {ex.Message}");
            // Fallback to a hardcoded URL for local development
            MainView.BaseUrl = "http://localhost:5235";
            Console.WriteLine($"Fallback BaseUrl = '{MainView.BaseUrl}'");
        }

        await BuildAvaloniaApp()
            .WithInterFont()
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}
