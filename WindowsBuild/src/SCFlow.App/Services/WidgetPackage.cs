using System.IO;
using Microsoft.Win32;
using Windows.Management.Deployment;

namespace SCFlow.App.Services;

public static class WidgetPackage
{
    private const string Name = "SCFlow.Widgets", Publisher = "CN=SCFlow";
    private static string Folder => Path.Combine(AppContext.BaseDirectory, "Widgets");

    public static bool DeveloperMode
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock");
            return key?.GetValue("AllowDevelopmentWithoutDevLicense") is int v && v != 0;
        }
    }

    public static bool IsAdded() => new PackageManager().FindPackagesForUser("", Name, Publisher).Any();

    public static async Task AddAsync()
    {
        string manifest = Path.Combine(Folder, "AppxManifest.xml");
        if (!File.Exists(manifest)) throw new FileNotFoundException($"The widget files are missing from {Folder}. Run Build-Windows.bat again.");
        var manager = new PackageManager();
        foreach (var old in manager.FindPackagesForUser("", Name, Publisher).ToList())
            if (!SameFolder(old)) Check(await manager.RemovePackageAsync(old.Id.FullName));
        Check(await manager.RegisterPackageAsync(new Uri(manifest), null,
            DeploymentOptions.DevelopmentMode | DeploymentOptions.ForceApplicationShutdown));
    }

    public static async Task RemoveAsync()
    {
        var manager = new PackageManager();
        foreach (var p in manager.FindPackagesForUser("", Name, Publisher).ToList())
            Check(await manager.RemovePackageAsync(p.Id.FullName));
    }

    private static bool SameFolder(Windows.ApplicationModel.Package p)
    {
        try { return string.Equals(Path.GetFullPath(p.InstalledPath).TrimEnd('\\'), Path.GetFullPath(Folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static void Check(DeploymentResult result)
    {
        if (result.ExtendedErrorCode is { } ex) throw new InvalidOperationException($"Windows refused the widgets: {(result.ErrorText is { Length: > 0 } t ? t : ex.Message)}", ex);
    }
}
