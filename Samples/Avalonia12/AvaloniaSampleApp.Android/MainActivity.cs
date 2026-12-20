using System;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Avalonia;
using Avalonia.Android;

namespace AvaloniaSampleApp.Android;

[Activity(
    Label = "AvaloniaSampleApp.Android",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Must happen before base.OnCreate, which creates the MainView that
        // resolves the sample files through MainView.DataRoot
        AssetFiles.CopyToStorageAndSetDataRoot(this);

        base.OnCreate(savedInstanceState);
    }
}
