using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ModTek.Common;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using Mono.Cecil;

namespace ModTek.Injectors;

class AssemblyCache : IAssemblyResolver
{
    private static readonly string NormalizedModTekLibDirectory = NormalizeDirectory(Paths.ModTekLibDirectory);
    private static readonly string NormalizedManagedDirectory = NormalizeDirectory(Paths.ManagedDirectory);
    private static readonly string NormalizedCoreClrRuntimeDirectory = ResolveCoreClrRuntimeDirectory();
    private readonly Dictionary<string, AssemblyBag> _assemblies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AssemblyCandidate> _assemblyCandidates;

    internal AssemblyCache(IReadOnlyCollection<string> alreadyLoadedAssemblies)
    {
        _assemblyCandidates = GatherAssemblyCandidates(alreadyLoadedAssemblies);
    }

    public AssemblyDefinition Resolve(AssemblyNameReference name)
    {
        return Resolve(name, new ReaderParameters());
    }

    public AssemblyDefinition Resolve(AssemblyNameReference reference, ReaderParameters parameters)
    {
        parameters.AssemblyResolver ??= this;
        var readWrite = parameters.ReadWrite;
        parameters.ReadWrite = false;

        var assemblyName = reference.Name;
        if (!_assemblies.TryGetValue(assemblyName, out var assemblyBag))
        {
            if (!_assemblyCandidates.TryGetValue(assemblyName, out var assemblyCandidate))
            {
                throw new AssemblyResolutionException(reference);
            }
            var assembly = ModuleDefinition.ReadModule(assemblyCandidate.Path, parameters).Assembly;
            assemblyBag = new AssemblyBag(assembly, assemblyCandidate.IsReadOnly);
            _assemblies[assemblyName] = assemblyBag;
        }

        if (readWrite)
        {
            if (assemblyBag.IsReadOnly)
            {
                throw new ArgumentException($"Assembly {assemblyName} is not allowed to be opened for modification");
            }
            assemblyBag.Modified = true;
        }

        return assemblyBag.Definition;
    }

    private static Dictionary<string, AssemblyCandidate> GatherAssemblyCandidates(IReadOnlyCollection<string> alreadyLoadedAssemblies)
    {
        var candidates = new Dictionary<string, AssemblyCandidate>(StringComparer.Ordinal);
        // Assemblies already loaded in the host runtime before injectors run (captured from the root AppDomain on Mono
        // before entering ModTekInjectorsDomain) cannot be replaced by saving modified copies later.
        var loaded = new HashSet<string>(alreadyLoadedAssemblies ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (var searchDirectory in AssemblyDirectoryLayout.Instance.SearchDirectories)
        {
            if (!Directory.Exists(searchDirectory))
            {
                continue;
            }
            var isReadOnlyDirectory = IsReadOnlyDirectory(searchDirectory);
            foreach (var file in Directory.GetFiles(searchDirectory, "*.dll"))
            {
                var name = NormalizeAssemblyName(Path.GetFileNameWithoutExtension(file));
                if (candidates.ContainsKey(name))
                {
                    continue;
                }
                var isReadOnly = isReadOnlyDirectory || loaded.Contains(name);
                candidates[name] = new AssemblyCandidate(file, isReadOnly);
            }
        }
        return candidates;
    }
    private record AssemblyCandidate(string Path, bool IsReadOnly);

    private static bool IsReadOnlyDirectory(string directory)
    {
        var normalized = NormalizeDirectory(directory);
        return string.Equals(normalized, NormalizedModTekLibDirectory, StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith(NormalizedModTekLibDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, NormalizedCoreClrRuntimeDirectory, StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveCoreClrRuntimeDirectory()
    {
        var location = typeof(object).Assembly.Location;
        if (string.IsNullOrEmpty(location))
        {
            return null;
        }
        var directory = NormalizeDirectory(Path.GetDirectoryName(location));
        // On Mono, typeof(object).Assembly is mscorlib.dll in Managed, which must remain modifiable.
        return string.Equals(directory, NormalizedManagedDirectory, StringComparison.OrdinalIgnoreCase) ? null : directory;
    }

    private static string NormalizeAssemblyName(string fileNameWithoutExtension)
    {
        // fix wrong dll name
        return fileNameWithoutExtension == "Dapper.Unity" ? "Dapper" : fileNameWithoutExtension;
    }

    private static string NormalizeDirectory(string directory)
    {
        return Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    internal void SaveAssembliesToDisk()
    {
        FileUtils.SetupCleanDirectory(Paths.AssembliesInjectedDirectory);
        Logger.Main.Log($"Assemblies modified by injectors and saved to `{FileUtils.GetRelativePath(Paths.AssembliesInjectedDirectory)}`:");
        foreach (var kv in _assemblies.OrderBy(kv => kv.Key))
        {
            var name = kv.Key;
            var bag = kv.Value;
            if (!bag.Modified)
            {
                continue;
            }
            var path = Path.Combine(Paths.AssembliesInjectedDirectory, $"{name}.dll");
            Logger.Main.Log($"\t{Path.GetFileName(path)}");
            bag.SaveTo(path);
        }
    }

    public void Dispose()
    {
        _assemblies.Clear();
    }

    private class AssemblyBag(AssemblyDefinition definition, bool isReadOnly)
    {
        internal AssemblyDefinition Definition { get; } = definition;
        internal bool IsReadOnly { get; } = isReadOnly;
        internal bool Modified;

        public void SaveTo(string path)
        {
            using var stream = new FileStream(path, FileMode.Create);
            Definition.Write(stream);
        }
    }
}