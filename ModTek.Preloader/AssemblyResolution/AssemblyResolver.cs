using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ModTek.Common.AssemblyResolution;
using ModTek.Preloader.Shimmers;
using Mono.Cecil;

namespace ModTek.Preloader.AssemblyResolution;

// Runtime resolution policy, shim-path preparation, and read-only Cecil resolver factory shared by
// the Mono and CoreCLR adapters. Resolution order is loaded assemblies, Injected, Lib, Basedir,
// Managed. BasedirLookup only needs sibling directories of arbitrary explicit-load paths; fixed
// search directories already have their own lookup step.
internal sealed class AssemblyResolver
{
    private volatile bool _injectedAvailable;

    internal AssemblyBasedirLookup BasedirLookup { get; } = new();

    // The injected output is only an input after the injector phase has produced/validated it.
    internal void EnableInjected() => _injectedAvailable = true;

    // Loads a resolved assembly path using the runtime-specific load context.
    // path: resolved DLL path. sourceDirectory: directory that supplied it, or null for Basedir.
    internal delegate Assembly ResolvedAssemblyLoader(string path, string sourceDirectory);
    internal Assembly Resolve(AssemblyName assemblyName, ResolvedAssemblyLoader loadAssembly)
    {
        var name = assemblyName?.Name;
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(
            assembly => !assembly.IsDynamic && string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase)
        );
        if (loaded != null)
        {
            return loaded;
        }

        var path = FindAssemblyPath(name, out var sourceDirectory);
        return path == null ? null : loadAssembly(path, sourceDirectory);
    }

    internal string FindAssemblyPath(string name) => FindAssemblyPath(name, out _);

    // sourceDirectory is the directory that supplied the path, or null for the basedir lookup.
    private string FindAssemblyPath(string name, out string sourceDirectory)
    {
        sourceDirectory = null;
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (_injectedAvailable && TryFindInDirectory(AssemblyFileSets.Injected, name, out var path, out sourceDirectory))
        {
            return path;
        }
        if (TryFindInDirectory(AssemblyFileSets.Lib, name, out path, out sourceDirectory))
        {
            return path;
        }
        if (BasedirLookup.TryGetPath(name, out path))
        {
            return path;
        }
        return TryFindInDirectory(AssemblyFileSets.Managed, name, out path, out sourceDirectory) ? path : null;
    }

    private static bool TryFindInDirectory(string directory, string name, out string path, out string sourceDirectory)
    {
        path = AssemblyFileSets.FindAssembly(directory, name);
        if (path == null)
        {
            sourceDirectory = null;
            return false;
        }
        sourceDirectory = directory;
        return true;
    }

    internal ShimmerService ShimmerService { get; set; }
    internal void InjectShimIfNecessary(ref string assemblyFile)
    {
        if (string.IsNullOrEmpty(assemblyFile))
        {
            return;
        }
        try
        {
            var path = Path.GetFullPath(assemblyFile);
            assemblyFile = path;

            // dont shim libs we dont need to (not necessary since we know, or already done)
            if (AssemblyFileSets.Contains(path, AssemblyFileSets.Shimmed)
                || AssemblyFileSets.Contains(path, AssemblyFileSets.Lib))
            {
                return;
            }

            // Managed game assemblies don't need rewriting except Assembly-CSharp.dll, which references legacy 0Harmony 1.2.
            if (AssemblyFileSets.Contains(path, AssemblyFileSets.Managed)
                && !string.Equals(Path.GetFileName(path), "Assembly-CSharp.dll", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            // only add siblings for dlls not already on the search path
            if (!AssemblyFileSets.Contains(path, AssemblyFileSets.Injected)
                && !AssemblyFileSets.Contains(path, AssemblyFileSets.Managed))
            {
                BasedirLookup.AddSiblings(path);
            }

            ShimmerService?.InjectShimIfNecessary(ref assemblyFile);
        }
        catch (Exception e)
        {
            Logger.Main.Log("Error preparing assembly load for shim: " + e);
        }
    }

    internal static DefaultAssemblyResolver CreateReadOnlyMonoCecilResolver()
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
}
