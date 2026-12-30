using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ModTek.Common;
using ModTek.Common.AssemblyResolution;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using ModTek.Preloader.AssemblyResolution;
using Mono.Cecil;

namespace ModTek.Preloader.Harmony12X;

// Caches original-to-loadable assembly path decisions and writes Cecil-shimmed copies to AssembliesShimmed.
internal class ShimmedAssemblyCache
{
    internal static DefaultAssemblyResolver CreateReadOnlyResolver()
    {
        var resolver = new DefaultAssemblyResolver();
        foreach (var existing in resolver.GetSearchDirectories())
        {
            resolver.RemoveSearchDirectory(existing);
        }
        foreach (var directory in AssemblyFileSets.CecilSearchOrder)
        {
            resolver.AddSearchDirectory(directory);
        }
        return resolver;
    }

    private DefaultAssemblyResolver CreateResolver()
    {
        var resolver = CreateReadOnlyResolver();
        // writing can resolve a referenced type (an enum-typed parameter default, for one), and a mod may reference
        // another mod: fall back to the DLLs in the folders of the assemblies loaded so far (dependencies load first)
        resolver.ResolveFailure += (_, reference) =>
            _resolver.BasedirLookup.TryGetPath(reference.Name, out var location)
                ? AssemblyDefinition.ReadAssembly(location, new ReaderParameters { AssemblyResolver = resolver })
                : null;
        return resolver;
    }

    private readonly SortedDictionary<string, CacheEntry> data = new();
    private readonly ShimService _shimService;
    private readonly AssemblyResolver _resolver;
    private readonly string manifestHeader;

    internal ShimmedAssemblyCache(ShimService shimService, AssemblyResolver resolver)
    {
        _shimService = shimService;
        _resolver = resolver;
        // the version token invalidates caches written before the shim step added IgnoresAccessChecksTo, CoreCLR
        // metadata rewrites (AnyCPU retargeting / <Module>-nested types / DefineDynamicAssembly), and embedded shimmed-location attribute
        manifestHeader = "shim-v11 " + InjectionManifest.GetActualManifestContent();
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

    internal void InjectShimIfNecessary(ref byte[] rawAssembly)
    {
        // TODO implement caching if needed
        // probably a checksum -> (no shimming necessary || path to shimmed assembly)
        using var resolver = CreateResolver();
        using var stream = new MemoryStream(rawAssembly, false);
        using var definition = AssemblyDefinition.ReadAssembly(stream, new ReaderParameters { AssemblyResolver = resolver });
        var name = definition.Name.Name;
        if (name.StartsWith("DMDASM.") || name == "MonoMod.Utils.GetManagedSizeHelper")
        {
            return;
        }

        var begin = DateTime.Now;
        if (!_shimService.TryShimAssembly(definition, isModAssembly: true))
        {
            return;
        }

        using (var newStream = new MemoryStream(rawAssembly.Length * 2))
        {
            definition.Write(newStream);
            rawAssembly = newStream.ToArray();
        }

        var text = $"Loading shimmed assembly {name} from memory";
        text += $", shimming took {(DateTime.Now - begin).TotalSeconds:#0.000}s";
        text += ".";
        Logger.Main.Log(text);
    }

    internal string InjectShimIfNecessary(string originalAbsolutePath)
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
        var shimmedPath = ShimAndSave(originalAbsolutePath);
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

    private string ShimAndSave(string originalPath)
    {
        // Cecil needs the game references when it rewrites an assembly (for example an injected Assembly-CSharp)
        using var resolver = CreateResolver();
        using var assemblyDefinition = AssemblyDefinition.ReadAssembly(originalPath, new ReaderParameters { AssemblyResolver = resolver });
        // access grants go to mod assemblies only: never the game's own (Managed, AssembliesInjected) nor ModTek's,
        // which is built with IgnoresAccessChecksTo
        var patched = _shimService.TryShimAssembly(assemblyDefinition, IsModAssembly(originalPath));
        if (!patched)
        {
            return null;
        }

        var path = Path.Combine(Paths.AssembliesShimmedDirectory, $"{assemblyDefinition.Name.Name}.dll");
        EmbedLocationMetadata(assemblyDefinition, originalPath, path);
        Logger.Main.Log($"Saving shimmed assembly to `{FileUtils.GetRelativePath(path)}`.");
        assemblyDefinition.Write(path);
        return path;
    }

    private static void EmbedLocationMetadata(AssemblyDefinition assemblyDefinition, string originalAbsolutePath, string shimmedAbsolutePath)
    {
        var module = assemblyDefinition.MainModule;
        var originalRelative = FileUtils.GetRealRelativePath(originalAbsolutePath, Paths.BaseDirectory).Replace('\\', '/');
        var shimmedRelative = FileUtils.GetRealRelativePath(shimmedAbsolutePath, Paths.BaseDirectory).Replace('\\', '/');

        var attrTypeName = typeof(ModTekInternalShimmedLocationAttribute).FullName;
        for (var i = assemblyDefinition.CustomAttributes.Count - 1; i >= 0; i--)
        {
            if (assemblyDefinition.CustomAttributes[i].AttributeType.FullName == attrTypeName)
            {
                assemblyDefinition.CustomAttributes.RemoveAt(i);
            }
        }

        var ctor = module.ImportReference(
            typeof(ModTekInternalShimmedLocationAttribute).GetConstructor(new[] { typeof(string), typeof(string) })
        );
        var attribute = new CustomAttribute(ctor);
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, originalRelative));
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, shimmedRelative));
        assemblyDefinition.CustomAttributes.Add(attribute);
    }

    private static bool IsModAssembly(string absolutePath)
    {
        return IsUnder(absolutePath, Paths.ModsDirectory)
            && !IsUnder(absolutePath, Paths.ModTekDirectory)
            && !IsUnder(absolutePath, Paths.DotModTekDirectory);
    }

    private static bool IsUnder(string path, string directory)
    {
        return path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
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

        internal static string GetTimeFromFile(string file)
        {
            return File.GetLastWriteTimeUtc(file).ToString("o", CultureInfo.InvariantCulture);
        }
    }
}
