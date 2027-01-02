using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using ModTek.Preloader.Utils;

namespace ModTek.Preloader.AssemblyResolution;

// Name-based lookup of DLLs sitting in the basedir of an assembly loaded by path. CoreCLR lacks
// basedir probing; Mono has it, but shimming can move a DLL to AssembliesShimmed and lose its
// original basedir. This lookup enables/restores basedir probing for resolver fallbacks. It is keyed
// by simple name because CoreCLR's Resolving event does not provide the requesting assembly.
internal sealed class AssemblyBasedirLookup
{
    private readonly ConcurrentDictionary<string, string> _assemblyPaths = new(StringComparer.OrdinalIgnoreCase);

    private const byte UnusedValue = 0; // value to use for _indexedDirectories ConcurrentDictionary
    private readonly ConcurrentDictionary<string, byte> _indexedDirectories = new();

    internal void AddSiblings(string assemblyFile)
    {
        var directory = Path.GetDirectoryName(assemblyFile);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory) || _indexedDirectories.ContainsKey(directory))
        {
            return;
        }

        foreach (var path in Directory.GetFiles(directory, "*.dll"))
        {
            string name;
            try
            {
                if (!PeUtils.HasManagedMetadata(path))
                {
                    continue;
                }
                name = AssemblyName.GetAssemblyName(path).Name;
            }
            catch (Exception e)
            {
                Logger.Main.Log($"Error when getting assembly name from {path}: {e}");
                continue;
            }
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }
            if (!_assemblyPaths.TryAdd(name, path) && _assemblyPaths.TryGetValue(name, out var existingPath) && existingPath != path)
            {
                Logger.Main.Log($"Warning: Assembly {name} found at {existingPath} and at {path}.");
            }
        }

        _indexedDirectories.TryAdd(directory, UnusedValue);
    }

    internal bool TryGetPath(string assemblyName, out string path)
    {
        return _assemblyPaths.TryGetValue(assemblyName, out path);
    }
}
