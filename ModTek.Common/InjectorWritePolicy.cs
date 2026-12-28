using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModTek.Common.AssemblyResolution;

namespace ModTek.Common;

[Serializable]
internal sealed class InjectorWritePolicy
{
    private readonly string[] _nonWritableAssemblies;

    private InjectorWritePolicy(string[] nonWritableAssemblies)
    {
        _nonWritableAssemblies = nonWritableAssemblies;
    }

    internal static InjectorWritePolicy CreateForCurrentAppDomain()
    {
        var nonWritableAssemblies =
            GetHostLoadedAssemblies()
            .Concat(GetLibAssemblyNames())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new InjectorWritePolicy(nonWritableAssemblies);
    }

    internal bool CanWrite(string assemblyName)
    {
        return !Array.Exists(
            _nonWritableAssemblies,
            name => string.Equals(name, assemblyName, StringComparison.OrdinalIgnoreCase)
        );
    }

    private static IEnumerable<string> GetHostLoadedAssemblies()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetName().Name)
            .Where(name => !string.IsNullOrEmpty(name));
    }

    private static IEnumerable<string> GetLibAssemblyNames()
    {
        return Directory.GetFiles(AssemblyFileSets.Lib, "*.dll", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => !string.IsNullOrEmpty(name));
    }
}
