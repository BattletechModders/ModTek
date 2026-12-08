using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

namespace ModTek.Preloader;

// Makes the preloader's own dependencies load from the coreclr10 directory on CoreCLR, and keeps track
// of assemblies the preloader loaded so later requests get the already-preloaded instance.
internal sealed class CoreClrAssemblyResolver
{
    private readonly Dictionary<string, Assembly> _preloadedAssemblies = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _coreClrLibDirectory;
    private readonly string _libDirectory;
    private bool _installed;

    internal CoreClrAssemblyResolver(string coreClrLibDirectory, string libDirectory)
    {
        _coreClrLibDirectory = coreClrLibDirectory;
        _libDirectory = libDirectory;
    }

    internal void Install()
    {
        if (_installed)
        {
            return;
        }

        _installed = true;
        AssemblyLoadContext.Default.Resolving += Resolve;
    }

    internal void Register(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        if (!string.IsNullOrEmpty(name))
        {
            _preloadedAssemblies[name] = assembly;
        }
    }

    internal static bool IsBclAssembly(string name)
    {
        return string.Equals(name, "netstandard", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "mscorlib", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "System", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase);
    }

    private Assembly Resolve(AssemblyLoadContext context, AssemblyName assemblyName)
    {
        var name = assemblyName.Name;
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (_preloadedAssemblies.TryGetValue(name, out var preloaded))
        {
            return preloaded;
        }

        // the coreclr10 variants must always win over anything in the lib directory or the Managed directory
        var path = Path.Combine(_coreClrLibDirectory, name + ".dll");
        if (File.Exists(path))
        {
            return context.LoadFromAssemblyPath(path);
        }

        // never shadow CoreCLR's own BCL with Mono472 facades/shims from lib (e.g. netstandard, System.ValueTuple)
        if (!IsBclAssembly(name))
        {
            path = Path.Combine(_libDirectory, name + ".dll");
            if (File.Exists(path))
            {
                return context.LoadFromAssemblyPath(path);
            }
        }

        return null;
    }
}
