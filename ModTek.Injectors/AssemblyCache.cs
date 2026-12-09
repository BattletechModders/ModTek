using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModTek.Common;
using ModTek.Common.AssemblyResolution;
using ModTek.Common.Globals;
using ModTek.Common.Utils;
using Mono.Cecil;

namespace ModTek.Injectors;

class AssemblyCache : IAssemblyResolver
{
    private readonly Dictionary<string, AssemblyBag> _assemblies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _assemblyCandidates;
    private readonly InjectorWritePolicy _writePolicy;

    internal AssemblyCache(InjectorWritePolicy writePolicy)
    {
        _assemblyCandidates = GatherAssemblyCandidates();
        _writePolicy = writePolicy;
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
            if (!_assemblyCandidates.TryGetValue(assemblyName, out var path))
            {
                throw new AssemblyResolutionException(reference);
            }
            var assembly = ModuleDefinition.ReadModule(path, parameters).Assembly;
            assemblyBag = new AssemblyBag(assembly);
            _assemblies[assemblyName] = assemblyBag;
        }

        if (readWrite)
        {
            if (!_writePolicy.CanWrite(assemblyName))
            {
                throw new ArgumentException($"Assembly {assemblyName} is read-only and cannot be opened for modification");
            }
            assemblyBag.Modified = true;
        }

        return assemblyBag.Definition;
    }

    private static Dictionary<string, string> GatherAssemblyCandidates()
    {
        var candidates = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var directory in AssemblyFileSets.CecilSearchOrder)
        {
            if (!Directory.Exists(directory))
            {
                continue;
            }
            foreach (var file in Directory.GetFiles(directory, "*.dll").OrderBy(p => p, StringComparer.Ordinal))
            {
                var name = AssemblyFileSets.NormalizeAssemblyName(Path.GetFileNameWithoutExtension(file));
                if (!candidates.ContainsKey(name))
                {
                    candidates[name] = file;
                }
            }
        }
        return candidates;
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

    private class AssemblyBag(AssemblyDefinition definition)
    {
        internal AssemblyDefinition Definition { get; } = definition;
        internal bool Modified;

        internal void SaveTo(string path)
        {
            using var stream = new FileStream(path, FileMode.Create);
            Definition.Write(stream);
        }
    }
}
