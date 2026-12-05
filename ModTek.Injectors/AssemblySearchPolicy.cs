using System;
using System.Collections.Generic;
using System.IO;
using ModTek.Common.Globals;
using Mono.Cecil;

namespace ModTek.Injectors;

internal static class AssemblySearchPolicy
{
    internal static IReadOnlyList<string> GetModTekLibDirectories(string platformLibDirectory)
    {
        if (string.IsNullOrEmpty(platformLibDirectory))
        {
            return new[] { Paths.ModTekLibDirectory };
        }

        return new[] { Paths.ModTekLibDirectory, platformLibDirectory };
    }

    internal static IReadOnlyList<string> GetSearchDirectories(string platformLibDirectory)
    {
        if (string.IsNullOrEmpty(platformLibDirectory))
        {
            return new[]
            {
                Paths.AssembliesOverrideDirectory,
                Paths.ModTekLibDirectory,
                Paths.ManagedDirectory
            };
        }

        return new[]
        {
            Paths.AssembliesOverrideDirectory,
            platformLibDirectory,
            Paths.ModTekLibDirectory,
            Paths.ManagedDirectory
        };
    }

    internal static bool IsReadOnlyDirectory(string directory, string platformLibDirectory)
    {
        var normalized = NormalizeDirectory(directory);
        if (string.Equals(normalized, NormalizeDirectory(Paths.ModTekLibDirectory), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.IsNullOrEmpty(platformLibDirectory)
            && string.Equals(normalized, NormalizeDirectory(platformLibDirectory), StringComparison.OrdinalIgnoreCase);
    }

    internal static string NormalizeAssemblyName(string fileNameWithoutExtension)
    {
        // fix wrong dll name
        return fileNameWithoutExtension == "Dapper.Unity" ? "Dapper" : fileNameWithoutExtension;
    }

    internal static DefaultAssemblyResolver CreateReadOnlyResolver(string platformLibDirectory)
    {
        var resolver = new DefaultAssemblyResolver();
        foreach (var existing in resolver.GetSearchDirectories())
        {
            resolver.RemoveSearchDirectory(existing);
        }
        foreach (var directory in GetSearchDirectories(platformLibDirectory))
        {
            if (Directory.Exists(directory))
            {
                resolver.AddSearchDirectory(directory);
            }
        }
        return resolver;
    }

    private static string NormalizeDirectory(string directory)
    {
        return Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
