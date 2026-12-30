using System;
using System.IO;
using ModTek.Common;
using ModTek.Common.Globals;
using ModTek.Common.Utils;

namespace ModTek.Injectors;

internal class InjectionCacheManifest
{
    internal bool IsUpToDate { get; }

    internal InjectionCacheManifest()
    {
        var expected = GetExpectedManifestContent();
        var actual = GetActualManifestContent();
        // File.WriteAllText("Mods/.modtek/cache_a.csv", actual);
        // File.WriteAllText("Mods/.modtek/cache_e.csv", expected);
        IsUpToDate = string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
        if (IsUpToDate)
        {
            Logger.Main.Log($"Injection cache manifest at `{FileUtils.GetRelativePath(Paths.InjectionCacheManifestFile)}` is up to date.");
        }
        else
        {
            Logger.Main.Log($"Injection cache manifest at `{FileUtils.GetRelativePath(Paths.InjectionCacheManifestFile)}` is outdated.");
        }
    }

    internal void RefreshAndSave()
    {
        var content = GetActualManifestContent();
        File.WriteAllText(Paths.InjectionCacheManifestFile, content);
    }

    private string GetActualManifestContent()
    {
        return CacheManifest.GetActualManifestContent(Paths.InjectorsDirectory, "Injector.dll");
    }

    private static string GetExpectedManifestContent()
    {
        try
        {
            if (File.Exists(Paths.InjectionCacheManifestFile))
            {
                return File.ReadAllText(Paths.InjectionCacheManifestFile);
            }
        }
        catch (Exception e)
        {
            Logger.Main.Log($"Error reading cache {Paths.InjectionCacheManifestFile}: {e}");
            File.Delete(Paths.InjectionCacheManifestFile);
        }
        return null;
    }
}
