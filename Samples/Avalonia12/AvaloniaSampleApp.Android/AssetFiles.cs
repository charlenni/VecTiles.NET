using System;
using System.IO;
using Android.Content;
using AvaloniaSampleApp.Views;

namespace AvaloniaSampleApp.Android;

/// <summary>
/// Copies the sample files from the APK assets ('Files/...') into the app's
/// private storage on first start and points MainView at that directory, so
/// the file:// based style and tile sources can load them.
/// </summary>
internal static class AssetFiles
{
    public static void CopyToStorageAndSetDataRoot(Context context)
    {
        var root = System.Environment.GetFolderPath(System.Environment.SpecialFolder.Personal);

        CopyDirectory(context, "Files", Path.Combine(root, "Files"));

        MainView.DataRoot = root;
    }

    private static void CopyDirectory(Context context, string assetPath, string targetPath)
    {
        Directory.CreateDirectory(targetPath);

        var entries = context.Assets?.List(assetPath);
        if (entries is null)
        {
            return;
        }

        foreach (var entry in entries)
        {
            var assetChild = $"{assetPath}/{entry}";
            var targetChild = Path.Combine(targetPath, entry);

            // An entry is a directory when listing it returns children; a
            // file has no children. Empty files would be copied as
            // directories, which does not occur in this sample.
            var children = context.Assets?.List(assetChild);

            if (children is { Length: > 0 })
            {
                CopyDirectory(context, assetChild, targetChild);
                continue;
            }

            using var stream = context.Assets!.Open(assetChild);

            // Skip files that already exist with the same size, otherwise
            // every start copies tens of megabytes.
            var existing = new FileInfo(targetChild);
            if (existing.Exists && existing.Length == stream.Length)
            {
                continue;
            }

            using var target = File.Create(targetChild);
            stream.CopyTo(target);
        }
    }
}
