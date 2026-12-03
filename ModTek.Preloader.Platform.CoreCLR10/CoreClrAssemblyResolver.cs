using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;

namespace ModTek.Preloader;

// Makes the preloader's own dependencies load from the coreclr10 directory on CoreCLR, and keeps track
// of assemblies the preloader loaded so later requests get the already-preloaded instance.
internal static class CoreClrAssemblyResolver
{
    private static readonly Dictionary<string, Assembly> PreloadedAssemblies = new(StringComparer.OrdinalIgnoreCase);
    private static string s_coreClrLibDirectory;
    private static string s_libDirectory;

    internal static void Install(string coreClrLibDirectory, string libDirectory)
    {
        s_coreClrLibDirectory = coreClrLibDirectory;
        s_libDirectory = libDirectory;
        AssemblyLoadContext.Default.Resolving += Resolve;
    }

    internal static void Register(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        if (!string.IsNullOrEmpty(name))
        {
            PreloadedAssemblies[name] = assembly;
        }
    }

    internal static bool TryGet(string assemblyName, out Assembly assembly)
    {
        return PreloadedAssemblies.TryGetValue(assemblyName, out assembly);
    }

    internal static bool IsBclAssembly(string name)
    {
        return string.Equals(name, "netstandard", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "mscorlib", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "System", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase);
    }

    private static Assembly Resolve(AssemblyLoadContext context, AssemblyName assemblyName)
    {
        var name = assemblyName.Name;
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (PreloadedAssemblies.TryGetValue(name, out var preloaded))
        {
            return preloaded;
        }

        // the coreclr10 variants must always win over anything in the lib directory or the Managed directory
        var path = Path.Combine(s_coreClrLibDirectory, name + ".dll");
        if (File.Exists(path))
        {
            return context.LoadFromAssemblyPath(path);
        }

        // never shadow CoreCLR's own BCL with Mono472 facades/shims from lib (e.g. netstandard, System.ValueTuple)
        if (!IsBclAssembly(name))
        {
            path = Path.Combine(s_libDirectory, name + ".dll");
            if (File.Exists(path))
            {
                return context.LoadFromAssemblyPath(path);
            }
        }

        return null;
    }
}
