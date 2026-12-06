using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ModTek.Common;
using ModTek.Common.Globals;
using ModTek.Common.Utils;

namespace ModTek.Injectors;

internal class InjectionCacheManifest
{
    private readonly AssemblyDirectoryLayout _directoryLayout;

    internal bool IsUpToDate { get; }

    internal InjectionCacheManifest(AssemblyDirectoryLayout directoryLayout)
    {
        _directoryLayout = directoryLayout ?? throw new ArgumentNullException(nameof(directoryLayout));
        var expected = GetExpectedManifestContent();
        var actual = GetActualManifestContent(_directoryLayout);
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
        var content = GetActualManifestContent(_directoryLayout);
        File.WriteAllText(Paths.InjectionCacheManifestFile, content);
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

    internal static string GetActualManifestContent(AssemblyDirectoryLayout directoryLayout)
    {
        if (directoryLayout == null)
        {
            throw new ArgumentNullException(nameof(directoryLayout));
        }

        var files = new List<string>();
        // input
        files.AddRange(Directory.GetFiles(Paths.ManagedDirectory));

        // preloader
        files.Add(Paths.PreloaderConfigFile);
        foreach (var libDir in directoryLayout.ModTekLibDirectories)
        {
            if (Directory.Exists(libDir))
            {
                files.AddRange(Directory.GetFiles(libDir, "*.dll"));
            }
        }
        files.AddRange(Directory.GetFiles(Paths.InjectorsDirectory));
        if (Directory.Exists(Paths.AssembliesOverrideDirectory))
        {
            files.AddRange(Directory.GetFiles(Paths.AssembliesOverrideDirectory, "*.dll"));
        }

        // output
        if (Directory.Exists(Paths.AssembliesInjectedDirectory))
        {
            files.AddRange(Directory.GetFiles(Paths.AssembliesInjectedDirectory, "*.dll"));
        }

        var content = files
            .Select(CacheEntry.FromFile)
            .OrderBy(x => x)
            .Aggregate("Generated:", (current, entry) => current + "\0" + entry);
        return content;
    }

    private class CacheEntry : IComparable<CacheEntry>, IEquatable<CacheEntry>
    {
        private readonly string Time;
        private readonly string Path;

        private CacheEntry(string time, string path)
        {
            Time = time;
            Path = path;
        }

        public int CompareTo(CacheEntry other)
        {
            return string.CompareOrdinal(Path, other.Path);
        }

        public bool Equals(CacheEntry other)
        {
            return other != null && CompareTo(other) == 0;
        }

        public override string ToString()
        {
            return $"{Time},{Path}";
        }

        public static CacheEntry FromFile(string absolutePath)
        {
            var time = File.GetLastWriteTimeUtc(absolutePath).ToString("o", CultureInfo.InvariantCulture);
            var path = FileUtils.GetRelativePath(absolutePath);
            return new CacheEntry(time, path);
        }
    }
}