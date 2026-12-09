using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.InteropServices;
using ModTek.Common;

namespace ModTek.Preloader;

// Resolving is a fallback after CoreCLR probing. Preserve already-preloaded assembly identities.
internal sealed class CoreClrAssemblyResolver
{
    private readonly Dictionary<string, Assembly> _preloadedAssemblies = new(StringComparer.OrdinalIgnoreCase);
    private bool _installed;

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
            || File.Exists(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), name + ".dll"));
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

        if (IsBclAssembly(name))
        {
            return null;
        }
        var path = AssemblyDirectoryLayout.Instance.FindAssembly(name);
        return path == null ? null : context.LoadFromAssemblyPath(path);
    }
}
