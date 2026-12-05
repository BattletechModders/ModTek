using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using Mono.Cecil;

namespace ModTek.Injectors;

class AssemblyCache : IAssemblyResolver
{
    private readonly Dictionary<string, AssemblyBag> _assemblies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AssemblyCandidate> _assemblyCandidates;

    internal AssemblyCache(string platformLibDirectory)
    {
        _assemblyCandidates = GatherAssemblyCandidates(platformLibDirectory);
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

    private static Dictionary<string, AssemblyCandidate> GatherAssemblyCandidates(string platformLibDirectory)
    {
        var candidates = new Dictionary<string, AssemblyCandidate>(StringComparer.Ordinal);
        // Combine assemblies already loaded in the active AppDomain with the baseline runtime assemblies
        // (needed for root-AppDomain Mono libs when running inside InjectorsAppDomain, and build-time InjectorsTask).
        var alreadyLoadedAssemblies = new HashSet<string>(
            [
                "mscorlib", "System", "System.Core", "Mono.Security", "System.Private.CoreLib", "netstandard"
            ],
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var loadedAssembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var loadedName = loadedAssembly.GetName().Name;
            if (!string.IsNullOrEmpty(loadedName))
            {
                alreadyLoadedAssemblies.Add(loadedName);
            }
        }
        foreach (var searchDirectory in AssemblySearchPolicy.GetSearchDirectories(platformLibDirectory))
        {
            if (!Directory.Exists(searchDirectory))
            {
                continue;
            }
            var isReadOnlyDirectory = AssemblySearchPolicy.IsReadOnlyDirectory(searchDirectory, platformLibDirectory);
            foreach (var file in Directory.GetFiles(searchDirectory, "*.dll"))
            {
                var name = AssemblySearchPolicy.NormalizeAssemblyName(Path.GetFileNameWithoutExtension(file));
                if (candidates.ContainsKey(name))
                {
                    continue;
                }
                var isReadOnly = isReadOnlyDirectory || alreadyLoadedAssemblies.Contains(name);
                candidates[name] = new AssemblyCandidate(file, isReadOnly);
            }
        }
        return candidates;
    }
    private record AssemblyCandidate(string Path, bool IsReadOnly);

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