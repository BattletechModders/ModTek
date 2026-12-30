using System;
using System.IO;
using Mono.Cecil;

namespace ModTek.Preloader.Platform.CoreCLR10.CompatShimmer;

public static class Shimmer
{
    public static bool Shim(AssemblyDefinition assembly)
    {
        if (assembly.Name.Name == UnityCoreModuleRewriter.AssemblyName)
        {
            return UnityCoreModuleRewriter.Patch(assembly);
        }

        if (IsModAssembly(assembly))
        {
            var accessGranted = AccessChecksRewriter.AddIgnoresAccessChecksTo(assembly);
            var coreClrCompat = CoreClrCompatRewriter.Patch(assembly);
            return accessGranted || coreClrCompat;
        }

        return false;
    }

    private static bool IsModAssembly(AssemblyDefinition assembly)
    {
        var path = assembly.MainModule.FileName;
        if (string.IsNullOrEmpty(path))
        {
            // In-memory assembly loads are treated as mod assemblies, matching the previous shim pipeline.
            return true;
        }

        path = Path.GetFullPath(path);

        return IsUnder(path, ModsDirectoryPrefix)
               && !IsUnder(path, ModTekDirectoryPrefix)
               && !IsUnder(path, DotModTekDirectoryPrefix);

        bool IsUnder(string checkPath, string directoryPrefix)
        {
            return checkPath.StartsWith(directoryPrefix, StringComparison.Ordinal);
        }
    }

    // Mods/ModTek/Shimmers -> Mods/
    private static readonly string ModsDirectoryPrefix = Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(typeof(Shimmer).Assembly.Location)!,
        "..",
        ".."
    )) + Path.DirectorySeparatorChar;
    private static readonly string ModTekDirectoryPrefix = Path.Combine(ModsDirectoryPrefix, "ModTek") + Path.DirectorySeparatorChar;
    private static readonly string DotModTekDirectoryPrefix = Path.Combine(ModsDirectoryPrefix, ".modtek") + Path.DirectorySeparatorChar;
}
