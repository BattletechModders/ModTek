using System;
using System.IO;
using ModTek.Common.Globals;

namespace ModTek.Common.AssemblyResolution;

// Fixed assembly directories. Injected and Shimmed are runtime outputs. CecilSearchOrder is the
// directory order for inputs to Cecil-based injector/shim rewrites and their cache manifests.
internal static class AssemblyFileSets
{
    internal static readonly string Injected = Paths.AssembliesInjectedDirectory;
    internal static readonly string Lib = Paths.ModTekLibDirectory;
    internal static readonly string Shimmed = Paths.AssembliesShimmedDirectory;

    internal static readonly string Managed = Paths.ManagedDirectory;

    // runtime does not include shimmed paths since those are introduced via Harmony patches on AssemblyLoad* methods
    internal static readonly string[] CecilSearchOrder = [Lib, Managed];

    internal static string NormalizeAssemblyName(string fileNameWithoutExtension)
    {
        // fix wrong dll name
        return fileNameWithoutExtension == "Dapper.Unity" ? "Dapper" : fileNameWithoutExtension;
    }

    internal static string FindAssembly(string directory, string name)
    {
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(name))
        {
            return null;
        }
        var path = Path.Combine(directory, name + ".dll");
        return File.Exists(path) ? path : null;
    }

    internal static bool Contains(string path, string directory)
    {
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(directory))
        {
            return false;
        }
        var prefix = directory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
            ? directory
            : directory + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
