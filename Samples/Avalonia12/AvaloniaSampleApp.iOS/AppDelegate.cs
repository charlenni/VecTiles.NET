using Foundation;
using UIKit;
using Avalonia;
using Avalonia.Controls;
using Avalonia.iOS;
using Avalonia.Media;
using AvaloniaSampleApp.Views;

namespace AvaloniaSampleApp.iOS;

// The UIApplicationDelegate for the application. This class is responsible for launching the 
// User Interface of the application, as well as listening (and optionally responding) to 
// application events from iOS.
[Register("AppDelegate")]
#pragma warning disable CA1711 // Identifiers should not have incorrect suffix
public partial class AppDelegate : AvaloniaAppDelegate<App>
#pragma warning restore CA1711 // Identifiers should not have incorrect suffix
{
    public AppDelegate()
    {
        // The sample files are embedded in the app bundle (BundleResource in
        // the csproj); point MainView at the bundle directory so the file://
        // style and tile sources resolve them. Must happen before the first
        // MainView is created (like AssetFiles on Android)
        MainView.DataRoot = NSBundle.MainBundle.BundlePath;
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        return base.CustomizeAppBuilder(builder)
            .WithInterFont();
    }
}
