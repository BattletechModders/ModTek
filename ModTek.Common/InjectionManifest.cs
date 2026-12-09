using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ModTek.Common.AssemblyResolution;
using ModTek.Common.Globals;
using ModTek.Common.Utils;

namespace ModTek.Common;

// Shared hash input for injection and shim caches. Keep this independent of the injector/Cecil
// assemblies so the preloader can invalidate the shim cache without loading mod injectors.
internal static class InjectionManifest
{
    internal static string GetActualManifestContent()
    {
        var files = new List<string>
        {
            Paths.PreloaderConfigFile
        };
        foreach (var directory in AssemblyFileSets.CecilSearchOrder)
        {
            if (Directory.Exists(directory))
            {
                files.AddRange(Directory.GetFiles(directory, "*.dll"));
            }
        }
        files.AddRange(Directory.GetFiles(Paths.InjectorsDirectory));
        if (Directory.Exists(Paths.AssembliesInjectedDirectory))
        {
            files.AddRange(Directory.GetFiles(Paths.AssembliesInjectedDirectory, "*.dll"));
        }

        var entries = files
            .Select(path => (
                Time: File.GetLastWriteTimeUtc(path).ToString("o", CultureInfo.InvariantCulture),
                Path: FileUtils.GetRelativePath(path)
            ))
            .OrderBy(entry => entry.Path, StringComparer.Ordinal)
            .Select(entry => $"{entry.Time},{entry.Path}");
        return string.Join("\0", entries.Prepend("Generated:"));
    }
}
