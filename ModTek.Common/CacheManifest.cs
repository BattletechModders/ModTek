using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ModTek.Common.AssemblyResolution;
using ModTek.Common.Globals;
using ModTek.Common.Utils;

namespace ModTek.Common;

// Shared file-timestamp manifest formatting for the injector and shimmer caches. Each cache owns its
// plugin input directory and cache data; only this serialization/ordering logic is shared.
internal static class CacheManifest
{
    // Config, Lib/Managed inputs, injected outputs (injection output validation and shimmer input),
    // and the phase's own plugin directory.
    internal static string GetActualManifestContent(string pluginDirectory, string pluginSuffix)
    {
        var files = new List<string>
        {
            Paths.PreloaderConfigFile
        };
        foreach (var directory in AssemblyFileSets.CecilSearchOrder)
        {
            AddDirectoryFiles(files, directory);
        }
        AddDirectoryFiles(files, Paths.AssembliesInjectedDirectory);
        AddDirectoryFiles(files, pluginDirectory, pluginSuffix);
        return GetContent(files);
    }

    // DLLs are the primary inputs; companion files named {dll-name}.* (configs, etc.) follow their DLL.
    private static void AddDirectoryFiles(List<string> files, string directory, string suffix = ".dll")
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        var directoryFiles = Directory.GetFiles(directory);
        var dllPrefixes = directoryFiles
            .Where(path => path.EndsWith(suffix, StringComparison.Ordinal))
            .Select(path => Path.GetFileNameWithoutExtension(path) + ".")
            .ToArray();

        foreach (var path in directoryFiles)
        {
            var fileName = Path.GetFileName(path);
            if (dllPrefixes.Any(prefix => fileName.StartsWith(prefix, StringComparison.Ordinal)))
            {
                files.Add(path);
            }
        }
    }

    private static string GetContent(IEnumerable<string> files)
    {
        var entries = files
            .Where(File.Exists)
            .Select(path => (
                Time: File.GetLastWriteTimeUtc(path).ToString("o", CultureInfo.InvariantCulture),
                Path: FileUtils.GetRelativePath(path)
            ))
            .OrderBy(entry => entry.Path, StringComparer.Ordinal)
            .Select(entry => $"{entry.Time},{entry.Path}");
        return string.Join("\0", entries.Prepend("Generated:"));
    }
}
