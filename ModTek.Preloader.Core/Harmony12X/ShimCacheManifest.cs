using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using ModTek.Injectors;
using Mono.Cecil;

namespace ModTek.Preloader.Harmony12X;

internal class ShimCacheManifest
{
    private readonly SortedDictionary<string, CacheEntry> data = new();
    private readonly IPreloaderPlatform _platform;
    private readonly DynamicShimInjector _injector;
    private readonly string manifestHeader;

    internal ShimCacheManifest(IPreloaderPlatform platform, DynamicShimInjector injector)
    {
        _platform = platform;
        _injector = injector;
        manifestHeader = InjectionCacheManifest.GetActualManifestContent();
        Load();
    }

    private void Load()
    {
        try
        {
            if (File.Exists(Paths.ShimmedCacheManifestFile))
            {
                var headerProcessed = false;
                foreach (var line in File.ReadAllLines(Paths.ShimmedCacheManifestFile))
                {
                    if (!headerProcessed)
                    {
                        if (manifestHeader != line)
                        {
                            throw new CacheInvalidatedException();
                        }

                        headerProcessed = true;
                        continue;
                    }

                    var entry = new CacheEntry(line);
                    data[entry.OriginalPath] = entry;
                }

                Logger.Main.Log("Shimmed cache manifest is up to date.");
                return;
            }
        }
        catch (CacheInvalidatedException)
        {
            Logger.Main.Log("Shimmed cache manifest is outdated.");
        }
        catch (Exception e)
        {
            Logger.Main.Log($"Shimmed cache manifest could not be loaded {Paths.ShimmedCacheManifestFile}: {e}");
            File.Delete(Paths.ShimmedCacheManifestFile);
        }
        FileUtils.SetupCleanDirectory(Paths.AssembliesShimmedDirectory);
    }

    private class CacheInvalidatedException : Exception
    {
    }

    private void Save()
    {
        File.WriteAllLines(Paths.ShimmedCacheManifestFile, data.Values.Select(x => x.ToString()).Prepend(manifestHeader));
    }

    internal string GetPathToShimmedAssembly(string originalAbsolutePath)
    {
        var time = CacheEntry.GetTimeFromFile(originalAbsolutePath);
        var originalPath = FileUtils.GetRelativePath(originalAbsolutePath);

        if (data.TryGetValue(originalPath, out var entry))
        {
            if (time.Equals(entry.Time) && File.Exists(entry.AbsolutePath))
            {
                LogLoading(originalAbsolutePath, entry.AbsolutePath);
                return entry.AbsolutePath;
            }
        }

        var begin = DateTime.Now;
        var shimmedPath = DetectAndPatchHarmony(originalAbsolutePath);
        var absolutePath = shimmedPath ?? originalAbsolutePath;
        data[originalPath] = new CacheEntry(time, originalPath, absolutePath);
        Save();
        LogLoading(originalAbsolutePath, absolutePath, begin);
        return absolutePath;
    }

    private static void LogLoading(string originalAbsolutePath, string absolutePath, DateTime? begin = null)
    {
        if (originalAbsolutePath == absolutePath)
        {
            return;
        }

        var text = $"Loading shimmed assembly from `{FileUtils.GetRelativePath(absolutePath)}` instead of `{FileUtils.GetRelativePath(originalAbsolutePath)}`";
        if (begin != null)
        {
            text += $", shimming took {(DateTime.Now - begin.Value).TotalSeconds:#0.000}s";
        }
        text += ".";
        Logger.Main.Log(text);
    }

    private string DetectAndPatchHarmony(string originalPath)
    {
        // Cecil needs the game references when it rewrites an assembly (for example an injected Assembly-CSharp)
        using var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Paths.ManagedDirectory);
        resolver.AddSearchDirectory(Paths.ModTekLibDirectory);
        foreach (var directory in _platform.GetAdditionalCecilSearchDirectories())
        {
            resolver.AddSearchDirectory(directory);
        }
        using var assemblyDefinition = AssemblyDefinition.ReadAssembly(originalPath, new ReaderParameters { AssemblyResolver = resolver });
        if (!_injector.DetectAndPatchHarmony(assemblyDefinition))
        {
            return null;
        }

        var path = Path.Combine(Paths.AssembliesShimmedDirectory, $"{assemblyDefinition.Name.Name}.dll");
        Logger.Main.Log($"Saving shimmed assembly to `{FileUtils.GetRelativePath(path)}`.");
        assemblyDefinition.Write(path);
        return path;
    }

    private class CacheEntry : IComparable<CacheEntry>, IEquatable<CacheEntry>
    {
        internal readonly string Time;
        internal readonly string OriginalPath;
        internal readonly string AbsolutePath;

        internal CacheEntry(string time, string originalPath, string absolutePath)
        {
            Time = time;
            OriginalPath = originalPath;
            AbsolutePath = absolutePath;
        }

        internal CacheEntry(string line)
        {
            var cols = line.Split('\0');
            Time = cols[0];
            OriginalPath = cols[1];
            AbsolutePath = cols[2];
        }

        public int CompareTo(CacheEntry other)
        {
            return string.CompareOrdinal(OriginalPath, other.OriginalPath);
        }

        public bool Equals(CacheEntry other)
        {
            return other != null && CompareTo(other) == 0;
        }

        public override string ToString()
        {
            return $"{Time}\0{OriginalPath}\0{AbsolutePath}";
        }

        public static string GetTimeFromFile(string file)
        {
            return File.GetLastWriteTimeUtc(file).ToString("o", CultureInfo.InvariantCulture);
        }
    }
}