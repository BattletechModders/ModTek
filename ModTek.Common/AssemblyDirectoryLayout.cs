using System;
using System.Collections.Generic;
using System.IO;
using ModTek.Common.Globals;

namespace ModTek.Common;

// Runtime-specific assembly search and caching layout derived by each platform / task host.
[Serializable]
internal sealed class AssemblyDirectoryLayout
{
    private readonly string _normalizedModTekLibDirectory = NormalizeDirectory(Paths.ModTekLibDirectory);
    private readonly string _normalizedPlatformLibDirectory;
    private readonly string _normalizedFallbackLibDirectory;

    private AssemblyDirectoryLayout(string platformLibDirectory, string fallbackLibDirectory)
    {
        if (string.IsNullOrWhiteSpace(platformLibDirectory))
        {
            throw new ArgumentException("Platform library directory must not be empty.", nameof(platformLibDirectory));
        }

        PlatformLibDirectory = platformLibDirectory;
        FallbackLibDirectory = string.IsNullOrWhiteSpace(fallbackLibDirectory) ? null : fallbackLibDirectory;

        _normalizedPlatformLibDirectory = NormalizeDirectory(PlatformLibDirectory);
        _normalizedFallbackLibDirectory = FallbackLibDirectory == null ? null : NormalizeDirectory(FallbackLibDirectory);

        var modTekLibDirectories = new List<string> { Paths.ModTekLibDirectory, PlatformLibDirectory };
        var searchDirectories = new List<string>
        {
            Paths.AssembliesOverrideDirectory,
            PlatformLibDirectory,
            Paths.ModTekLibDirectory,
            Paths.ManagedDirectory
        };
        if (FallbackLibDirectory != null)
        {
            modTekLibDirectories.Add(FallbackLibDirectory);
            searchDirectories.Add(FallbackLibDirectory);
        }

        ModTekLibDirectories = modTekLibDirectories.AsReadOnly();
        SearchDirectories = searchDirectories.AsReadOnly();
    }

    internal static AssemblyDirectoryLayout ForMono472(string mono472Directory)
    {
        if (string.IsNullOrWhiteSpace(mono472Directory))
        {
            throw new ArgumentException("Mono472 directory must not be empty.", nameof(mono472Directory));
        }

        return new AssemblyDirectoryLayout(mono472Directory, Path.Combine(mono472Directory, "fallback"));
    }

    internal static AssemblyDirectoryLayout ForCoreClr10(string coreClrDirectory)
    {
        return new AssemblyDirectoryLayout(coreClrDirectory, null);
    }

    internal string PlatformLibDirectory { get; }

    internal string FallbackLibDirectory { get; }

    internal IReadOnlyList<string> ModTekLibDirectories { get; }

    internal IReadOnlyList<string> SearchDirectories { get; }

    internal bool IsReadOnlyDirectory(string directory)
    {
        var normalized = NormalizeDirectory(directory);
        return string.Equals(normalized, _normalizedModTekLibDirectory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, _normalizedPlatformLibDirectory, StringComparison.OrdinalIgnoreCase)
            || (_normalizedFallbackLibDirectory != null
                && string.Equals(normalized, _normalizedFallbackLibDirectory, StringComparison.OrdinalIgnoreCase));
    }

    internal static string NormalizeAssemblyName(string fileNameWithoutExtension)
    {
        // fix wrong dll name
        return fileNameWithoutExtension == "Dapper.Unity" ? "Dapper" : fileNameWithoutExtension;
    }

    private static string NormalizeDirectory(string directory)
    {
        return Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
