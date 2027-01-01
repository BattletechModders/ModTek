using System;
using System.Collections.Generic;
using System.IO;
using ModTek.Misc;

namespace ModTek.Features.Manifest.Mods;

internal static class ModsDirectoryScanner
{
    // optimize search for mod.json files
    // this implementation just shaves off like a total 10ms to 30ms on biggest mod packs compared to a simple
    // Directory.GetFiles(FilePaths.ModsDirectory, FilePaths.MOD_JSON_NAME, SearchOption.AllDirectories);
    internal static string[] FindModJsonFiles()
    {
        var results = new List<string>();
        var maxDepth = Math.Max(1, ModTek.Config.SearchModsInSubDirectoriesMaxDepth);
        var maxModNestingDepth = Math.Max(1, ModTek.Config.SearchModsInSubDirectoriesMaxNestedMods);
        foreach (var directory in Directory.EnumerateDirectories(FilePaths.ModsDirectory))
        {
            Walk(directory, 1, 0);
        }
        return results.ToArray();

        void Walk(string directory, int depth, int modNestingDepth)
        {
            var name = Path.GetFileName(directory);
            if (name[0] == '.') // ignore .git .modtek
            {
                return;
            }

            var modJsonPath = Path.Combine(directory, FilePaths.MOD_JSON_NAME);
            if (File.Exists(modJsonPath))
            {
                results.Add(modJsonPath);
                modNestingDepth++;
                if (modNestingDepth >= maxModNestingDepth || depth >= maxDepth)
                {
                    return;
                }
            }
            else if (modNestingDepth > 0)
            {
                return;
            }

            if (depth >= maxDepth)
            {
                return;
            }

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                Walk(child, depth + 1, modNestingDepth);
            }
        }
    }
}
